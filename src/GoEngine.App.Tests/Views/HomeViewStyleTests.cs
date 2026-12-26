using System.Globalization;
using System.Text.RegularExpressions;
using GoEngine.App.Services;

namespace GoEngine.App.Tests;

/// <summary>Страж разметки главного экрана: токены темы, общие классы и доступность.</summary>
/// <remarks>
/// <para>
/// Регрессия 2026-11-10: цвета основной карточки «Партия с ИИ» задавались стилями
/// <c>Button.home-card.primary TextBlock.home-card-title/caption</c>, объявленными до общих
/// стилей тех же TextBlock. В Avalonia при равном приоритете побеждает объявленный позже,
/// поэтому на акценте рисовались обычные цвета темы, а подпись становилась почти невидимой.
/// </para>
/// <para>
/// Тест читает ту же разметку, что уезжает в приложение (Content в GoEngine.App.Tests.csproj),
/// и требует локальных значений: они важнее любого порядка стилей и не могут «переехать»
/// при будущей правке файла.
/// </para>
/// </remarks>
public sealed class HomeViewStyleTests
{
    /// <summary>Разметка главного экрана, включённая в выходные файлы тестов.</summary>
    private static readonly string Markup = ReadMarkup();

    [Fact]
    public void Заголовок_Основной_Карточки_Задаёт_Цвет_На_Акценте_Локально()
    {
        var block = Element("AiTitle");

        Assert.Contains(
            "Foreground=\"{DynamicResource AppOnAccentBrush}\"",
            block,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Подпись_Основной_Карточки_Задаёт_Приглушённый_Цвет_На_Акценте_Локально()
    {
        var block = Element("AiCaption");

        Assert.Contains(
            "Foreground=\"{DynamicResource AppOnAccentMutedBrush}\"",
            block,
            StringComparison.Ordinal);

        // Полупрозрачность — не цвет: на светлом акценте она уводила контраст ниже нормы,
        // а на тёмном делала подпись серой. Цвет приходит отдельным токеном (D-125).
        Assert.DoesNotContain("Opacity=", block, StringComparison.Ordinal);
    }

    [Fact]
    public void Цвет_На_Акценте_Не_Задаётся_Стилем_Который_Может_Быть_Перекрыт_Порядком()
    {
        // Этих селекторов не должно быть: их перекрывали общие стили, объявленные ниже.
        // Оставляем проверку только на создавшую дефект комбинацию селекторов.
        var selector = new Regex(
            "Style\\s+Selector=\"Button\\.home-card\\.primary\\s+TextBlock\\.home-card-(title|caption)\"",
            RegexOptions.None,
            TimeSpan.FromSeconds(2));

        Assert.DoesNotMatch(selector, Markup);
    }

    [Fact]
    public void Карточки_Одного_Класса_И_Только_Партия_С_ИИ_Акцентная()
    {
        var cards = Regex.Matches(
            Markup,
            "<Button\\b[^>]*Classes=\"home-card[^\"]*\"[^>]*>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.Equal(4, cards.Count);

        var accent = cards
            .Where(match => match.Value.Contains("primary", StringComparison.Ordinal))
            .ToArray();

        Assert.Single(accent);
        Assert.Contains("x:Name=\"AiCard\"", accent[0].Value, StringComparison.Ordinal);
        Assert.DoesNotContain("home-menu", Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Карточки_Берут_Поверхность_Рамку_Радиус_И_Тень_Из_Токенов()
    {
        var card = StyleBlock("Button.home-card");

        Assert.Equal("{DynamicResource AppSurfaceBrush}", Value(card, "Background"));
        Assert.Equal("{DynamicResource AppBorderBrush}", Value(card, "BorderBrush"));
        Assert.Equal("{DynamicResource AppRadiusLarge}", Value(card, "CornerRadius"));

        var presenter = StyleBlock("Button.home-card /template/ ContentPresenter#PART_ContentPresenter");

        Assert.Equal("{DynamicResource AppRadiusLarge}", Value(presenter, "CornerRadius"));
        Assert.Equal("{DynamicResource AppShadowCard}", Value(presenter, "BoxShadow"));
    }

    [Fact]
    public void Акцентная_Карточка_Берёт_Фон_И_Текст_Из_Токенов_Акцента()
    {
        var primary = StyleBlock("Button.home-card.primary");

        Assert.Equal("{DynamicResource AppAccentBrush}", Value(primary, "Background"));
        Assert.Equal("{DynamicResource AppAccentBrush}", Value(primary, "BorderBrush"));
        Assert.Equal("{DynamicResource AppOnAccentBrush}", Value(primary, "Foreground"));
        Assert.Equal(
            "{DynamicResource AppSegmentedBgBrush}",
            Value(StyleBlock("Border.home-card-icon"), "Background"));
        Assert.Contains(
            "Foreground=\"{DynamicResource AppOnAccentBrush}\"",
            Element("AiTitle"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Наведение_Карточки_Поднимает_Тень_И_Акцентирует_Рамку()
    {
        var hover = StyleBlock("Button.home-card:pointerover /template/ ContentPresenter#PART_ContentPresenter");

        Assert.Equal("{DynamicResource AppAccentBrush}", Value(hover, "BorderBrush"));
        Assert.Equal("{DynamicResource AppShadowOverlay}", Value(hover, "BoxShadow"));
    }

    [Fact]
    public void Наведение_Карточки_Подчёркивает_Заголовок_Акцентом()
    {
        var hoverTitle = StyleBlock("Button.home-card:pointerover TextBlock.home-card-title");

        Assert.Contains("Location=\"Underline\"", hoverTitle, StringComparison.Ordinal);
        Assert.Contains("Stroke=\"{DynamicResource AppAccentBrush}\"", hoverTitle, StringComparison.Ordinal);
    }

    [Fact]
    public void Стрелка_Карточки_Круглая_И_Содержит_Шеврон()
    {
        var arrow = StyleBlock("Border.home-card-arrow");

        Assert.Equal("{DynamicResource AppRadiusPill}", Value(arrow, "CornerRadius"));
        Assert.Contains("Classes=\"home-card-arrow\"", Markup, StringComparison.Ordinal);
        Assert.Contains("Classes=\"home-card-chevron\"", Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Подложка_Стрелки_Прозрачна()
    {
        var arrow = StyleBlock("Border.home-card-arrow");

        Assert.Equal("Transparent", Value(arrow, "Background"));
        Assert.DoesNotContain("Selector=\"Button.home-card.primary Border.home-card-arrow\"", Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Шеврон_Стрелки_Берёт_Цвет_Текста_Карточки()
    {
        var chevron = StyleBlock("Border.home-card-arrow Path");
        var primary = StyleBlock("Button.home-card.primary Border.home-card-arrow Path");

        Assert.Equal("{DynamicResource AppTextBrush}", Value(chevron, "Fill"));
        Assert.Equal("0.7", Value(chevron, "Opacity"));
        Assert.Equal("{DynamicResource AppOnAccentBrush}", Value(primary, "Fill"));
    }

    [Fact]
    public void Иконка_Обычной_Карточки_Берёт_Знак_Акцентом()
    {
        var icon = StyleBlock("Border.home-card-icon Path");

        Assert.Equal("{DynamicResource AppAccentBrush}", Value(icon, "Fill"));
    }

    [Fact]
    public void Иконка_Акцентной_Карточки_На_Полупрозрачной_Подложке_Со_Знаком_На_Акценте()
    {
        var icon = StyleBlock("Button.home-card.primary Border.home-card-icon");
        var path = StyleBlock("Button.home-card.primary Border.home-card-icon Path");
        var stroke = StyleBlock("Button.home-card.primary Border.home-card-icon Path.home-card-icon-stroke");

        Assert.Equal("{DynamicResource AppOnAccentOverlayBrush}", Value(icon, "Background"));
        Assert.Equal("{DynamicResource AppAccentTextBrush}", Value(path, "Fill"));
        Assert.Equal("{DynamicResource AppAccentTextBrush}", Value(stroke, "Stroke"));
        Assert.Contains("AppOnAccentOverlayBrush", Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Подпись_Карточки_Тринадцать_Пикселей()
    {
        var caption = StyleBlock("TextBlock.home-card-caption");

        Assert.Equal("13", Value(caption, "FontSize"));
    }

    [Fact]
    public void Заголовок_Берёт_Общий_Класс()
    {
        var title = Element("TitleText");

        Assert.Contains("Classes=\"app-title\"", title, StringComparison.Ordinal);
        Assert.DoesNotContain("home-title", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("FontSize=", title, StringComparison.Ordinal);
    }

    [Fact]
    public void Надзаголовок_GO_ENGINE_Удалён_Из_Разметки()
    {
        // Задача 1: HomeEyebrow и его класс удалены вместе с надписью «GO ENGINE · ИГРА ГО».
        Assert.DoesNotContain("HomeEyebrow", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("GO ENGINE", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("ИГРА ГО", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("app-eyebrow", Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Бренд_И_Версия_В_Разметке_Совпадают_С_Константами()
    {
        Assert.Contains($"Text=\"{AppIdentity.ShortName}\"", Element("BrandTitle"), StringComparison.Ordinal);
        Assert.Contains($"Text=\"{AppIdentity.Subtitle}\"", Element("BrandSubtitle"), StringComparison.Ordinal);
        Assert.Contains($"Text=\"{AppIdentity.Name}\"", Element("HomeVersionText"), StringComparison.Ordinal);
    }

    [Fact]
    public void Верхняя_Полоса_Берёт_Фон_И_Линию_Из_Токенов()
    {
        var bar = StyleBlock("Border.home-topbar");

        Assert.Equal("{DynamicResource AppSurfaceStrongBrush}", Value(bar, "Background"));
        Assert.Equal("{DynamicResource AppLineBrush}", Value(bar, "BorderBrush"));
        Assert.Equal("0,0,0,1", Value(bar, "BorderThickness"));
    }

    [Fact]
    public void На_Главном_Нет_Переключателя_Скина_В_Разметке()
    {
        Assert.DoesNotContain("skin-switch", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("skin-swatch", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("skin-drop", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("SkinCedarButton", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("SkinObsidianButton", Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void На_Главном_Нет_Подписи_О_Двух_Скинах_В_Разметке()
    {
        Assert.DoesNotContain("HomeFootText", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("home-foot-text", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("один стиль на всю игру", Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Знак_Бренда_Берёт_Кисти_Из_Токенов_Темы()
    {
        // Токены скинов (AppSkinCedarBrush/AppSkinObsidianBrush) остаются в UiTheme.axaml,
        // но главный экран больше не показывает переключатель и не дублирует их.
        Assert.Contains("AppStoneBrush", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("AppSkinCedarBrush", Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("AppSkinObsidianBrush", Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Карточки_Не_Добавляют_Новых_Цветов()
    {
        var hex = new Regex("#[0-9A-Fa-f]{3,8}", RegexOptions.None, TimeSpan.FromSeconds(2));

        Assert.DoesNotMatch(hex, Markup);
    }

    [Fact]
    public void Карточки_Не_Задают_Курсорных_Свойств_В_Стилях()
    {
        // Тестовая среда без платформы падает на ICursorFactory, поэтому курсор в стилях не задаётся.
        Assert.DoesNotContain("Cursor", Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Компактная_Иконка_Берёт_Радиус_Из_Токена()
    {
        var icon = StyleBlock("Button.home-card.compact Border.home-card-icon");

        Assert.Equal("{DynamicResource AppRadiusSmall}", Value(icon, "CornerRadius"));
    }

    [Fact]
    public void Цель_Нажатия_Карточки_Не_Меньше_72_На_Телефоне()
    {
        var desktop = double.Parse(Value(StyleBlock("Button.home-card"), "MinHeight"), CultureInfo.InvariantCulture);
        var compact = double.Parse(
            Value(StyleBlock("Button.home-card.compact"), "MinHeight"),
            CultureInfo.InvariantCulture);

        Assert.True(desktop >= 72, $"высота карточки на столе {desktop} меньше 72");
        Assert.True(compact >= 72, $"высота карточки на телефоне {compact} меньше 72");
    }

    /// <summary>Возвращает разметку TextBlock по имени.</summary>
    /// <param name="name">Значение <c>x:Name</c>.</param>
    /// <returns>Текст элемента вместе с атрибутами.</returns>
    private static string Element(string name)
    {
        var pattern = "<TextBlock\\b[^>]*x:Name=\"" + Regex.Escape(name) + "\"[^>]*/>";
        var match = Regex.Match(Markup, pattern, RegexOptions.None, TimeSpan.FromSeconds(2));

        Assert.True(match.Success, "в HomeView.axaml нет TextBlock x:Name=\"" + name + "\"");

        return match.Value;
    }

    /// <summary>Возвращает текст правила по точному селектору.</summary>
    /// <param name="selector">Селектор правила.</param>
    /// <returns>Содержимое элемента Style.</returns>
    private static string StyleBlock(string selector)
    {
        var pattern = "<Style\\s+Selector=\"" + Regex.Escape(selector) + "\"\\s*>(?<body>.*?)</Style>";
        var match = Regex.Match(Markup, pattern, RegexOptions.Singleline, TimeSpan.FromSeconds(2));

        Assert.True(match.Success, $"в HomeView.axaml нет стиля {selector}");

        return match.Groups["body"].Value;
    }

    /// <summary>Значение сеттера свойства из текста правила.</summary>
    /// <param name="block">Текст правила.</param>
    /// <param name="property">Имя свойства.</param>
    /// <returns>Значение сеттера как записано.</returns>
    private static string Value(string block, string property)
    {
        var match = Regex.Match(
            block,
            "Property=\"" + Regex.Escape(property) + "\"\\s+Value=\"(?<value>[^\"]+)\"",
            RegexOptions.None,
            TimeSpan.FromSeconds(2));

        Assert.True(match.Success, $"в правиле нет свойства {property}");

        return match.Groups["value"].Value;
    }

    /// <summary>Читает разметку главного экрана из каталога тестовой сборки.</summary>
    /// <returns>Текст XAML.</returns>
    private static string ReadMarkup()
    {
        var directory = Path.GetDirectoryName(typeof(HomeViewStyleTests).Assembly.Location)!;

        return File.ReadAllText(Path.Combine(directory, "Views", "HomeView.axaml"));
    }
}

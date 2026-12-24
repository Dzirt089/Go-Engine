using System.Globalization;
using System.Text.RegularExpressions;

namespace GoEngine.App.Tests;

/// <summary>Страж разметки главного экрана: цвета «на акценте» заданы локально (R-003, D-125) и токены темы.</summary>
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
        var block = Element("GameTitle");

        Assert.Contains(
            "Foreground=\"{DynamicResource AppOnAccentBrush}\"",
            block,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Подпись_Основной_Карточки_Задаёт_Приглушённый_Цвет_На_Акценте_Локально()
    {
        var block = Element("GameCaption");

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
        Assert.Contains("x:Name=\"GameCard\"", accent[0].Value, StringComparison.Ordinal);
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
            "{DynamicResource AppAccentSoftBrush}",
            Value(StyleBlock("Border.home-card-icon"), "Background"));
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
    public void Цель_Нажатия_Карточки_Не_Меньше_72_На_Телефоне()
    {
        var desktop = double.Parse(Value(StyleBlock("Button.home-card"), "MinHeight"), CultureInfo.InvariantCulture);
        var compact = double.Parse(
            Value(StyleBlock("Button.home-card.compact"), "MinHeight"),
            CultureInfo.InvariantCulture);

        Assert.True(desktop >= 72, $"высота карточки на столе {desktop} меньше 72");
        Assert.True(compact >= 72, $"высота карточки на телефоне {compact} меньше 72");
    }

    /// <summary>Возвращает разметку элемента по имени.</summary>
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

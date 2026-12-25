using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using GoEngine.App.Services;
using GoEngine.App.Services.Updates;
using GoEngine.App.Views;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace GoEngine.App.Tests;

/// <summary>Тесты главного экрана: верхняя полоса, заголовок и четыре карточки выбора.</summary>
/// <remarks>
/// <para>
/// Экран не принимает решений: карточки и переключатель скина только поднимают события, а раздел
/// и тему показывает оболочка. Поэтому здесь проверяются сами элементы, события выбора,
/// доступность и раскладка в размеры телефона (360) и настольного окна (920), без окна
/// и графической платформы.
/// </para>
/// <para>
/// «Меню» — такая же карточка в сетке, как режимы, без отдельной нижней кнопки: на рабочем
/// столе четыре карточки стоят 2×2, на телефоне — одним столбцом в порядке чтения.
/// </para>
/// </remarks>
public sealed class HomeViewTests
{
    /// <summary>Ширина телефона из живой приёмки: 360 dp.</summary>
    private const double PhoneWidth = 360;

    /// <summary>Высота телефона из живой приёмки.</summary>
    private const double PhoneHeight = 780;

    /// <summary>Ширина настольного окна по умолчанию (<c>MainWindow</c>).</summary>
    private const double WindowWidth = 920;

    /// <summary>Высота настольного окна по умолчанию (<c>MainWindow</c>).</summary>
    private const double WindowHeight = 720;

    /// <summary>Неакцентные карточки: проверяются на отсутствие класса <c>primary</c>.</summary>
    private static readonly string[] NonAccentCards = ["NetworkCard", "LessonCard", "MenuCard"];

    /// <summary>Порядок карточек на экране: ИИ, друг, обучение, меню.</summary>
    private static readonly string[] CardOrder = ["AiCard", "NetworkCard", "LessonCard", "MenuCard"];

    /// <summary>Ожидаемый порядок событий при нажатии карточек.</summary>
    private static readonly string[] EventOrder = ["game", "network", "lessons", "menu"];

    [Fact]
    public void Главный_Экран_Показывает_Заголовок_И_Подзаголовок()
    {
        var home = new HomeView();

        Assert.Equal("Во что будем играть?", home.FindControl<TextBlock>("TitleText")!.Text);
        Assert.Equal("Выберите, чем хотите заняться.", home.FindControl<TextBlock>("SubtitleText")!.Text);
    }

    [Fact]
    public void Главный_Экран_Показывает_Надзаголовок()
    {
        var home = new HomeView();
        var eyebrow = home.FindControl<TextBlock>("HomeEyebrow")!;

        Assert.Equal("GO ENGINE · ИГРА ГО", eyebrow.Text);
        Assert.Contains("app-eyebrow", eyebrow.Classes);
    }

    [Fact]
    public void Верхняя_Полоса_Показывает_Бренд()
    {
        var home = new HomeView();

        Assert.NotNull(home.FindControl<Border>("HomeTopBar"));
        Assert.Equal("Go Engine", home.FindControl<TextBlock>("BrandTitle")!.Text);
        Assert.Equal("ИГРА ГО", home.FindControl<TextBlock>("BrandSubtitle")!.Text);
    }

    [Fact]
    public void Версия_На_Главном_Экране_Берётся_Из_AppVersion()
    {
        var home = new HomeView();
        var version = home.FindControl<TextBlock>("HomeVersionText")!;

        Assert.True(
            version.Text?.StartsWith("Go Engine ", StringComparison.Ordinal) == true,
            $"версия «{version.Text}» не начинается с «Go Engine »");
        Assert.Equal($"Go Engine {AppVersion.Display}", version.Text);
    }

    [Fact]
    public void Заголовок_Имеет_Общий_Класс_AppTitle()
    {
        var home = new HomeView();
        var title = home.FindControl<TextBlock>("TitleText")!;

        Assert.Contains("app-title", title.Classes);
        Assert.DoesNotContain("home-title", title.Classes);
    }

    [Fact]
    public void Подвал_Показывает_Подпись_Двух_Скинов()
    {
        var home = new HomeView();

        Assert.Equal(
            "Тёплый кедр ↔ Обсидиан и нефрит · один стиль на всю игру",
            home.FindControl<TextBlock>("HomeFootText")!.Text);
    }

    [Theory]
    [InlineData("SkinCedarButton", "Тёплый кедр")]
    [InlineData("SkinObsidianButton", "Обсидиан и нефрит")]
    public void Кнопка_Скина_Озвучена_Для_Экранного_Диктора(string buttonName, string expectedName)
    {
        var home = new HomeView();
        var button = home.FindControl<Button>(buttonName);

        Assert.NotNull(button);
        Assert.Equal(expectedName, AutomationProperties.GetName(button));
    }

    [Fact]
    public void Клик_По_Кедру_Просит_Светлую_Тему()
    {
        var home = new HomeView();
        ThemeChoice? reported = null;
        home.ThemeRequested += (_, choice) => reported = choice;

        Click(home.FindControl<Button>("SkinCedarButton")!);

        Assert.Equal(ThemeChoice.Light, reported);
    }

    [Fact]
    public void Клик_По_Обсидиану_Просит_Тёмную_Тему()
    {
        var home = new HomeView();
        ThemeChoice? reported = null;
        home.ThemeRequested += (_, choice) => reported = choice;

        Click(home.FindControl<Button>("SkinObsidianButton")!);

        Assert.Equal(ThemeChoice.Dark, reported);
    }

    [Fact]
    public void Светлая_Тема_Отмечает_Кедр()
    {
        var home = new HomeView();

        home.SetTheme(ThemeChoice.Light);

        Assert.Contains("active", home.FindControl<Button>("SkinCedarButton")!.Classes);
        Assert.DoesNotContain("active", home.FindControl<Button>("SkinObsidianButton")!.Classes);
    }

    [Fact]
    public void Тёмная_Тема_Отмечает_Обсидиан()
    {
        var home = new HomeView();

        home.SetTheme(ThemeChoice.Dark);

        Assert.DoesNotContain("active", home.FindControl<Button>("SkinCedarButton")!.Classes);
        Assert.Contains("active", home.FindControl<Button>("SkinObsidianButton")!.Classes);
    }

    [Fact]
    public void Системная_Светлая_Тема_Отмечает_Кедр()
    {
        var home = new HomeView();

        home.SetTheme(ThemeChoice.System, ThemeVariant.Light);

        Assert.Contains("active", home.FindControl<Button>("SkinCedarButton")!.Classes);
        Assert.DoesNotContain("active", home.FindControl<Button>("SkinObsidianButton")!.Classes);
    }

    [Fact]
    public void Системная_Тёмная_Тема_Отмечает_Обсидиан()
    {
        var home = new HomeView();

        home.SetTheme(ThemeChoice.System, ThemeVariant.Dark);

        Assert.DoesNotContain("active", home.FindControl<Button>("SkinCedarButton")!.Classes);
        Assert.Contains("active", home.FindControl<Button>("SkinObsidianButton")!.Classes);
    }

    [Fact]
    public void Главный_Экран_Показывает_Ровно_Четыре_Карточки()
    {
        var home = Layout(PhoneWidth);
        var cards = home
            .GetLogicalDescendants()
            .OfType<Button>()
            .Where(button => button.Classes.Contains("home-card"))
            .ToArray();

        Assert.NotNull(home.FindControl<Button>("AiCard"));
        Assert.NotNull(home.FindControl<Button>("NetworkCard"));
        Assert.NotNull(home.FindControl<Button>("LessonCard"));
        Assert.NotNull(home.FindControl<Button>("MenuCard"));
        Assert.Null(home.FindControl<Button>("ProblemCard"));
        Assert.Equal(4, cards.Length);
    }

    [Theory]
    [InlineData("AiTitle", "AiCaption", "Партия с ИИ", "Сыграйте с компьютером")]
    [InlineData("NetworkTitle", "NetworkCaption", "Партия с другом", "Играйте вдвоём по сети")]
    [InlineData("LessonTitle", "LessonCaption", "Обучение", "Уроки, партии и задачи")]
    [InlineData("MenuTitle", "MenuCaption", "Меню", "Оформление, словарь и выход")]
    public void Карточка_Показывает_Точные_Подписи(
        string titleName,
        string captionName,
        string title,
        string caption)
    {
        var home = new HomeView();

        Assert.Equal(title, home.FindControl<TextBlock>(titleName)!.Text);
        Assert.Equal(caption, home.FindControl<TextBlock>(captionName)!.Text);
    }

    [Fact]
    public void Карточки_Поднимают_События_Выбора()
    {
        var home = new HomeView();
        var raised = new List<string>();

        home.GameRequested += (_, _) => raised.Add("game");
        home.NetworkRequested += (_, _) => raised.Add("network");
        home.LessonsRequested += (_, _) => raised.Add("lessons");
        home.MenuRequested += (_, _) => raised.Add("menu");

        Click(home.FindControl<Button>("AiCard")!);
        Click(home.FindControl<Button>("NetworkCard")!);
        Click(home.FindControl<Button>("LessonCard")!);
        Click(home.FindControl<Button>("MenuCard")!);

        Assert.Equal(EventOrder, raised);
    }

    [Fact]
    public void Карточка_Партии_С_ИИ_Акцентная()
    {
        var home = new HomeView();
        var game = home.FindControl<Button>("AiCard")!;

        Assert.Contains("home-card", game.Classes);
        Assert.Contains("primary", game.Classes);

        foreach (var name in NonAccentCards)
        {
            var card = home.FindControl<Button>(name)!;

            Assert.Contains("home-card", card.Classes);
            Assert.DoesNotContain("primary", card.Classes);
        }
    }

    [Fact]
    public void Меню_Оформлено_Такой_Же_Карточкой_В_Сетке()
    {
        // «Меню» — четвёртая равноправная карточка, а не отдельная нижняя кнопка.
        var home = Layout(PhoneWidth);
        var menu = home.FindControl<Button>("MenuCard")!;
        var caption = home.FindControl<TextBlock>("MenuCaption")!;

        Assert.Contains("home-card", menu.Classes);
        Assert.DoesNotContain("home-menu", menu.Classes);
        Assert.NotNull(home.FindControl<Border>("MenuIcon"));
        Assert.Equal("Оформление, словарь и выход", caption.Text);
        Assert.NotEmpty(menu.GetLogicalDescendants().OfType<ShapePath>());
    }

    [Theory]
    [InlineData("AiCard", "AiIcon", "AiTitle", "AiCaption")]
    [InlineData("NetworkCard", "NetworkIcon", "NetworkTitle", "NetworkCaption")]
    [InlineData("LessonCard", "LessonIcon", "LessonTitle", "LessonCaption")]
    [InlineData("MenuCard", "MenuIcon", "MenuTitle", "MenuCaption")]
    public void Карточка_Содержит_Иконку_Заголовок_Подпись_И_Шеврон(
        string cardName,
        string iconName,
        string titleName,
        string captionName)
    {
        var home = new HomeView();
        var card = home.FindControl<Button>(cardName)!;
        var icon = home.FindControl<Border>(iconName);

        Assert.NotNull(icon);
        Assert.Contains("home-card-icon", icon!.Classes);
        Assert.NotEmpty(icon.GetLogicalDescendants().OfType<ShapePath>());
        Assert.NotNull(home.FindControl<TextBlock>(titleName));
        Assert.NotNull(home.FindControl<TextBlock>(captionName));
        Assert.Single(
            card.GetLogicalDescendants().OfType<ShapePath>(),
            path => path.Classes.Contains("home-card-chevron"));
    }

    [Theory]
    [InlineData("AiCard")]
    [InlineData("NetworkCard")]
    [InlineData("LessonCard")]
    [InlineData("MenuCard")]
    public void У_Карточки_Круглая_Стрелка_С_Шевроном(string cardName)
    {
        var home = new HomeView();
        var card = home.FindControl<Button>(cardName)!;
        var arrow = card
            .GetLogicalDescendants()
            .OfType<Border>()
            .Single(border => border.Classes.Contains("home-card-arrow"));

        Assert.Single(
            arrow.GetLogicalDescendants().OfType<ShapePath>(),
            path => path.Classes.Contains("home-card-chevron"));
    }

    [Theory]
    [InlineData("AiCard", "Партия с ИИ")]
    [InlineData("NetworkCard", "Партия с другом")]
    [InlineData("LessonCard", "Обучение")]
    [InlineData("MenuCard", "Меню")]
    public void Карточка_Озвучена_Для_Экранного_Диктора(string cardName, string expectedName)
    {
        var home = new HomeView();
        var card = home.FindControl<Button>(cardName)!;

        Assert.Equal(expectedName, AutomationProperties.GetName(card));
    }

    [Fact]
    public void На_Телефоне_Карточки_В_Один_Столбец()
    {
        var home = Layout(PhoneWidth);
        var grid = home.FindControl<UniformGrid>("CardsGrid")!;
        var cards = Cards(home);

        Assert.True(home.IsCompactLayout);
        Assert.Equal(1, grid.Columns);
        Assert.Equal(4, grid.Rows);
        Assert.All(cards, card => Assert.Contains("compact", card.Classes));
        Assert.All(cards, card =>
        {
            Assert.Equal(0, card.Margin.Left);
            Assert.Equal(0, card.Margin.Right);
        });
    }

    [Fact]
    public void На_Рабочем_Столе_Карточки_В_Сетке_Два_На_Два()
    {
        var home = Layout(WindowWidth);
        var grid = home.FindControl<UniformGrid>("CardsGrid")!;
        var cards = Cards(home);

        Assert.False(home.IsCompactLayout);
        Assert.Equal(2, grid.Columns);
        Assert.Equal(2, grid.Rows);
        Assert.All(cards, card => Assert.DoesNotContain("compact", card.Classes));
        Assert.Equal(6, home.FindControl<Button>("AiCard")!.Margin.Right);
        Assert.Equal(6, home.FindControl<Button>("NetworkCard")!.Margin.Left);
        Assert.Equal(6, home.FindControl<Button>("LessonCard")!.Margin.Right);
        Assert.Equal(6, home.FindControl<Button>("MenuCard")!.Margin.Left);
    }

    [Fact]
    public void На_Телефоне_Заголовок_И_Верхняя_Полоса_Компактные()
    {
        var home = Layout(PhoneWidth);

        Assert.Contains("compact", home.FindControl<TextBlock>("TitleText")!.Classes);
        Assert.Contains("compact", home.FindControl<Border>("HomeTopBar")!.Classes);
    }

    [Fact]
    public void На_Рабочем_Столе_Заголовок_И_Верхняя_Полоса_Не_Компактные()
    {
        var home = Layout(WindowWidth);

        Assert.DoesNotContain("compact", home.FindControl<TextBlock>("TitleText")!.Classes);
        Assert.DoesNotContain("compact", home.FindControl<Border>("HomeTopBar")!.Classes);
    }

    [Fact]
    public void На_Телефоне_Версия_Скрыта()
    {
        var home = Layout(PhoneWidth);

        Assert.False(home.FindControl<TextBlock>("HomeVersionText")!.IsVisible);
    }

    [Fact]
    public void На_Рабочем_Столе_Версия_Видна()
    {
        var home = Layout(WindowWidth);

        Assert.True(home.FindControl<TextBlock>("HomeVersionText")!.IsVisible);
    }

    [Theory]
    [InlineData(PhoneWidth)]
    [InlineData(WindowWidth)]
    public void Карточки_Идут_В_Порядке_ИИ_Друг_Обучение_Меню(double width)
    {
        var home = Layout(width);
        var grid = home.FindControl<UniformGrid>("CardsGrid")!;

        Assert.Equal(
            CardOrder,
            grid.Children.OfType<Button>().Select(button => button.Name).ToArray());
    }

    [Theory]
    [InlineData(PhoneWidth, PhoneWidth - 40)]
    [InlineData(WindowWidth, 640)]
    public void Страница_Занимает_Ширину_Экрана_В_Пределах_Максимума(double width, double expectedWidth)
    {
        var home = Layout(width);
        var page = home.FindControl<StackPanel>("HomeContent")!;

        Assert.Equal(expectedWidth, page.Width);
        Assert.All(Cards(home), card => Assert.Equal(HorizontalAlignment.Stretch, card.HorizontalAlignment));
    }

    [Fact]
    public void При_Неизвестной_Ширине_Остаётся_Настольная_Раскладка()
    {
        // До первого измерения размер равен нулю: экран показывает сетку 2×2 из разметки.
        var home = new HomeView();
        var grid = home.FindControl<UniformGrid>("CardsGrid")!;

        Assert.False(home.IsCompactLayout);
        Assert.Equal(2, grid.Columns);
        Assert.Equal(2, grid.Rows);
        Assert.True(double.IsNaN(home.FindControl<StackPanel>("HomeContent")!.Width));
    }

    /// <summary>Собирает главный экран и раскладывает его в заданную ширину.</summary>
    /// <param name="width">Ширина экрана.</param>
    /// <returns>Разложенный вид.</returns>
    /// <remarks>
    /// Окно в тестах не открывается (<c>AGENTS.md</c>, п. 14), а раскладка выбирается по ширине
    /// вида, поэтому размер задаётся измерением и укладкой вручную — так же, как это делает окно.
    /// </remarks>
    private static HomeView Layout(double width)
    {
        var height = width < 600 ? PhoneHeight : WindowHeight;
        var home = new HomeView();

        home.ApplyLayout(width);
        home.Measure(new Size(width, height));
        home.Arrange(new Rect(0, 0, width, height));

        return home;
    }

    /// <summary>Четыре карточки главного экрана в порядке разметки.</summary>
    /// <param name="home">Главный экран.</param>
    /// <returns>Карточки ИИ, друга, обучения и меню.</returns>
    private static Button[] Cards(HomeView home) =>
    [
        home.FindControl<Button>("AiCard")!,
        home.FindControl<Button>("NetworkCard")!,
        home.FindControl<Button>("LessonCard")!,
        home.FindControl<Button>("MenuCard")!
    ];

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using ShapePath = Avalonia.Controls.Shapes.Path;
using GoEngine.App.Views;

namespace GoEngine.App.Tests;

/// <summary>Тесты главного экрана: четыре карточки выбора и раскладка 2×2 / столбец.</summary>
/// <remarks>
/// <para>
/// Экран не принимает решений: карточки только поднимают события, а раздел показывает оболочка.
/// Поэтому здесь проверяются сами карточки, события выбора, доступность и раскладка в размеры
/// телефона (360) и настольного окна (920), без окна и графической платформы.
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
    private static readonly string[] NonAccentCards = ["NetworkCard", "LessonCard", "MenuButton"];

    /// <summary>Порядок карточек на экране: ИИ, друг, обучение, меню.</summary>
    private static readonly string[] CardOrder = ["GameCard", "NetworkCard", "LessonCard", "MenuButton"];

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
    public void Главный_Экран_Показывает_Ровно_Четыре_Карточки()
    {
        var home = Layout(PhoneWidth);
        var cards = home
            .GetLogicalDescendants()
            .OfType<Button>()
            .Where(button => button.Classes.Contains("home-card"))
            .ToArray();

        Assert.NotNull(home.FindControl<Button>("GameCard"));
        Assert.NotNull(home.FindControl<Button>("NetworkCard"));
        Assert.NotNull(home.FindControl<Button>("LessonCard"));
        Assert.NotNull(home.FindControl<Button>("MenuButton"));
        Assert.Null(home.FindControl<Button>("ProblemCard"));
        Assert.Equal(4, cards.Length);
    }

    [Theory]
    [InlineData("GameTitle", "GameCaption", "Партия с ИИ", "Сыграйте с компьютером")]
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

        Click(home.FindControl<Button>("GameCard")!);
        Click(home.FindControl<Button>("NetworkCard")!);
        Click(home.FindControl<Button>("LessonCard")!);
        Click(home.FindControl<Button>("MenuButton")!);

        Assert.Equal(EventOrder, raised);
    }

    [Fact]
    public void Карточка_Партии_С_ИИ_Акцентная()
    {
        var home = new HomeView();
        var game = home.FindControl<Button>("GameCard")!;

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
        var menu = home.FindControl<Button>("MenuButton")!;
        var caption = home.FindControl<TextBlock>("MenuCaption")!;

        Assert.Contains("home-card", menu.Classes);
        Assert.DoesNotContain("home-menu", menu.Classes);
        Assert.NotNull(home.FindControl<Border>("MenuIcon"));
        Assert.Equal("Оформление, словарь и выход", caption.Text);
        Assert.NotEmpty(menu.GetLogicalDescendants().OfType<ShapePath>());
    }

    [Theory]
    [InlineData("GameCard", "GameIcon", "GameTitle", "GameCaption")]
    [InlineData("NetworkCard", "NetworkIcon", "NetworkTitle", "NetworkCaption")]
    [InlineData("LessonCard", "LessonIcon", "LessonTitle", "LessonCaption")]
    [InlineData("MenuButton", "MenuIcon", "MenuTitle", "MenuCaption")]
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
        Assert.NotNull(home.FindControl<TextBlock>(titleName));
        Assert.NotNull(home.FindControl<TextBlock>(captionName));
        Assert.Single(
            card.GetLogicalDescendants().OfType<ShapePath>(),
            path => path.Classes.Contains("home-card-chevron"));
    }

    [Theory]
    [InlineData("GameCard", "Партия с ИИ")]
    [InlineData("NetworkCard", "Партия с другом")]
    [InlineData("LessonCard", "Обучение")]
    [InlineData("MenuButton", "Меню")]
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
        Assert.Equal(6, home.FindControl<Button>("GameCard")!.Margin.Right);
        Assert.Equal(6, home.FindControl<Button>("NetworkCard")!.Margin.Left);
        Assert.Equal(6, home.FindControl<Button>("LessonCard")!.Margin.Right);
        Assert.Equal(6, home.FindControl<Button>("MenuButton")!.Margin.Left);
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
        home.FindControl<Button>("GameCard")!,
        home.FindControl<Button>("NetworkCard")!,
        home.FindControl<Button>("LessonCard")!,
        home.FindControl<Button>("MenuButton")!
    ];

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Экран «Статистика» и пункт меню: секции, привязки, периоды и раскладка.</summary>
public sealed class StatsViewTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-statsview-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Экран_Показывает_Все_Секции_И_Данные_Модели()
    {
        var vm = CreateViewModel(3);
        var view = new StatsView(vm);

        Assert.Same(vm, view.ViewModel);
        Assert.Same(vm, view.DataContext);

        foreach (var name in new[]
        {
            "PeriodAllButton", "Period30Button", "Period7Button", "KpiPanel",
            "DailyCard", "DailyChart", "WinrateCard", "WinrateChart",
            "OutcomeCard", "OutcomeChart", "SizeCard", "SizeChart",
            "DifficultyCard", "DifficultyChart", "ModeCard", "ModeChart",
            "ColorCard", "ColorChart", "RecentCard", "RecentList",
            "StudyCard", "LessonsProgressBar", "ReviewsProgressBar"
        })
        {
            Assert.NotNull(view.FindControl<Control>(name));
        }

        Assert.Equal("3", view.FindControl<TextBlock>("KpiGamesText")!.Text);
        Assert.Equal("3", vm.GamesText);
        Assert.NotEmpty(view.FindControl<ItemsControl>("RecentList")!.ItemsSource as System.Collections.IEnumerable ?? Array.Empty<object>());

        var tile = view.FindControl<WrapPanel>("KpiPanel")!.Children.OfType<Border>().First();
        Assert.Contains("app-card", tile.Classes);
        Assert.Contains("stats-tile", tile.Classes);
    }

    [Fact]
    public void Заголовок_Карточки_Винрейта_Стоит_Отдельной_Строкой_От_Подписи()
    {
        var view = new StatsView(CreateViewModel(3));
        var title = view.FindControl<TextBlock>("WinrateCardTitle");
        var caption = view.FindControl<TextBlock>("WinrateCardCaption");

        Assert.NotNull(title);
        Assert.NotNull(caption);
        Assert.Equal("Винрейт по партиям", title!.Text);
        Assert.Equal("Личные партии: последние 3 из 3", caption!.Text);

        var grid = Assert.IsType<Grid>(title.Parent);
        Assert.Equal(2, grid.RowDefinitions.Count);
        Assert.Equal(0, Grid.GetRow(title));
        Assert.Equal(1, Grid.GetRow(caption));
        Assert.Equal(2, Grid.GetRow(caption) - Grid.GetRow(title) + 1);
    }

    [Fact]
    public void Периоды_Переключаются_Кнопками_И_Подсвечиваютcя()
    {
        var vm = CreateViewModel(1);
        var view = new StatsView(vm);

        Assert.Contains("selected", view.FindControl<Button>("PeriodAllButton")!.Classes);

        Click(view.FindControl<Button>("Period7Button")!);
        Assert.Equal(StatsPeriod.Days7, vm.SelectedPeriod);
        Assert.Contains("selected", view.FindControl<Button>("Period7Button")!.Classes);
        Assert.DoesNotContain("selected", view.FindControl<Button>("PeriodAllButton")!.Classes);

        Click(view.FindControl<Button>("Period30Button")!);
        Assert.Equal(StatsPeriod.Days30, vm.SelectedPeriod);

        Click(view.FindControl<Button>("PeriodAllButton")!);
        Assert.Equal(StatsPeriod.AllTime, vm.SelectedPeriod);
    }

    [Fact]
    public void Пустое_Состояние_Видно_Только_Без_Партий()
    {
        var empty = CreateViewModel(0);
        var emptyView = new StatsView(empty);

        Assert.True(emptyView.FindControl<Border>("EmptyStateCard")!.IsVisible);
        Assert.False(emptyView.FindControl<Border>("PeriodEmptyCard")!.IsVisible);

        var filled = CreateViewModel(2);
        var filledView = new StatsView(filled);

        Assert.False(filledView.FindControl<Border>("EmptyStateCard")!.IsVisible);
        Assert.False(filledView.FindControl<Border>("PeriodEmptyCard")!.IsVisible);
    }

    [Fact]
    public void Раскладка_Переключается_По_Ширине_Как_У_Словаря()
    {
        var view = new StatsView(CreateViewModel(1));

        view.ApplyLayout(380);
        Assert.True(view.IsCompactLayout);
        Assert.Contains("compact", view.FindControl<Border>("StatsBody")!.Classes);

        view.ApplyLayout(920);
        Assert.False(view.IsCompactLayout);
        Assert.DoesNotContain("compact", view.FindControl<Border>("StatsBody")!.Classes);
        Assert.Equal(820, view.FindControl<StackPanel>("StatsContent")!.Width);
    }

    [Fact]
    public void Стол_Задаёт_Две_Колонки_Карточек_А_Телефон_Одну()
    {
        var view = new StatsView(CreateViewModel(2));
        var content = view.FindControl<StackPanel>("StatsContent")!;
        var daily = view.FindControl<Border>("DailyCard")!;
        var winrate = view.FindControl<Border>("WinrateCard")!;
        var tiles = view.FindControl<WrapPanel>("KpiPanel")!.Children.OfType<Border>().ToList();

        view.ApplyLayout(920);

        Assert.False(view.IsCompactLayout);
        Assert.Equal(820, content.Width);
        Assert.Equal(395, daily.Width, 1);
        Assert.Equal(daily.Width, winrate.Width);
        Assert.Equal(14, daily.Margin.Right, 1);
        Assert.Equal(8, tiles.Count);
        Assert.All(tiles, tile => Assert.Equal(196, tile.Width, 1));

        view.ApplyLayout(380);

        Assert.True(view.IsCompactLayout);
        Assert.True(double.IsNaN(content.Width), "на телефоне колонка должна растягиваться");
        Assert.Equal(352, daily.Width, 1);
        Assert.Equal(0, daily.Margin.Right, 1);
        Assert.All(tiles, tile => Assert.Equal(167, tile.Width, 1));
    }

    [Fact]
    public void В_Меню_Есть_Статистика_Перед_Выходом()
    {
        var (view, _) = CreateMenu();

        var stats = view.FindControl<Button>("StatsRow");
        var exit = view.FindControl<Button>("ExitRow");

        Assert.NotNull(stats);
        Assert.NotNull(exit);
        Assert.Equal("Статистика", ButtonText(stats!));
        Assert.Contains("app-menu-row", stats!.Classes);
        var card = Assert.IsType<StackPanel>(view.FindControl<Border>("MenuCard")!.Child);
        Assert.True(
            card.Children.IndexOf(stats) < card.Children.IndexOf(exit!),
            "«Статистика» должна стоять в меню перед «Выходом»");
    }

    [Fact]
    public void Строка_Статистики_Сообщает_О_Запросе()
    {
        var (view, _) = CreateMenu();
        var requested = false;
        view.StatsRequested += (_, _) => requested = true;

        Click(view.FindControl<Button>("StatsRow")!);

        Assert.True(requested);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private StatsViewModel CreateViewModel(int games)
    {
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var records = Enumerable.Range(0, games)
            .Select(index => new GameRecord
            {
                Id = $"game-{index}",
                PlayedAt = Now.AddHours(-index),
                Mode = GameMode.AI,
                BoardSize = 9,
                Komi = 5.5,
                PlayerColor = StoneColor.Black,
                Outcome = index % 2 == 0 ? GameOutcome.Win : GameOutcome.Loss,
                MoveCount = 20,
                DurationSeconds = 60,
                Difficulty = "20 кю"
            })
            .ToList();
        Assert.True(store.Save(new GameHistory(records)).IsSuccess);
        var vm = new StatsViewModel(store, StudyProgress.Empty, new TestClock(Now));
        vm.Refresh();

        return vm;
    }

    private static (AppMenuView View, ShellViewModel Shell) CreateMenu()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var shell = new ShellViewModel(
            settings,
            new MainViewModel(settings, new Random(TestViewModel.Seed)),
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));

        return (new AppMenuView(shell), shell);
    }

    /// <summary>Укладывает вид в заданный размер за два прохода, как окно после смены размера.</summary>
    /// <param name="view">Вид статистики.</param>
    /// <param name="width">Ширина вида.</param>
    /// <param name="height">Высота вида.</param>
    private static void Arrange(UserControl view, double width, double height)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            view.Measure(new Avalonia.Size(width, height));
            view.Arrange(new Avalonia.Rect(0, 0, width, height));

            if (view.Content is Control content)
            {
                content.Measure(new Avalonia.Size(width, height));
                content.Arrange(new Avalonia.Rect(0, 0, width, height));
            }
        }
    }

    private static string ButtonText(Button button) =>
        button.Content as string
        ?? string.Join(" ", button.GetLogicalDescendants().OfType<TextBlock>().Select(static text => text.Text));

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}

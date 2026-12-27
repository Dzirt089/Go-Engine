using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoEngine.Problems;
using AvaloniaPoint = Avalonia.Point;

namespace GoEngine.App.Headless.Tests;

/// <summary>Статистика в оболочке: меню → экран, возврат кнопкой и Esc, данные и обе темы.</summary>
public sealed class StatsHeadlessTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly string[] ChartNames = ["DailyChart", "WinrateChart", "OutcomeChart", "SizeChart", "DifficultyChart"];
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-statsheadless-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Меню_Открывает_Статистику_И_Назад_Возвращает_В_Меню()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var (view, shell, _) = Create(0);
            shell.ShowMenu();
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                Assert.True(view.MenuArea!.IsVisible, "меню не открылось");
                HeadlessScreen.Click(window, view.MenuArea.FindControl<Button>("StatsRow")!);

                Assert.True(view.IsStatsShown, "«Статистика» не открылась из меню");
                Assert.False(view.FindControl<Panel>("ModeContent")!.IsVisible, "содержимое меню осталось в кадре");
                Assert.True(view.StatsArea!.FindControl<Border>("EmptyStateCard")!.IsVisible, "пустое состояние не показано");

                HeadlessScreen.Click(window, view.FindControl<Button>("StatsBackButton")!);

                Assert.False(view.IsStatsShown, "«Назад» не закрыл статистику");
                Assert.True(shell.IsMenuSection, "закрытие статистики увело из меню");
                Assert.True(view.MenuArea.IsVisible, "меню не вернулось в кадр");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Escape_Закрывает_Статистику_И_Возвращает_В_Меню()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var (view, shell, _) = Create(2);
            shell.ShowMenu();
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                HeadlessScreen.Click(window, view.MenuArea!.FindControl<Button>("StatsRow")!);
                Assert.True(view.IsStatsShown, "«Статистика» не открылась");

                var back = view.FindControl<Button>("StatsBackButton")!;
                Assert.True(back.Focus(NavigationMethod.Tab), "кнопка «Назад» не получила фокус");
                HeadlessScreen.Pump();

                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
                window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
                HeadlessScreen.Pump();

                Assert.False(view.IsStatsShown, "Esc не закрыл статистику");
                Assert.True(shell.IsMenuSection, "Esc увёл из меню");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void После_Трёх_Партий_Цифры_И_Графики_Совпадают_С_Историей()
    {
        var records = new List<GameRecord>
        {
            new()
            {
                Id = "1", PlayedAt = Now.AddDays(-2), Mode = GameMode.AI, BoardSize = 9, Komi = 5.5,
                PlayerColor = StoneColor.Black, Outcome = GameOutcome.Win, MoveCount = 24,
                DurationSeconds = 300, Difficulty = "20 кю"
            },
            new()
            {
                Id = "2", PlayedAt = Now.AddDays(-1), Mode = GameMode.AI, BoardSize = 9, Komi = 5.5,
                PlayerColor = StoneColor.White, Outcome = GameOutcome.Loss, MoveCount = 30,
                DurationSeconds = 420, Difficulty = "20 кю"
            },
            new()
            {
                Id = "3", PlayedAt = Now, Mode = GameMode.Network, BoardSize = 13, Komi = 6.5,
                PlayerColor = StoneColor.Black, Outcome = GameOutcome.Win, MoveCount = 48,
                DurationSeconds = 0, Difficulty = null
            }
        };

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var (view, shell, _) = Create(3, records);
            shell.ShowMenu();
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                HeadlessScreen.Click(window, view.MenuArea!.FindControl<Button>("StatsRow")!);

                var stats = view.StatsArea!;
                var vm = stats.ViewModel;

                Assert.Equal(3, vm.TotalGames);
                Assert.Equal(2, vm.Wins);
                Assert.Equal(1, vm.Losses);
                Assert.Equal(0, vm.Draws);
                Assert.Equal("67%", vm.WinrateText);
                Assert.Equal("3", stats.FindControl<TextBlock>("KpiGamesText")!.Text);
                Assert.Equal("2", stats.FindControl<TextBlock>("KpiWinsText")!.Text);
                Assert.Equal("1", stats.FindControl<TextBlock>("KpiLossesText")!.Text);
                Assert.Equal("67%", stats.FindControl<TextBlock>("KpiWinrateText")!.Text);
                Assert.Equal("34", stats.FindControl<TextBlock>("KpiAverageMovesText")!.Text);
                Assert.Equal("00:12", stats.FindControl<TextBlock>("KpiDurationText")!.Text);
                Assert.False(stats.FindControl<Border>("EmptyStateCard")!.IsVisible);
                Assert.NotNull(stats.FindControl<Controls.DailyBarsChart>("DailyChart")!.Data);
                Assert.Equal(3, (stats.FindControl<ItemsControl>("RecentList")!.ItemsSource as System.Collections.IList)!.Count);

                // На 380×780 колонка не выходит за экран: горизонтального скролла нет.
                var content = stats.FindControl<StackPanel>("StatsContent")!;
                var contentLeft = content.TranslatePoint(new AvaloniaPoint(0, 0), view)!.Value.X;
                Assert.True(contentLeft >= -0.5, $"колонка статистики левее экрана: {contentLeft}");
                Assert.True(
                    contentLeft + content.Bounds.Width <= HeadlessScreen.PhoneWidth + 0.5,
                    $"колонка статистики шире экрана 380: left={contentLeft}, width={content.Bounds.Width}");

                foreach (var chartName in ChartNames)
                {
                    var chart = stats.FindControl<Control>(chartName)!;
                    var left = chart.TranslatePoint(new AvaloniaPoint(0, 0), view)!.Value.X;
                    Assert.True(left >= -0.5, $"{chartName} левее экрана");
                    Assert.True(
                        left + chart.Bounds.Width <= HeadlessScreen.PhoneWidth + 0.5,
                        $"{chartName} выходит за экран 380: left={left}, width={chart.Bounds.Width}");
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Стол_Ставит_Карточки_В_Две_Колонки_А_Телефон_В_Одну()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var (view, shell, _) = Create(2);
            shell.ShowMenu();
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                HeadlessScreen.Click(window, view.MenuArea!.FindControl<Button>("StatsRow")!);
                HeadlessScreen.Pump();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                HeadlessScreen.Pump();

                var stats = view.StatsArea!;
                var daily = stats.FindControl<Border>("DailyCard")!;
                var winrate = stats.FindControl<Border>("WinrateCard")!;
                var dailyTop = daily.TranslatePoint(new AvaloniaPoint(0, 0), view)!.Value;
                var winrateTop = winrate.TranslatePoint(new AvaloniaPoint(0, 0), view)!.Value;

                Assert.True(Math.Abs(dailyTop.Y - winrateTop.Y) < 1, $"на столе карточки не в одной строке: {dailyTop.Y} и {winrateTop.Y}");
                Assert.True(winrateTop.X > dailyTop.X + 100, $"вторая карточка не во второй колонке: {dailyTop.X} и {winrateTop.X}");
                Assert.True(winrateTop.X + winrate.Bounds.Width <= HeadlessScreen.WindowWidth + 0.5, "вторая колонка вышла за экран 920");

                window.Width = HeadlessScreen.PhoneWidth;
                window.Height = HeadlessScreen.PhoneHeight;
                window.UpdateLayout();
                HeadlessScreen.Pump();

                var dailyCompact = daily.TranslatePoint(new AvaloniaPoint(0, 0), view)!.Value;
                var winrateCompact = winrate.TranslatePoint(new AvaloniaPoint(0, 0), view)!.Value;

                Assert.True(winrateCompact.Y > dailyCompact.Y + 50, "на телефоне карточки не в одну колонку");
                Assert.True(dailyCompact.X + daily.Bounds.Width <= HeadlessScreen.PhoneWidth + 0.5, "карточка шире телефона");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Графики_Перерисовываются_В_Обеих_Темах()
    {
        var records = new List<GameRecord>
        {
            new()
            {
                Id = "1", PlayedAt = Now, Mode = GameMode.AI, BoardSize = 9, Komi = 5.5,
                PlayerColor = StoneColor.Black, Outcome = GameOutcome.Win, MoveCount = 20,
                DurationSeconds = 60, Difficulty = "20 кю"
            }
        };

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var application = Application.Current!;
            var previousTheme = application.RequestedThemeVariant;
            application.RequestedThemeVariant = ThemeVariant.Light;
            HeadlessScreen.Pump();

            var (view, shell, _) = Create(1, records);
            shell.ShowMenu();
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                HeadlessScreen.Click(window, view.MenuArea!.FindControl<Button>("StatsRow")!);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                HeadlessScreen.Pump();
                var light = CapturePixels(window);

                application.RequestedThemeVariant = ThemeVariant.Dark;
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                HeadlessScreen.Pump();
                var dark = CapturePixels(window);

                Assert.NotEmpty(light);
                Assert.NotEmpty(dark);
                Assert.False(light.SequenceEqual(dark), "смена темы не изменила кадр статистики");
            }
            finally
            {
                application.RequestedThemeVariant = previousTheme;
                window.Close();
            }
        });
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private (ShellView View, ShellViewModel Shell, GameHistoryStore Store) Create(int games, IReadOnlyList<GameRecord>? records = null)
    {
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var list = records ?? Enumerable.Range(0, games)
            .Select(index => new GameRecord
            {
                Id = $"game-{index}",
                PlayedAt = Now.AddMinutes(-index),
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
        Assert.True(store.Save(new GameHistory(list)).IsSuccess);

        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var progress = StudyProgress.Empty;
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed), history: store);
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new LessonViewModel(LessonLibrary.All, progress),
            new ReviewViewModel(ReviewLibrary.All, progress),
            new Random(TestViewModel.Seed),
            progress: progress,
            history: store);

        return (new ShellView(shell), shell, store);
    }

    private static byte[] CapturePixels(Window window)
    {
        using var frame = window.CaptureRenderedFrame();

        Assert.NotNull(frame);

        using var buffer = frame!.Lock();
        var pixels = new byte[buffer.RowBytes * buffer.Size.Height];

        Marshal.Copy(buffer.Address, pixels, 0, pixels.Length);

        return pixels;
    }
}

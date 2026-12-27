using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoEngine.Problems;
using AvaloniaPoint = Avalonia.Point;
using GoPoint = GoEngine.Core.Point;

namespace GoEngine.App.Headless.Tests;

/// <summary>Подтверждение выхода и предложение продолжить партию в настоящем дереве вида.</summary>
public sealed class ActiveGameHeadlessTests : IDisposable
{
    private const double MinTapHeight = 48;

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-active-headless-" + Guid.NewGuid().ToString("N"));

    private string ActivePath => Path.Combine(_directory, "active-game.json");

    [Theory]
    [InlineData(380, 780, "Light")]
    [InlineData(380, 780, "Dark")]
    [InlineData(920, 720, "Light")]
    [InlineData(920, 720, "Dark")]
    public void Подтверждение_Выхода_Видно_С_Фокусом_И_Без_Обрезки(double width, double height, string themeName)
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var application = Application.Current!;
            var previousTheme = application.RequestedThemeVariant;
            application.RequestedThemeVariant = themeName == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            var (view, shell, game, store) = Create();
            var window = HeadlessScreen.Show(view, width, height);

            try
            {
                StartGameFromSetup(window, view, shell);
                Assert.True(game.PlayMove(new GoPoint(4, 4)), "ход игрока не принят");
                var moves = game.MoveNumber;

                HeadlessScreen.Click(window, view.GameArea!.FindControl<Button>("BackToHomeButton")!);
                HeadlessScreen.Pump();

                Assert.True(view.IsGameExitConfirmShown, "подтверждение выхода не показано");
                Assert.Equal("Выйти из партии?", view.FindControl<TextBlock>("GameExitTitle")!.Text);
                var text = view.FindControl<TextBlock>("GameExitText")!.Text ?? string.Empty;
                Assert.Contains("Партия сохранится", text, StringComparison.Ordinal);
                Assert.Contains("сложность", text, StringComparison.Ordinal);
                var cancel = view.FindControl<Button>("GameExitCancelButton")!;
                var confirm = view.FindControl<Button>("GameExitConfirmButton")!;
                Assert.Equal("Остаться", cancel.Content);
                Assert.Equal("Выйти", confirm.Content);
                Assert.True(cancel.IsFocused, "фокус не встал на «Остаться»");
                Assert.True(cancel.Bounds.Height >= MinTapHeight, $"«Остаться» ниже 48: {cancel.Bounds.Height}");
                Assert.True(confirm.Bounds.Height >= MinTapHeight, $"«Выйти» ниже 48: {confirm.Bounds.Height}");

                var dialog = view.FindControl<Border>("GameExitDialog")!;
                AssertInside(view, dialog, width, height);
                Assert.Equal(width < 600, dialog.Classes.Contains("bottom-sheet"));

                // Esc = «Остаться»: партия идёт дальше, подтверждение закрыто.
                PressEscape(window);
                Assert.False(view.IsGameExitConfirmShown, "Esc не закрыл подтверждение выхода");
                Assert.True(shell.IsGameSection, "Esc увёл из партии без подтверждения");
                Assert.Equal(moves, game.MoveNumber);
                Assert.True(game.IsGameRunning, "партия остановилась после «Остаться»");

                // Выход подтверждён — снимок сохранён, игрок на главной.
                HeadlessScreen.Click(window, view.GameArea!.FindControl<Button>("BackToHomeButton")!);
                HeadlessScreen.Pump();
                Assert.True(view.IsGameExitConfirmShown);
                HeadlessScreen.Click(window, confirm);
                HeadlessScreen.Pump();

                Assert.True(shell.IsHomeSection, "подтверждённый выход не вернул на главную");
                Assert.False(view.IsGameExitConfirmShown);
                Assert.NotNull(store.Load());
            }
            finally
            {
                global::GoEngine.App.App.KeepScreenOn = false;
                application.RequestedThemeVariant = previousTheme;
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData(380, 780, "Light")]
    [InlineData(380, 780, "Dark")]
    [InlineData(920, 720, "Light")]
    [InlineData(920, 720, "Dark")]
    public void Предложение_Продолжить_С_Фокусом_И_Esc_Не_Начинает_Партию(double width, double height, string themeName)
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var application = Application.Current!;
            var previousTheme = application.RequestedThemeVariant;
            application.RequestedThemeVariant = themeName == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            var (view, shell, game, store) = Create();
            Assert.True(store.Save(Snapshot(["ee", "ff"])).IsSuccess);
            var window = HeadlessScreen.Show(view, width, height);

            try
            {
                HeadlessScreen.Click(window, view.HomeArea!.FindControl<Button>("AiCard")!);
                HeadlessScreen.Pump();
                Assert.True(shell.IsAiSetupSection);

                ClickInView(window, view.AiSetupArea!.FindControl<Button>("StartButton")!);
                HeadlessScreen.Pump();

                Assert.True(view.IsContinueGameConfirmShown, "предложение продолжить партию не показано");
                Assert.Equal("Продолжить партию?", view.FindControl<TextBlock>("ContinueGameTitle")!.Text);
                Assert.Equal(
                    "Незавершённая партия: доска 9×9, 20 кю, ходов 2.",
                    view.FindControl<TextBlock>("ContinueGameText")!.Text);
                var keep = view.FindControl<Button>("ContinueGameContinueButton")!;
                var fresh = view.FindControl<Button>("ContinueGameNewButton")!;
                Assert.Equal("Продолжить", keep.Content);
                Assert.Equal("Новая партия", fresh.Content);
                Assert.True(keep.IsFocused, "фокус не встал на «Продолжить»");
                Assert.True(keep.Bounds.Height >= MinTapHeight, $"«Продолжить» ниже 48: {keep.Bounds.Height}");
                Assert.True(fresh.Bounds.Height >= MinTapHeight, $"«Новая партия» ниже 48: {fresh.Bounds.Height}");

                var dialog = view.FindControl<Border>("ContinueGameDialog")!;
                AssertInside(view, dialog, width, height);
                Assert.Equal(width < 600, dialog.Classes.Contains("bottom-sheet"));

                // Esc закрывает вопрос и не начинает партию: настройка остаётся открытой.
                PressEscape(window);
                Assert.False(view.IsContinueGameConfirmShown, "Esc не закрыл предложение продолжить");
                Assert.True(shell.IsAiSetupSection, "Esc увёл с экрана настройки");
                Assert.False(game.IsGameStarted, "Esc начал партию");
                Assert.NotNull(store.Load());

                // Повторный старт и «Продолжить»: позиция и цвет восстановлены, снимок удалён.
                ClickInView(window, view.AiSetupArea!.FindControl<Button>("StartButton")!);
                HeadlessScreen.Pump();
                Assert.True(view.IsContinueGameConfirmShown);
                HeadlessScreen.Click(window, keep);
                HeadlessScreen.Pump();
                Assert.True(
                    WaitFor(() => shell.IsGameSection),
                    "«Продолжить» не открыло экран партии");

                Assert.False(view.IsContinueGameConfirmShown);
                Assert.True(game.IsGameStarted);
                Assert.Equal("2", game.MoveNumber);
                Assert.Equal(StoneColor.Black, game.Board.At(new GoPoint(4, 4)));
                Assert.Equal(StoneColor.White, game.Board.At(new GoPoint(5, 5)));
                Assert.Equal(StoneColorLabels.Label(StoneColor.Black), game.PlayerColor);
                Assert.Null(store.Load());
            }
            finally
            {
                global::GoEngine.App.App.KeepScreenOn = false;
                application.RequestedThemeVariant = previousTheme;
                window.Close();
            }
        });
    }

    [Fact]
    public void Два_Хода_Выход_И_Продолжение_Затем_Новая_Партия_С_Чистой_Доски()
    {
        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var application = Application.Current!;
            var previousTheme = application.RequestedThemeVariant;
            application.RequestedThemeVariant = ThemeVariant.Light;
            var (view, shell, game, store) = Create(DifficultyLevel.Kyu30);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                StartGameFromSetup(window, view, shell);
                var board = view.GameArea!.FindControl<BoardControl>("Board")!;
                var point = new GoPoint(4, 4);
                HeadlessScreen.ClickAt(window, board, Pixel(board, point));
                await HeadlessScreen.WaitAsync(
                    () => game.Board.At(point) == StoneColor.Black && game.MoveNumber == "2" && !game.IsThinking,
                    "ход игрока и ответ ИИ не доиграны");
                var moves = game.MoveNumber;

                // Выход: стрелка → подтверждение → «Выйти».
                HeadlessScreen.Click(window, view.GameArea!.FindControl<Button>("BackToHomeButton")!);
                HeadlessScreen.Pump();
                Assert.True(view.IsGameExitConfirmShown, "подтверждение выхода не показано");
                HeadlessScreen.Click(window, view.FindControl<Button>("GameExitConfirmButton")!);
                HeadlessScreen.Pump();
                Assert.True(shell.IsHomeSection, "подтверждённый выход не вернул на главную");
                Assert.NotNull(store.Load());

                // Тот же setup (размер и сложность те же) → предложение → «Продолжить».
                HeadlessScreen.Click(window, view.HomeArea!.FindControl<Button>("AiCard")!);
                HeadlessScreen.Pump();
                ClickInView(window, view.AiSetupArea!.FindControl<Button>("StartButton")!);
                HeadlessScreen.Pump();
                Assert.True(view.IsContinueGameConfirmShown, "предложение продолжить не показано");
                Assert.Contains("30 кю", view.FindControl<TextBlock>("ContinueGameText")!.Text ?? string.Empty, StringComparison.Ordinal);
                HeadlessScreen.Click(window, view.FindControl<Button>("ContinueGameContinueButton")!);
                HeadlessScreen.Pump();
                Assert.True(await WaitAsync(() => shell.IsGameSection), "«Продолжить» не открыло партию");

                Assert.Equal(moves, game.MoveNumber);
                Assert.Equal(StoneColor.Black, game.Board.At(point));
                Assert.Equal(StoneColorLabels.Label(StoneColor.Black), game.PlayerColor);
                Assert.Null(store.Load());

                // Снова выход, тот же setup → «Новая партия» → чистая доска.
                HeadlessScreen.Click(window, view.GameArea!.FindControl<Button>("BackToHomeButton")!);
                HeadlessScreen.Pump();
                Assert.True(view.IsGameExitConfirmShown);
                HeadlessScreen.Click(window, view.FindControl<Button>("GameExitConfirmButton")!);
                HeadlessScreen.Pump();
                Assert.True(shell.IsHomeSection);
                HeadlessScreen.Click(window, view.HomeArea!.FindControl<Button>("AiCard")!);
                HeadlessScreen.Pump();
                ClickInView(window, view.AiSetupArea!.FindControl<Button>("StartButton")!);
                HeadlessScreen.Pump();
                Assert.True(view.IsContinueGameConfirmShown);
                HeadlessScreen.Click(window, view.FindControl<Button>("ContinueGameNewButton")!);
                HeadlessScreen.Pump();
                Assert.True(await WaitAsync(() => shell.IsGameSection), "«Новая партия» не открыла партию");

                Assert.Equal("0", game.MoveNumber);
                Assert.True(game.Board.IsEmpty(point), "новая партия началась не с чистой доски");
                Assert.Null(store.Load());
            }
            finally
            {
                global::GoEngine.App.App.KeepScreenOn = false;
                application.RequestedThemeVariant = previousTheme;
                window.Close();
            }
        });
    }

    private (ShellView View, ShellViewModel Shell, MainViewModel Game, ActiveGameStore Store) Create(
        DifficultyLevel? level = null)
    {
        var settings = AppSettings.From(BoardSize.Size9, level ?? DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var progress = StudyProgress.Empty;
        var store = new ActiveGameStore(ActivePath);
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed), activeGame: store);
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new LessonViewModel(LessonLibrary.All, progress),
            new ReviewViewModel(ReviewLibrary.All, progress),
            new Random(TestViewModel.Seed),
            progress: progress,
            activeGame: store);
        var view = new ShellView(shell);
        view.SaveSettings = _ => Result.Ok();

        return (view, shell, game, store);
    }

    private static void StartGameFromSetup(Window window, ShellView view, ShellViewModel shell)
    {
        HeadlessScreen.Click(window, view.HomeArea!.FindControl<Button>("AiCard")!);
        HeadlessScreen.Pump();
        ClickInView(window, view.AiSetupArea!.FindControl<Button>("StartButton")!);
        HeadlessScreen.Pump();
        Assert.True(WaitFor(() => shell.IsGameSection), "«Начать партию» не открыло экран партии");
    }

    private static ActiveGameSnapshot Snapshot(string[] moves) => new()
    {
        Mode = GameMode.AI,
        BoardSize = 9,
        Difficulty = "20 кю",
        Komi = 5.5,
        ScoringRule = "Japanese",
        PlayerColor = StoneColor.Black,
        Moves = moves,
        ElapsedSeconds = 12,
        SavedAt = new DateTimeOffset(2026, 12, 27, 14, 30, 0, TimeSpan.Zero)
    };

    private static void PressEscape(Window window)
    {
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
        HeadlessScreen.Pump();
    }

    private static void ClickInView(Window window, Button button)
    {
        button.BringIntoView();
        HeadlessScreen.Pump();
        HeadlessScreen.Click(window, button);
    }

    private static void AssertInside(ShellView view, Border dialog, double width, double height)
    {
        var origin = dialog.TranslatePoint(new AvaloniaPoint(0, 0), view);
        Assert.NotNull(origin);
        var left = origin!.Value.X;
        var top = origin.Value.Y;
        Assert.True(left >= -0.5, $"карточка левее экрана: {left}");
        Assert.True(top >= -0.5, $"карточка выше экрана: {top}");
        Assert.True(left + dialog.Bounds.Width <= width + 0.5, $"карточка шире экрана: {left + dialog.Bounds.Width} > {width}");
        Assert.True(top + dialog.Bounds.Height <= height + 0.5, $"карточка ниже экрана: {top + dialog.Bounds.Height} > {height}");
    }

    private static bool WaitFor(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            if (condition())
            {
                return true;
            }

            HeadlessScreen.Pump();
            Thread.Sleep(5);
        }

        return condition();
    }

    private static async Task<bool> WaitAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 400; attempt++)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(10);
            HeadlessScreen.Pump();
        }

        return condition();
    }

    private static AvaloniaPoint Pixel(BoardControl board, GoPoint point)
    {
        var geometry = BoardGeometry.Fit(
            board.Board!.Size,
            (float)board.Bounds.Width,
            (float)board.Bounds.Height);
        var pixel = geometry.Pixel(point);

        return new AvaloniaPoint(pixel.X, pixel.Y);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

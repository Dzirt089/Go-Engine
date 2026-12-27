using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoEngine.Multiplayer;
using GoEngine.Problems;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.App.Tests;

/// <summary>Выход из локальной партии с подтверждением и продолжение незавершённой партии.</summary>
public sealed class ActiveGameFlowTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-active-flow-" + Guid.NewGuid().ToString("N"));

    private string ActivePath => Path.Combine(_directory, "active-game.json");

    [Fact]
    public void Назад_В_Идущей_Партии_Показывает_Подтверждение_И_Не_Выходит()
    {
        var time = new FakeTime();
        var (view, shell, game, _) = Create(time);
        shell.ShowGame();
        game.StartGame();
        Assert.True(game.PlayMove(new Point(4, 4)));
        var moves = game.MoveNumber;
        var color = game.PlayerColor;

        var handled = view.HandleBack();

        Assert.True(handled);
        Assert.True(view.IsGameExitConfirmShown);
        Assert.True(shell.IsGameSection);
        Assert.Equal(moves, game.MoveNumber);
        Assert.Equal(color, game.PlayerColor);
        Assert.True(game.IsGameStarted);
    }

    [Fact]
    public void Назад_Через_Шапку_Ведёт_К_Тому_Же_Подтверждению()
    {
        var (view, shell, game, _) = Create(new FakeTime());
        shell.ShowGame();
        game.StartGame();
        Assert.True(game.PlayMove(new Point(4, 4)));

        Click(view.GameArea!.FindControl<Button>("BackToHomeButton")!);

        Assert.True(view.IsGameExitConfirmShown);
        Assert.True(shell.IsGameSection);
    }

    [Fact]
    public void Остаться_Закрывает_Подтверждение_И_Оставляет_Партию_Как_Была()
    {
        var time = new FakeTime();
        var (view, shell, game, store) = Create(time);
        shell.ShowGame();
        game.StartGame();
        Assert.True(game.PlayMove(new Point(4, 4)));
        var moves = game.MoveNumber;
        var turn = game.ToMove;
        Assert.True(view.HandleBack());
        Assert.True(view.IsGameExitConfirmShown);

        Click(view.FindControl<Button>("GameExitCancelButton")!);
        time.Advance(TimeSpan.FromSeconds(5));

        Assert.False(view.IsGameExitConfirmShown);
        Assert.True(shell.IsGameSection);
        Assert.Equal(moves, game.MoveNumber);
        Assert.Equal(turn, game.ToMove);
        Assert.Equal(StoneColor.Black, game.Board.At(new Point(4, 4)));
        Assert.True(game.IsGameRunning, "таймер партии остановился после «Остаться»");
        Assert.Null(store.Load());
    }

    [Fact]
    public void Выйти_Сохраняет_Снимок_С_Ходами_Цветом_Временем_И_Возвращает_На_Главную()
    {
        var time = new FakeTime();
        var (view, shell, game, store) = Create(time);
        shell.ShowGame();
        game.StartGame();
        time.Advance(TimeSpan.FromSeconds(30));
        Assert.True(game.PlayMove(new Point(4, 4)));
        time.Advance(TimeSpan.FromSeconds(15));
        Assert.True(view.HandleBack());
        Assert.True(view.IsGameExitConfirmShown);

        Click(view.FindControl<Button>("GameExitConfirmButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.False(view.IsGameExitConfirmShown);
        var snapshot = store.Load();
        Assert.NotNull(snapshot);
        Assert.Equal(GameMode.AI, snapshot!.Mode);
        Assert.Equal(9, snapshot.BoardSize);
        Assert.Equal("20 кю", snapshot.Difficulty);
        Assert.Equal(5.5, snapshot.Komi, 6);
        Assert.Equal("Japanese", snapshot.ScoringRule);
        Assert.Equal(StoneColor.Black, snapshot.PlayerColor);
        Assert.Equal(game.MoveNumber, snapshot.Moves.Count.ToString());
        Assert.Equal("ee", snapshot.Moves[0]);
        Assert.Equal(45, snapshot.ElapsedSeconds);

        time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(TimeSpan.FromSeconds(45), game.GameTime);
        Assert.False(game.IsGameRunning);
    }

    [Fact]
    public void Партия_Без_Ходов_Выходит_Без_Снимка()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        shell.ShowGame();
        game.StartGame();
        Assert.True(view.HandleBack());
        Assert.True(view.IsGameExitConfirmShown);
        Assert.Contains("ещё не начата", view.FindControl<TextBlock>("GameExitText")!.Text ?? string.Empty, StringComparison.Ordinal);

        Click(view.FindControl<Button>("GameExitConfirmButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.Null(store.Load());
    }

    [Fact]
    public void Завершённая_Партия_Выходит_Без_Подтверждения_И_Очищает_Снимок()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        shell.ShowGame();
        game.StartGame();
        Assert.True(game.PlayMove(new Point(4, 4)));
        Assert.True(game.SaveActiveGame().IsSuccess);
        Assert.NotNull(store.Load());
        Assert.True(game.FinishGame());

        Assert.Null(store.Load());
        var handled = view.HandleBack();

        // Первое «Назад» может закрыть карточку итога (она не подтверждение выхода),
        // второе — вернуть на главную; подтверждения выхода в обоих случаях нет.
        Assert.True(handled);
        Assert.False(view.IsGameExitConfirmShown);
        if (!shell.IsHomeSection)
        {
            Assert.True(view.HandleBack());
        }

        Assert.False(view.IsGameExitConfirmShown);
        Assert.True(shell.IsHomeSection);
        Assert.Null(store.Load());
    }

    [Fact]
    public async Task Стрелка_Назад_В_Сетевой_Партии_Показывает_Подтверждение_Выхода_Из_Сети_И_Не_Трогает_Снимок()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        Assert.True(store.Save(Snapshot(GameMode.AI, 9, "20 кю", ["ee"])).IsSuccess);
        var before = File.ReadAllText(ActivePath);
        var client = new FakeNetworkClient();
        var started = game.StartNetworkGuest(
            client,
            new GuestSessionStarted("0123456789abcdef0123456789abcdef", 9, 5.5, StoneColor.White, 1, 90_000));
        Assert.True(started.IsSuccess, started.Error);
        shell.ShowGame();

        Click(view.GameArea!.FindControl<Button>("BackToHomeButton")!);

        Assert.True(view.IsNetworkLeaveConfirmShown, "«←» в сети не спросил подтверждение выхода из сети");
        Assert.False(view.IsGameExitConfirmShown);
        Assert.True(shell.IsGameSection, "«←» в сети увёл на главную без выхода из сети");
        Assert.True(shell.Game.IsNetworkGame);
        Assert.Equal(before, File.ReadAllText(ActivePath));

        Click(view.FindControl<Button>("NetworkLeaveCancelButton")!);

        Assert.False(view.IsNetworkLeaveConfirmShown);
        Assert.True(shell.IsGameSection, "после отмены выхода из сети игрок ушёл с экрана партии");
        Assert.True(shell.Game.IsNetworkGame, "после отмены сетевая партия закрылась");
        Assert.False(client.Left);
        Assert.Equal(before, File.ReadAllText(ActivePath));

        Click(view.GameArea!.FindControl<Button>("BackToHomeButton")!);
        Assert.True(view.IsNetworkLeaveConfirmShown);
        await view.LeaveNetworkAndReturnHomeAsync();

        Assert.True(shell.IsHomeSection);
        Assert.False(shell.Game.IsNetworkGame);
        Assert.Equal(before, File.ReadAllText(ActivePath));
    }

    [Fact]
    public async Task Сетевой_Старт_Из_Настройки_Не_Читает_И_Не_Удаляет_Снимок_И_Не_Пишет_Настройки()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        Assert.True(store.Save(Snapshot(GameMode.AI, 9, "20 кю", ["ee"])).IsSuccess);
        var before = File.ReadAllText(ActivePath);
        var saved = 0;
        view.SaveSettings = _ =>
        {
            saved++;
            return Result.Ok();
        };
        var client = new FakeNetworkClient();
        var started = game.StartNetworkGuest(
            client,
            new GuestSessionStarted("0123456789abcdef0123456789abcdef", 9, 5.5, StoneColor.White, 1, 90_000));
        Assert.True(started.IsSuccess, started.Error);
        shell.ShowGame();

        var start = view.StartGameFromSetupAsync(game.Settings, 0);

        Assert.True(start.IsCompleted, "старт из настройки во время сети повис");
        Assert.False(view.IsContinueGameConfirmShown, "во время сети показано предложение продолжить локальную партию");
        Assert.Equal(before, File.ReadAllText(ActivePath));
        Assert.Equal(0, saved);
        Assert.True(game.IsNetworkGame);
        Assert.True(shell.IsGameSection);

        await view.LeaveNetworkAndReturnHomeAsync();

        Assert.Equal(before, File.ReadAllText(ActivePath));
        Assert.Equal(0, saved);
    }

    [Fact]
    public async Task Сетевой_Старт_Из_Настройки_Не_Читает_Повреждённый_Снимок()
    {
        var (view, shell, game, _) = Create(new FakeTime());
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(ActivePath, "это не json");
        var client = new FakeNetworkClient();
        var started = game.StartNetworkGuest(
            client,
            new GuestSessionStarted("0123456789abcdef0123456789abcdef", 9, 5.5, StoneColor.White, 1, 90_000));
        Assert.True(started.IsSuccess, started.Error);
        shell.ShowGame();

        var start = view.StartGameFromSetupAsync(game.Settings, 0);

        Assert.True(start.IsCompleted);
        Assert.Equal("это не json", File.ReadAllText(ActivePath));
        Assert.False(File.Exists(ActivePath + ".corrupt"), "сетевой старт читал снимок и создал .corrupt");
        Assert.True(game.IsNetworkGame);

        await view.LeaveNetworkAndReturnHomeAsync();

        Assert.Equal("это не json", File.ReadAllText(ActivePath));
        Assert.False(File.Exists(ActivePath + ".corrupt"));
    }

    [Fact]
    public void Партия_Из_Sgf_С_Форой_Не_Сохраняется_И_Не_Предлагается_Продолжить()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        Assert.True(store.Save(Snapshot(GameMode.AI, 9, "20 кю", ["ee"])).IsSuccess);
        shell.ShowGame();
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]HA[2]AB[cc][gg]PL[W];W[aa];B[bb])").Value!;
        var loaded = game.LoadGame(tree);
        Assert.True(loaded.IsSuccess, loaded.Error);
        Assert.True(game.HasLoadedSgfTree);
        Assert.False(game.CanSaveActiveGame);
        Assert.Null(store.Load());

        Assert.True(view.HandleBack());

        Assert.True(view.IsGameExitConfirmShown, "для партии из SGF не показано подтверждение выхода");
        var text = view.FindControl<TextBlock>("GameExitText")!.Text ?? string.Empty;
        Assert.Contains("не сохранится", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Партия сохранится", text, StringComparison.Ordinal);
        Assert.True(game.SaveActiveGame().IsSuccess);

        Click(view.FindControl<Button>("GameExitConfirmButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.Null(store.Load());

        // «Продолжить партию?» после такой партии не предлагается.
        OpenSetup(view);
        Click(view.AiSetupArea!.FindControl<Button>("StartButton")!);
        Assert.False(view.IsContinueGameConfirmShown, "после партии из SGF предложено продолжить");
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task Сетевая_Партия_Спрашивает_Прежним_Подтверждением_И_Не_Трогает_Снимок()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        Assert.True(store.Save(Snapshot(GameMode.AI, 9, "20 кю", ["ee"])).IsSuccess);
        var before = File.ReadAllText(ActivePath);
        var client = new FakeNetworkClient();
        var started = game.StartNetworkGuest(
            client,
            new GuestSessionStarted("0123456789abcdef0123456789abcdef", 9, 5.5, StoneColor.White, 1, 90_000));
        Assert.True(started.IsSuccess, started.Error);
        shell.ShowGame();

        Assert.True(view.HandleBack());

        Assert.True(view.IsNetworkLeaveConfirmShown);
        Assert.False(view.IsGameExitConfirmShown);
        await view.LeaveNetworkAndReturnHomeAsync();

        Assert.True(shell.IsHomeSection);
        Assert.Equal(before, File.ReadAllText(ActivePath));
    }

    [Fact]
    public async Task Совпадающий_Снимок_Предлагает_Продолжить_И_Восстанавливает_Партию()
    {
        var historyPath = Path.Combine(_directory, "games.json");
        var (view, shell, game, store) = Create(new FakeTime(), history: new GameHistoryStore(historyPath));
        Assert.True(store.Save(Snapshot(GameMode.AI, 9, "20 кю", ["ee", "ff"], StoneColor.Black, elapsed: 42)).IsSuccess);
        OpenSetup(view);

        Click(view.AiSetupArea!.FindControl<Button>("StartButton")!);

        Assert.True(view.IsContinueGameConfirmShown);
        Assert.True(shell.IsAiSetupSection);
        Assert.Equal(
            "Незавершённая партия: доска 9×9, 20 кю, ходов 2.",
            view.FindControl<TextBlock>("ContinueGameText")!.Text);
        Click(view.FindControl<Button>("ContinueGameContinueButton")!);
        await view.AiSetupStartTask;
        Dispatcher.UIThread.RunJobs();

        Assert.True(shell.IsGameSection);
        Assert.False(view.IsContinueGameConfirmShown);
        Assert.True(game.IsGameStarted);
        Assert.Equal("2", game.MoveNumber);
        Assert.Equal(StoneColor.Black, game.Board.At(new Point(4, 4)));
        Assert.Equal(StoneColor.White, game.Board.At(new Point(5, 5)));
        Assert.Equal(StoneColorLabels.Label(StoneColor.Black), game.PlayerColor);
        Assert.Equal(DifficultyLevel.Kyu20, game.CurrentLevel);
        Assert.Equal(TimeSpan.FromSeconds(42), game.GameTime);
        Assert.True(game.IsGameRunning);
        Assert.Null(store.Load());
        Assert.False(File.Exists(historyPath), "продолжение партии не должно писать историю");
    }

    [Fact]
    public async Task Новая_Партия_Очищает_Снимок_И_Начинает_С_Чистой_Доски()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        Assert.True(store.Save(Snapshot(GameMode.AI, 9, "20 кю", ["ee", "ff"])).IsSuccess);
        OpenSetup(view);

        Click(view.AiSetupArea!.FindControl<Button>("StartButton")!);
        Assert.True(view.IsContinueGameConfirmShown);

        Click(view.FindControl<Button>("ContinueGameNewButton")!);
        await view.AiSetupStartTask;
        Dispatcher.UIThread.RunJobs();

        Assert.True(shell.IsGameSection);
        Assert.Equal("0", game.MoveNumber);
        Assert.True(game.Board.IsEmpty(new Point(4, 4)));
        Assert.Null(store.Load());
    }

    [Fact]
    public async Task Другая_Доска_Не_Показывает_Предложение_И_Удаляет_Старый_Снимок()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        Assert.True(store.Save(Snapshot(GameMode.AI, 9, "20 кю", ["ee"])).IsSuccess);
        OpenSetup(view);
        Click(view.AiSetupArea!.FindControl<Button>("Size13Button")!);

        Click(view.AiSetupArea!.FindControl<Button>("StartButton")!);

        Assert.False(view.IsContinueGameConfirmShown);
        await view.AiSetupStartTask;
        Dispatcher.UIThread.RunJobs();

        Assert.True(shell.IsGameSection);
        Assert.Equal(BoardSize.Size13, game.Board.Size);
        Assert.Equal("0", game.MoveNumber);
        Assert.Null(store.Load());
    }

    [Fact]
    public async Task Новая_Партия_С_Случайным_Цветом_После_Снимка_Запускает_Новый_Розыгрыш()
    {
        var time = new FakeTimeProvider();
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9, randomColor: true);
        var (view, shell, game, store) = Create(time, settings: settings);
        Assert.True(store.Save(Snapshot(GameMode.AI, 9, "20 кю", ["ee"], StoneColor.White)).IsSuccess);
        OpenSetup(view);
        Assert.Equal(PlayerColorOption.Random, view.AiSetupArea!.ViewModel.PlayerColorChoice);

        Click(view.AiSetupArea!.FindControl<Button>("StartButton")!);
        Assert.True(view.IsContinueGameConfirmShown);

        Click(view.FindControl<Button>("ContinueGameNewButton")!);
        Dispatcher.UIThread.RunJobs();

        Assert.True(game.IsColorDrawActive, "новая партия с «Случайный» не начала розыгрыш цвета");
        Assert.Null(store.Load());
        time.Advance(MainViewModel.AiColorDrawSpinDuration);
        time.Advance(MainViewModel.AiColorDrawResultDuration);
        await view.AiSetupStartTask.WaitAsync(TimeSpan.FromSeconds(10));
        Dispatcher.UIThread.RunJobs();
        await HeadlessLikeWaitAsync(() => game.IsGameStarted && !game.IsColorDrawActive, "розыгрыш не завершился");
        Assert.True(shell.IsGameSection);
    }

    [Fact]
    public async Task Для_Друга_Совпадающий_Снимок_Предлагает_Продолжить_Без_Сложности()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        Assert.True(store.Save(Snapshot(GameMode.Friend, 9, null, ["ee", "ff"], StoneColor.Black)).IsSuccess);

        var start = view.StartFriendGameFromSetupAsync();

        Assert.True(view.IsContinueGameConfirmShown);
        Assert.Equal(
            "Незавершённая партия: доска 9×9, ходов 2.",
            view.FindControl<TextBlock>("ContinueGameText")!.Text);
        Click(view.FindControl<Button>("ContinueGameContinueButton")!);
        await start;

        Assert.True(shell.IsGameSection);
        Assert.True(game.IsLocalFriendGame);
        Assert.Equal("2", game.MoveNumber);
        Assert.Equal(StoneColor.Black, game.Board.At(new Point(4, 4)));
        Assert.Equal(StoneColor.White, game.Board.At(new Point(5, 5)));
        Assert.Null(store.Load());
    }

    [Fact]
    public async Task Для_Друга_Новая_Партия_Удаляет_Снимок_И_Начинает_Заново()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        Assert.True(store.Save(Snapshot(GameMode.Friend, 9, null, ["ee", "ff"], StoneColor.Black)).IsSuccess);

        var start = view.StartFriendGameFromSetupAsync();
        Click(view.FindControl<Button>("ContinueGameNewButton")!);
        await start;

        Assert.True(shell.IsGameSection);
        Assert.True(game.IsLocalFriendGame);
        Assert.Equal("0", game.MoveNumber);
        Assert.Null(store.Load());
    }

    [Fact]
    public async Task Продолжение_При_Очереди_ИИ_Запускает_Ход_Соперника()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        Assert.True(store.Save(Snapshot(GameMode.AI, 9, "20 кю", ["ee"], StoneColor.Black)).IsSuccess);
        OpenSetup(view);
        Click(view.AiSetupArea!.FindControl<Button>("StartButton")!);
        Assert.True(view.IsContinueGameConfirmShown);

        Click(view.FindControl<Button>("ContinueGameContinueButton")!);
        await view.AiSetupStartTask.WaitAsync(TimeSpan.FromSeconds(10));
        Dispatcher.UIThread.RunJobs();

        Assert.True(shell.IsGameSection);
        Assert.Equal("2", game.MoveNumber);
        Assert.False(game.IsThinking);
        Assert.Null(store.Load());
    }

    [Fact]
    public async Task Продолжение_Восстанавливает_Пленных_И_Очередь_Хода()
    {
        var (view, shell, game, store) = Create(new FakeTime());
        // Чёрные (1,0), белые (0,0), чёрные (0,1) снимают белый камень в углу.
        Assert.True(store.Save(Snapshot(GameMode.AI, 9, "20 кю", ["ba", "aa", "ab"], StoneColor.White, elapsed: 7)).IsSuccess);
        OpenSetup(view);
        Click(view.AiSetupArea!.FindControl<Button>("StartButton")!);
        Assert.True(view.IsContinueGameConfirmShown);

        Click(view.FindControl<Button>("ContinueGameContinueButton")!);
        await view.AiSetupStartTask;
        Dispatcher.UIThread.RunJobs();

        Assert.True(shell.IsGameSection);
        Assert.Equal("3", game.MoveNumber);
        Assert.Equal(StoneColor.Empty, game.Board.At(new Point(0, 0)));
        Assert.Equal(StoneColor.Black, game.Board.At(new Point(1, 0)));
        Assert.Equal(StoneColor.Black, game.Board.At(new Point(0, 1)));
        Assert.Contains("1 пленный", game.BlackScoreText, StringComparison.Ordinal);
        Assert.Equal("Белые", game.ToMove);
        Assert.Equal(StoneColorLabels.Label(StoneColor.White), game.PlayerColor);
        Assert.Equal(TimeSpan.FromSeconds(7), game.GameTime);
        Assert.Null(store.Load());
    }

    [Fact]
    public void Часы_Запускаются_С_Накопленного_Времени()
    {
        var time = new FakeTime();
        var clock = new GameClock(time);

        clock.Start(TimeSpan.FromSeconds(12));
        time.Advance(TimeSpan.FromSeconds(3));

        Assert.Equal(TimeSpan.FromSeconds(15), clock.Elapsed);
        Assert.True(clock.IsRunning);
        Assert.False(clock.IsPaused);
    }

    private (ShellView View, ShellViewModel Shell, MainViewModel Game, ActiveGameStore Store) Create(
        TimeProvider time,
        AppSettings? settings = null,
        GameHistoryStore? history = null)
    {
        settings ??= AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var store = new ActiveGameStore(ActivePath);
        var progress = StudyProgress.Empty;
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed), time: time, history: history, activeGame: store);
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new LessonViewModel(LessonLibrary.All, progress),
            new ReviewViewModel(ReviewLibrary.All, progress),
            new Random(TestViewModel.Seed),
            progress: progress,
            history: history,
            activeGame: store);
        var view = new ShellView(shell);
        view.SaveSettings = _ => Result.Ok();

        return (view, shell, game, store);
    }

    private static ActiveGameSnapshot Snapshot(
        GameMode mode,
        int size,
        string? difficulty,
        string[] moves,
        StoneColor? color = null,
        int elapsed = 10) => new()
    {
        Mode = mode,
        BoardSize = size,
        Difficulty = difficulty,
        Komi = 5.5,
        ScoringRule = "Japanese",
        PlayerColor = color ?? StoneColor.Black,
        Moves = moves,
        ElapsedSeconds = elapsed,
        SavedAt = new DateTimeOffset(2026, 12, 27, 14, 30, 0, TimeSpan.Zero)
    };

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void OpenSetup(ShellView view) =>
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);

    private static async Task HeadlessLikeWaitAsync(Func<bool> condition, string because)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Fail($"не дождались: {because}");
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

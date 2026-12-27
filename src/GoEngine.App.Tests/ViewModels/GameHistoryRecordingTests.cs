using System.Globalization;
using System.Reflection;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Multiplayer;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.App.Tests;

/// <summary>Запись завершённых партий в историю: ИИ, друг, сеть и защита от дублей.</summary>
public sealed class GameHistoryRecordingTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-record-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Партия_С_ИИ_Записывается_Один_Раз()
    {
        var time = new FakeTime();
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        using var model = new MainViewModel(settings, new Random(TestViewModel.Seed), time: time, history: store);

        model.StartGame();
        time.Advance(TimeSpan.FromSeconds(95));
        Assert.True(model.PlayMove(new Point(4, 4)));
        Assert.True(model.FinishGame());
        var finishedAt = time.GetUtcNow();
        var moves = int.Parse(model.MoveNumber, CultureInfo.InvariantCulture);
        var expected = ExpectedOutcome(model);

        Assert.False(model.FinishGame());
        _ = model.ToSgfGame();

        var record = Assert.Single(store.Load().Records);
        Assert.Equal(GameMode.AI, record.Mode);
        Assert.Equal(StoneColor.Black, record.PlayerColor);
        Assert.Equal(expected, record.Outcome);
        Assert.Equal(9, record.BoardSize);
        Assert.Equal(5.5, record.Komi, 6);
        Assert.Equal(moves, record.MoveCount);
        Assert.Equal(95, record.DurationSeconds);
        Assert.Equal(finishedAt, record.PlayedAt);
        Assert.Equal("20 кю", record.Difficulty);
        Assert.True(record.IsPersonal);
    }

    [Fact]
    public void Партия_С_Другом_Пишется_В_Режиме_Друг()
    {
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        using var model = new MainViewModel(settings, new Random(TestViewModel.Seed), history: store);

        model.StartFriendGame();
        Assert.True(model.IsLocalFriendGame);
        Assert.True(model.PlayMove(new Point(4, 4)));
        Assert.Equal(StoneColor.White, model.ToMoveColor);
        Assert.True(model.PlayMove(new Point(5, 5)));
        Assert.True(model.FinishGame());
        var expected = ExpectedOutcome(model);

        var record = Assert.Single(store.Load().Records);
        Assert.Equal(GameMode.Friend, record.Mode);
        Assert.Equal(StoneColor.Black, record.PlayerColor);
        Assert.Equal(expected, record.Outcome);
        Assert.Equal(2, record.MoveCount);
        Assert.Null(record.Difficulty);
        Assert.False(record.IsPersonal);
    }

    [Fact]
    public void Недоигранная_Партия_С_Непринятым_Счётом_В_Историю_Не_Пишется()
    {
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        using var model = new MainViewModel(settings, new Random(TestViewModel.Seed), history: store);

        model.StartFriendGame();
        Assert.True(model.Pass());
        Assert.True(model.Pass());
        Assert.True(model.NeedsScoreConfirmation);

        Assert.Empty(store.Load().Records);
        Assert.False(File.Exists(Path.Combine(_directory, "games.json")));
    }

    [Fact]
    public void Доигранная_После_Непринятого_Счёта_Партия_Пишется_Один_Раз_С_Реальным_Исходом()
    {
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        using var model = new MainViewModel(settings, new Random(TestViewModel.Seed), history: store);

        model.StartFriendGame();
        Assert.True(model.Pass());
        Assert.True(model.Pass());
        Assert.True(model.NeedsScoreConfirmation);
        Assert.Empty(store.Load().Records);

        Assert.True(model.ResumeFinishedGame());
        Assert.True(model.PlayMove(new Point(4, 4)));
        Assert.True(model.PlayMove(new Point(5, 5)));
        Assert.True(model.FinishGame());
        Assert.False(model.FinishGame());

        var record = Assert.Single(store.Load().Records);
        Assert.Equal(GameMode.Friend, record.Mode);
        Assert.Equal(StoneColor.Black, record.PlayerColor);
        Assert.Equal(GameOutcome.Loss, record.Outcome);
        Assert.Equal(ExpectedOutcome(model), record.Outcome);
        Assert.NotEqual(GameOutcome.Draw, record.Outcome);
        Assert.Equal(4, record.MoveCount);
    }

    [Fact]
    public void Два_Паса_После_Ходов_Пишутся_Один_Раз_С_Верным_Исходом()
    {
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        using var model = new MainViewModel(settings, new Random(TestViewModel.Seed), history: store);

        model.StartFriendGame();
        Assert.True(model.PlayMove(new Point(4, 4)));
        Assert.True(model.PlayMove(new Point(5, 5)));
        Assert.True(model.Pass());
        Assert.True(model.Pass());
        Assert.Equal("Завершена двумя пасами", model.Status);
        Assert.False(model.NeedsScoreConfirmation);

        var record = Assert.Single(store.Load().Records);
        Assert.Equal(GameMode.Friend, record.Mode);
        Assert.Equal(GameOutcome.Loss, record.Outcome);
        Assert.Equal(ExpectedOutcome(model), record.Outcome);
        Assert.False(model.FinishGame());
        Assert.Single(store.Load().Records);
    }

    [Fact]
    public void Сдача_Пишется_Один_Раз_С_Верным_Исходом()
    {
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        using var model = new MainViewModel(settings, new Random(TestViewModel.Seed), history: store);

        model.StartFriendGame();
        Assert.True(model.PlayMove(new Point(4, 4)));
        Assert.True(model.PlayMove(new Point(5, 5)));

        // Публичного входа «сдаться» у локальной партии нет — он есть только у сети; здесь
        // проверяется тот же путь завершения, что и у UI, через внутренний TryPlay.
        var tryPlay = typeof(MainViewModel).GetMethod("TryPlay", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.True((bool)tryPlay.Invoke(model, [Move.Resign(StoneColor.Black), 0.0, false, false])!);
        Assert.Equal("Завершена сдачей", model.Status);

        var record = Assert.Single(store.Load().Records);
        Assert.Equal(GameMode.Friend, record.Mode);
        Assert.Equal(StoneColor.Black, record.PlayerColor);
        Assert.Equal(GameOutcome.Loss, record.Outcome);
        Assert.False(model.FinishGame());
        Assert.Single(store.Load().Records);
    }

    [Fact]
    public async Task Сетевая_Партия_Пишется_Хозяином()
    {
        var cancellation = CancellationToken.None;
        var time = new FakeTimeProvider();
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var options = new MultiplayerOptions
        {
            TimeProvider = time,
            MoveTimeout = TimeSpan.FromSeconds(90),
            ReconnectTimeout = TimeSpan.FromSeconds(60)
        };
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        using var model = new MainViewModel(settings, new Random(TestViewModel.Seed), time: time, networkOptions: options, history: store);
        var host = new FakeNetworkHost();
        var started = await model.StartNetworkHostAsync(host, 9, 5.5, StoneColor.Black, 1, cancellation);

        Assert.True(started.IsSuccess, started.Error);

        var local = host.NextMoveAsync();
        Assert.True(await model.PlayMoveAsync(new Point(4, 4)));
        _ = await local.WaitAsync(TimeSpan.FromSeconds(2));

        var guest = host.NextMoveAsync();
        host.RaiseGuestMove(new GuestMoveRequestEventArgs(2, Move.Play(new Point(5, 5), StoneColor.White)));
        _ = await guest.WaitAsync(TimeSpan.FromSeconds(2));

        var resign = host.NextMoveAsync();
        Assert.True(await model.ResignNetworkAsync());
        _ = await resign.WaitAsync(TimeSpan.FromSeconds(2));

        var record = Assert.Single(store.Load().Records);
        Assert.Equal(GameMode.Network, record.Mode);
        Assert.Equal(StoneColor.Black, record.PlayerColor);
        Assert.Equal(GameOutcome.Loss, record.Outcome);
        Assert.Equal(3, record.MoveCount);
        Assert.Equal(0, record.DurationSeconds);
        Assert.Null(record.Difficulty);
        Assert.True(record.IsPersonal);
    }

    [Fact]
    public async Task Загруженная_Завершённая_Партия_В_Историю_Не_Пишется()
    {
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        using var model = new MainViewModel(settings, new Random(TestViewModel.Seed), history: store);
        var sgf = new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [
                Move.Play(new Point(4, 4), StoneColor.Black),
                Move.Play(new Point(5, 5), StoneColor.White),
                Move.Pass(StoneColor.Black),
                Move.Pass(StoneColor.White)
            ],
            null);

        var loaded = await model.LoadGameAsync(sgf).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(loaded.IsSuccess, loaded.Error);
        Assert.Empty(store.Load().Records);
        Assert.False(File.Exists(Path.Combine(_directory, "games.json")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static GameOutcome ExpectedOutcome(MainViewModel model) => model.ResultTone switch
    {
        GameTone.Win => GameOutcome.Win,
        GameTone.Loss => GameOutcome.Loss,
        _ => GameOutcome.Draw
    };
}

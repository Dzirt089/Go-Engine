using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Multiplayer;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.App.Tests;

/// <summary>Розыгрыш случайного цвета перед партией с ИИ и подписи цветов сторон.</summary>
/// <remarks>
/// Жребий идёт двумя фазами через <see cref="FakeTimeProvider"/>: сначала «Бросаем жребий…»,
/// затем итог с цветами сторон, и только потом партия начинается с выпавшим цветом игрока.
/// </remarks>
public sealed class AiColorDrawTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-aicolordraw-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Случайный_Старт_Показывает_Розыгрыш_И_Начинает_Партию_Чёрными()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        var seed = SeedFor(0);
        var settings = RandomSettings();
        using var model = new MainViewModel(settings, new Random(seed), time: time);

        var starting = model.ApplySettingsAsync(settings);

        Assert.True(model.IsColorDrawActive);
        Assert.True(model.IsAiColorDrawActive);
        Assert.False(model.IsGameStarted);
        Assert.Equal("Розыгрыш цвета", model.ColorDrawTitle);
        Assert.Equal(MainViewModel.AiColorDrawSpinText, model.ColorDrawStateText);
        Assert.False(model.ColorDrawShowGuess);
        Assert.False(model.ColorDrawShowChoice);
        Assert.Equal(0, model.ColorDrawSecondsLeft);

        time.Advance(MainViewModel.AiColorDrawSpinDuration);

        Assert.True(model.IsColorDrawActive);
        Assert.Equal("Вы — Чёрные · ИИ — Белые", model.ColorDrawStateText);
        Assert.True(model.IsPlayerBlack);
        Assert.Equal("Вы — Чёрные · ИИ — Белые", model.SidesColorFullText);
        Assert.False(model.IsGameStarted);

        time.Advance(MainViewModel.AiColorDrawResultDuration);
        await starting.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(model.IsColorDrawActive);
        Assert.False(model.IsAiColorDrawActive);
        Assert.True(model.IsGameStarted);
        Assert.True(model.IsPlayerBlack);
        Assert.False(model.IsPlayerWhite);
        Assert.Equal("Чёрные", model.PlayerColor);
        Assert.Equal("Белые", model.OpponentColor);
        Assert.Equal("0", model.MoveNumber);
        Assert.True(model.Settings.IsRandomPlayerColor);
        Assert.Equal("Вы: Ч · ИИ: Б", model.SidesColorShortText);
        Assert.Equal("Вы — Чёрные · ИИ — Белые", model.SidesColorFullText);
        Assert.Contains(new KeyValuePair<string, string>("Мой цвет", "Чёрные"), model.DetailsFieldRows);
        Assert.Contains(new KeyValuePair<string, string>("Цвет ИИ", "Белые"), model.DetailsFieldRows);
    }

    [Fact]
    public async Task Случайный_Старт_Показывает_Розыгрыш_И_Начинает_Партию_Белыми()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        var seed = SeedFor(1);
        var settings = RandomSettings();
        using var model = new MainViewModel(settings, new Random(seed), time: time);

        var starting = model.ApplySettingsAsync(settings);

        time.Advance(MainViewModel.AiColorDrawSpinDuration);

        Assert.True(model.IsColorDrawActive);
        Assert.Equal("Вы — Белые · ИИ — Чёрные", model.ColorDrawStateText);
        Assert.True(model.IsPlayerWhite);
        Assert.Equal("Вы — Белые · ИИ — Чёрные", model.SidesColorFullText);
        Assert.False(model.IsGameStarted);

        time.Advance(MainViewModel.AiColorDrawResultDuration);
        await starting.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(model.IsColorDrawActive);
        Assert.True(model.IsGameStarted);
        Assert.True(model.IsPlayerWhite);
        Assert.False(model.IsPlayerBlack);
        Assert.Equal("Белые", model.PlayerColor);
        Assert.Equal("Чёрные", model.OpponentColor);
        Assert.Equal("1", model.MoveNumber);
        Assert.Equal("Белые", model.ToMove);
        Assert.NotEmpty(model.Board.OccupiedPoints(StoneColor.Black));
        Assert.True(model.Settings.IsRandomPlayerColor);
        Assert.Equal("Вы: Б · ИИ: Ч", model.SidesColorShortText);
        Assert.Equal("Вы — Белые · ИИ — Чёрные", model.SidesColorFullText);
        Assert.Contains(new KeyValuePair<string, string>("Мой цвет", "Белые"), model.DetailsFieldRows);
        Assert.Contains(new KeyValuePair<string, string>("Цвет ИИ", "Чёрные"), model.DetailsFieldRows);
    }

    [Theory]
    [InlineData(nameof(StoneColor.Black))]
    [InlineData(nameof(StoneColor.White))]
    public async Task Явный_Цвет_Не_Показывает_Розыгрыш(string colorName)
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var color = Enumeration.FromName<StoneColor>(colorName);
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, color, Komi.For9x9);
        var time = new FakeTimeProvider();
        using var model = new MainViewModel(settings, new Random(TestViewModel.Seed), time: time);

        var starting = model.ApplySettingsAsync(settings);

        Assert.False(model.IsColorDrawActive);
        Assert.False(model.IsAiColorDrawActive);
        Assert.True(model.IsGameStarted);
        await starting.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(model.IsColorDrawActive);
        Assert.Equal(color == StoneColor.White, model.IsPlayerWhite);
        Assert.Equal(color == StoneColor.White ? "1" : "0", model.MoveNumber);
        Assert.False(model.Settings.IsRandomPlayerColor);
    }

    [Fact]
    public async Task Отмена_Розыгрыша_Закрывает_Оверлей_И_Не_Начинает_Партию()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        var settings = RandomSettings();
        using var model = new MainViewModel(settings, new Random(SeedFor(0)), time: time);

        var starting = model.ApplySettingsAsync(settings);
        Assert.True(model.IsColorDrawActive);

        Assert.True(model.CancelAiColorDraw());
        Assert.False(model.IsColorDrawActive);
        Assert.False(model.IsAiColorDrawActive);
        Assert.Equal(string.Empty, model.ColorDrawStateText);
        Assert.True(model.ShowsColorIndicators);
        Assert.NotEqual("Розыгрыш цвета", model.TurnLineText);
        Assert.NotEqual("Розыгрыш цвета", model.DetailsStatusLine);
        Assert.False(model.IsGameStarted);
        Assert.Equal("0", model.MoveNumber);

        await starting.WaitAsync(TimeSpan.FromSeconds(5));
        time.Advance(TimeSpan.FromSeconds(10));
        await Task.Delay(20);

        Assert.False(model.IsColorDrawActive);
        Assert.False(model.IsGameStarted);
        Assert.Equal("0", model.MoveNumber);
        Assert.False(model.CancelAiColorDraw());
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key is "Оценка позиции" or "Лучший ход" or "Цена вашего хода");
    }

    [Fact]
    public async Task Во_Время_Спина_Цвета_Сторон_И_Строки_Оценки_Скрыты()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        var settings = RandomSettings();
        using var model = new MainViewModel(settings, new Random(SeedFor(0)), time: time);

        var starting = model.ApplySettingsAsync(settings);

        Assert.True(model.IsAiColorDrawActive);
        Assert.False(model.ShowsSideColors);
        Assert.False(model.ShowsColorIndicators);
        Assert.Equal(string.Empty, model.SidesColorShortText);
        Assert.Equal(string.Empty, model.SidesColorFullText);
        Assert.Equal("—", model.PlayerColor);
        Assert.Equal("—", model.OpponentColor);
        Assert.Equal("Коми 5,5 · 9×9", model.TopMetaText);
        Assert.Equal("—", model.DetailsFieldRows.Single(row => row.Key == "Мой цвет").Value);
        Assert.Equal("—", model.DetailsFieldRows.Single(row => row.Key == "Цвет ИИ").Value);
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key is "Оценка позиции" or "Лучший ход" or "Цена вашего хода");

        // На спине жребия под оверлеем нет подстановочных «Чёрные/Белые», камешков и хода цвета.
        Assert.Equal("Ход 0", model.TurnPillText);
        Assert.Equal("Розыгрыш цвета", model.TurnLineText);
        Assert.Equal(string.Empty, model.BlackScoreText);
        Assert.Equal(string.Empty, model.WhiteScoreText);
        Assert.False(model.IsBlackTurnActive);
        Assert.False(model.IsWhiteTurnActive);
        Assert.Equal("Ход 0", model.MobileStatusLine);
        Assert.Equal("Коми 5,5 · 9×9", model.MobileStatusSecondLine);
        Assert.Equal("Розыгрыш цвета", model.DetailsStatusLine);
        Assert.Empty(model.DetailsScoreRows);
        Assert.False(model.HasGameEvaluationText);
        Assert.False(model.HasMoveCostText);
        Assert.False(model.HasHintText);
        Assert.False(model.HintAvailable);
        Assert.Equal(string.Empty, model.GameEvaluationText);
        Assert.Equal(string.Empty, model.MoveCostText);
        Assert.Equal(string.Empty, model.HintText);
        AssertNoColors(model.TurnPillText);
        AssertNoColors(model.TurnLineText);
        AssertNoColors(model.MobileStatusLine);
        AssertNoColors(model.MobileStatusSecondLine);
        AssertNoColors(model.DetailsStatusLine);
        AssertNoColors(model.GameEvaluationText);
        AssertNoColors(model.MoveCostText);
        AssertNoColors(model.HintText);
        Assert.All(model.DetailsFieldRows, row =>
        {
            AssertNoColors(row.Key);
            AssertNoColors(row.Value);
        });
        Assert.All(model.DetailsScoreRows, row =>
        {
            AssertNoColors(row.Key);
            AssertNoColors(row.Value);
        });
        model.ToggleHint();
        Assert.False(model.IsHintShown);
        Assert.Equal(string.Empty, model.HintText);

        time.Advance(MainViewModel.AiColorDrawSpinDuration);

        Assert.True(model.ShowsSideColors);
        Assert.True(model.ShowsColorIndicators);
        Assert.Equal("Вы — Чёрные · ИИ — Белые", model.ColorDrawStateText);
        Assert.Equal("Вы — Чёрные · ИИ — Белые", model.SidesColorFullText);
        Assert.Equal("Вы: Ч · ИИ: Б", model.SidesColorShortText);
        Assert.Equal("Чёрные", model.PlayerColor);
        Assert.Equal("Белые", model.OpponentColor);
        Assert.Contains(new KeyValuePair<string, string>("Мой цвет", "Чёрные"), model.DetailsFieldRows);
        Assert.Contains(new KeyValuePair<string, string>("Цвет ИИ", "Белые"), model.DetailsFieldRows);
        Assert.Equal("Ход 0 · Чёрные", model.TurnPillText);
        Assert.Equal("● Чёрные ходят", model.TurnLineText);
        Assert.Contains("Чёрные", model.BlackScoreText, StringComparison.Ordinal);
        Assert.Contains("Белые", model.WhiteScoreText, StringComparison.Ordinal);
        Assert.True(model.IsBlackTurnActive);
        Assert.False(model.IsWhiteTurnActive);
        Assert.Equal($"Ход 0 · Чёрные · {model.ClockShortDisplay}", model.MobileStatusLine);
        Assert.Contains("Белые +5,5", model.MobileStatusSecondLine, StringComparison.Ordinal);
        Assert.Equal("Партия идёт · Ход 0 · Чёрные ходят", model.DetailsStatusLine);
        Assert.Equal(3, model.DetailsScoreRows.Count);
        AssertNoGlyphs(model.ColorDrawStateText);
        AssertNoGlyphs(model.SidesColorFullText);
        AssertNoGlyphs(model.SidesColorShortText);
        Assert.False(model.IsGameStarted);

        time.Advance(MainViewModel.AiColorDrawResultDuration);
        await starting.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(model.IsGameStarted);
        Assert.True(model.ShowsColorIndicators);
        Assert.Equal("Вы — Чёрные · ИИ — Белые", model.SidesColorFullText);
        Assert.Equal("Вы: Ч · ИИ: Б", model.SidesColorShortText);
        Assert.Equal($"Ход {model.MoveNumber} · {model.ToMove}", model.TurnPillText);
        Assert.Equal($"● {model.ToMove} ходят", model.TurnLineText);
        Assert.Contains($"Ход {model.MoveNumber} · {model.ToMove}", model.MobileStatusLine, StringComparison.Ordinal);
        Assert.Contains("Коми 5,5 · 9×9", model.MobileStatusSecondLine, StringComparison.Ordinal);
        Assert.Equal($"Партия идёт · Ход {model.MoveNumber} · {model.ToMove} ходят", model.DetailsStatusLine);
        Assert.Contains(model.DetailsFieldRows, row => row.Key == "Оценка позиции");
    }

    [Fact]
    public async Task Повторный_Старт_С_Случайным_Цветом_Разыгрывает_Заново()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        var settings = RandomSettings();
        using var model = new MainViewModel(settings, new QueueRandom(0, 1), time: time);

        var first = model.ApplySettingsAsync(settings);
        Assert.True(model.IsColorDrawActive);
        time.Advance(MainViewModel.AiColorDrawSpinDuration);
        time.Advance(MainViewModel.AiColorDrawResultDuration);
        await first.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(model.IsPlayerBlack);

        var second = model.StartNewGameAsync();

        Assert.True(model.IsColorDrawActive);
        Assert.True(model.IsAiColorDrawActive);
        Assert.False(model.IsGameStarted);

        time.Advance(MainViewModel.AiColorDrawSpinDuration);
        Assert.Equal("Вы — Белые · ИИ — Чёрные", model.ColorDrawStateText);
        time.Advance(MainViewModel.AiColorDrawResultDuration);
        await second.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(model.IsColorDrawActive);
        Assert.True(model.IsGameStarted);
        Assert.True(model.IsPlayerWhite);
        Assert.Equal("1", model.MoveNumber);
        Assert.True(model.Settings.IsRandomPlayerColor);
    }

    [Fact]
    public async Task Запись_В_Историю_Получает_Фактический_Цвет_После_Розыгрыша()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        Directory.CreateDirectory(_directory);
        var time = new FakeTimeProvider();
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var settings = RandomSettings();
        using var model = new MainViewModel(settings, new Random(SeedFor(1)), time: time, history: store);

        var starting = model.ApplySettingsAsync(settings);
        time.Advance(MainViewModel.AiColorDrawSpinDuration);
        time.Advance(MainViewModel.AiColorDrawResultDuration);
        await starting.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(model.IsPlayerWhite);
        var point = FirstEmptyPoint(model);
        Assert.True(model.PlayMove(point));
        Assert.True(model.FinishGame());

        var record = Assert.Single(store.Load().Records);
        Assert.Equal(StoneColor.White, record.PlayerColor);
        Assert.Equal(GameMode.AI, record.Mode);
    }

    [Fact]
    public void В_Сетевой_Партии_Подписи_Вы_Ии_Скрыты()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        var options = new MultiplayerOptions { TimeProvider = time };
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        using var model = new MainViewModel(settings, new Random(TestViewModel.Seed), time: time, networkOptions: options);
        var client = new FakeNetworkClient();

        var started = model.StartNetworkGuest(
            client,
            new GuestSessionStarted("0123456789abcdef0123456789abcdef", 9, 5.5, StoneColor.White, 1, 90_000));

        Assert.True(started.IsSuccess, started.Error);
        Assert.False(model.ShowsSideColors);
        Assert.Equal(string.Empty, model.SidesColorShortText);
        Assert.Equal(string.Empty, model.SidesColorFullText);
        Assert.Equal("Коми 5,5 · 9×9", model.TopMetaText);
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key == "Цвет ИИ");
        Assert.Contains(new KeyValuePair<string, string>("Мой цвет", "Белые"), model.DetailsFieldRows);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static AppSettings RandomSettings() =>
        AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu30,
            StoneColor.Black,
            Komi.For9x9,
            randomColor: true);

    private static int SeedFor(int value)
    {
        for (var seed = 1; seed < 10_000; seed++)
        {
            if (new Random(seed).Next(2) == value)
            {
                return seed;
            }
        }

        throw new InvalidOperationException("Не найден seed для нужного жребия.");
    }

    private static void AssertNoColors(string? text)
    {
        var value = text ?? string.Empty;

        Assert.DoesNotContain("Чёрные", value, StringComparison.Ordinal);
        Assert.DoesNotContain("Белые", value, StringComparison.Ordinal);
        AssertNoGlyphs(value);
    }

    private static void AssertNoGlyphs(string? text)
    {
        var value = text ?? string.Empty;

        Assert.DoesNotContain("●", value, StringComparison.Ordinal);
        Assert.DoesNotContain("○", value, StringComparison.Ordinal);
    }

    private static Point FirstEmptyPoint(MainViewModel model)
    {
        var size = model.Board.Size.Value;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var point = new Point((byte)x, (byte)y);

                if (model.Board.At(point) == StoneColor.Empty)
                {
                    return point;
                }
            }
        }

        throw new InvalidOperationException("На доске нет пустой точки.");
    }

    private sealed class QueueRandom : Random
    {
        private readonly Queue<int> _values;

        public QueueRandom(params int[] values) => _values = new Queue<int>(values);

        public override int Next(int maxValue) => _values.Count > 0 ? _values.Dequeue() : base.Next(maxValue);
    }
}

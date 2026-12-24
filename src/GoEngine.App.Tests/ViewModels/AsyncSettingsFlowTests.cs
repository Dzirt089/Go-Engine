using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты асинхронного применения выбранных настроек из интерфейса.</summary>
/// <remarks>
/// Регрессия аудита W3: сохранение настроек из окна и с панели вызывало синхронный путь
/// и считало ход соперника в потоке интерфейса. Асинхронный вариант обязан считать ответ
/// в фоне и не пересоздавать партию, если свойства позиции не изменились.
/// </remarks>
public sealed class AsyncSettingsFlowTests
{
    private const int Seed = 20260926;

    [Fact]
    public async Task ApplyChosenSettingsAsync_Смена_Размера_Считает_Ход_В_Фоне()
    {
        var previous = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = "models";
        var gate = new GatedEvaluator();

        try
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);
            var model = new MainViewModel(settings, new Random(Seed), gate, new HashSet<int> { 9, 13 });
            var chosen = AppSettings.From(BoardSize.Size13, DifficultyLevel.Dan5, StoneColor.White, Komi.For13x13);

            var apply = model.ApplyChosenSettingsAsync(chosen);
            await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.True(model.IsThinking);
            Assert.False(apply.IsCompleted);

            gate.Release.Set();

            Assert.True(await apply.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal("1", model.MoveNumber);
            Assert.False(model.IsThinking);
        }
        finally
        {
            gate.Release.Set();
            global::GoEngine.App.App.ModelsDirectory = previous;
        }
    }

    [Fact]
    public async Task ApplyChosenSettingsAsync_Без_Смены_Позиции_Не_Начинает_Партию()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(Seed));
        var board = model.Board;
        var chosen = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu15, StoneColor.Black, Komi.For9x9);

        var started = await model.ApplyChosenSettingsAsync(chosen);

        Assert.False(started);
        Assert.Same(board, model.Board);
        Assert.Equal("0", model.MoveNumber);
        Assert.Equal(DifficultyLevel.Kyu15, model.Settings.ToDifficultyLevel());
    }

    /// <summary>Оценщик, который задерживает первый поиск до разрешения теста.</summary>
    private sealed class GatedEvaluator : IPositionEvaluator
    {
        /// <summary>Поиск вошёл в оценку позиции.</summary>
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Разрешение завершить оценку.</summary>
        public ManualResetEventSlim Release { get; } = new(false);

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = Entered.TrySetResult();
            _ = Release.Wait(TimeSpan.FromSeconds(10));

            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[0] = 1.0;

            return new PositionEvaluation(policy, 0.5, area);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }
}

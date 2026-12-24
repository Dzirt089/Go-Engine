using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты фонового расчёта хода по неизменяемому снимку позиции.</summary>
/// <remarks>
/// Регрессия аудита W3: фон читал живой <see cref="GameState"/>, пока поток интерфейса мог
/// отменить ход или начать новую партию. Снимок берётся до <c>Task.Run</c>, поэтому оценщик
/// обязан видеть ту позицию, для которой считался ход, даже если партия уже изменилась.
/// </remarks>
public sealed class AiSnapshotTests
{
    private const int Seed = 20260926;

    [Fact]
    public async Task Фоновый_Расчёт_Видит_Снимок_После_Отмены_Хода()
    {
        var previous = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = "models";
        var evaluator = new SnapshotProbeEvaluator();

        try
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.Black, Komi.For9x9);
            var model = new MainViewModel(settings, new Random(Seed), evaluator, new HashSet<int> { 9 });
            evaluator.GateNextLoad = true;

            var turn = model.PlayMoveAsync(new Point(4, 4));
            await evaluator.LoadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.True(model.Undo());
            evaluator.ReleaseLoad.Set();

            Assert.True(await turn.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.True(evaluator.SawBlackStone, "фон считал ход по изменившейся партии, а не по снимку");
            Assert.False(model.IsThinking);
        }
        finally
        {
            evaluator.ReleaseLoad.Set();
            global::GoEngine.App.App.ModelsDirectory = previous;
        }
    }

    /// <summary>Оценщик, который запоминает, был ли камень в точке хода на момент оценки.</summary>
    private sealed class SnapshotProbeEvaluator : IPositionEvaluator
    {
        private int _loads;

        /// <summary>Задержать следующую загрузку модели до разрешения теста.</summary>
        public bool GateNextLoad { get; set; }

        /// <summary>Фоновая загрузка модели началась и ждёт разрешения.</summary>
        public TaskCompletionSource LoadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Разрешение продолжить загрузку модели.</summary>
        public ManualResetEventSlim ReleaseLoad { get; } = new(false);

        /// <summary>Оценщик увидел чёрный камень в точке (4,4).</summary>
        public bool SawBlackStone { get; private set; }

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            if (!SawBlackStone && board.At(new Point(4, 4)) == StoneColor.Black)
            {
                SawBlackStone = true;
            }

            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[area] = 1.0;

            return new PositionEvaluation(policy, 0.5, area);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory)
        {
            if (GateNextLoad && Interlocked.Increment(ref _loads) == 1)
            {
                _ = LoadStarted.TrySetResult();
                _ = ReleaseLoad.Wait(TimeSpan.FromSeconds(10));
                GateNextLoad = false;
            }

            return true;
        }
    }
}

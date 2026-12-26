using System.ComponentModel;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты работника хода ИИ и асинхронной отмены хода.</summary>
/// <remarks>
/// Повторные вызовы <see cref="MainViewModel.PlayAiTurnAsync"/> не должны создавать очередь
/// поисков за общим замком, а отмена обязана освобождать CTS и не блокировать вызывающий поток.
/// </remarks>
public sealed class AiTurnConcurrencyTests
{
    /// <summary>Зерно проверок: партии детерминированы.</summary>
    private const int Seed = 20260926;

    [Fact]
    public async Task Два_Одновременных_PlayAiTurnAsync_Дают_Один_Поиск_И_Корректный_Итог()
    {
        await WithModelsDirectoryAsync(async () =>
        {
            using var evaluator = new BlockingEvaluator();
            var model = CreateModel(StoneColor.White, evaluator);

            var first = model.PlayAiTurnAsync();
            await evaluator.Started.WaitAsync(TimeSpan.FromSeconds(10));
            var second = model.PlayAiTurnAsync();

            Assert.Same(first, second);
            Assert.True(model.IsThinking);

            evaluator.Release();

            await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));

            Assert.True(evaluator.Calls > 0);
            Assert.Equal("1", model.MoveNumber);
            Assert.False(model.IsThinking);
        });
    }

    [Fact]
    public async Task CancelThinking_Освобождает_CTS_И_Снимает_Признак_Раздумий()
    {
        await WithModelsDirectoryAsync(async () =>
        {
            using var evaluator = new BlockingEvaluator();
            var model = CreateModel(StoneColor.White, evaluator);

            try
            {
                var turn = model.PlayAiTurnAsync();
                await evaluator.Started.WaitAsync(TimeSpan.FromSeconds(10));

                var cancellation = model.ActiveAiCancellation;
                Assert.NotNull(cancellation);
                Assert.True(model.IsThinking);

                model.CancelThinking();

                Assert.Null(model.ActiveAiCancellation);
                Assert.False(model.IsThinking);
                Assert.Throws<ObjectDisposedException>(() =>
                {
                    _ = cancellation.Token;
                });

                evaluator.Release();
                await turn.WaitAsync(TimeSpan.FromSeconds(10));
            }
            finally
            {
                evaluator.Release();
            }
        });
    }

    [Fact]
    public async Task Исключение_Подписчика_После_Поиска_Не_Оставляет_Воркер_Занятым()
    {
        await WithModelsDirectoryAsync(async () =>
        {
            using var evaluator = new BlockingEvaluator();
            var model = CreateModel(StoneColor.White, evaluator);
            var thrown = 0;

            void FailOnThinkingStopped(object? sender, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == nameof(MainViewModel.IsThinking)
                    && !model.IsThinking
                    && Interlocked.Increment(ref thrown) == 1)
                {
                    throw new InvalidOperationException("Сбой подписчика после поиска");
                }
            }

            model.PropertyChanged += FailOnThinkingStopped;

            try
            {
                var first = model.PlayAiTurnAsync();
                await evaluator.Started.WaitAsync(TimeSpan.FromSeconds(10));
                evaluator.Release();

                // До исправления исключение подписчика в post-processing оставляло заявку
                // незавершённой, и это ожидание висело до тайм-аута.
                await first.WaitAsync(TimeSpan.FromSeconds(10));

                model.PropertyChanged -= FailOnThinkingStopped;

                Assert.False(model.IsThinking);
                Assert.Null(model.ActiveAiCancellation);
                Assert.Equal(1, thrown);
                Assert.Equal("1", model.MoveNumber);

                await model.StartGameAsync().WaitAsync(TimeSpan.FromSeconds(10));

                Assert.Equal("1", model.MoveNumber);
                Assert.False(model.IsThinking);
            }
            finally
            {
                model.PropertyChanged -= FailOnThinkingStopped;
                evaluator.Release();
            }
        });
    }

    [Fact]
    public async Task UndoAsync_Не_Блокирует_Вызывающий_Поток_И_Отменяет_Поиск()
    {
        await WithModelsDirectoryAsync(async () =>
        {
            using var evaluator = new BlockingEvaluator();
            var model = CreateModel(StoneColor.Black, evaluator);

            try
            {
                var turn = model.PlayMoveAsync(new Point(4, 4));
                await evaluator.Started.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.True(model.IsThinking);
                Assert.True(model.CanUndo);

                var undone = await model.UndoAsync().WaitAsync(TimeSpan.FromSeconds(1));

                Assert.True(undone);
                Assert.Equal("0", model.MoveNumber);
                Assert.Equal("Чёрные", model.ToMove);
                Assert.False(model.IsThinking);

                evaluator.Release();
                Assert.True(await turn.WaitAsync(TimeSpan.FromSeconds(10)));
                Assert.False(model.IsThinking);
            }
            finally
            {
                evaluator.Release();
            }
        });
    }

    [Fact]
    public async Task UndoAsync_Без_Ходов_Возвращает_False_И_Не_Запускает_Поиск()
    {
        var model = TestViewModel.Create(StoneColor.Black, DifficultyLevel.Kyu30);

        Assert.False(await model.UndoAsync().WaitAsync(TimeSpan.FromSeconds(1)));
        Assert.Equal("0", model.MoveNumber);
        Assert.False(model.IsThinking);
    }

    /// <summary>Временно задаёт каталог моделей для проверки нейросетевого уровня.</summary>
    /// <param name="test">Проверка, которой нужен заданный каталог.</param>
    /// <returns>Задача проверки.</returns>
    private static async Task WithModelsDirectoryAsync(Func<Task> test)
    {
        var previous = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = "models";

        try
        {
            await test();
        }
        finally
        {
            global::GoEngine.App.App.ModelsDirectory = previous;
        }
    }

    /// <summary>Создаёт модель с заданным цветом игрока и блокирующим оценщиком.</summary>
    /// <param name="color">Цвет игрока.</param>
    /// <param name="evaluator">Оценщик, блокирующий поиск до разрешения.</param>
    /// <returns>Модель представления партии 9×9.</returns>
    private static MainViewModel CreateModel(StoneColor color, IPositionEvaluator evaluator)
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, color, Komi.For9x9);

        return new MainViewModel(settings, new Random(Seed), evaluator, new HashSet<int> { 9 });
    }

    /// <summary>Оценщик, который блокирует первый поиск до явного разрешения.</summary>
    private sealed class BlockingEvaluator : IPositionEvaluator, IDisposable
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _release = new(false);
        private int _calls;

        /// <summary>Первый поиск вошёл в оценку.</summary>
        public Task Started => _started.Task;

        /// <summary>Сколько раз вызывалась оценка.</summary>
        public int Calls => Volatile.Read(ref _calls);

        /// <summary>Разрешает поиску завершиться.</summary>
        public void Release() => _release.Set();

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                _ = _started.TrySetResult();
                _ = _release.Wait(TimeSpan.FromSeconds(10));
            }

            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[0] = 1.0;

            return new PositionEvaluation(policy, 0.5, area);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;

        /// <inheritdoc />
        public void Dispose() => _release.Dispose();
    }
}

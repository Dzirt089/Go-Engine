using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Tests;

/// <summary>Тесты фонового поиска хода соперника: ход игрока виден сразу, ответ приходит потом.</summary>
/// <remarks>
/// Регрессия жалобы «не хватает анимации хода противника и его поедания моего камня, всё происходит
/// в один миг»: поиск хода соперника выполнялся в потоке интерфейса, поэтому ход игрока и ответ
/// появлялись на доске одновременно, анимация успевала закончиться до первой отрисовки. Измерение
/// на живом приложении: интерфейс не обновлялся 1702 мс после щелчка.
/// </remarks>
public sealed class MainViewModelAsyncTests
{
    private const int Seed = 20260926;

    /// <summary>Модель с игроком за чёрных: соперник отвечает после хода игрока.</summary>
    private static MainViewModel Model(DifficultyLevel? level = null, StoneColor? color = null) =>
        new(
            AppSettings.From(BoardSize.Size9, level ?? DifficultyLevel.Kyu20, color ?? StoneColor.Black, Komi.For9x9),
            new Random(Seed));

    [Fact]
    public async Task Фоновый_Ход_Применяется_И_Соперник_Отвечает()
    {
        var model = Model();

        Assert.True(await model.PlayMoveAsync(new Point(4, 4)));

        Assert.Equal("2", model.MoveNumber);
        Assert.False(model.IsThinking);
    }

    [Fact]
    public async Task Пас_В_Фоне_Даёт_Ответ_Соперника()
    {
        var model = Model();

        Assert.True(await model.PassAsync());

        Assert.Equal("2", model.MoveNumber);
        Assert.False(model.IsThinking);
    }

    [Fact]
    public async Task Пока_Соперник_Думает_Ход_Игрока_Не_Принимается()
    {
        var model = Model();

        var turn = model.PlayMoveAsync(new Point(4, 4));

        // Поиск начинается синхронно: к этому моменту соперник уже думает.
        Assert.True(model.IsThinking);
        Assert.False(model.PlayMove(new Point(3, 3)));
        Assert.False(model.Pass());

        model.CancelThinking();

        Assert.True(await turn);
    }

    [Fact]
    public async Task Отменённый_Поиск_Не_Играет_Устаревший_Ход()
    {
        var model = Model();

        var turn = model.PlayMoveAsync(new Point(4, 4));
        model.CancelThinking();

        Assert.True(await turn);

        // Ход игрока остался, ответа соперника нет: очередь за ним, но ход не применён.
        Assert.Equal("1", model.MoveNumber);
        Assert.False(model.IsThinking);
    }

    [Fact]
    public async Task Фоновый_Путь_Даёт_Ту_Же_Партию_Что_Синхронный()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var background = new MainViewModel(settings, new Random(Seed));
        var synchronous = new MainViewModel(settings, new Random(Seed));

        _ = await background.PlayMoveAsync(new Point(4, 4));
        _ = synchronous.PlayMove(new Point(4, 4));

        Assert.Equal(synchronous.MoveNumber, background.MoveNumber);
        Assert.Equal(
            synchronous.ToSgfGame().Moves.Select(move => move.Point),
            background.ToSgfGame().Moves.Select(move => move.Point));
    }

    [Fact]
    public async Task Отмена_Хода_Во_Время_Раздумий_Возвращает_Очередь_Игроку()
    {
        // Игрок чёрными: его ход запускает фоновый поиск ответа соперника.
        var model = Model();
        var turn = model.PlayMoveAsync(new Point(4, 4));

        Assert.True(model.IsThinking);
        model.CancelThinking();
        _ = await turn;

        Assert.False(model.IsThinking);
        Assert.Equal("1", model.MoveNumber);
        Assert.Equal("Белые", model.ToMove);
        Assert.True(model.CanUndo);

        Assert.True(model.Undo());
        Assert.Equal("0", model.MoveNumber);
        Assert.Equal("Чёрные", model.ToMove);
        Assert.False(model.IsThinking);
    }

    [Fact]
    public async Task Поздний_Отказ_Отменённого_Поиска_Не_Трогает_Новую_Партию()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);

        await WithModelsDirectoryAsync(async () =>
        {
            using var evaluator = new LateFailingEvaluator();
            var model = new MainViewModel(settings, new Random(Seed), evaluator, new HashSet<int> { 9 });

            var oldTurn = model.StartGameAsync();
            await evaluator.FirstCallStarted.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.True(model.IsThinking);
            var newTurn = model.StartGameAsync();

            // Старый поиск падает уже после отмены и старта новой партии: его отказ
            // не должен ни показывать ошибку, ни играть пас, ни сбрасывать IsThinking новой задачи.
            evaluator.FailFirst();
            await oldTurn;
            await evaluator.SecondCallStarted.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.True(model.IsThinking, "поздний отказ сбросил признак раздумий новой партии");
            Assert.Null(model.AiErrorMessage);
            Assert.Equal("0", model.MoveNumber);
            Assert.Equal("Чёрные", model.ToMove);

            evaluator.CompleteSecond();
            await newTurn;

            Assert.Equal("1", model.MoveNumber);
            Assert.False(model.IsThinking);
            Assert.Null(model.AiErrorMessage);
        });
    }

    [Fact]
    public async Task Фоновый_Ход_При_Нехватке_Памяти_Пишет_Ошибку_В_Лог()
    {
        // Регрессия F5: fire-and-forget вызов PlayAiTurnAsync при OutOfMemoryException оставлял
        // необработанную задачу; обёртка наблюдает её и пишет причину в лог.
        await WithModelsDirectoryAsync(async () =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);
            var logger = new RecordingLogger();
            var model = new MainViewModel(
                settings,
                new Random(Seed),
                new OutOfMemoryEvaluator(),
                new HashSet<int> { 9 },
                logger: logger);
            var loaded = model.LoadGame(new SgfGame(
                BoardSize.Size9,
                Komi.For9x9,
                [Move.Pass(StoneColor.Black), Move.Pass(StoneColor.White)],
                null));

            Assert.True(loaded.IsSuccess, loaded.Error);
            Assert.True(model.NeedsScoreConfirmation);
            Assert.True(model.ResumeFinishedGame());

            await logger.ErrorLogged.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Contains(
                logger.Entries,
                entry => entry.Level == LogLevel.Error
                    && entry.Message.Contains("OutOfMemoryException", StringComparison.Ordinal));
        });
    }

    /// <summary>Временно задаёт каталог моделей для асинхронной проверки.</summary>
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

    /// <summary>Оценщик, который блокирует первый и второй поиск для проверки позднего отказа.</summary>
    private sealed class LateFailingEvaluator : IPositionEvaluator, IDisposable
    {
        private readonly TaskCompletionSource _firstStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _secondStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _failFirst = new(false);
        private readonly ManualResetEventSlim _completeSecond = new(false);
        private int _calls;

        /// <summary>Первый поиск вошёл в оценку.</summary>
        public Task FirstCallStarted => _firstStarted.Task;

        /// <summary>Второй поиск вошёл в оценку.</summary>
        public Task SecondCallStarted => _secondStarted.Task;

        /// <summary>Разрешает первому поиску упасть.</summary>
        public void FailFirst() => _failFirst.Set();

        /// <summary>Разрешает второму поиску завершиться.</summary>
        public void CompleteSecond() => _completeSecond.Set();

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var call = Interlocked.Increment(ref _calls);

            if (call == 1)
            {
                _ = _firstStarted.TrySetResult();
                _ = _failFirst.Wait(TimeSpan.FromSeconds(10));
                throw new AiException("Сеть не оценила позицию: поздний отказ");
            }

            if (call == 2)
            {
                _ = _secondStarted.TrySetResult();
                _ = _completeSecond.Wait(TimeSpan.FromSeconds(10));
            }

            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[0] = 1.0;

            return new PositionEvaluation(policy, 0.5, area);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;

        /// <inheritdoc />
        public void Dispose()
        {
            _failFirst.Dispose();
            _completeSecond.Dispose();
        }
    }

    /// <summary>Оценщик, который имитирует нехватку памяти при поиске хода.</summary>
    private sealed class OutOfMemoryEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        [System.Diagnostics.CodeAnalysis.SuppressMessage(
            "Design",
            "CA2201:Do not raise reserved exception types",
            Justification = "Тест имитирует нехватку памяти в оценщике, чтобы проверить наблюдение фоновой задачи.")]
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves) =>
            throw new OutOfMemoryException("Тестовая нехватка памяти");

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Логгер, записывающий сообщения модели и сигналящий об ошибке.</summary>
    private sealed class RecordingLogger : ILogger<MainViewModel>
    {
        private readonly List<LogEntry> _entries = [];
        private readonly TaskCompletionSource _errorLogged = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Задача, завершающаяся после первой записи уровня ошибки.</summary>
        public Task ErrorLogged => _errorLogged.Task;

        /// <summary>Записанные сообщения в порядке поступления.</summary>
        public IReadOnlyList<LogEntry> Entries
        {
            get
            {
                lock (_entries)
                {
                    return [.. _entries];
                }
            }
        }

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);

            lock (_entries)
            {
                _entries.Add(new LogEntry(logLevel, formatter(state, exception)));
            }

            if (logLevel >= LogLevel.Error)
            {
                _ = _errorLogged.TrySetResult();
            }
        }
    }

    /// <summary>Запись лога: уровень и отформатированный текст.</summary>
    /// <param name="Level">Уровень сообщения.</param>
    /// <param name="Message">Текст сообщения.</param>
    private readonly record struct LogEntry(LogLevel Level, string Message);
}

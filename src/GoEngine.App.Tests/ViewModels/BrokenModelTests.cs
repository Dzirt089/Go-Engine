using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты повреждённой или не загружаемой модели нейросети.</summary>
/// <remarks>
/// Регрессия аудита W3/W6: модель нельзя загружать синхронно в конструкторе и геттерах (это
/// возвращало тяжёлую работу в поток интерфейса), но и повреждённый файл не должен давать пас
/// на каждом ходу. Проверка наличия модели дешёвая, а отказ её загрузки запоминается после хода
/// и откатывает уровень на 10 кю.
/// </remarks>
public sealed class BrokenModelTests
{
    private const int Seed = 20260926;

    [Fact]
    public void Конструктор_И_Геттеры_Не_Загружают_Модель()
    {
        WithModelsDirectory(() =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.Black, Komi.For9x9);
            var evaluator = new CountingEvaluator();

            var model = new MainViewModel(settings, new Random(Seed), evaluator, new HashSet<int> { 9 });
            _ = model.HasModelFor(BoardSize.Size9);
            _ = model.LevelOptions;
            _ = model.LevelDescription;

            Assert.Equal(0, evaluator.LoadCalls(9));
        });
    }

    [Fact]
    public void Повреждённая_Модель_Откатывает_Уровень_И_Не_Срывает_Партию()
    {
        WithModelsDirectory(() =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);
            var evaluator = new BrokenEvaluator();
            var model = new MainViewModel(settings, new Random(Seed), evaluator, new HashSet<int> { 9 });

            model.StartGame();

            Assert.Null(model.AiErrorMessage);
            Assert.Equal("1", model.MoveNumber);
            Assert.NotNull(model.LastMove);
            Assert.False(model.HasModelFor(BoardSize.Size9));
            Assert.Equal(LevelChooser.Rank(DifficultyLevel.Kyu10), model.Level);
            Assert.Equal(
                LevelChooser.Describe(DifficultyLevel.Kyu10, BoardSize.Size9, false),
                model.LevelDescription);
            Assert.DoesNotContain(DifficultyLevel.Dan5, model.LevelOptions);
            Assert.Equal(1, evaluator.LoadCalls(9));

            var point = model.Board.AllPoints().First(candidate => model.Board.At(candidate) == StoneColor.Empty);
            Assert.True(model.PlayMove(point));
            Assert.Equal(1, evaluator.LoadCalls(9));
        });
    }

    [Fact]
    public async Task Повреждённая_Модель_В_Фоновом_Ходу_Откатывает_Уровень()
    {
        await WithModelsDirectoryAsync(async () =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);
            var evaluator = new BrokenEvaluator();
            var model = new MainViewModel(settings, new Random(Seed), evaluator, new HashSet<int> { 9 });

            await model.StartGameAsync();

            Assert.Null(model.AiErrorMessage);
            Assert.Equal("1", model.MoveNumber);
            Assert.NotNull(model.LastMove);
            Assert.False(model.HasModelFor(BoardSize.Size9));
            Assert.Equal(LevelChooser.Rank(DifficultyLevel.Kyu10), model.Level);
            Assert.DoesNotContain(DifficultyLevel.Dan5, model.LevelOptions);
            Assert.Equal(1, evaluator.LoadCalls(9));
        });
    }

    [Fact]
    public void Оценщик_Падающий_При_Загрузке_Модели_Не_Считается_Доступным()
    {
        WithModelsDirectory(() =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);
            var evaluator = new ThrowingLoadEvaluator();
            var model = new MainViewModel(settings, new Random(Seed), evaluator, new HashSet<int> { 9 });

            var exception = Record.Exception(() => model.StartGame());

            Assert.Null(exception);
            Assert.Null(model.AiErrorMessage);
            Assert.Equal("1", model.MoveNumber);
            Assert.NotNull(model.LastMove);
            Assert.False(model.HasModelFor(BoardSize.Size9));
            Assert.Equal(LevelChooser.Rank(DifficultyLevel.Kyu10), model.Level);
            Assert.DoesNotContain(DifficultyLevel.Dan5, model.LevelOptions);
            Assert.Equal(1, evaluator.LoadCalls(9));
        });
    }

    [Fact]
    public void Отказ_Модели_Для_Уровня_С_Необязательной_Сетью_Запоминается()
    {
        WithModelsDirectory(() =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu8, StoneColor.White, Komi.For9x9);
            var evaluator = new BrokenEvaluator();
            var model = new MainViewModel(settings, new Random(Seed), evaluator, new HashSet<int> { 9 });

            // Дешёвая проверка до хода не грузит модель и ещё не знает про отказ.
            Assert.True(model.HasModelFor(BoardSize.Size9));
            Assert.Equal(0, evaluator.LoadCalls(9));

            model.StartGame();

            // Уровень с необязательной сетью играет перебором, а отказ загрузки запоминается.
            Assert.Null(model.AiErrorMessage);
            Assert.Equal("1", model.MoveNumber);
            Assert.NotNull(model.LastMove);
            Assert.False(model.HasModelFor(BoardSize.Size9));
            Assert.Equal(1, evaluator.LoadCalls(9));
            Assert.Equal(
                LevelChooser.Describe(DifficultyLevel.Kyu8, BoardSize.Size9, false),
                model.LevelDescription);
        });
    }

    [Fact]
    public async Task Повторные_Проверки_Не_Вызывают_Повторную_Загрузку()
    {
        await WithModelsDirectoryAsync(async () =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);
            var evaluator = new CountingEvaluator();
            var model = new MainViewModel(settings, new Random(Seed), evaluator, new HashSet<int> { 9 });

            Assert.Equal(0, evaluator.LoadCalls(9));
            model.StartGame();
            var evaluation = model.ActiveGameEvaluationTask;
            Assert.NotNull(evaluation);
            await evaluation!.WaitAsync(TimeSpan.FromSeconds(10));

            // Один вызов — загрузка модели ходом ИИ, второй — подтверждение модели фоновой
            // оценкой под размер доски (оценщик держит одну сессию, см. регрессию 9×13×9).
            Assert.Equal(2, evaluator.LoadCalls(9));

            _ = model.HasModelFor(BoardSize.Size9);
            _ = model.HasModelFor(BoardSize.Size9);
            _ = model.LevelOptions;
            _ = model.LevelDescription;

            Assert.Equal(2, evaluator.LoadCalls(9));
        });
    }

    [Fact]
    public void Недоступность_Модели_Помнится_Для_Своего_Каталога()
    {
        WithModelsDirectory(() =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);
            var evaluator = new BrokenEvaluator();
            var model = new MainViewModel(settings, new Random(Seed), evaluator, new HashSet<int> { 9 });

            model.StartGame();

            Assert.False(model.HasModelFor(BoardSize.Size9));
            Assert.Equal(1, evaluator.LoadCalls(9));

            global::GoEngine.App.App.ModelsDirectory = "models-other";
            Assert.True(model.HasModelFor(BoardSize.Size9));

            global::GoEngine.App.App.ModelsDirectory = "models";
            Assert.False(model.HasModelFor(BoardSize.Size9));
            Assert.Equal(1, evaluator.LoadCalls(9));
        });
    }

    /// <summary>Временно задаёт каталог моделей и восстанавливает прежнее значение.</summary>
    /// <param name="test">Проверка, которой нужен заданный каталог.</param>
    private static void WithModelsDirectory(Action test)
    {
        var previous = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = "models";

        try
        {
            test();
        }
        finally
        {
            global::GoEngine.App.App.ModelsDirectory = previous;
        }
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

    /// <summary>Оценщик, у которого модель не загружается: файл повреждён.</summary>
    private sealed class BrokenEvaluator : IPositionEvaluator
    {
        private readonly Dictionary<int, int> _calls = [];

        /// <summary>Сколько раз запрашивалась загрузка модели для размера.</summary>
        /// <param name="boardSize">Сторона доски.</param>
        /// <returns>Число вызовов.</returns>
        public int LoadCalls(int boardSize) => _calls.GetValueOrDefault(boardSize);

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves) =>
            throw new AiException("Сеть не оценила позицию: повреждённая модель");

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory)
        {
            _calls[boardSize] = _calls.GetValueOrDefault(boardSize) + 1;

            return false;
        }
    }

    /// <summary>Оценщик, у которого загрузка модели бросает исключение.</summary>
    private sealed class ThrowingLoadEvaluator : IPositionEvaluator
    {
        private readonly Dictionary<int, int> _calls = [];

        /// <summary>Сколько раз запрашивалась загрузка модели для размера.</summary>
        /// <param name="boardSize">Сторона доски.</param>
        /// <returns>Число вызовов.</returns>
        public int LoadCalls(int boardSize) => _calls.GetValueOrDefault(boardSize);

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves) =>
            throw new AiException("Сеть не оценила позицию");

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory)
        {
            _calls[boardSize] = _calls.GetValueOrDefault(boardSize) + 1;

            throw new InvalidOperationException("файл модели повреждён");
        }
    }

    /// <summary>Оценщик, считающий вызовы загрузки модели по размеру.</summary>
    private sealed class CountingEvaluator : IPositionEvaluator
    {
        private readonly Dictionary<int, int> _calls = [];

        /// <summary>Сколько раз запрашивалась загрузка модели для размера.</summary>
        /// <param name="boardSize">Сторона доски.</param>
        /// <returns>Число вызовов.</returns>
        public int LoadCalls(int boardSize) => _calls.GetValueOrDefault(boardSize);

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[0] = 1.0;

            return new PositionEvaluation(policy, 0.5, area);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory)
        {
            _calls[boardSize] = _calls.GetValueOrDefault(boardSize) + 1;

            return true;
        }
    }
}

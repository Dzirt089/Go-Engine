using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

using static GoEngine.App.Tests.TestViewModel;

namespace GoEngine.App.Tests;

/// <summary>Тесты уровней Дан в интерфейсе — T-034, D-038.</summary>
/// <remarks>
/// Интерфейс не должен срывать партию из-за настроек, которые сам же и не предлагает:
/// ступени с обязательной сетью (1 и 5 кю, 5 дан) без загруженной модели или на доске 9×9
/// заменяются на 10 кю. 1 дан сети не требует: без модели он играет перебором и остаётся
/// доступным (T-086).
/// </remarks>
public sealed class NeuralLevelFallbackTests
{
    [Fact]
    public void Белый_Игрок_Не_Ходит_До_Явного_Старта()
    {
        // Главный экран Home не должен показывать уже начатую партию, даже если сохранён
        // цвет «белые»: конструктор модели не имеет права запускать AI.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.White, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(Seed));

        Assert.Equal("0", model.MoveNumber);
        Assert.False(model.IsGameStarted);
        Assert.True(model.IsFirstMove);
    }

    [Fact]
    public void Уровень_Дан_Без_Модели_Не_Срывает_Партию()
    {
        // Игрок белыми: первый ход за AI, и без оценщика он обязан откатиться на уровень кю.
        var settings = AppSettings.From(BoardSize.Size19, DifficultyLevel.Dan5, StoneColor.White, Komi.For19x19);

        var model = new MainViewModel(settings, new Random(Seed));
        model.StartGame();

        Assert.Equal("1", model.MoveNumber);
    }

    [Fact]
    public void Уровень_Дан_На_Доске_9x9_Не_Срывает_Партию()
    {
        // Модель есть только для 13×13 и 19×19: сохранённый 5 дан на 9×9 обязан
        // откатиться на 10 кю до создания селектора, иначе партия падает с DomainException.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);

        WithModelsDirectory(() =>
        {
            var model = new MainViewModel(
                settings,
                new Random(Seed),
                new SelectiveEvaluator(),
                new HashSet<int> { 13, 19 });
            model.StartGame();

            Assert.Equal("1", model.MoveNumber);
        });
    }

    [Fact]
    public void Уровень_Дан_С_Моделью_Ходит_На_19x19()
    {
        var settings = AppSettings.From(BoardSize.Size19, DifficultyLevel.Dan5, StoneColor.White, Komi.For19x19);

        WithModelsDirectory(() =>
        {
            var model = new MainViewModel(
                settings,
                new Random(Seed),
                new FakeEvaluator(),
                new HashSet<int> { 19 });
            model.StartGame();

            Assert.Equal("1", model.MoveNumber);
            Assert.Equal("5 дан · нейросеть 19×19", model.LevelDescription);
        });
    }

    [Fact]
    public void Сохранённый_Дан5_На_9x9_Без_Модели_9x9_Показывает_10кю()
    {
        // A1: каталог моделей задан, но модели для 9×9 нет. Сохранённый 5 дан не должен
        // ни срывать старт партии, ни оставаться в списке и подписи уровня.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);

        WithModelsDirectory(() =>
        {
            var model = new MainViewModel(
                settings,
                new Random(Seed),
                new SelectiveEvaluator(),
                new HashSet<int> { 13, 19 });

            var exception = Record.Exception(() => model.StartGame());

            Assert.Null(exception);
            Assert.Equal("1", model.MoveNumber);
            Assert.DoesNotContain(DifficultyLevel.Dan5, model.LevelOptions);
            Assert.Equal(LevelChooser.Rank(DifficultyLevel.Kyu10), model.Level);
            Assert.Equal(
                LevelChooser.Describe(DifficultyLevel.Kyu10, BoardSize.Size9, false),
                model.LevelDescription);
            Assert.Equal(model.LevelOptions.ToList().IndexOf(DifficultyLevel.Kyu10), model.SelectedLevelIndex);
        });
    }

    [Fact]
    public void Модель_Без_Каталога_Не_Считается_Доступной()
    {
        // A10: один предикат модели — оценщик, размер и каталог. Иначе список уровней
        // и подпись говорили «нейросеть», а партия играла 10 кю.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.Black, Komi.For9x9);
        var previous = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = null;

        try
        {
            var model = new MainViewModel(settings, new Random(Seed), new FakeEvaluator(), new HashSet<int> { 9 });

            Assert.False(model.HasModelFor(BoardSize.Size9));
            Assert.DoesNotContain("нейросеть", model.LevelDescription, StringComparison.Ordinal);
            Assert.Equal(LevelChooser.Describe(DifficultyLevel.Kyu10, BoardSize.Size9, false), model.LevelDescription);

            global::GoEngine.App.App.ModelsDirectory = "models";

            Assert.True(model.HasModelFor(BoardSize.Size9));
            Assert.Contains("нейросеть", model.LevelDescription, StringComparison.Ordinal);
            Assert.Equal(LevelChooser.Describe(DifficultyLevel.Dan5, BoardSize.Size9, true), model.LevelDescription);
        }
        finally
        {
            global::GoEngine.App.App.ModelsDirectory = previous;
        }
    }

    [Fact]
    public void Создание_Оболочки_Передаёт_Партии_Размеры_Моделей()
    {
        // A9: Create принимал оценщик, но терял набор размеров модели — уровни с сетью
        // откатывались, хотя модель для доски есть.
        WithModelsDirectory(() =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.Black, Komi.For9x9);
            var shell = ShellViewModel.Create(
                settings,
                new Random(Seed),
                new UpdateViewModel(null),
                evaluator: new FakeEvaluator(),
                modelSizes: new HashSet<int> { 9 });

            Assert.Equal(DifficultyLevel.Dan5, shell.Game.CurrentLevel);
            Assert.Contains(DifficultyLevel.Dan5, shell.Game.LevelOptions);
            Assert.Equal(LevelChooser.Rank(DifficultyLevel.Dan5), shell.Game.Level);
            Assert.Equal(
                LevelChooser.Describe(DifficultyLevel.Dan5, BoardSize.Size9, true),
                shell.Game.LevelDescription);
        });
    }

    [Fact]
    public void Создание_Оболочки_Без_Размеров_Моделей_Откатывает_Уровень()
    {
        // Без modelSizes модель для доски неизвестна: сохранённый 5 дан обязан откатиться на 10 кю.
        WithModelsDirectory(() =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.Black, Komi.For9x9);
            var shell = ShellViewModel.Create(
                settings,
                new Random(Seed),
                new UpdateViewModel(null),
                evaluator: new FakeEvaluator());

            Assert.DoesNotContain(DifficultyLevel.Dan5, shell.Game.LevelOptions);
            Assert.Equal(LevelChooser.Rank(DifficultyLevel.Kyu10), shell.Game.Level);
            Assert.Equal(
                LevelChooser.Describe(DifficultyLevel.Kyu10, BoardSize.Size9, false),
                shell.Game.LevelDescription);
            Assert.Equal(shell.Game.LevelOptions.ToList().IndexOf(DifficultyLevel.Kyu10), shell.Game.SelectedLevelIndex);
        });
    }

    [Fact]
    public void Выбор_Показанного_Индекса_Откатившегося_Уровня_Не_Начинает_Партию()
    {
        // A8: в списке показан откатившийся Kyu10, а сохранён Dan5. Запись того же
        // показанного индекса не должна перезапускать идущую партию.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(Seed));
        model.StartGame();

        var index = model.SelectedLevelIndex;
        var board = model.Board;
        var startedNotifications = 0;
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsGameStarted))
            {
                startedNotifications++;
            }
        };

        Assert.Equal(model.LevelOptions.ToList().IndexOf(DifficultyLevel.Kyu10), index);

        model.SelectedLevelIndex = index;

        Assert.Same(board, model.Board);
        Assert.Equal("0", model.MoveNumber);
        Assert.Equal(0, startedNotifications);
    }

    [Fact]
    public void Kyu5_Без_Модели_Скрыт_В_Списке()
    {
        // 5 кю теперь нейроуровень: без модели он не создаётся и не предлагается (T-086).
        var settings = AppSettings.From(BoardSize.Size19, DifficultyLevel.Kyu5, StoneColor.White, Komi.For19x19);

        var model = new MainViewModel(settings, new Random(Seed));

        Assert.DoesNotContain(DifficultyLevel.Kyu5, model.LevelOptions);
    }

    [Fact]
    public void Kyu5_Без_Модели_Не_Срывает_Партию()
    {
        // Сохранённый выбор 5 кю без модели откатывается на 10 кю, как и другие ступени с сетью.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu5, StoneColor.White, Komi.For9x9);

        var model = new MainViewModel(settings, new Random(Seed));
        model.StartGame();

        Assert.Equal("1", model.MoveNumber);
    }

    [Fact]
    public void Dan1_Без_Модели_Доступен_В_Списке()
    {
        // 1 дан — MCTS: без модели он играет перебором, поэтому не скрывается (T-086).
        var settings = AppSettings.From(BoardSize.Size19, DifficultyLevel.Dan1, StoneColor.White, Komi.For19x19);

        var model = new MainViewModel(settings, new Random(Seed));

        Assert.Contains(DifficultyLevel.Dan1, model.LevelOptions);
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

    /// <summary>Оценщик, у которого модель есть только для 13×13 и 19×19.</summary>
    private sealed class SelectiveEvaluator : IPositionEvaluator
    {
        private readonly FakeEvaluator _inner = new();

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves) =>
            _inner.Evaluate(board, toMove, komi, moves);

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => boardSize is 13 or 19;
    }
}

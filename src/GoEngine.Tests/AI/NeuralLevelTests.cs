using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Тесты уровней с сетью и профилей моделей — T-034, T-035 (D-038, D-039).</summary>
/// <remarks>
/// Ступени с обязательной сетью (1 и 5 кю, 5 дан) играют только с загруженной моделью, и модель
/// эта зависит от размера доски: для 13×13 и 19×19 — основная, для 9×9 — специализированная.
/// Нет модели под размер — уровень недоступен, и это ожидаемый отказ, а не ошибка программиста.
/// 1 дан сети не требует: без неё он играет перебором по времени.
/// </remarks>
public sealed class NeuralLevelTests
{
    /// <summary>Каталог моделей для тестов: файлов в нём нет, наличие модели решает подстановка.</summary>
    private const string ModelsDirectory = "models";

    [Fact]
    public void Уровень_Дан_Требует_Сети()
    {
        Assert.True(DifficultyLevel.Dan5.NeedsNetwork);
    }

    [Fact]
    public void Лестница_Сети_Состоит_Из_Трёх_Ступеней()
    {
        Assert.True(DifficultyLevel.Kyu1.NeedsNetwork);
        Assert.True(DifficultyLevel.Kyu5.NeedsNetwork);
        Assert.True(DifficultyLevel.Dan5.NeedsNetwork);
    }

    [Fact]
    public void Dan1_Сети_Не_Требует()
    {
        // Конфигурация прежнего 5 кю: MCTS по времени, сеть — необязательный ускоритель (T-086).
        Assert.False(DifficultyLevel.Dan1.NeedsNetwork);
        Assert.Equal(SelectorKind.Mcts, DifficultyLevel.Dan1.Kind);
        Assert.Equal(TimeSpan.FromMilliseconds(3000), DifficultyLevel.Dan1.TimeBudget);
    }

    [Fact]
    public void Ранг_Kyu5_Слабее_Ранга_Kyu1()
    {
        // Больше кю — слабее: 5 кю младше 1 кю, и конфигурация это повторяет (T-086).
        Assert.True(DifficultyLevel.Kyu5.RankKyu > DifficultyLevel.Kyu1.RankKyu);
    }

    [Fact]
    public void Бюджет_Kyu1_Больше_Бюджета_Kyu5()
    {
        // Старшая ступень с сетью просматривает больше итераций и реже ошибается наугад.
        foreach (var size in new[] { BoardSize.Size9, BoardSize.Size13, BoardSize.Size19 })
        {
            var stronger = RankCalibration.For(DifficultyLevel.Kyu1, size);
            var weaker = RankCalibration.For(DifficultyLevel.Kyu5, size);

            Assert.True(stronger.NeuralIterations > weaker.NeuralIterations, size.ToString());
            Assert.True(stronger.RandomnessPercent < weaker.RandomnessPercent, size.ToString());
        }
    }

    [Fact]
    public void Ступени_Лестницы_Идут_По_Возрастанию_Силы()
    {
        // Порядок по силе: Kyu5 < Kyu1 < Dan5 на каждой доске; сила — из таблицы калибровки (T-088).
        foreach (var size in new[] { BoardSize.Size9, BoardSize.Size13, BoardSize.Size19 })
        {
            Assert.True(
                RankCalibration.For(DifficultyLevel.Kyu1, size).NeuralIterations
                > RankCalibration.For(DifficultyLevel.Kyu5, size).NeuralIterations);
            Assert.True(
                RankCalibration.For(DifficultyLevel.Dan5, size).NeuralIterations
                > RankCalibration.For(DifficultyLevel.Kyu1, size).NeuralIterations);
        }
    }

    [Fact]
    public void Каждая_Ступень_Лестницы_Создаётся_На_Доске_С_Моделью()
    {
        foreach (var level in new[] { DifficultyLevel.Kyu1, DifficultyLevel.Kyu5, DifficultyLevel.Dan5 })
        {
            var selector = level.CreateSelector(new Random(1), BoardSize.Size9, new FakeEvaluator(true), ModelsDirectory);

            Assert.IsType<MctsMoveSelector>(selector);
        }
    }

    [Fact]
    public void Уровень_Кю_Не_Требует_Сети()
    {
        Assert.False(DifficultyLevel.Kyu10.NeedsNetwork);
    }

    [Fact]
    public void Уровень_Kyu5_Без_Модели_Отказ()
    {
        Assert.Throws<DomainException>(() =>
            DifficultyLevel.Kyu5.CreateSelector(new Random(1), BoardSize.Size19, null, ModelsDirectory));
    }

    [Fact]
    public void Dan1_Без_Модели_Создаётся()
    {
        // Сеть не обязательна: без оценщика уровень играет MCTS по времени (T-086).
        var selector = DifficultyLevel.Dan1.CreateSelector(new Random(1), BoardSize.Size9);

        Assert.IsType<MctsMoveSelector>(selector);
    }

    [Fact]
    public void Уровень_Дан_Без_Модели_Отказ()
    {
        Assert.Throws<DomainException>(() =>
            DifficultyLevel.Dan5.CreateSelector(new Random(1), BoardSize.Size19, null, ModelsDirectory));
    }

    [Fact]
    public void Уровень_Дан_Без_Размера_Доски_Отказ()
    {
        Assert.Throws<DomainException>(() =>
            DifficultyLevel.Dan5.CreateSelector(new Random(1), null, new FakeEvaluator(true), ModelsDirectory));
    }

    [Fact]
    public void Уровень_Дан_Без_Каталога_Моделей_Отказ()
    {
        Assert.Throws<DomainException>(() =>
            DifficultyLevel.Dan5.CreateSelector(new Random(1), BoardSize.Size19, new FakeEvaluator(true)));
    }

    [Fact]
    public void Уровень_Дан_Без_Модели_Для_Размера_Отказ()
    {
        Assert.Throws<DomainException>(() =>
            DifficultyLevel.Dan5.CreateSelector(new Random(1), BoardSize.Size9, new FakeEvaluator(false), ModelsDirectory));
    }

    [Fact]
    public void Уровень_Дан_На_Доске_19x19_Создаётся()
    {
        var selector = DifficultyLevel.Dan5.CreateSelector(new Random(1), BoardSize.Size19, new FakeEvaluator(true), ModelsDirectory);

        Assert.IsType<MctsMoveSelector>(selector);
    }

    [Fact]
    public void Уровень_Дан_На_Доске_9x9_С_Моделью_Создаётся()
    {
        // Специализированная модель для 9×9 делает уровень доступным и на этой доске (D-039).
        var selector = DifficultyLevel.Dan5.CreateSelector(new Random(1), BoardSize.Size9, new FakeEvaluator(true), ModelsDirectory);

        Assert.IsType<MctsMoveSelector>(selector);
    }

    [Fact]
    public void Уровень_Кю_Работает_На_Доске_9x9_Без_Сети()
    {
        var selector = DifficultyLevel.Kyu10.CreateSelector(new Random(1), BoardSize.Size9);

        Assert.IsType<MctsMoveSelector>(selector);
    }

    [Fact]
    public void Уровни_Дан_Идут_После_Кю_По_Силе()
    {
        // Ранг отрицательный: Дан выше любого кю.
        Assert.True(DifficultyLevel.Dan5.RankKyu < DifficultyLevel.Kyu5.RankKyu);
    }

    /// <summary>Подставная оценка позиции: тестам не нужна модель.</summary>
    /// <param name="modelAvailable">Есть ли модель для запрошенного размера доски.</param>
    private sealed class FakeEvaluator(bool modelAvailable) : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[0] = 1.0;

            return new PositionEvaluation(policy, 0.5, area);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => modelAvailable;
    }
}

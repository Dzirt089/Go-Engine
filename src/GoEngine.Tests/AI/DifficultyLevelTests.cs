using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Тесты уровней сложности — <c>DECISIONS.md</c> D-003 и D-012.</summary>
public sealed class DifficultyLevelTests
{
    private const int Seed = 20260926;

    /// <summary>Каталог моделей для тестов: файлов в нём нет, наличие модели решает подстановка.</summary>
    private const string ModelsDirectory = "models";

    /// <summary>Все уровни лестницы: от 30 кю до 5 дана.</summary>
    private static readonly string[] LevelNames =
    [
        "Kyu30", "Kyu25", "Kyu20", "Kyu15", "Kyu10", "Kyu8", "Kyu5", "Kyu1", "Dan1", "Dan5"
    ];

    [Fact]
    public void DifficultyLevel_Все_Уровни_Создают_Селектор()
    {
        // 5 кю, 1 кю и 5 дан требуют сеть, поэтому оценщик передаётся всем уровням: остальные
        // используют его как необязательный путь с калиброванной силой.
        Assert.All(LevelNames, name =>
            Assert.NotNull(DifficultyLevel.FromName<DifficultyLevel>(name).CreateSelector(
                new Random(Seed), BoardSize.Size9, new FakeEvaluator(), ModelsDirectory)));
    }

    [Fact]
    public void DifficultyLevel_Десять_Уровней_Лестницы()
    {
        Assert.Equal(LevelNames, RankCalibration.Ladder.Select(level => level.Name));
    }

    [Fact]
    public void Kyu30_Играет_Поиском()
    {
        // Слабые уровни тоже играют MCTS: эвристики и случайные ходы выглядели «тупыми»
        // рядом с соседними ступенями (D-054).
        Assert.IsType<MctsMoveSelector>(DifficultyLevel.Kyu30.CreateSelector(new Random(Seed)));
    }

    [Fact]
    public void Kyu20_Играет_Поиском()
    {
        Assert.IsType<MctsMoveSelector>(DifficultyLevel.Kyu20.CreateSelector(new Random(Seed)));
    }

    [Fact]
    public void Kyu25_Играет_Поиском()
    {
        Assert.IsType<MctsMoveSelector>(DifficultyLevel.Kyu25.CreateSelector(new Random(Seed)));
    }

    [Fact]
    public void Kyu5_Требует_Сети()
    {
        Assert.True(DifficultyLevel.Kyu5.NeedsNetwork);
    }

    [Fact]
    public void Kyu5_Ищет_Глубже_Чем_Kyu10()
    {
        foreach (var size in new[] { BoardSize.Size9, BoardSize.Size13, BoardSize.Size19 })
        {
            Assert.True(
                RankCalibration.For(DifficultyLevel.Kyu5, size).NeuralIterations
                > RankCalibration.For(DifficultyLevel.Kyu10, size).NeuralIterations);
        }
    }

    [Fact]
    public void Kyu10_Ищет_Глубже_Чем_Kyu15()
    {
        // Сила ступеней с сетью — из таблицы калибровки (T-088), а не из общих чисел уровня.
        foreach (var size in new[] { BoardSize.Size9, BoardSize.Size13, BoardSize.Size19 })
        {
            Assert.True(
                RankCalibration.For(DifficultyLevel.Kyu10, size).NeuralIterations
                > RankCalibration.For(DifficultyLevel.Kyu15, size).NeuralIterations);
        }
    }

    [Fact]
    public void DifficultyLevel_Ранги_Убывают_С_Уровнем()
    {
        var ranks = LevelNames.Select(name => DifficultyLevel.FromName<DifficultyLevel>(name).RankKyu).ToList();
        var descending = ranks.OrderByDescending(rank => rank).ToList();

        Assert.Equal(descending, ranks);
    }

    [Fact]
    public void DifficultyLevel_Бюджеты_Сети_Растут_С_Уровнем()
    {
        // Сила ступеней с сетью задаётся калиброванной таблицей: итерации не убывают по лестнице
        // на каждой доске (T-088, D-163). Dan1 — MCTS, но с моделью тоже играет по таблице.
        var levels = new[]
        {
            DifficultyLevel.Kyu10, DifficultyLevel.Kyu8, DifficultyLevel.Kyu5,
            DifficultyLevel.Kyu1, DifficultyLevel.Dan1, DifficultyLevel.Dan5
        };

        foreach (var size in new[] { BoardSize.Size9, BoardSize.Size13, BoardSize.Size19 })
        {
            var iterations = levels
                .Select(level => RankCalibration.For(level, size).NeuralIterations)
                .ToList();

            Assert.Equal(iterations.OrderBy(value => value).ToList(), iterations);
        }
    }

    [Fact]
    public void DifficultyLevel_Случайность_Падает_С_Уровнем()
    {
        Assert.True(DifficultyLevel.Kyu30.RandomnessPercent > DifficultyLevel.Kyu25.RandomnessPercent
            && DifficultyLevel.Kyu25.RandomnessPercent > DifficultyLevel.Kyu20.RandomnessPercent);
    }

    [Fact]
    public void DifficultyLevel_Идентификатор_Равен_Рангу()
    {
        Assert.Equal(DifficultyLevel.Kyu15, DifficultyLevel.FromId<DifficultyLevel>(15));
    }

    [Fact]
    public void DifficultyLevel_Пас_Возвращает_Подходящий_Класс()
    {
        Assert.Equal(SelectorKind.Mcts, DifficultyLevel.Kyu8.Kind);
    }

    [Fact]
    public void DifficultyLevel_Уровней_Без_Поиска_Больше_Нет()
    {
        // Уровни без поиска остались только как селекторы (эвристика и случайные ходы) —
        // в лестнице их нет: 30–8 кю играют MCTS, 5 кю — MCTS с сетью (D-054, T-086).
        var ladder = new[]
        {
            DifficultyLevel.Kyu30, DifficultyLevel.Kyu25, DifficultyLevel.Kyu20, DifficultyLevel.Kyu15,
            DifficultyLevel.Kyu10, DifficultyLevel.Kyu8, DifficultyLevel.Kyu5
        };

        Assert.All(ladder, level => Assert.True(
            level.PlayoutBudget > 0 || level.TimeBudget is not null || level.NeedsNetwork));
        Assert.All(ladder.Where(level => level != DifficultyLevel.Kyu5), level =>
            Assert.Equal(SelectorKind.Mcts, level.Kind));
        Assert.Equal(SelectorKind.Neural, DifficultyLevel.Kyu5.Kind);
    }

    /// <summary>Подставная оценка позиции: тестам не нужна модель.</summary>
    private sealed class FakeEvaluator : IPositionEvaluator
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
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }
}

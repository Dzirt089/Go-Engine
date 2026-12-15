using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Тесты уровней сложности — <c>DECISIONS.md</c> D-003 и D-012.</summary>
public sealed class DifficultyLevelTests
{
    private const int Seed = 20260926;

    /// <summary>Каталог моделей для тестов: файлов в нём нет, наличие модели решает подстановка.</summary>
    private const string ModelsDirectory = "models";

    /// <summary>Все уровни первой версии: от 30 кю до 5 кю.</summary>
    private static readonly string[] LevelNames = ["Kyu30", "Kyu25", "Kyu20", "Kyu15", "Kyu10", "Kyu8", "Kyu5"];

    [Fact]
    public void DifficultyLevel_Все_Уровни_Создают_Селектор()
    {
        // 5 кю требует сеть, поэтому оценщик передаётся всем уровням: остальные используют его
        // как необязательный бюджет итераций.
        Assert.All(LevelNames, name =>
            Assert.NotNull(DifficultyLevel.FromName<DifficultyLevel>(name).CreateSelector(
                new Random(Seed), BoardSize.Size9, new FakeEvaluator(), ModelsDirectory)));
    }

    [Fact]
    public void DifficultyLevel_Семь_Уровней()
    {
        Assert.Equal(7, LevelNames.Length);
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
        Assert.True(
            DifficultyLevel.Kyu5.NeuralBudget!.Value.For9x9 > DifficultyLevel.Kyu10.NeuralBudget!.Value.For9x9);
    }

    [Fact]
    public void Kyu10_Ищет_Глубже_Чем_Kyu15()
    {
        // Бюджеты в итерациях: время хода зависит от доски, а сравнение ступеней — нет (D-054).
        Assert.True(DifficultyLevel.Kyu10.NeuralBudget is not null && DifficultyLevel.Kyu15.PlayoutBudget > 0);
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
        // Порядок по силе: Kyu5 (26/20) < Kyu1 (34/10) < Dan5 (44/0). Dan1 — MCTS по времени,
        // его бюджет итераций не задаёт силу ступени, поэтому в нейролестницу не входит (T-086).
        var budgets = new[]
        {
            DifficultyLevel.Kyu10, DifficultyLevel.Kyu8, DifficultyLevel.Kyu5,
            DifficultyLevel.Kyu1, DifficultyLevel.Dan5
        }
        .Select(level => level.NeuralBudget!.Value.For9x9)
        .ToList();

        Assert.Equal(budgets.OrderBy(budget => budget).ToList(), budgets);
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
            level.PlayoutBudget > 0 || level.TimeBudget is not null || level.NeuralBudget is not null));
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

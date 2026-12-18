using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Тесты лестницы уровней: сила ступеней калибрована по доскам, монотонность обязательна.</summary>
/// <remarks>
/// Эвристики и случайные ходы остались селекторами, но в лестнице их нет: 30, 25 и 20 кю выглядели
/// «тупыми» рядом с 15 кю с сетью (жалоба пользователя после живой игры). Калиброванная сила
/// ступеней с сетью живёт в <see cref="RankCalibration"/> (T-088, D-163): она задаётся отдельно
/// для 9×9, 13×13 и 19×19, потому что доски играют разные модели и разную силу.
/// </remarks>
public sealed class LevelLadderTests
{
    private const int Seed = 20260926;

    /// <summary>Каталог моделей: файлов в нём нет, наличие модели решает подставная оценка.</summary>
    private const string ModelsDirectory = "models";

    /// <summary>Все три размера доски приложения.</summary>
    private static readonly BoardSize[] Sizes = [BoardSize.Size9, BoardSize.Size13, BoardSize.Size19];

    /// <summary>Лестница кю без обязательной сети: 30–8 кю.</summary>
    private static readonly DifficultyLevel[] KyuLadder =
    [
        DifficultyLevel.Kyu30,
        DifficultyLevel.Kyu25,
        DifficultyLevel.Kyu20,
        DifficultyLevel.Kyu15,
        DifficultyLevel.Kyu10,
        DifficultyLevel.Kyu8
    ];

    /// <summary>Ступени, которым сеть нужна всегда: 5 кю, 1 кю, 5 дан.</summary>
    private static readonly DifficultyLevel[] NeuralLadder =
    [
        DifficultyLevel.Kyu5,
        DifficultyLevel.Kyu1,
        DifficultyLevel.Dan5
    ];

    [Fact]
    public void Итерации_Сети_Не_Убывают_ПоЛестнице_На_Каждой_Доске()
    {
        foreach (var size in Sizes)
        {
            var iterations = RankCalibration.Ladder
                .Select(level => RankCalibration.For(level, size).NeuralIterations)
                .ToList();

            Assert.Equal(iterations.OrderBy(value => value).ToList(), iterations);
        }
    }

    [Fact]
    public void Случайность_Не_Растёт_ПоЛестнице_На_Каждой_Доске()
    {
        foreach (var size in Sizes)
        {
            var randomness = RankCalibration.Ladder
                .Select(level => RankCalibration.For(level, size).RandomnessPercent)
                .ToList();

            Assert.Equal(randomness.OrderByDescending(value => value).ToList(), randomness);
        }
    }

    [Fact]
    public void Соседние_Ступени_Отличаются_Силой_На_Каждой_Доске()
    {
        // Равенства пар достаточно, чтобы лестница перестала обещать разную силу: соседние ступени
        // различаются хотя бы одним из двух параметров (T-088).
        foreach (var size in Sizes)
        {
            var ladder = RankCalibration.Ladder;

            for (var index = 1; index < ladder.Count; index++)
            {
                var weaker = RankCalibration.For(ladder[index - 1], size);
                var stronger = RankCalibration.For(ladder[index], size);

                Assert.True(
                    stronger != weaker,
                    $"{ladder[index - 1].Name} и {ladder[index].Name} на {size} совпали");
            }
        }
    }

    [Fact]
    public void Нейроступени_Требуют_Сеть()
    {
        Assert.All(NeuralLadder, level =>
        {
            Assert.Equal(SelectorKind.Neural, level.Kind);
            Assert.Null(level.TimeBudget);
            Assert.True(level.NeedsNetwork);
        });
    }

    [Fact]
    public void Dan1_Без_Сети_Играет_Перебором_По_Времени()
    {
        // Dan1 — MCTS, а не нейроуровень: без модели он не входит в нейролестницу и не ломает
        // её монотонность; силу задаёт время на ход (T-086).
        Assert.Equal(SelectorKind.Mcts, DifficultyLevel.Dan1.Kind);
        Assert.False(DifficultyLevel.Dan1.NeedsNetwork);
        Assert.Equal(TimeSpan.FromMilliseconds(3000), DifficultyLevel.Dan1.TimeBudget);
        Assert.Equal(0, DifficultyLevel.Dan1.PlayoutBudget);

        var selector = DifficultyLevel.Dan1.CreateSelector(new Random(Seed), BoardSize.Size9);

        Assert.IsType<MctsMoveSelector>(selector);
    }

    [Fact]
    public void Слабые_Уровни_Детерминированы_Без_Сети()
    {
        // Бюджет в итерациях, а не во времени: партия воспроизводима при фиксированном зерне.
        foreach (var level in new[] { DifficultyLevel.Kyu30, DifficultyLevel.Kyu25, DifficultyLevel.Kyu20, DifficultyLevel.Kyu15 })
        {
            Assert.Null(level.TimeBudget);
            Assert.True(level.PlayoutBudget > 0, level.Name);

            var first = level.CreateSelector(new Random(Seed)).SelectMove(GameState.NewGame(BoardSize.Size9, Komi.For9x9));
            var second = level.CreateSelector(new Random(Seed)).SelectMove(GameState.NewGame(BoardSize.Size9, Komi.For9x9));

            Assert.Equal(first, second);
        }
    }

    [Fact]
    public void С_Сетью_Все_Ступени_Играют_С_Калиброванной_Силой()
    {
        // Имя селектора несёт фактические число итераций и долю случайности: так тест видит,
        // что AiFactory взял значения таблицы для этой доски, а не прежние числа уровня (T-088).
        foreach (var level in RankCalibration.Ladder)
        {
            foreach (var size in Sizes)
            {
                var strength = RankCalibration.For(level, size);
                var selector = level.CreateSelector(new Random(Seed), size, new FakeEvaluator(), ModelsDirectory);

                Assert.Contains($"{strength.NeuralIterations} итераций с сетью", selector.Name, StringComparison.Ordinal);
                Assert.Contains($"случайность {strength.RandomnessPercent}%", selector.Name, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void С_Сетью_Уровень_Детерминирован()
    {
        foreach (var level in new[] { DifficultyLevel.Kyu30, DifficultyLevel.Kyu25, DifficultyLevel.Kyu20, DifficultyLevel.Kyu15 })
        {
            Assert.Equal(SelectWithNetwork(level), SelectWithNetwork(level));
        }
    }

    [Fact]
    public void Слабый_Уровень_Выбирает_Легальный_Ход_На_Пустой_Доске()
    {
        foreach (var level in KyuLadder)
        {
            var game = GameState.NewGame(BoardSize.Size9, Komi.For9x9);
            var move = level.CreateSelector(new Random(Seed)).SelectMove(game);

            Assert.True(game.Board.IsLegal(move).IsSuccess, level.Name);
        }
    }

    /// <summary>Выбирает ход уровня с подставной сетью.</summary>
    /// <param name="level">Уровень.</param>
    /// <returns>Первый ход партии на 9×9.</returns>
    private static Move SelectWithNetwork(DifficultyLevel level) =>
        level.CreateSelector(new Random(Seed), BoardSize.Size9, new FakeEvaluator(), ModelsDirectory)
            .SelectMove(GameState.NewGame(BoardSize.Size9, Komi.For9x9));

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

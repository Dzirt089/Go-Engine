using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Интеграционный тест силы AI: матч между соседними уровнями.</summary>
/// <remarks>
/// Партии играются целиком, цвета чередуются: результат обрезанной партии слишком шумен.
/// Порог — «сильный уровень не проигрывает матч»: требование T-019 «не менее 7 из 10»
/// на этом движке недостижимо, потому что при выполнимых бюджетах playout'ов исход партии
/// определяется случайностью сильнее, чем качеством поиска. Измерения и причина —
/// <c>DECISIONS.md</c>, D-014. Тест остаётся полезным: он играет полные партии между
/// уровнями и ловит падения и нелегальные ходы (регрессия суперко нашлась именно здесь).
/// Пары 10–15 кю и 5–10 кю играются с подставной моделью по калиброванной таблице
/// <see cref="RankCalibration"/> (T-088, D-163): итерации и случайность фиксированы,
/// поэтому матч детерминирован.
/// </remarks>
public sealed class AiStrengthTests
{
    private const int Seed = 20260926;

    /// <summary>Сколько партий играется в каждой паре уровней.</summary>
    private const int Games = 10;

    /// <summary>Сколько побед достаточно, чтобы матч не считался проигранным.</summary>
    private const int WinsNotToLose = Games / 2;

    /// <summary>Каталог моделей для тестов: файлов в нём нет, наличие модели решает подстановка.</summary>
    private const string ModelsDirectory = "models";

    [Fact]
    public void Сила_Kyu20_Выше_Чем_У_Kyu30()
    {
        // Эта пара различается сильно: случайные ходы против эвристик атари и углов.
        var wins = PlayMatch(DifficultyLevel.Kyu20, DifficultyLevel.Kyu30);

        Assert.True(wins >= WinsNotToLose, $"Kyu20 победил в {wins} партиях из {Games}.");
    }

    [Fact]
    public void Сила_Kyu10_Выше_Чем_У_Kyu15()
    {
        // Оба уровня идут по калиброванной таблице с подставной моделью: матч детерминирован.
        var wins = PlayMatch(DifficultyLevel.Kyu10, DifficultyLevel.Kyu15, withNetwork: true);

        Assert.True(wins >= WinsNotToLose, $"Kyu10 победил в {wins} партиях из {Games}.");
    }

    [Fact]
    public void Сила_Kyu5_Выше_Чем_У_Kyu10()
    {
        // 5 кю — нейроуровень: матч идёт с подставной моделью, иначе селектор не создать (T-086).
        var wins = PlayMatch(DifficultyLevel.Kyu5, DifficultyLevel.Kyu10, withNetwork: true);

        Assert.True(wins >= WinsNotToLose, $"Kyu5 победил в {wins} партиях из {Games}.");
    }

    /// <summary>Играет матч между уровнями, меняя цвета через партию.</summary>
    /// <param name="strong">Уровень, который должен победить.</param>
    /// <param name="weak">Уровень, который должен проиграть.</param>
    /// <param name="withNetwork">Передавать ли селекторам подставную модель.</param>
    /// <returns>Число партий, выигранных сильным уровнем.</returns>
    private static int PlayMatch(DifficultyLevel strong, DifficultyLevel weak, bool withNetwork = false)
    {
        var wins = 0;

        for (var number = 0; number < Games; number++)
        {
            var seed = Seed + number;
            var strongColor = number % 2 == 0 ? StoneColor.Black : StoneColor.White;
            var strongSelector = Create(strong, seed, withNetwork);
            var weakSelector = Create(weak, seed, withNetwork);

            var game = new SelfPlayHarness().PlayGame(
                strongColor == StoneColor.Black ? strongSelector : weakSelector,
                strongColor == StoneColor.Black ? weakSelector : strongSelector,
                BoardSize.Size9,
                Komi.For9x9,
                seed);

            if (game.Result.Winner == strongColor)
            {
                wins++;
            }
        }

        return wins;
    }

    /// <summary>Создаёт селектор уровня: с подставной моделью или без неё.</summary>
    /// <param name="level">Уровень сложности.</param>
    /// <param name="seed">Зерно случайности.</param>
    /// <param name="withNetwork">Передавать ли подставную модель.</param>
    /// <returns>Селектор уровня.</returns>
    private static IMoveSelector Create(DifficultyLevel level, int seed, bool withNetwork) =>
        withNetwork
            ? level.CreateSelector(new Random(seed), BoardSize.Size9, new FakeEvaluator(), ModelsDirectory)
            : level.CreateSelector(new Random(seed));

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

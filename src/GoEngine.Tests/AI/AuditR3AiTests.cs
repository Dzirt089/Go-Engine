using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Регрессии аудита раунда 3: настройки MCTS и суперко по переданной истории.</summary>
public sealed class AuditR3AiTests
{
    private const int Seed = 20260926;

    [Fact]
    public void MctsSearch_С_Пустыми_Бюджетами_Бросает_DomainException()
    {
        Assert.Throws<DomainException>(() => new MctsSearch(default(MctsConfig), new NoopEvaluation()));
    }

    [Fact]
    public void MctsMoveSelector_С_Пустыми_Бюджетами_Бросает_DomainException()
    {
        Assert.Throws<DomainException>(
            () => new MctsMoveSelector(new Random(Seed), new PlayoutPolicy(), default(MctsConfig)));
    }

    [Fact]
    public void SelectMove_Учитывает_Суперко_Из_Переданной_Истории()
    {
        var history = new List<Move>
        {
            Move.Play(new Point(2, 2), StoneColor.Black),
            Move.Play(new Point(1, 2), StoneColor.White),
            Move.Play(new Point(3, 2), StoneColor.White),
            Move.Play(new Point(2, 3), StoneColor.White),
            Move.Play(new Point(1, 1), StoneColor.Black),
            Move.Play(new Point(3, 1), StoneColor.Black),
            Move.Play(new Point(2, 0), StoneColor.Black),
            Move.Play(new Point(2, 1), StoneColor.White)
        };
        var board = TestPositions.KoShape(null).ApplyMove(Move.Play(new Point(2, 1), StoneColor.White));
        var evaluator = new PreferPointEvaluator(new Point(2, 2));
        var selector = new MctsMoveSelector(
            new Random(Seed),
            new PlayoutPolicy(),
            new MctsConfig(40),
            evaluator: evaluator);

        var move = selector.SelectMove(board, StoneColor.Black, Komi.For9x9, history);

        Assert.True(
            move.Type != MoveType.Play || move.Point != new Point(2, 2),
            $"выбран ход в ко ({move.Point}), повторяющий позицию из истории");
    }

    /// <summary>Подставная оценка без поиска: одним ходом не пользуется.</summary>
    private sealed class NoopEvaluation : IMctsEvaluation
    {
        /// <inheritdoc />
        public bool GivesPriors => false;

        /// <inheritdoc />
        public void Evaluate(MctsTree tree, MctsNode node, IReadOnlyList<Move> history, Komi komi)
        {
            ArgumentNullException.ThrowIfNull(tree);
            ArgumentNullException.ThrowIfNull(node);
        }
    }

    /// <summary>Подставная сеть, отдающая максимальный приоритет указанной точке.</summary>
    /// <param name="preferred">Точка с максимальной вероятностью.</param>
    private sealed class PreferPointEvaluator(Point preferred) : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            ArgumentNullException.ThrowIfNull(board);
            ArgumentNullException.ThrowIfNull(moves);

            var area = board.Size.Area;
            var policy = new double[area + 1];

            for (var index = 0; index < area; index++)
            {
                policy[index] = 0.0001;
            }

            policy[(preferred.Y * board.Size.Value) + preferred.X] = 1.0;
            policy[area] = 0.0001;

            return new PositionEvaluation(policy, 0.5, area);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }
}

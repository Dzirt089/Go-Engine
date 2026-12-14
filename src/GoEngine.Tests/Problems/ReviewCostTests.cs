using GoEngine.AI;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.Tests;

/// <summary>Тесты цены хода в разборе партии (T-086, фаза C).</summary>
/// <remarks>
/// Цена хода — разница перевеса между лучшим ходом политики и сыгранным на одной глубине.
/// Проверяется детерминированным подставным оценщиком: без файла модели и без ONNX Runtime,
/// чтобы числа не плавали от машины к машине.
/// </remarks>
public sealed class ReviewCostTests
{
    /// <summary>История позиций: на N ходов приходится N+1 снимок, без дублей.</summary>
    [Fact]
    public void ReviewSession_хранит_позиции_на_каждый_ход()
    {
        var game = GameOn(
            BoardSize.Size9,
            Move.Play(new Point(2, 2), StoneColor.Black),
            Move.Play(new Point(3, 3), StoneColor.White),
            Move.Play(new Point(4, 4), StoneColor.Black));
        var session = new ReviewSession(game);

        while (session.Next())
        {
        }

        Assert.Equal(session.MoveCount + 1, session.Positions.Count);
        Assert.Same(session.Board, session.Positions[^1]);
        Assert.Equal(session.Positions.Count, session.Positions.Distinct().Count());

        _ = session.Back();

        Assert.Equal(session.MoveNumber + 1, session.Positions.Count);
    }

    /// <summary>Цена хода — разница ScoreLead лучшего и сыгранного хода; кэш не считает дважды.</summary>
    [Fact]
    public void Цена_хода_разница_ScoreLead_на_одной_глубине()
    {
        var game = GameOn(
            BoardSize.Size13,
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White));
        var evaluator = new WeightedEvaluator();
        var session = new ReviewSession(game, evaluator);

        var result = session.EvaluateCost(0);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(18.0, result.Value.LossPoints);
        Assert.Equal(new Point(12, 12), result.Value.BestMove!.Value.Point);

        var calls = evaluator.Calls;

        _ = session.EvaluateCost(0);

        Assert.Equal(calls, evaluator.Calls);
    }

    /// <summary>На 9×9 сеть не считает счёт: числа нет, «оценка недоступна».</summary>
    [Fact]
    public void Девять_на_девять_оценка_недоступна_без_числа()
    {
        var game = GameOn(BoardSize.Size9, Move.Play(new Point(5, 5), StoneColor.Black));
        var session = new ReviewSession(game, new WeightedEvaluator());

        var result = session.EvaluateCost(0);

        Assert.True(result.IsSuccess, result.Error);
        Assert.False(result.Value.IsAvailable);
        Assert.Null(result.Value.LossPoints);
        Assert.Null(result.Value.LossWinProbability);
        Assert.Null(result.Value.Comment);
    }

    /// <summary>Отмена токена не оставляет ни частичной позиции, ни недосчитанной цены.</summary>
    [Fact]
    public void Отмена_токена_не_оставляет_частичную_позицию()
    {
        var game = GameOn(
            BoardSize.Size13,
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White));
        using var cancellation = new CancellationTokenSource();
        var evaluator = new WeightedEvaluator { OnEvaluate = cancellation.Cancel };
        var session = new ReviewSession(game, evaluator);
        var board = session.Board;

        var result = session.EvaluateCost(0, null, cancellation.Token);

        Assert.False(result.IsSuccess);
        Assert.Single(session.Positions);
        Assert.Same(board, session.Board);
        Assert.Equal(0, session.MoveNumber);
        Assert.Null(session.CostOf(0));
    }

    /// <summary>Падение ONNX даёт Result с ошибкой, а сессия продолжает работать.</summary>
    [Fact]
    public void Падение_ONNX_Result_с_ошибкой_сессия_жива()
    {
        var game = GameOn(
            BoardSize.Size13,
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White));
        var session = new ReviewSession(game, new WeightedEvaluator { ThrowAi = true });

        var result = session.EvaluateCost(0);

        Assert.False(result.IsSuccess);
        Assert.Contains("Сеть не оценила позицию", result.Error ?? string.Empty, StringComparison.Ordinal);
        Assert.True(session.Next());
        Assert.Equal(1, session.MoveNumber);
        Assert.Equal(2, session.Positions.Count);
    }

    /// <summary>Дорогие ходы отбираются по порогу потери в очках; порядок — по номерам ходов.</summary>
    [Fact]
    public void Дорогие_ходы_отбираются_по_порогу_потери()
    {
        var game = GameOn(
            BoardSize.Size13,
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White));
        var session = new ReviewSession(game, new WeightedEvaluator());

        Assert.True(session.EvaluateCost(0).IsSuccess);
        Assert.True(session.EvaluateCost(1).IsSuccess);

        var costs = session.Costs;
        var expensive = session.ExpensiveCosts(10.0);

        Assert.Equal(2, costs.Count);
        Assert.Equal([0, 1], costs.Select(cost => cost.MoveNumber));
        Assert.Equal(2, expensive.Count);
        Assert.Empty(session.ExpensiveCosts(100.0));
    }

    /// <summary>Цена хода берёт позицию из истории снимков, а не проигрывает запись заново.</summary>
    [Fact]
    public void Оценка_цены_берёт_позицию_из_истории()
    {
        var game = GameOn(
            BoardSize.Size13,
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White));
        var evaluator = new BoardRecorder();
        var session = new ReviewSession(game, evaluator);

        _ = session.Next();
        _ = session.Next();

        var expected = session.Positions[0];

        Assert.True(session.EvaluateCost(0).IsSuccess);
        Assert.Same(expected, evaluator.Boards[0]);
    }

    /// <summary>Отмена на 9×9 во время оценки корня не кладёт цену в кэш.</summary>
    [Fact]
    public void Отмена_на_9х9_во_время_оценки_корня_не_пишет_цену()
    {
        var game = GameOn(BoardSize.Size9, Move.Play(new Point(5, 5), StoneColor.Black));
        using var cancellation = new CancellationTokenSource();
        var evaluator = new WeightedEvaluator { OnEvaluate = cancellation.Cancel };
        var session = new ReviewSession(game, evaluator);

        var result = session.EvaluateCost(0, null, cancellation.Token);

        Assert.False(result.IsSuccess);
        Assert.Null(session.CostOf(0));
        Assert.Empty(session.Costs);
    }

    /// <summary>Экспорт SGF пишет главную линию с комментариями-делтами и читается обратно.</summary>
    [Fact]
    public void Экспорт_SGF_главной_линии_с_комментариями_дельт()
    {
        var game = GameOn(
            BoardSize.Size13,
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White));
        var session = new ReviewSession(game, new WeightedEvaluator());

        Assert.True(session.EvaluateCost(0).IsSuccess);
        Assert.True(session.EvaluateCost(1).IsSuccess);

        var sgf = session.ExportSgf();
        var parsed = SgfReader.Read(sgf);

        Assert.True(parsed.IsSuccess, parsed.Error);
        Assert.Equal(game.Moves, parsed.Value.Moves);
        Assert.NotNull(parsed.Value.MoveComments);
        Assert.Equal(2, parsed.Value.MoveComments!.Count);
        Assert.All(
            parsed.Value.MoveComments,
            comment => Assert.Contains("потеря", comment ?? string.Empty, StringComparison.Ordinal));
        Assert.Contains("C[", sgf, StringComparison.Ordinal);
    }

    /// <summary>Комментарий к ходу с лучшим ходом-точкой называет её координату.</summary>
    [Fact]
    public void Комментарий_к_ходу_называет_координату_лучшего_хода()
    {
        var cost = CostWith(Move.Play(new Point(4, 4), StoneColor.White));

        Assert.Equal("Лучший ход: E5; потеря: 1.5 очка", cost.Comment);
    }

    /// <summary>Комментарий к ходу с лучшим ходом-пасом пишет «пас», а не координату.</summary>
    [Fact]
    public void Комментарий_к_ходу_называет_пас_пасом()
    {
        var cost = CostWith(Move.Pass(StoneColor.White));

        Assert.Equal("Лучший ход: пас; потеря: 1.5 очка", cost.Comment);
    }

    /// <summary>Сдача не называется пасом: комментарий показывает имя типа хода.</summary>
    [Fact]
    public void Комментарий_к_ходу_называет_сдачу_по_имени_типа()
    {
        var cost = CostWith(Move.Resign(StoneColor.White));

        Assert.Equal("Лучший ход: Resign; потеря: 1.5 очка", cost.Comment);
    }

    /// <summary>Без лучшего хода комментарий ставит тире вместо выдуманного хода.</summary>
    [Fact]
    public void Комментарий_без_лучшего_хода_ставит_тире()
    {
        var cost = CostWith(null);

        Assert.Equal("Лучший ход: —; потеря: 1.5 очка", cost.Comment);
    }

    /// <summary>Ход без типа (Move.None) в комментарии даёт тире, а не «пас».</summary>
    [Fact]
    public void Комментарий_к_ходу_без_типа_ставит_тире()
    {
        var cost = CostWith(Move.None);

        Assert.Equal("Лучший ход: —; потеря: 1.5 очка", cost.Comment);
    }

    /// <summary>Собирает цену хода с заданным лучшим ходом для проверки комментария.</summary>
    /// <param name="bestMove">Лучший ход политики или <c>null</c>.</param>
    /// <returns>Цена хода с потерей 1.5 очка.</returns>
    private static ReviewCost CostWith(Move? bestMove) => new(
        0,
        Move.Play(new Point(3, 3), StoneColor.Black),
        bestMove,
        1.5,
        null);

    /// <summary>Собирает партию для проверки цены хода.</summary>
    /// <param name="size">Размер доски.</param>
    /// <param name="moves">Ходы партии по порядку.</param>
    /// <returns>Обучающая партия без заметок.</returns>
    private static ReviewGame GameOn(BoardSize size, params Move[] moves) => new(
        "test",
        "Тестовая партия",
        "Проверка цены хода",
        "движок",
        "вы и движок",
        "ничья",
        size,
        Komi.For(size),
        moves,
        []);

    /// <summary>Подставной оценщик, запоминающий доски, которые ему передали.</summary>
    /// <remarks>
    /// Нужен проверке истории: если цена хода берёт снимок из <c>Positions</c>, оценщик увидит
    /// тот же объект доски, а не её копию после повторного проигрывания записи.
    /// </remarks>
    private sealed class BoardRecorder : IPositionEvaluator
    {
        /// <summary>Доски в порядке обращения к оценщику.</summary>
        public List<Board> Boards { get; } = [];

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            Boards.Add(board);

            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[0] = 1.0;

            return new PositionEvaluation(policy, 0.5, area, 0.0);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Подставной оценщик: перевес детерминированно зависит от занятых точек.</summary>
    /// <remarks>
    /// Вес точки — сумма её координат: лучший ход политики — правый нижний угол, он всегда
    /// легален в тестовых позициях. Перевес считается от лица цвета, который ходит.
    /// </remarks>
    private sealed class WeightedEvaluator : IPositionEvaluator
    {
        /// <summary>Сколько раз оценщик был вызван.</summary>
        public int Calls { get; private set; }

        /// <summary>Действие перед ответом: например, отмена токена.</summary>
        public Action? OnEvaluate { get; init; }

        /// <summary>Бросать исключение AiException, как сломанная сеть.</summary>
        public bool ThrowAi { get; init; }

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            Calls++;
            OnEvaluate?.Invoke();

            if (ThrowAi)
            {
                throw new AiException("Сеть не оценила позицию: тестовый сбой.");
            }

            var size = board.Size.Value;
            var area = board.Size.Area;
            var policy = new double[area + 1];
            var bestIndex = area - 1;
            policy[bestIndex] = 1.0;

            var blackLead = 0.0;

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var stone = board.At(new Point((byte)x, (byte)y));

                    if (stone == StoneColor.Black)
                    {
                        blackLead += x + y;
                    }
                    else if (stone == StoneColor.White)
                    {
                        blackLead -= x + y;
                    }
                }
            }

            var lead = toMove == StoneColor.White ? -blackLead : blackLead;

            return new PositionEvaluation(policy, 0.5, area, lead);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }
}

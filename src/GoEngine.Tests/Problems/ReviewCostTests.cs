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

    /// <summary>На 9×9 очков нет, но оценка позиции есть: цена без чисел, но оценка доступна.</summary>
    [Fact]
    public void Девять_на_девять_оценка_позиции_есть_цена_без_чисел()
    {
        var game = GameOn(BoardSize.Size9, Move.Play(new Point(5, 5), StoneColor.Black));
        var session = new ReviewSession(game, new WeightedEvaluator());

        var result = session.EvaluateCost(0);

        Assert.True(result.IsSuccess, result.Error);
        Assert.True(result.Value.IsAvailable);
        Assert.Null(result.Value.LossPoints);
        Assert.Null(result.Value.LossWinProbability);
        Assert.Equal(0.5, result.Value.PositionWinProbability!.Value, 6);
        Assert.Null(result.Value.Comment);
    }

    /// <summary>Оценка позиции входит в доступность: «недоступно» при ней показывать нельзя.</summary>
    [Fact]
    public void Оценка_позиции_входит_в_IsAvailable()
    {
        var cost = new ReviewCost(
            0,
            Move.Play(new Point(3, 3), StoneColor.Black),
            null,
            null,
            null)
        {
            PositionWinProbability = 0.62
        };

        Assert.True(cost.IsAvailable);
        Assert.Null(cost.Comment);
    }

    /// <summary>Оценка позиции после хода: 9×9, 13×13 и 19×19 сверяются с вероятностью после хода.</summary>
    /// <param name="size">Размер доски.</param>
    [Fact]
    public void Оценка_позиции_относится_к_позиции_после_хода()
    {
        foreach (var size in new[] { BoardSize.Size9, BoardSize.Size13, BoardSize.Size19 })
        {
            var game = GameOn(size, Move.Play(new Point(5, 5), StoneColor.Black));
            var session = new ReviewSession(game, new PhaseWinEvaluator());

            var result = session.EvaluateCost(0);

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(0.7, result.Value.PositionWinProbability!.Value, 6);
        }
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

    /// <summary>Запасная оценка по вероятности победы пишется процентами, без очков.</summary>
    [Fact]
    public void Комментарий_к_ходу_по_вероятности_победы()
    {
        var cost = new ReviewCost(
            0,
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White),
            null,
            0.125);

        Assert.Equal("Лучший ход: E5; потеря: 12.5% вероятности победы", cost.Comment);
        Assert.DoesNotContain("очк", cost.Comment ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>Отрицательная потеря — прирост: без минуса и без «-0.0».</summary>
    [Fact]
    public void Комментарий_к_улучшению_показывает_прирост_а_не_минус()
    {
        var cost = new ReviewCost(
            0,
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White),
            -3.0,
            null);

        Assert.Equal("Лучший ход: E5; прирост: 3.0 очка", cost.Comment);
    }

    /// <summary>Околонулевая потеря округляется в честный ноль без «-0.0».</summary>
    [Fact]
    public void Комментарий_к_нулевой_потере_без_минус_ноль()
    {
        var cost = new ReviewCost(
            0,
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White),
            -0.001,
            null);

        Assert.Equal("Лучший ход: E5; потеря: 0.0 очка", cost.Comment);
    }

    /// <summary>Малая потеря вероятности не схлопывается в «0.0%».</summary>
    [Fact]
    public void Комментарий_к_малой_потере_вероятности_не_схлопывает_в_ноль()
    {
        var cost = new ReviewCost(
            0,
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White),
            null,
            0.0004);

        Assert.Equal("Лучший ход: E5; потеря: 0.04% вероятности победы", cost.Comment);
    }

    /// <summary>
    /// На 13×13 без ScoreLead цена считается по вероятности победы: LossPoints пуст, в
    /// комментарии нет очков (C4).
    /// </summary>
    [Fact]
    public void Цена_по_вероятности_победы_без_очков()
    {
        var game = GameOn(BoardSize.Size13, Move.Play(new Point(3, 3), StoneColor.Black));
        var session = new ReviewSession(game, new WinProbabilityEvaluator());

        var result = session.EvaluateCost(0);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Null(result.Value.LossPoints);
        Assert.NotNull(result.Value.LossWinProbability);
        Assert.Equal(0.4, result.Value.LossWinProbability!.Value, 6);
        Assert.True(result.Value.IsAvailable);
        Assert.Contains("40.0% вероятности победы", result.Value.Comment ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain("очк", result.Value.Comment ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>
    /// Заранее размеченная партия (C4): потери по ходам и список дорогих ходов совпадают
    /// с ожидаемыми значениями подставного оценщика.
    /// </summary>
    [Fact]
    public void Заранее_размеченная_партия_даёт_ожидаемые_потери_и_дорогие_ходы()
    {
        var game = GameOn(
            BoardSize.Size13,
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White),
            Move.Play(new Point(5, 5), StoneColor.Black),
            Move.Play(new Point(6, 6), StoneColor.White));
        var start = game.StartPosition();
        var point = new Point(0, 0);
        var played0 = start.ApplyMove(game.Moves[0]);
        var played1 = played0.ApplyMove(game.Moves[1]);
        var played2 = played1.ApplyMove(game.Moves[2]);
        var played3 = played2.ApplyMove(game.Moves[3]);
        var leads = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            [ScriptedEvaluator.Key(start, StoneColor.Black)] = 0.0,
            [ScriptedEvaluator.Key(start.ApplyMove(Move.Play(point, StoneColor.Black)), StoneColor.White)] = -1.0,
            [ScriptedEvaluator.Key(played0, StoneColor.White)] = 9.0,
            [ScriptedEvaluator.Key(played0.ApplyMove(Move.Play(point, StoneColor.White)), StoneColor.Black)] = -3.0,
            [ScriptedEvaluator.Key(played1, StoneColor.Black)] = 4.0,
            [ScriptedEvaluator.Key(played1.ApplyMove(Move.Play(point, StoneColor.Black)), StoneColor.White)] = -1.5,
            [ScriptedEvaluator.Key(played2, StoneColor.White)] = 1.0,
            [ScriptedEvaluator.Key(played2.ApplyMove(Move.Play(point, StoneColor.White)), StoneColor.Black)] = -2.0,
            [ScriptedEvaluator.Key(played3, StoneColor.Black)] = 4.0
        };
        var session = new ReviewSession(game, new ScriptedEvaluator(leads));
        double[] expectedLosses = [10.0, 7.0, 2.5, 6.0];

        for (var moveNumber = 0; moveNumber < expectedLosses.Length; moveNumber++)
        {
            var result = session.EvaluateCost(moveNumber);

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(moveNumber, result.Value.MoveNumber);
            Assert.Equal(game.Moves[moveNumber], result.Value.PlayedMove);
            Assert.Equal(point, result.Value.BestMove!.Value.Point);
            Assert.Equal(expectedLosses[moveNumber], result.Value.LossPoints);
            Assert.Null(result.Value.LossWinProbability);
        }

        var costs = session.Costs;

        Assert.Equal([0, 1, 2, 3], costs.Select(cost => cost.MoveNumber));
        Assert.Equal(expectedLosses, costs.Select(cost => cost.LossPoints!.Value).ToArray());

        var expensive = session.ExpensiveCosts(5.0);

        Assert.Equal([0, 1, 3], expensive.Select(cost => cost.MoveNumber));
        Assert.Equal([10.0, 7.0, 6.0], expensive.Select(cost => cost.LossPoints!.Value).ToArray());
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

    /// <summary>Подставной оценщик с заданными ScoreLead для конкретных позиций.</summary>
    /// <remarks>
    /// Политика всегда ставит лучшим ход (0,0): он свободен во всех позициях тестовой партии.
    /// Ключ — вся доска и цвет ходящего: тест ловит любую неожиданную позицию, а не только
    /// совпадение занятых тестовых точек.
    /// </remarks>
    private sealed class ScriptedEvaluator : IPositionEvaluator
    {
        private readonly Dictionary<string, double> _leads;

        /// <summary>Создаёт оценщик с таблицей перевесов по позициям.</summary>
        /// <param name="leads">Перевес в очках по ключу <see cref="Key"/>.</param>
        public ScriptedEvaluator(Dictionary<string, double> leads) => _leads = leads;

        /// <summary>Собирает ключ позиции для таблицы перевесов.</summary>
        /// <param name="board">Позиция.</param>
        /// <param name="toMove">Цвет, который ходит.</param>
        /// <returns>Строка с цветом и всеми точками доски.</returns>
        public static string Key(Board board, StoneColor toMove)
        {
            var builder = new System.Text.StringBuilder();
            var size = board.Size.Value;

            _ = builder.Append(toMove == StoneColor.Black ? 'B' : 'W');

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var stone = board.At(new Point((byte)x, (byte)y));
                    _ = builder.Append(stone == StoneColor.Black ? 'b' : stone == StoneColor.White ? 'w' : '.');
                }
            }

            return builder.ToString();
        }

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[0] = 1.0;

            if (!_leads.TryGetValue(Key(board, toMove), out var lead))
            {
                throw new AiException($"Позиция не размечена в тесте: {Key(board, toMove)}");
            }

            return new PositionEvaluation(policy, 0.5, area, lead);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик, различающий позицию до и после хода: до хода 0.9, после — 0.3.</summary>
    private sealed class PhaseWinEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[area - 1] = 1.0;

            // Соперник (белые) ходит после чёрного камня (5,5): его шанс 0.3,
            // значит у сделавшего ход чёрного — 0.7; до хода у ходящего 0.9.
            var win = board.At(new Point(5, 5)) == StoneColor.Black ? 0.3 : 0.9;

            return new PositionEvaluation(policy, win, area, null);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Подставной оценщик без ScoreLead: задаёт вероятность победы по позиции.</summary>
    private sealed class WinProbabilityEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[area - 1] = 1.0;

            var win = 0.5;

            if (board.At(new Point(12, 12)) == StoneColor.Black)
            {
                win = 0.2;
            }
            else if (board.At(new Point(3, 3)) == StoneColor.Black)
            {
                win = 0.6;
            }

            return new PositionEvaluation(policy, win, area, null);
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

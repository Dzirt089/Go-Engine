using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Тесты оценки корня и цены хода поверх оценщика позиции.</summary>
/// <remarks>
/// Подставной оценщик детерминирован: без файла модели и ONNX Runtime числа не плавают
/// от машины к машине. Проверяются правила хелпера — лучший ход только среди легальных,
/// пересчёт вероятности на обе стороны, пас, цена по очкам и по вероятности, отмена и отказ.
/// </remarks>
public sealed class PositionAdvisorTests
{
    [Fact]
    public void Корень_при_ходе_чёрных_даёт_вероятности_обеих_сторон()
    {
        var advisor = new PositionAdvisor(new FakeEvaluator((board, toMove) =>
            Evaluation(board, toMove, win: 0.7, scoreLead: 3.5)));

        var result = advisor.EvaluateRoot(new Board(BoardSize.Size9), StoneColor.Black, Komi.For9x9, []);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(0.7, result.Value.BlackWinProbability, 6);
        Assert.Equal(0.3, result.Value.WhiteWinProbability, 6);
        Assert.Equal(3.5, result.Value.ScoreLead);
    }

    [Fact]
    public void Корень_при_ходе_белых_пересчитывает_вероятность_для_чёрных()
    {
        var advisor = new PositionAdvisor(new FakeEvaluator((board, toMove) =>
            Evaluation(board, toMove, win: 0.7, scoreLead: null)));

        var result = advisor.EvaluateRoot(new Board(BoardSize.Size9), StoneColor.White, Komi.For9x9, []);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(0.3, result.Value.BlackWinProbability, 6);
        Assert.Equal(0.7, result.Value.WhiteWinProbability, 6);
        Assert.Null(result.Value.ScoreLead);
    }

    [Fact]
    public void Лучший_ход_выбирается_среди_легальных_точек()
    {
        var advisor = new PositionAdvisor(new FakeEvaluator((board, toMove) =>
            Evaluation(board, toMove, win: 0.5, scoreLead: null, (0, 1.0), (40, 0.5))));
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(new Point(0, 0), StoneColor.Black));

        var result = advisor.EvaluateRoot(board, StoneColor.White, Komi.For9x9, []);

        Assert.True(result.IsSuccess, result.Error);
        Assert.NotNull(result.Value.BestMove);
        Assert.Equal(new Point(4, 4), result.Value.BestMove!.Value.Point);
    }

    [Fact]
    public void Пас_выбирается_когда_его_вероятность_выше_легальных_точек()
    {
        var advisor = new PositionAdvisor(new FakeEvaluator((board, toMove) =>
            Evaluation(board, toMove, win: 0.5, scoreLead: null, (board.Size.Area, 0.9))));

        var result = advisor.EvaluateRoot(new Board(BoardSize.Size9), StoneColor.Black, Komi.For9x9, []);

        Assert.True(result.IsSuccess, result.Error);
        Assert.NotNull(result.Value.BestMove);
        Assert.Equal(MoveType.Pass, result.Value.BestMove!.Value.Type);
        Assert.Equal(0.9, result.Value.PassPolicy, 6);
    }

    [Fact]
    public void Пас_не_выбирается_когда_легальная_точка_лучше()
    {
        var advisor = new PositionAdvisor(new FakeEvaluator((board, toMove) =>
            Evaluation(board, toMove, win: 0.5, scoreLead: null, (board.Size.Area, 0.4), (40, 0.9))));

        var result = advisor.EvaluateRoot(new Board(BoardSize.Size9), StoneColor.Black, Komi.For9x9, []);

        Assert.True(result.IsSuccess, result.Error);
        Assert.NotNull(result.Value.BestMove);
        Assert.Equal(new Point(4, 4), result.Value.BestMove!.Value.Point);
        Assert.Equal(0.4, result.Value.PassPolicy, 6);
    }

    [Fact]
    public void Цена_хода_на_13x13_считается_по_перевесу_очков()
    {
        var advisor = new PositionAdvisor(new WeightedEvaluator());

        var result = advisor.EvaluateMoveCost(
            new Board(BoardSize.Size13),
            StoneColor.Black,
            Komi.For(BoardSize.Size13),
            [],
            Move.Play(new Point(3, 3), StoneColor.Black));

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(18.0, result.Value.LossPoints);
        Assert.Null(result.Value.LossWinProbability);
        Assert.Equal(new Point(12, 12), result.Value.BestMove!.Value.Point);
    }

    [Fact]
    public void Цена_хода_на_9x9_считается_по_вероятности_победы()
    {
        var advisor = new PositionAdvisor(new WinByPointEvaluator(BoardSize.Size9));

        var result = advisor.EvaluateMoveCost(
            new Board(BoardSize.Size9),
            StoneColor.Black,
            Komi.For9x9,
            [],
            Move.Play(new Point(3, 3), StoneColor.Black));

        Assert.True(result.IsSuccess, result.Error);
        Assert.Null(result.Value.LossPoints);
        Assert.Equal(0.4, result.Value.LossWinProbability!.Value, 6);
        Assert.Equal(0.4, result.Value.PositionWinProbability!.Value, 6);
        Assert.Equal(new Point(8, 8), result.Value.BestMove!.Value.Point);
    }

    [Fact]
    public void Цена_хода_на_13x13_без_очков_считается_по_вероятности_победы()
    {
        var advisor = new PositionAdvisor(new WinByPointEvaluator(BoardSize.Size13));

        var result = advisor.EvaluateMoveCost(
            new Board(BoardSize.Size13),
            StoneColor.Black,
            Komi.For(BoardSize.Size13),
            [],
            Move.Play(new Point(3, 3), StoneColor.Black));

        Assert.True(result.IsSuccess, result.Error);
        Assert.Null(result.Value.LossPoints);
        Assert.Equal(0.4, result.Value.LossWinProbability!.Value, 6);
    }

    [Fact]
    public void Цена_хода_разбора_на_9x9_оставляет_только_оценку_позиции()
    {
        var evaluator = new WinByPointEvaluator(BoardSize.Size9);
        var advisor = new PositionAdvisor(evaluator);

        var result = advisor.EvaluateMoveCost(
            new Board(BoardSize.Size9),
            StoneColor.Black,
            Komi.For9x9,
            [],
            Move.Play(new Point(3, 3), StoneColor.Black),
            progress: null,
            includeSmallBoardLoss: false);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Null(result.Value.LossPoints);
        Assert.Null(result.Value.LossWinProbability);
        Assert.Equal(0.4, result.Value.PositionWinProbability!.Value, 6);
        Assert.Equal(2, evaluator.Calls);
    }

    [Fact]
    public void Отмена_до_расчёта_возвращает_ошибку_без_вызова_оценщика()
    {
        var evaluator = new FakeEvaluator((board, toMove) => Evaluation(board, toMove, 0.5, null));
        var advisor = new PositionAdvisor(evaluator);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = advisor.EvaluateRoot(
            new Board(BoardSize.Size9),
            StoneColor.Black,
            Komi.For9x9,
            [],
            cancellation.Token);

        Assert.False(result.IsSuccess);
        Assert.Equal(PositionAdvisor.CancelledError, result.Error);
        Assert.Equal(0, evaluator.Calls);
    }

    [Fact]
    public void Отмена_после_прохода_сети_не_кэширует_результат()
    {
        using var cancellation = new CancellationTokenSource();
        var evaluator = new FakeEvaluator((board, toMove) =>
        {
            cancellation.Cancel();

            return Evaluation(board, toMove, 0.5, null);
        });
        var advisor = new PositionAdvisor(evaluator);

        var first = advisor.EvaluateRoot(
            new Board(BoardSize.Size9),
            StoneColor.Black,
            Komi.For9x9,
            [],
            cancellation.Token);
        var second = advisor.EvaluateRoot(new Board(BoardSize.Size9), StoneColor.Black, Komi.For9x9, []);

        Assert.False(first.IsSuccess);
        Assert.Equal(PositionAdvisor.CancelledError, first.Error);
        Assert.True(second.IsSuccess, second.Error);
        Assert.Equal(2, evaluator.Calls);
    }

    [Fact]
    public void Исключение_оценщика_возвращается_ошибкой()
    {
        var advisor = new PositionAdvisor(new ThrowingEvaluator(new AiException("Сеть не оценила позицию: сбой")));

        var result = advisor.EvaluateRoot(new Board(BoardSize.Size9), StoneColor.Black, Komi.For9x9, []);

        Assert.False(result.IsSuccess);
        Assert.Contains("Сеть не оценила позицию", result.Error ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Непредвиденное_исключение_оценщика_возвращается_ошибкой()
    {
        var advisor = new PositionAdvisor(new ThrowingEvaluator(new InvalidOperationException("поломка")));

        var result = advisor.EvaluateRoot(new Board(BoardSize.Size9), StoneColor.Black, Komi.For9x9, []);

        Assert.False(result.IsSuccess);
        Assert.Contains("Оценка позиции не удалась", result.Error ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Без_оценщика_оценка_недоступна()
    {
        var advisor = new PositionAdvisor(null);

        var root = advisor.EvaluateRoot(new Board(BoardSize.Size9), StoneColor.Black, Komi.For9x9, []);
        var cost = advisor.EvaluateMoveCost(
            new Board(BoardSize.Size9),
            StoneColor.Black,
            Komi.For9x9,
            [],
            Move.Play(new Point(3, 3), StoneColor.Black));

        Assert.False(advisor.IsAvailable);
        Assert.False(root.IsSuccess);
        Assert.False(cost.IsSuccess);
    }

    [Fact]
    public void Нелегальный_сыгранный_ход_возвращается_ошибкой()
    {
        var advisor = new PositionAdvisor(new FakeEvaluator((board, toMove) => Evaluation(board, toMove, 0.5, null)));
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(new Point(0, 0), StoneColor.Black));

        var result = advisor.EvaluateMoveCost(
            board,
            StoneColor.White,
            Komi.For9x9,
            [],
            Move.Play(new Point(0, 0), StoneColor.White));

        Assert.False(result.IsSuccess);
        Assert.Contains("Ход не принят правилами", result.Error ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Цена_хода_на_доске_с_историей_при_лучшем_сыгранном_ходе_считается()
    {
        // Регрессия: доски детей делили историю суперко с исходной, и повтор лучшего хода,
        // совпавшего с сыгранным, падал с DomainException.
        var advisor = new PositionAdvisor(new FakeEvaluator((board, toMove) =>
            Evaluation(board, toMove, 0.5, null, (40, 1.0))));
        var history = new PositionHistory();
        var empty = new Board(BoardSize.Size9);
        history.Add(empty);
        var played = Move.Play(new Point(4, 4), StoneColor.Black);

        var result = advisor.EvaluateMoveCost(empty.WithHistory(history), StoneColor.Black, Komi.For9x9, [], played);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(played, result.Value.BestMove);
        Assert.Equal(0.0, result.Value.LossWinProbability!.Value, 6);
    }

    [Fact]
    public void Кэш_не_вызывает_оценщика_повторно_для_той_же_позиции()
    {
        var evaluator = new FakeEvaluator((board, toMove) => Evaluation(board, toMove, 0.5, null));
        var advisor = new PositionAdvisor(evaluator);
        var board = new Board(BoardSize.Size9);

        _ = advisor.EvaluateRoot(board, StoneColor.Black, Komi.For9x9, []);
        _ = advisor.EvaluateRoot(board, StoneColor.Black, Komi.For9x9, []);
        var cached = evaluator.Calls;

        advisor.ClearCache();
        _ = advisor.EvaluateRoot(board, StoneColor.Black, Komi.For9x9, []);

        Assert.Equal(1, cached);
        Assert.Equal(2, evaluator.Calls);
    }

    [Fact]
    public void Цена_хода_с_незаданным_ходом_даёт_понятный_отказ()
    {
        var advisor = new PositionAdvisor(new FakeEvaluator((board, toMove) =>
            Evaluation(board, toMove, 0.5, null)));

        var result = advisor.EvaluateMoveCost(
            new Board(BoardSize.Size9),
            StoneColor.Black,
            Komi.For9x9,
            [],
            Move.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("Ход не задан: оценивать нечего.", result.Error);
    }

    [Fact]
    public void Цена_хода_другого_цвета_даёт_отказ()
    {
        var advisor = new PositionAdvisor(new FakeEvaluator((board, toMove) =>
            Evaluation(board, toMove, 0.5, null)));

        var result = advisor.EvaluateMoveCost(
            new Board(BoardSize.Size9),
            StoneColor.Black,
            Komi.For9x9,
            [],
            Move.Play(new Point(4, 4), StoneColor.White));

        Assert.False(result.IsSuccess);
        Assert.Equal("Сыгранный ход относится к другому цвету.", result.Error);
    }

    /// <summary>Собирает оценку с заданной политикой: пары «индекс — вероятность».</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <param name="win">Вероятность победы ходящего.</param>
    /// <param name="scoreLead">Перевес ходящего в очках или <c>null</c>.</param>
    /// <param name="policy">Вероятности отдельных ходов; остальные нули, пас по умолчанию ноль.</param>
    /// <returns>Оценка позиции.</returns>
    private static PositionEvaluation Evaluation(
        Board board,
        StoneColor toMove,
        double win,
        double? scoreLead,
        params (int Index, double Probability)[] policy)
    {
        _ = toMove;

        var values = new double[board.Size.Area + 1];

        foreach (var (index, probability) in policy)
        {
            values[index] = probability;
        }

        return new PositionEvaluation(values, win, board.Size.Area, scoreLead);
    }

    /// <summary>Подставной оценщик, считающий вызовы.</summary>
    private sealed class FakeEvaluator : IPositionEvaluator
    {
        private readonly Func<Board, StoneColor, PositionEvaluation> _evaluate;

        /// <summary>Создаёт оценщик по функции позиции и цвета хода.</summary>
        /// <param name="evaluate">Оценка позиции.</param>
        public FakeEvaluator(Func<Board, StoneColor, PositionEvaluation> evaluate) => _evaluate = evaluate;

        /// <summary>Сколько раз вызывалась оценка.</summary>
        public int Calls { get; private set; }

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = komi;
            _ = moves;
            Calls++;

            return _evaluate(board, toMove);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик, всегда бросающий заданное исключение.</summary>
    private sealed class ThrowingEvaluator : IPositionEvaluator
    {
        private readonly Exception _exception;

        /// <summary>Создаёт оценщик с исключением.</summary>
        /// <param name="exception">Исключение, которое бросает оценка.</param>
        public ThrowingEvaluator(Exception exception) => _exception = exception;

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves) =>
            throw _exception;

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик с перевесом в очках, зависящим от занятых точек.</summary>
    /// <remarks>
    /// Вес точки — сумма её координат: лучший ход политики — правый нижний угол, он всегда
    /// легален в тестовых позициях. Перевес считается от лица цвета, который ходит.
    /// </remarks>
    private sealed class WeightedEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = komi;
            _ = moves;

            var size = board.Size.Value;
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[area - 1] = 1.0;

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

    /// <summary>Оценщик без перевеса в очках: вероятность победы зависит от занятой точки.</summary>
    /// <remarks>
    /// После лучшего хода в правом нижнем углу соперник имеет 0.2, после сыгранного (3,3) — 0.6.
    /// Корень до хода — 0.5. Цена хода в вероятности — 0.4 в пользу сыгранного.
    /// </remarks>
    private sealed class WinByPointEvaluator : IPositionEvaluator
    {
        private readonly int _side;

        /// <summary>Создаёт оценщик для доски указанного размера.</summary>
        /// <param name="size">Размер доски.</param>
        public WinByPointEvaluator(BoardSize size) => _side = size.Value;

        /// <summary>Сколько раз вызывалась оценка.</summary>
        public int Calls { get; private set; }

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = toMove;
            _ = komi;
            _ = moves;
            Calls++;

            var size = board.Size.Value;
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[((_side - 1) * size) + (_side - 1)] = 1.0;

            var win = 0.5;

            if (board.At(new Point((byte)(size - 1), (byte)(size - 1))) == StoneColor.Black)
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
}

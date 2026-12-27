namespace GoEngine.AI;

using System.Globalization;
using System.Text;
using GoEngine.Core;

/// <summary>Оценка корневой позиции: шансы победы сторон и лучший ход политики сети.</summary>
/// <param name="BlackWinProbability">Вероятность победы чёрных от 0 до 1.</param>
/// <param name="WhiteWinProbability">Вероятность победы белых от 0 до 1.</param>
/// <param name="BestMove">
/// Лучший легальный ход для стороны, чей ход; пас — только если он лучший по политике
/// или легальных точек не осталось.
/// </param>
/// <param name="PassPolicy">Вероятность паса в векторе политики сети.</param>
/// <param name="ScoreLead">Перевес ходящего в очках или <c>null</c>, если сеть его не считает.</param>
public readonly record struct RootEvaluation(
    double BlackWinProbability,
    double WhiteWinProbability,
    Move? BestMove,
    double PassPolicy,
    double? ScoreLead);

/// <summary>Цена сыгранного хода: потеря очков или шансов на победу против лучшего хода.</summary>
/// <param name="PlayedMove">Сыгранный ход.</param>
/// <param name="BestMove">Лучший ход политики или <c>null</c>.</param>
/// <param name="LossPoints">
/// Потеря в очках: положительное значение — сыгранный ход хуже лучшего. <c>null</c> — очков нет:
/// доска 9×9, модель без головы владения или оценщик её не дал.
/// </param>
/// <param name="LossWinProbability">
/// Потеря вероятности победы (доли от 0 до 1): положительное значение — сыгранный ход хуже лучшего.
/// <c>null</c> — оценка шла по очкам или её нет.
/// </param>
public readonly record struct MoveCost(
    Move PlayedMove,
    Move? BestMove,
    double? LossPoints,
    double? LossWinProbability)
{
    /// <summary>
    /// Оценка позиции после хода: вероятность победы сделавшего ход от 0 до 1.
    /// <c>null</c> — позиция после хода не оценивалась.
    /// </summary>
    public double? PositionWinProbability { get; init; }

    /// <summary>Есть ли у цены хода хоть какое-то число или оценка позиции.</summary>
    public bool IsAvailable =>
        LossPoints.HasValue || LossWinProbability.HasValue || PositionWinProbability.HasValue;
}

/// <summary>Оценка позиции и цена хода поверх <see cref="IPositionEvaluator"/>.</summary>
/// <remarks>
/// <para>
/// Хелпер живёт в слое <c>AI</c> и не знает про интерфейс: им пользуются и разбор партии
/// (<c>ReviewSession</c>), и партия с ИИ (модель представления игры). Поэтому правила оценки
/// корня и цены хода записаны в одном месте и не расползаются между обучением и игрой.
/// </para>
/// <para>
/// Оценщик синхронный, а его отказ — ожидаемый исход: падение сети или отмена возвращаются
/// как <see cref="Result{T}"/> с русским текстом, без исключений (<c>backend.md</c> §4).
/// Логов здесь нет — технические подробности пишет вызывающий слой <c>App</c> (<c>AGENTS.md</c> §7).
/// </para>
/// <para>
/// Оценки позиций кэшируются по содержимому доски, цвету хода, коми и истории ходов: одна
/// и та же позиция не проходит через сеть дважды (например, корень перед ходом и разбор
/// этого же хода). Отменённый расчёт в кэш не попадает. Кэш ограничен временем жизни
/// экземпляра; <see cref="ClearCache"/> сбрасывает его при новой партии.
/// </para>
/// </remarks>
public sealed class PositionAdvisor
{
    /// <summary>Текст отказа, когда расчёт отменён токеном.</summary>
    public const string CancelledError = "Оценка хода отменена.";

    /// <summary>Текст отказа, когда оценщик не подключён.</summary>
    public const string UnavailableError = "Оценщик позиции не подключён.";

    private readonly IPositionEvaluator? _evaluator;
    private readonly Dictionary<string, PositionEvaluation> _evaluations = new(StringComparer.Ordinal);
    private readonly object _sync = new();

    /// <summary>Создаёт хелпер поверх оценщика позиции.</summary>
    /// <param name="evaluator">Оценщик позиции; <c>null</c> — оценки недоступны.</param>
    public PositionAdvisor(IPositionEvaluator? evaluator) => _evaluator = evaluator;

    /// <summary>Оценщик позиции подключён.</summary>
    public bool IsAvailable => _evaluator is not null;

    /// <summary>Забывает кэшированные оценки позиций.</summary>
    /// <remarks>Нужно при новой партии или смене каталога моделей, чтобы кэш не рос и не смешивал партии.</remarks>
    public void ClearCache()
    {
        lock (_sync)
        {
            _evaluations.Clear();
        }
    }

    /// <summary>Оценивает корневую позицию: вероятность победы обеих сторон и лучший ход.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <param name="komi">Коми партии.</param>
    /// <param name="moves">Ходы партии до позиции — для плоскостей истории сети.</param>
    /// <param name="cancellationToken">Токен отмены; проверяется до и после прохода сети.</param>
    /// <returns>Оценка корня или причина отказа на русском языке.</returns>
    /// <exception cref="ArgumentNullException">Позиция, цвет или история ходов не заданы.</exception>
    public Result<RootEvaluation> EvaluateRoot(
        Board board,
        StoneColor toMove,
        Komi komi,
        IReadOnlyList<Move> moves,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(toMove);
        ArgumentNullException.ThrowIfNull(moves);

        if (toMove != StoneColor.Black && toMove != StoneColor.White)
        {
            return Result<RootEvaluation>.Fail("Цвет хода не задан: оценивать некого.");
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<RootEvaluation>.Fail(CancelledError);
        }

        var evaluated = EvaluatePosition(board, toMove, komi, moves, cancellationToken);

        if (!evaluated.IsSuccess)
        {
            return Result<RootEvaluation>.Fail(evaluated.Error!);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<RootEvaluation>.Fail(CancelledError);
        }

        var evaluation = evaluated.Value;

        // Порт отдаёт вероятность стороны, чей ход; для чёрных при ходе белых её нужно обратить.
        var win = Math.Clamp(evaluation.WinProbability, 0.0, 1.0);
        var blackWin = toMove == StoneColor.Black ? win : 1.0 - win;
        var whiteWin = 1.0 - blackWin;
        var bestMove = Policy.Best(board, toMove, evaluation);
        var passPolicy = evaluation.ProbabilityOf(evaluation.PassIndex);

        return Result<RootEvaluation>.Ok(
            new RootEvaluation(blackWin, whiteWin, bestMove, passPolicy, evaluation.ScoreLead));
    }

    /// <summary>Оценивает цену сыгранного хода: потерю очков или шансов на победу.</summary>
    /// <param name="board">Позиция до хода.</param>
    /// <param name="toMove">Цвет, сделавший ход.</param>
    /// <param name="komi">Коми партии.</param>
    /// <param name="moves">Ходы партии до позиции.</param>
    /// <param name="played">Сыгранный ход.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Цена хода или причина отказа на русском языке.</returns>
    /// <remarks>
    /// На 13×13 и 19×19 цена считается по <see cref="PositionEvaluation.ScoreLead"/> лучшего
    /// и сыгранного хода на одной глубине, а без перевеса в очках — по вероятности победы.
    /// На 9×9 сеть перевес не считает, поэтому цена — разница вероятности победы между лучшим
    /// и сыгранным ходом. Позиция после хода оценивается отдельно для строки оценки.
    /// </remarks>
    public Result<MoveCost> EvaluateMoveCost(
        Board board,
        StoneColor toMove,
        Komi komi,
        IReadOnlyList<Move> moves,
        Move played,
        CancellationToken cancellationToken = default) =>
        EvaluateMoveCost(board, toMove, komi, moves, played, progress: null, includeSmallBoardLoss: true, cancellationToken);

    /// <summary>Оценивает цену сыгранного хода с отчётом о ходе расчёта.</summary>
    /// <param name="board">Позиция до хода.</param>
    /// <param name="toMove">Цвет, сделавший ход.</param>
    /// <param name="komi">Коми партии.</param>
    /// <param name="moves">Ходы партии до позиции.</param>
    /// <param name="played">Сыгранный ход.</param>
    /// <param name="progress">Приёмник хода оценки в процентах или <c>null</c>.</param>
    /// <param name="includeSmallBoardLoss">
    /// <c>true</c> — на 9×9 считать потерю вероятности победы между лучшим и сыгранным ходом;
    /// <c>false</c> — оставить на 9×9 только оценку позиции после хода, как показывает разбор
    /// партии (C2: «оценка недоступна» без выдуманных чисел).
    /// </param>
    /// <param name="cancellationToken">Токен отмены; проверяется перед каждым проходом сети и после него.</param>
    /// <returns>Цена хода или причина отказа на русском языке.</returns>
    /// <remarks>
    /// <see cref="Move.None"/> — ожидаемый отказ с понятным текстом, а не исключение: <c>Move</c> —
    /// структура, и проверка на <c>null</c> для неё не работает.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Позиция, цвет или история ходов не заданы.</exception>
    public Result<MoveCost> EvaluateMoveCost(
        Board board,
        StoneColor toMove,
        Komi komi,
        IReadOnlyList<Move> moves,
        Move played,
        IProgress<int>? progress,
        bool includeSmallBoardLoss,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(toMove);
        ArgumentNullException.ThrowIfNull(moves);

        if (played.IsNone)
        {
            return Result<MoveCost>.Fail("Ход не задан: оценивать нечего.");
        }

        if (toMove != StoneColor.Black && toMove != StoneColor.White)
        {
            return Result<MoveCost>.Fail("Цвет хода не задан: оценивать некого.");
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<MoveCost>.Fail(CancelledError);
        }

        progress?.Report(0);

        if (_evaluator is null)
        {
            progress?.Report(100);

            return Result<MoveCost>.Fail(UnavailableError);
        }

        var legality = board.IsLegal(played);

        if (!legality.IsSuccess)
        {
            return Result<MoveCost>.Fail($"Ход не принят правилами: {legality.Error}");
        }

        if (played.Color != toMove)
        {
            return Result<MoveCost>.Fail("Сыгранный ход относится к другому цвету.");
        }

        var root = EvaluatePosition(board, toMove, komi, moves, cancellationToken);

        if (!root.IsSuccess)
        {
            return Result<MoveCost>.Fail(root.Error!);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<MoveCost>.Fail(CancelledError);
        }

        progress?.Report(25);

        var best = Policy.Best(board, toMove, root.Value);
        var opponent = toMove.Opponent();

        // Дочерние позиции считаются без истории суперко: ApplyMove делит историю с исходной
        // доской, и тогда сыгранный ход пополнял бы её для лучшего хода. Когда лучший ход
        // совпадает с сыгранным, повторная постановка получала бы запрет суперко.
        var children = board.WithoutHistory();
        var playedBoard = children.ApplyMove(played);
        var playedMoves = WithMove(moves, played);

        if (!includeSmallBoardLoss && board.Size == BoardSize.Size9)
        {
            // Сеть 9×9 не считает перевес в очках: показывать число значило бы выдумать его.
            // Но вероятность позиции после сыгранного хода есть, и строка оценки относится
            // к позиции после хода, а не до него.
            var playedOnly = EvaluatePosition(playedBoard, opponent, komi, playedMoves, cancellationToken);

            if (!playedOnly.IsSuccess)
            {
                return Result<MoveCost>.Fail(playedOnly.Error!);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return Result<MoveCost>.Fail(CancelledError);
            }

            progress?.Report(100);

            var unavailable = new MoveCost(played, best, null, null)
            {
                PositionWinProbability = 1.0 - playedOnly.Value.WinProbability
            };

            return Result<MoveCost>.Ok(unavailable);
        }

        var bestBoard = children.ApplyMove(best);
        var bestResult = EvaluatePosition(bestBoard, opponent, komi, WithMove(moves, best), cancellationToken);

        if (!bestResult.IsSuccess)
        {
            return Result<MoveCost>.Fail(bestResult.Error!);
        }

        progress?.Report(50);

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<MoveCost>.Fail(CancelledError);
        }

        var playedResult = EvaluatePosition(playedBoard, opponent, komi, playedMoves, cancellationToken);

        if (!playedResult.IsSuccess)
        {
            return Result<MoveCost>.Fail(playedResult.Error!);
        }

        progress?.Report(75);

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<MoveCost>.Fail(CancelledError);
        }

        var bestEvaluation = bestResult.Value;
        var playedEvaluation = playedResult.Value;
        var fullScore = board.Size == BoardSize.Size13 || board.Size == BoardSize.Size19;
        double? lossPoints = null;
        double? lossWinProbability = null;

        if (fullScore
            && bestEvaluation.ScoreLead is { } bestLead
            && playedEvaluation.ScoreLead is { } playedLead)
        {
            // Перевес ребёнка считается от лица соперника: потеря — разница «сыграно минус
            // лучшее» на одной глубине.
            lossPoints = playedLead - bestLead;
        }
        else
        {
            // Та же разница по вероятности победы: у соперника, который теперь ходит,
            // вероятность победы обратная вероятности сделавшего ход.
            lossWinProbability = playedEvaluation.WinProbability - bestEvaluation.WinProbability;
        }

        var cost = new MoveCost(played, best, lossPoints, lossWinProbability)
        {
            PositionWinProbability = 1.0 - playedEvaluation.WinProbability
        };

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<MoveCost>.Fail(CancelledError);
        }

        progress?.Report(100);

        return Result<MoveCost>.Ok(cost);
    }

    /// <summary>Оценивает позицию с кэшем по её содержимому и истории.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <param name="komi">Коми партии.</param>
    /// <param name="moves">Ходы до позиции.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Оценка или причина отказа.</returns>
    private Result<PositionEvaluation> EvaluatePosition(
        Board board,
        StoneColor toMove,
        Komi komi,
        IReadOnlyList<Move> moves,
        CancellationToken cancellationToken)
    {
        var key = PositionKey(board, toMove, komi, moves);

        lock (_sync)
        {
            if (_evaluations.TryGetValue(key, out var cached))
            {
                return Result<PositionEvaluation>.Ok(cached);
            }
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<PositionEvaluation>.Fail(CancelledError);
        }

        var evaluated = new EvaluationAdapter(_evaluator).Evaluate(board, toMove, komi, moves);

        // Отменённая оценка в кэш не попадает: токен мог быть отменён внутри вызова оценщика,
        // а кэш переживает отмену и вернул бы её следующему расчёту.
        if (evaluated.IsSuccess && !cancellationToken.IsCancellationRequested)
        {
            lock (_sync)
            {
                _evaluations[key] = evaluated.Value;
            }
        }

        return evaluated;
    }

    /// <summary>Дописывает ход к истории.</summary>
    /// <param name="history">История ходов.</param>
    /// <param name="move">Новый ход.</param>
    /// <returns>История с ходом в конце.</returns>
    private static IReadOnlyList<Move> WithMove(IReadOnlyList<Move> history, Move move)
    {
        List<Move> moves = [.. history];

        moves.Add(move);

        return moves;
    }

    /// <summary>Собирает подпись позиции для кэша оценок.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <param name="komi">Коми партии.</param>
    /// <param name="moves">Ходы до позиции.</param>
    /// <returns>Строка, однозначно описывающая позицию и её историю.</returns>
    private static string PositionKey(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
    {
        var builder = new StringBuilder();
        var size = board.Size.Value;

        _ = builder.Append(toMove.Id).Append('|');
        _ = builder.Append(komi.Value.ToString(CultureInfo.InvariantCulture)).Append('|');

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var stone = board.At(new Point((byte)x, (byte)y));

                _ = builder.Append(stone == StoneColor.Black ? 'b' : stone == StoneColor.White ? 'w' : '.');
            }
        }

        _ = builder.Append('|');

        foreach (var move in moves)
        {
            _ = builder
                .Append(move.Type?.Id ?? 0).Append(',')
                .Append(move.Point.X).Append(',')
                .Append(move.Point.Y).Append(';');
        }

        return builder.ToString();
    }
}

namespace GoEngine.Problems;

using System.Text;
using GoEngine.AI;
using GoEngine.Core;

/// <summary>Проведение обучающей партии: ход за ходом с разбором и вопросами.</summary>
/// <remarks>
/// <para>
/// Сессия идёт по записи партии: игрок листает ходы, читает разбор и в отмеченных местах ищет
/// ход сам. Ход партии всегда играется записью, а не ходом игрока: даже если вопрос принял
/// равноценное продолжение, партия продолжается своим ходом — разбор показывает именно её.
/// </para>
/// <para>
/// Неверный ответ позицию не меняет: игрок пробует снова, как в задании урока. Вердикты те же
/// (<see cref="LessonVerdict"/>): ход не требовался, верный, неверный, партия просмотрена.
/// </para>
/// </remarks>
public sealed class ReviewSession
{
    /// <summary>Что сказать игроку, когда оценка хода отменена.</summary>
    private const string CancellationText = "Оценка хода отменена.";

    private Board _board;
    private Board _before;
    private int _played;
    private int _passes;
    private bool _answered;

    private readonly List<Board> _positions;
    private readonly IPositionEvaluator? _evaluator;
    private readonly Dictionary<string, PositionEvaluation> _evaluations = new(StringComparer.Ordinal);
    private readonly Dictionary<int, ReviewCost> _costs = [];
    private readonly object _sync = new();

    /// <summary>Начинает разбор партии с начала.</summary>
    /// <param name="game">Обучающая партия.</param>
    /// <param name="evaluator">Оценщик позиции; <c>null</c> — разбор без оценки.</param>
    /// <exception cref="ArgumentNullException">Партия не задана.</exception>
    public ReviewSession(ReviewGame game, IPositionEvaluator? evaluator = null)
    {
        ArgumentNullException.ThrowIfNull(game);

        Game = game;
        _evaluator = evaluator;
        _board = game.StartPosition();
        _before = _board;
        _positions = [_board];
        Message = game.Summary;
    }

    /// <summary>Разбираемая партия.</summary>
    public ReviewGame Game { get; }

    /// <summary>Доска в текущей позиции разбора.</summary>
    public Board Board => _board;

    /// <summary>Позиции после каждого хода партии: от начальной до текущей.</summary>
    /// <remarks>
    /// Снимки не выбрасываются: цена ошибки и экспорт главной линии берут позицию до хода
    /// без повторного проигрывания записи. История не растёт после отмены токена (D-156):
    /// оценка позиции её не касается, а ход в партию добавляет только <c>Advance</c>.
    /// </remarks>
    public IReadOnlyList<Board> Positions
    {
        get
        {
            // Снимок под тем же замком, что и запись в Advance/GoTo: фоновая оценка читает
            // историю одновременно с ходом разбора, и List<T> без замка не потокобезопасен.
            lock (_sync)
            {
                return _positions.ToList().AsReadOnly();
            }
        }
    }

    /// <summary>Сколько ходов партии уже сыграно.</summary>
    public int MoveNumber => _played;

    /// <summary>Сколько ходов в партии.</summary>
    public int MoveCount => Game.MoveCount;

    /// <summary>Последний сыгранный ход партии.</summary>
    public Move LastMove { get; private set; } = Move.None;

    /// <summary>Камни, снятые последним ходом партии.</summary>
    public IReadOnlyList<Point> CapturedStones => _board.CapturedStones;

    /// <summary>Сколько пасов подряд сделано: два паса заканчивают партию.</summary>
    public int ConsecutivePasses => _passes;

    /// <summary>Заметка разбора к текущей позиции.</summary>
    public ReviewNote? Note => Game.NoteBefore(_played);

    /// <summary>Что произошло последним ходом партии, словами.</summary>
    /// <remarks>
    /// Жалоба пользователя 2026-10-10: между заметками экран молчал, и о ходе противника
    /// (или о своём, когда партию ведёт приложение) сказать было нечего. Строка собирается
    /// по правилам — координата, линия, снятия, атари, — и показывается там, где своей заметки нет.
    /// </remarks>
    public string MoveInfo => _played == 0
        ? string.Empty
        : MoveDescriber.Describe(MoveDescriber.FactsOf(_before, _board, Game.Moves[_played - 1], _played), Game.Size);

    /// <summary>Чей ход в текущей позиции партии.</summary>
    /// <remarks>
    /// Цвета в записи чередуются, а первым ходит <see cref="ReviewGame.FirstColor"/>: без форы
    /// это чёрные, с форой — белые (камни форы уже стоят на доске).
    /// </remarks>
    public StoneColor ToMove => _played % 2 == 0 ? Game.FirstColor : Game.FirstColor.Opponent();

    /// <summary>Партия просмотрена до конца.</summary>
    public bool IsCompleted => _played >= Game.MoveCount;

    /// <summary>Ход игрока в позиции: ответ на вопрос разбора.</summary>
    public LessonVerdict Verdict { get; private set; } = LessonVerdict.None;

    /// <summary>Что сказать игроку: разбор, похвала или объяснение ошибки.</summary>
    public string Message { get; private set; }

    /// <summary>Точка подсказки или <c>null</c>, если подсказка не показана.</summary>
    public Point? HintPoint { get; private set; }

    /// <summary>В позиции есть нерешённый вопрос: подсказку показать можно.</summary>
    public bool CanHint => !IsCompleted && !_answered && Note?.Quiz is not null;

    /// <summary>Можно перейти к следующему ходу: вопроса нет или он решён.</summary>
    public bool CanGoNext => !IsCompleted && (Note?.Quiz is null || _answered);

    /// <summary>Показывает подсказку к вопросу.</summary>
    /// <returns>Точка подсказки или <c>null</c>, если подсказывать нечего.</returns>
    public Point? ShowHint()
    {
        if (!CanHint)
        {
            return null;
        }

        HintPoint = Note?.Quiz?.Hint?.Point;

        return HintPoint;
    }

    /// <summary>Принимает ход игрока: ответ на вопрос разбора.</summary>
    /// <param name="move">Ход игрока.</param>
    /// <returns>Вердикт: верный, неверный, не требовался или партия просмотрена.</returns>
    public LessonVerdict Play(Move move)
    {
        ArgumentNullException.ThrowIfNull(move);

        if (IsCompleted)
        {
            return LessonVerdict.Completed;
        }

        var quiz = Note?.Quiz;

        if (quiz is null)
        {
            Message = "Здесь искать ход не нужно: посмотрите разбор и нажмите «Далее».";
            Verdict = LessonVerdict.None;

            return Verdict;
        }

        if (_answered)
        {
            return LessonVerdict.Correct;
        }

        if (!quiz.Answer.Contains(move))
        {
            // Причина отказа правил важнее формулировки «не подходит»: игрок узнаёт правило,
            // а не угадывает ответ (то же решение, что в уроке).
            var legal = Board.IsLegal(move);

            Verdict = LessonVerdict.Wrong;
            Message = legal.IsSuccess ? quiz.Failure : legal.Error ?? quiz.Failure;

            return Verdict;
        }

        HintPoint = null;
        Message = quiz.Success;
        _answered = true;

        // Ход партии играется записью: разбор показывает её продолжение, даже если вопрос принял
        // равноценный ход игрока. Вердикт ставится после хода: Advance сбрасывает его для
        // следующей позиции, а похвалу за верный ответ игрок должен увидеть.
        _ = Advance();

        Verdict = LessonVerdict.Correct;

        return Verdict;
    }

    /// <summary>Играет следующий ход партии.</summary>
    /// <returns>Ход сделан; <c>false</c> — сначала нужно ответить на вопрос или партия кончилась.</returns>
    public bool Next()
    {
        if (IsCompleted)
        {
            return false;
        }

        if (!CanGoNext)
        {
            Message = "Сначала найдите ход в этой позиции: партия продолжается по разбору.";

            return false;
        }

        return Advance();
    }

    /// <summary>Возвращает разбор на ход назад.</summary>
    /// <returns>Разбор сдвинулся; <c>false</c> — это начало партии.</returns>
    public bool Back()
    {
        if (_played == 0)
        {
            return false;
        }

        return GoTo(_played - 1);
    }

    /// <summary>Начинает разбор партии заново.</summary>
    public void Restart() => GoTo(0);

    /// <summary>Переходит к позиции после указанного числа ходов.</summary>
    /// <param name="moveNumber">Сколько ходов партии сыграть (0 — начало).</param>
    /// <returns>Переход выполнен; <c>false</c> — номер вне партии.</returns>
    public bool GoTo(int moveNumber)
    {
        if (moveNumber < 0 || moveNumber > Game.MoveCount)
        {
            return false;
        }

        _board = Game.StartPosition();
        _before = _board;
        _played = 0;
        _passes = 0;
        _answered = false;
        HintPoint = null;
        Verdict = LessonVerdict.None;
        LastMove = Move.None;
        Message = Game.Summary;

        // История строится заново от начала: возврат и переход не копят дубли, а Positions
        // остаётся «N+1 на N ходов» в любой момент разбора (T-086 C1). Замок тот же, что
        // у BoardBefore: фоновая цена хода не должна застать список посреди очистки.
        lock (_sync)
        {
            _positions.Clear();
            _positions.Add(_board);
        }

        while (_played < moveNumber)
        {
            if (!Advance())
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Считает цену хода: насколько сыгранный ход хуже лучшего хода политики.</summary>
    /// <param name="moveNumber">Номер хода партии с нуля.</param>
    /// <param name="progress">Приёмник хода оценки в процентах от 0 до 100; <c>null</c> — не сообщать.</param>
    /// <param name="cancellationToken">Токен отмены: отмена не меняет позицию и историю сессии.</param>
    /// <returns>Цена хода или причина отказа.</returns>
    /// <remarks>
    /// <para>
    /// Лучший ход берётся из политики сети (<see cref="Policy.Best"/>), а потеря — разница
    /// <see cref="PositionEvaluation.ScoreLead"/> между лучшим и сыгранным ходом на одной глубине:
    /// обе пробы идут от одного снимка позиции и с одним оценщиком (D-153). Знак потери — от
    /// стороны, чей ход: положительное значение означает, что сыгранный ход хуже.
    /// </para>
    /// <para>
    /// Число в очках — только на 13×13 и 19×19 с моделью; иначе потеря остаётся <c>null</c>:
    /// на 9×9 сеть не считает счёт, без модели оценивать нечем. Win-prob — запасная оценка,
    /// когда модель есть, но головы владения нет.
    /// </para>
    /// <para>
    /// Метод синхронный: тяжёлый вызов сети в фон уносит вызывающий слой (App), а отмена
    /// проверяется между пробами — частично посчитанная позиция в кэш не попадает.
    /// </para>
    /// </remarks>
    public Result<ReviewCost> EvaluateCost(
        int moveNumber,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default) =>
        EvaluateCostCore(moveNumber, progress, cancellationToken);

    /// <summary>Возвращает сохранённую цену хода.</summary>
    /// <param name="moveNumber">Номер хода партии с нуля.</param>
    /// <returns>Цена хода или <c>null</c>, если она ещё не считалась.</returns>
    public ReviewCost? CostOf(int moveNumber)
    {
        lock (_sync)
        {
            return _costs.TryGetValue(moveNumber, out var cost) ? cost : null;
        }
    }

    /// <summary>Все посчитанные цены ходов в порядке номеров ходов.</summary>
    /// <remarks>
    /// Нужно разбору для списка дорогих ходов (C1) и экспорта: кэш ведётся по номеру хода,
    /// а наружу отдаётся упорядоченный снимок — порядок словаря не гарантирован.
    /// </remarks>
    public IReadOnlyList<ReviewCost> Costs
    {
        get
        {
            lock (_sync)
            {
                return _costs.Values.OrderBy(static cost => cost.MoveNumber).ToList().AsReadOnly();
            }
        }
    }

    /// <summary>Дорогие ходы: потеря в очках не меньше порога.</summary>
    /// <param name="thresholdPoints">Порог потери в очках: ход с потерей не меньше порога — дорогой.</param>
    /// <returns>Цены ходов с потерей не меньше порога, по номерам ходов.</returns>
    /// <remarks>
    /// В список попадают только ходы с числом в очках: на 9×9, без модели и без головы владения
    /// числа нет, и выдумывать «дорогой» ход нельзя (C2). Запасная оценка по вероятности победы
    /// в порог по очкам не переводится — такие ходы остаются вне списка.
    /// </remarks>
    public IReadOnlyList<ReviewCost> ExpensiveCosts(double thresholdPoints) =>
        Costs
            .Where(cost => cost.LossPoints is { } points && points >= thresholdPoints)
            .ToList()
            .AsReadOnly();

    /// <summary>Сбрасывает сохранённые оценки: «ещё раз» пересчитывает цену заново.</summary>
    /// <param name="moveNumber">Номер хода, цену которого надо забыть.</param>
    public void ForgetCost(int moveNumber)
    {
        lock (_sync)
        {
            _ = _costs.Remove(moveNumber);
            _evaluations.Clear();
        }
    }

    /// <summary>Экспортирует главную линию партии в SGF с комментариями-делтами.</summary>
    /// <returns>Текст SGF одной строкой.</returns>
    /// <remarks>
    /// Пишется только главная линия (линейный <see cref="SgfGame"/>), дерево вариантов не
    /// затрагивается: разбор в этой фазе показывает главную линию. Комментарии берутся из уже
    /// посчитанных цен ходов; у хода без оценки комментария нет.
    /// </remarks>
    public string ExportSgf()
    {
        List<string?> comments = [];

        lock (_sync)
        {
            for (var index = 0; index < Game.MoveCount; index++)
            {
                comments.Add(_costs.TryGetValue(index, out var cost) ? cost.Comment : null);
            }
        }

        var hasComments = false;

        foreach (var comment in comments)
        {
            if (comment is not null)
            {
                hasComments = true;
                break;
            }
        }

        var game = new SgfGame(
            Game.Size,
            Game.Komi,
            Game.Moves,
            Game.Summary,
            hasComments ? comments.AsReadOnly() : null);

        return SgfWriter.Write(game);
    }

    /// <summary>Считает цену хода без обёртки проверки входа.</summary>
    /// <param name="moveNumber">Номер хода партии с нуля.</param>
    /// <param name="progress">Приёмник хода оценки в процентах.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Цена хода или причина отказа.</returns>
    private Result<ReviewCost> EvaluateCostCore(
        int moveNumber,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        if (moveNumber < 0 || moveNumber >= Game.MoveCount)
        {
            return Result<ReviewCost>.Fail($"Ход {moveNumber} вне партии: ходов {Game.MoveCount}.");
        }

        var played = Game.Moves[moveNumber];

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<ReviewCost>.Fail(CancellationText);
        }

        progress?.Report(0);

        if (_evaluator is null)
        {
            progress?.Report(100);

            if (cancellationToken.IsCancellationRequested)
            {
                return Result<ReviewCost>.Fail(CancellationText);
            }

            return Result<ReviewCost>.Ok(Unavailable(moveNumber, played, null));
        }

        var board = BoardBefore(moveNumber);
        var toMove = moveNumber % 2 == 0 ? Game.FirstColor : Game.FirstColor.Opponent();
        var history = History(moveNumber);

        var root = EvaluatePosition(board, toMove, history, cancellationToken);

        if (!root.IsSuccess)
        {
            return Result<ReviewCost>.Fail(root.Error!);
        }

        // Отмена во время оценки корня не должна попасть в кэш: на 9×9 ниже возвращается
        // Unavailable без второго обращение к сети, и без проверки отменённая цена легла бы
        // в _costs как посчитанная (находка ревью фазы C).
        if (cancellationToken.IsCancellationRequested)
        {
            return Result<ReviewCost>.Fail(CancellationText);
        }

        progress?.Report(25);

        var best = Policy.Best(board, toMove, root.Value);
        var opponent = toMove.Opponent();
        var playedBoard = board.ApplyMove(played);

        if (Game.Size == BoardSize.Size9)
        {
            // Сеть 9×9 не считает перевес в очках (контракт OnnxModelTests): показывать число
            // значило бы выдумать его. Но вероятность позиции после сыгранного хода есть,
            // и полоса оценки должна относиться к позиции после хода, а не до него.
            var played9 = EvaluatePosition(playedBoard, opponent, WithMove(history, played), cancellationToken);

            if (!played9.IsSuccess)
            {
                return Result<ReviewCost>.Fail(played9.Error!);
            }

            progress?.Report(100);

            if (cancellationToken.IsCancellationRequested)
            {
                return Result<ReviewCost>.Fail(CancellationText);
            }

            return Result<ReviewCost>.Ok(
                Unavailable(moveNumber, played, best, 1.0 - played9.Value.WinProbability));
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<ReviewCost>.Fail(CancellationText);
        }

        var bestBoard = board.ApplyMove(best);
        var bestEvaluationResult = EvaluatePosition(bestBoard, opponent, WithMove(history, best), cancellationToken);

        if (!bestEvaluationResult.IsSuccess)
        {
            return Result<ReviewCost>.Fail(bestEvaluationResult.Error!);
        }

        progress?.Report(50);

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<ReviewCost>.Fail(CancellationText);
        }

        var playedEvaluationResult = EvaluatePosition(playedBoard, opponent, WithMove(history, played), cancellationToken);

        if (!playedEvaluationResult.IsSuccess)
        {
            return Result<ReviewCost>.Fail(playedEvaluationResult.Error!);
        }

        progress?.Report(75);

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<ReviewCost>.Fail(CancellationText);
        }

        var bestEvaluation = bestEvaluationResult.Value;
        var playedEvaluation = playedEvaluationResult.Value;
        var fullScore = Game.Size == BoardSize.Size13 || Game.Size == BoardSize.Size19;
        double? lossPoints = null;
        double? lossWinProbability = null;

        if (fullScore
            && bestEvaluation.ScoreLead is { } bestLead
            && playedEvaluation.ScoreLead is { } playedLead)
        {
            // Перевес ребёнка считается от лица соперника: потеря — разница «сыграно минус
            // лучшее» после смены знака на сторону того, чей ход был.
            lossPoints = playedLead - bestLead;
        }
        else
        {
            // Запасная оценка: та же разница, только по вероятности победы (1 − W соперника).
            lossWinProbability = playedEvaluation.WinProbability - bestEvaluation.WinProbability;
        }

        var cost = new ReviewCost(moveNumber, played, best, lossPoints, lossWinProbability)
        {
            // Оценка позиции после хода с точки зрения игрока, сделавшего ход: у соперника,
            // который теперь ходит, вероятность победы обратная.
            PositionWinProbability = 1.0 - playedEvaluation.WinProbability
        };

        // Финальная проверка перед записью: отмена между пробами не должна оставить
        // в кэше цену, которую игрок уже не ждёт.
        if (cancellationToken.IsCancellationRequested)
        {
            return Result<ReviewCost>.Fail(CancellationText);
        }

        RememberCost(cost);
        progress?.Report(100);

        return Result<ReviewCost>.Ok(cost);
    }

    /// <summary>Собирает цену хода, когда числа нет.</summary>
    /// <param name="moveNumber">Номер хода партии.</param>
    /// <param name="played">Сыгранный ход.</param>
    /// <param name="best">Лучший ход политики или <c>null</c>.</param>
    /// <param name="winProbability">Оценка позиции после хода (0..1) или <c>null</c>.</param>
    /// <returns>Цена хода без чисел — «оценка недоступна».</returns>
    private ReviewCost Unavailable(int moveNumber, Move played, Move? best, double? winProbability = null)
    {
        var cost = new ReviewCost(moveNumber, played, best, null, null)
        {
            PositionWinProbability = winProbability
        };

        RememberCost(cost);

        return cost;
    }

    /// <summary>Запоминает посчитанную цену хода.</summary>
    /// <param name="cost">Цена хода.</param>
    private void RememberCost(ReviewCost cost)
    {
        lock (_sync)
        {
            _costs[cost.MoveNumber] = cost;
        }
    }

    /// <summary>Оценивает позицию с кэшем по снимку позиции.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <param name="moves">Ходы до позиции.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Оценка или причина отказа.</returns>
    /// <remarks>
    /// Кэш по позиции, а не по номеру хода: одна и та же позиция в сессии не пересчитывается,
    /// даже если к ней пришли разными путями (ход партии и лучший ход политики).
    /// </remarks>
    private Result<PositionEvaluation> EvaluatePosition(
        Board board,
        StoneColor toMove,
        IReadOnlyList<Move> moves,
        CancellationToken cancellationToken)
    {
        var key = PositionKey(board, toMove, moves);

        lock (_sync)
        {
            if (_evaluations.TryGetValue(key, out var cached))
            {
                return Result<PositionEvaluation>.Ok(cached);
            }
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<PositionEvaluation>.Fail(CancellationText);
        }

        var evaluated = new EvaluationAdapter(_evaluator).Evaluate(board, toMove, Game.Komi, moves);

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

    /// <summary>Собирает позицию перед ходом с указанным номером.</summary>
    /// <param name="moveNumber">Номер хода партии с нуля.</param>
    /// <returns>Позиция перед ходом.</returns>
    /// <remarks>
    /// Сначала берётся снимок из <see cref="Positions"/>: XML обещает позицию без повторного
    /// проигрывания записи, и это важно — цена хода считается из фонового потока на каждый ход.
    /// Реплей остаётся запасным путём для номера, которого ещё нет в истории (например, оценка
    /// хода вперёд, до перехода разбора). Список позиций меняется на UI-потоке, поэтому
    /// чтение идёт под тем же замком, что и запись.
    /// </remarks>
    private Board BoardBefore(int moveNumber)
    {
        lock (_sync)
        {
            if (moveNumber >= 0 && moveNumber < _positions.Count)
            {
                return _positions[moveNumber];
            }
        }

        var board = Game.StartPosition();

        for (var index = 0; index < moveNumber; index++)
        {
            board = board.ApplyMove(Game.Moves[index]);
        }

        return board;
    }

    /// <summary>Собирает историю ходов до позиции.</summary>
    /// <param name="moveNumber">Номер хода партии с нуля.</param>
    /// <returns>Ходы в порядке игры.</returns>
    private IReadOnlyList<Move> History(int moveNumber)
    {
        List<Move> moves = [];

        for (var index = 0; index < moveNumber; index++)
        {
            moves.Add(Game.Moves[index]);
        }

        return moves;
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
    /// <param name="moves">Ходы до позиции.</param>
    /// <returns>Строка, однозначно описывающая позицию и её историю.</returns>
    private static string PositionKey(Board board, StoneColor toMove, IReadOnlyList<Move> moves)
    {
        var builder = new StringBuilder();
        var size = board.Size.Value;

        _ = builder.Append(toMove.Id).Append('|');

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

    /// <summary>Играет очередной ход партии и сдвигает разбор.</summary>
    private bool Advance()
    {
        if (_played >= Game.MoveCount)
        {
            return false;
        }

        var move = Game.Moves[_played];
        var legality = _board.IsLegal(move);

        if (!legality.IsSuccess)
        {
            // Запись проверена конструктором партии: сюда попасть нельзя.
            throw new DomainException($"Партия {Game.Id}: ход {_played + 1} ({move}) не принят — {legality.Error}");
        }

        // Позиция до хода запоминается: по ней строка о ходе видит соединение и разрезание —
        // что было на доске, когда игрок выбирал ход.
        _before = _board;
        _board = _board.ApplyMove(move);

        lock (_sync)
        {
            _positions.Add(_board);
        }

        _played++;
        _passes = move.Type == MoveType.Pass ? _passes + 1 : 0;
        _answered = false;
        HintPoint = null;
        Verdict = LessonVerdict.None;
        LastMove = move;
        // Заметка разбора показывается отдельной строкой (NoteText): копировать её целиком
        // в сообщение нельзя — панель резервировала под неё вторую копию абзаца и отнимала место
        // у самой заметки (жалоба пользователя 2026-10-15: «нужно нормальное отображение
        // информации ходов, а не 1.5 строки»). Сообщение говорит только об исходе хода.
        Message = string.Empty;

        return true;
    }
}

namespace GoEngine.Core;

/// <summary>Партия: доска, очередь хода, коми, счётчик ходов и состояние.</summary>
/// <remarks>
/// Состояние меняется ходами: <see cref="Play"/> проверяет ход, применяет его и обновляет партию.
/// Партия завершается двумя ручными пасами, сдачей, лимитом ходов (<c>GO_RULES.md</c>, п. 7–8)
/// или согласием сторон — <see cref="FinishByAgreement"/>: доигранную партию надо уметь
/// закончить, даже если соперник не пасует.
/// Авто-пас по таймеру ход передаёт, но партию не завершает: он сбрасывает цепочку ручных пасов.
/// История позиций ведётся с самого начала: начальная позиция тоже входит в партию.
/// Партия же ведёт счёт пленных: сколько камней снял каждый цвет за всю партию
/// (<see cref="BlackPrisoners"/>, <see cref="WhitePrisoners"/>). Отмена и возврат хода
/// восстанавливают и это счёт, иначе он разошёлся бы с позицией.
/// </remarks>
public sealed class GameState
{
    /// <summary>Сколько ручных пасов подряд завершают партию.</summary>
    private const int PassesToFinish = 2;

    /// <summary>Причина завершения партии сдачей.</summary>
    private const string ResignReason = "Соперник сдался.";

    private readonly List<Move> _moves = [];
    private readonly Stack<Snapshot> _undo = [];
    private readonly Stack<Snapshot> _redo = [];
    private int _consecutivePlayerPasses;
    private GameResult? _result;

    private GameState(Board board, StoneColor toMove, Komi komi, int moveLimit, PositionHistory history)
    {
        Board = board;
        ToMove = toMove;
        Komi = komi;
        MoveLimit = moveLimit;
        History = history;
    }

    /// <summary>Текущая позиция.</summary>
    public Board Board { get; private set; }

    /// <summary>Цвет, который ходит следующим.</summary>
    public StoneColor ToMove { get; private set; }

    /// <summary>Коми партии: прибавляется белым при подсчёте.</summary>
    public Komi Komi { get; }

    /// <summary>Номер последнего сделанного хода; в начале партии — 0.</summary>
    public int MoveNumber { get; private set; }

    /// <summary>Лимит ходов партии; 0 — без ограничения.</summary>
    public int MoveLimit { get; }

    /// <summary>Состояние партии.</summary>
    public GameStatus Status { get; private set; } = GameStatus.InProgress;

    /// <summary>Сделанные ходы в порядке игры.</summary>
    public IReadOnlyList<Move> Moves => _moves.AsReadOnly();

    /// <summary>История позиций партии: нужна позиционному суперко.</summary>
    public PositionHistory History { get; private set; }

    /// <summary>Сколько камней сняли чёрные за партию.</summary>
    /// <remarks>
    /// Пленные называются по тому, кто их взял: <see cref="BlackPrisoners"/> — это снятые чёрными
    /// белые камни. Так их складывает японская система подсчёта (снятый камень приносит очко
    /// снявшему) и так же читается панель партии. Пас и сдача не снимают ничего, отмена хода
    /// возвращает счётчик назад вместе с позицией.
    /// </remarks>
    public int BlackPrisoners { get; private set; }

    /// <summary>Сколько камней сняли белые за партию.</summary>
    /// <remarks>Пленные белых — снятые ими чёрные камни; см. <see cref="BlackPrisoners"/>.</remarks>
    public int WhitePrisoners { get; private set; }

    /// <summary>Можно ли отменить последний ход.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>Можно ли вернуть отменённый ход.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Возвращает число камней, снятых указанным цветом.</summary>
    /// <param name="color">Цвет: <see cref="StoneColor.Black"/> или <see cref="StoneColor.White"/>.</param>
    /// <returns>Сколько камней соперника снял этот цвет за партию.</returns>
    /// <exception cref="DomainException">Передан <see cref="StoneColor.Empty"/>.</exception>
    /// <remarks>Нужен панели партии и итогу: пленные показываются и по ходу игры, и в подсчёте.</remarks>
    public int PrisonersOf(StoneColor color)
    {
        ArgumentNullException.ThrowIfNull(color);

        if (color == StoneColor.Empty)
        {
            throw new DomainException("Пустой цвет камней не снимает: пленные есть только у чёрных и белых.");
        }

        return color == StoneColor.Black ? BlackPrisoners : WhitePrisoners;
    }

    /// <summary>Есть ли в истории отмены состояние, в котором ход был за этот цвет.</summary>
    /// <param name="color">Цвет, который ходит.</param>
    /// <returns><c>true</c>, если отмена (возможно, не одна) вернёт ход этому цвету.</returns>
    /// <remarks>
    /// Отмена идёт до тех пор, пока очередь не вернётся нужному цвету, поэтому одного состояния
    /// в стеке достаточно. Нужна интерфейсу: кнопка «Отменить» должна быть недоступна, когда
    /// отмена не вернёт ход игроку, — иначе партия оставалась бы ждать хода соперника, который
    /// никто не делает.
    /// </remarks>
    public bool CanUndoTo(StoneColor color)
    {
        ArgumentNullException.ThrowIfNull(color);

        return _undo.Any(snapshot => snapshot.ToMove == color);
    }

    /// <summary>Есть ли в истории возврата состояние, в котором ход был за этот цвет.</summary>
    /// <param name="color">Цвет, который ходит.</param>
    /// <returns><c>true</c>, если возврат (возможно, не один) вернёт ход этому цвету.</returns>
    public bool CanRedoTo(StoneColor color)
    {
        ArgumentNullException.ThrowIfNull(color);

        return _redo.Any(snapshot => snapshot.ToMove == color);
    }

    /// <summary>Начинает новую партию.</summary>
    /// <param name="size">Размер доски.</param>
    /// <param name="komi">Коми партии.</param>
    /// <param name="moveLimit">Лимит ходов; 0 — взять <see cref="BoardSize.DefaultMoveLimit"/>.</param>
    /// <returns>Партия, в которой ходят чёрные, а история уже содержит начальную позицию.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Лимит ходов отрицательный.</exception>
    /// <exception cref="DomainException">Размер доски не инициализирован или недопустим.</exception>
    public static GameState NewGame(BoardSize size, Komi komi, int moveLimit = 0)
    {
        BoardSize.EnsureValid(size);
        ArgumentOutOfRangeException.ThrowIfNegative(moveLimit);

        var limit = moveLimit == 0 ? size.DefaultMoveLimit : moveLimit;
        var board = new Board(size);
        var history = new PositionHistory();

        // Начальная позиция — часть партии: иначе первый ход в любую точку выглядел бы повторением.
        history.Add(board);

        return new GameState(board.WithHistory(history), StoneColor.Black, komi, limit, history);
    }

    /// <summary>Начинает партию с готовой расстановки и выбранным цветом хода.</summary>
    /// <param name="board">Позиция с начальными камнями (например, фора из SGF).</param>
    /// <param name="toMove">Цвет, который ходит первым.</param>
    /// <param name="komi">Коми партии.</param>
    /// <param name="moveLimit">Лимит ходов; 0 — взять <see cref="BoardSize.DefaultMoveLimit"/>.</param>
    /// <returns>Партия без сделанных ходов, история которой начинается с расстановки.</returns>
    /// <exception cref="DomainException">Цвет хода пустой.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Лимит ходов отрицательный.</exception>
    /// <remarks>
    /// Нужна загрузке SGF с форой: <c>AB</c>/<c>AW</c> стоят до первого хода, а очередь задают
    /// <c>HA</c>/<c>PL</c>. Начальная позиция попадает в историю, поэтому позиционное суперко
    /// видит и расстановку — иначе партия могла бы повторить её безнаказанно.
    /// </remarks>
    public static GameState FromPosition(Board board, StoneColor toMove, Komi komi, int moveLimit = 0)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(toMove);
        ArgumentOutOfRangeException.ThrowIfNegative(moveLimit);

        if (toMove == StoneColor.Empty)
        {
            throw new DomainException("Ход должен быть за чёрных или белых: пустой цвет ходить не может.");
        }

        var limit = moveLimit == 0 ? board.Size.DefaultMoveLimit : moveLimit;
        var history = new PositionHistory();

        // Расстановка — первая позиция партии: с неё начинается история суперко.
        history.Add(board);

        return new GameState(board.WithHistory(history), toMove, komi, limit, history);
    }

    /// <summary>Делает ход.</summary>
    /// <param name="move">Ход того цвета, который ходит; пас и сдача разрешены всегда.</param>
    /// <returns>Итог хода или причина отказа.</returns>
    /// <remarks>
    /// Нелегальный ход партию не меняет: ни доска, ни номер хода, ни очередь хода не обновляются.
    /// Отказ возвращается значением, а не исключением (<c>AGENTS.md</c>, п. 4).
    /// </remarks>
    public Result<MoveResult> Play(Move move) => PlayCore(move, countsAsPlayerPass: true);

    /// <summary>Делает вынужденный пас по таймеру: ход переходит, но партия не завершается.</summary>
    /// <param name="move">Пас того цвета, который ходит.</param>
    /// <returns>Итог хода или причина отказа.</returns>
    /// <remarks>
    /// <para>
    /// Авто-пас — не согласие игрока закончить партию: он не увеличивает счётчик ручных пасов,
    /// а сбрасывает его. Поэтому два авто-паса подряд партию не завершают; завершить её могут только
    /// два ручных паса подряд (а также сдача, лимит ходов или согласие сторон).
    /// </para>
    /// <para>
    /// Пауза и прерывание зависшей партии — политика сетевого слоя, а не правило пасов: домен
    /// только честно фиксирует, что ход был вынужденным. Ход всё равно попадает в историю,
    /// чтобы воспроизведение и отмена не разошлись с очередью хода.
    /// </para>
    /// </remarks>
    public Result<MoveResult> PlayAutoPass(Move move)
    {
        if (move.IsNone)
        {
            return Result<MoveResult>.Fail("Ход не задан.");
        }

        if (move.Type != MoveType.Pass)
        {
            return Result<MoveResult>.Fail("Авто-пас должен быть пасом: точку или сдачу он не заменяет.");
        }

        return PlayCore(move, countsAsPlayerPass: false);
    }

    /// <summary>Общая часть ручного и вынужденного хода: проверка, применение и учёт пасов.</summary>
    /// <param name="move">Проверяемый ход.</param>
    /// <param name="countsAsPlayerPass">Пас сделан игроком вручную; только такие пасы завершают партию.</param>
    /// <returns>Итог хода или причина отказа.</returns>
    private Result<MoveResult> PlayCore(Move move, bool countsAsPlayerPass)
    {
        if (Status.IsFinished)
        {
            return Result<MoveResult>.Fail($"Партия завершена ({Status.Name}): ходы больше не принимаются.");
        }

        if (move.IsNone)
        {
            return Result<MoveResult>.Fail("Ход не задан.");
        }

        if (move.Color != ToMove)
        {
            return Result<MoveResult>.Fail($"Сейчас ход {ToMove.Name}, а ход сделан за {move.Color.Name}.");
        }

        var legality = Board.IsLegal(move);

        if (!legality.IsSuccess)
        {
            return Result<MoveResult>.Fail(legality.Error!);
        }

        // Снимок берётся до хода: откат возвращает и позицию, и историю суперко.
        _undo.Push(TakeSnapshot());
        _redo.Clear();

        Board = Board.ApplyMove(move);
        _moves.Add(move);
        MoveNumber++;

        // Пленные считаются по факту хода: CapturedStones — камни, снятые именно этим ходом,
        // и они достаются цвету ходившего. Считать их по доске нельзя: снятые камни на ней
        // уже не лежат, и отличить их от не поставленных было бы нечем.
        AddPrisoners(move.Color, Board.CapturedStones.Count);

        ApplyOutcome(move, countsAsPlayerPass);

        return Result<MoveResult>.Ok(new MoveResult(true, move, Board.CapturedStones, null));
    }

    /// <summary>Завершает партию и возвращает её итог.</summary>
    /// <returns>Итог партии: способ завершения, счёт и победитель.</returns>
    /// <remarks>
    /// Если партия ещё идёт, текущая позиция считается окончательной и подсчитывается
    /// по китайским правилам (<c>GO_RULES.md</c>, п. 9): это площадной <see cref="Score"/>.
    /// Мёртвые камни при этом не снимаются. Основной японский счёт (территория плюс пленные
    /// и согласованные мёртвые) считается отдельно — <see cref="FinalScore(IReadOnlyCollection{Point})"/>
    /// и <see cref="FinalScore(IReadOnlyCollection{Point}, ScoringRule)"/>.
    /// </remarks>
    public Result<GameResult> Finish()
    {
        var result = _result ?? FinishByScore(GameStatus.FinishedByTwoPasses);

        return Result<GameResult>.Ok(result);
    }

    /// <summary>Завершает партию по согласию сторон и подводит счёт.</summary>
    /// <returns>Итог партии или причина отказа, если партия уже завершена.</returns>
    /// <remarks>
    /// <para>
    /// Нужен игроку, который доиграл и хочет увидеть результат, а соперник пасовать не собирается:
    /// правило двух пасов (п. 7 <c>GO_RULES.md</c>) требует паса от обеих сторон, и без такого
    /// действия партия не заканчивалась вовсе (блокер B1 отчёта QA 2026-10-17).
    /// </para>
    /// <para>
    /// Позиция не меняется и ход не записывается: это не пас, а согласие закончить. Счёт считается
    /// по текущей позиции той же функцией, что и при двух пасах (<see cref="FinishByScore"/>),
    /// и остаётся площадным <see cref="Score"/>, как в <see cref="Finish"/>; мёртвые камни, как
    /// и там, не снимаются — их и японскую систему учитывает <see cref="FinalScore(IReadOnlyCollection{Point}, ScoringRule)"/>.
    /// </para>
    /// </remarks>
    public Result<GameResult> FinishByAgreement()
    {
        if (Status != GameStatus.InProgress)
        {
            return Result<GameResult>.Fail($"Партия уже завершена ({Status.Name}): заканчивать нечего.");
        }

        return Result<GameResult>.Ok(FinishByScore(GameStatus.FinishedByAgreement));
    }

    /// <summary>Возвращает завершённую партию в игру: счёт не принят, игрок продолжает.</summary>
    /// <returns>Успех или причина отказа.</returns>
    /// <remarks>
    /// <para>
    /// Продолжить можно партию, законченную пасами или по согласию сторон: обе — не приговор
    /// позиции, а решение её закрыть. Сдача и лимит ходов окончательны: отменять их нечем,
    /// и победитель в них уже назван.
    /// </para>
    /// <para>
    /// Позиция при возврате не меняется: ни доска, ни номер хода, ни очередь не трогаются.
    /// Сбрасываются только признак завершения и счётчик пасов — иначе первый же следующий пас
    /// снова закрыл бы партию, хотя игрок как раз решил её доиграть.
    /// </para>
    /// <para>
    /// Нужно интерфейсу для честного подсчёта: явно недоигранную позицию (одна сторона ещё
    /// не поставила ни камня) нельзя принимать за итог — игрок возвращается к партии и доигрывает
    /// (N2 отчёта QA 2026-10-17).
    /// </para>
    /// </remarks>
    public Result Resume()
    {
        if (Status == GameStatus.InProgress)
        {
            return Result.Fail("Партия идёт: продолжать нечего.");
        }

        if (Status != GameStatus.FinishedByTwoPasses && Status != GameStatus.FinishedByAgreement)
        {
            return Result.Fail($"Партия завершена ({Status.Name}): продолжить её нельзя.");
        }

        Status = GameStatus.InProgress;
        _result = null;
        _consecutivePlayerPasses = 0;

        return Result.Ok();
    }

    /// <summary>Записывает снятые ходом камни в счёт пленных ходившего.</summary>
    /// <param name="color">Цвет ходившего.</param>
    /// <param name="count">Сколько камней снято; ноль у паса и сдачи.</param>
    private void AddPrisoners(StoneColor color, int count)
    {
        if (count == 0)
        {
            return;
        }

        if (color == StoneColor.Black)
        {
            BlackPrisoners += count;
        }
        else
        {
            WhitePrisoners += count;
        }
    }

    /// <summary>Считает итог партии с согласованными мёртвыми камнями.</summary>
    /// <param name="dead">Помеченные мёртвыми камни: точка означает всю свою группу.</param>
    /// <returns>Итог с пленными за партию и обеими величинами подсчёта.</returns>
    /// <remarks>
    /// Отличие от <see cref="Finish"/>: тот считает по расположению на доске без снятия мёртвых
    /// (<c>GO_RULES.md</c>, п. 9), а этот снимает мёртвые группы, отдаёт их камни в пленные
    /// соперника и считает территорию по очищенной доске. Партию метод не меняет: ни доска,
    /// ни счётчики пленных не трогаются — подсчёт это вопрос, а не ход.
    /// </remarks>
    public FinalScore FinalScore(IReadOnlyCollection<Point> dead) =>
        Endgame.Finalize(Board, dead, Komi, BlackPrisoners, WhitePrisoners);

    /// <summary>Считает итог партии по выбранной системе подсчёта.</summary>
    /// <param name="dead">Помеченные мёртвыми камни: точка означает всю свою группу.</param>
    /// <param name="rule">Система подсчёта: японская или китайская.</param>
    /// <returns>Итог, победитель которого назван по указанной системе.</returns>
    /// <remarks>
    /// Обе величины (площадь и территория с пленными) считаются всегда — система выбирает только
    /// ту, по которой называется победитель. Это позволяет показывать обе рядом.
    /// </remarks>
    public FinalScore FinalScore(IReadOnlyCollection<Point> dead, ScoringRule rule) =>
        Endgame.Finalize(Board, dead, Komi, BlackPrisoners, WhitePrisoners, rule);

    /// <summary>Отменяет последний ход.</summary>
    /// <returns>Успех или причина отказа, если отменять нечего.</returns>
    public Result Undo()
    {
        if (_undo.Count == 0)
        {
            return Result.Fail("Отменять нечего: ходов не было.");
        }

        // Снимок текущего состояния кладёт ход, который Redo должен вернуть в _moves:
        // после отката самого хода в списке уже нет.
        _redo.Push(TakeSnapshot(_moves[^1]));
        Restore(_undo.Pop());

        return Result.Ok();
    }

    /// <summary>Возвращает последний отменённый ход.</summary>
    /// <returns>Успех или причина отказа, если возвращать нечего.</returns>
    public Result Redo()
    {
        if (_redo.Count == 0)
        {
            return Result.Fail("Возвращать нечего: ход не отменялся.");
        }

        _undo.Push(TakeSnapshot());
        Restore(_redo.Pop());

        return Result.Ok();
    }

    /// <summary>Снимает текущее состояние партии.</summary>
    /// <param name="redoMove">Ход, который нужно вернуть при восстановлении снимка; обычно отсутствует.</param>
    /// <returns>Снимок для отката.</returns>
    private Snapshot TakeSnapshot(Move? redoMove = null) => new(
        Board.WithHistory(History.CreateCopy()),
        ToMove,
        MoveNumber,
        Status,
        _consecutivePlayerPasses,
        _result,
        _moves.Count,
        BlackPrisoners,
        WhitePrisoners,
        redoMove);

    /// <summary>Восстанавливает партию из снимка.</summary>
    /// <param name="snapshot">Снимок состояния.</param>
    private void Restore(Snapshot snapshot)
    {
        Board = snapshot.Board;
        History = snapshot.Board.History!;
        ToMove = snapshot.ToMove;
        MoveNumber = snapshot.MoveNumber;
        Status = snapshot.Status;
        _consecutivePlayerPasses = snapshot.ConsecutivePlayerPasses;
        _result = snapshot.Result;
        BlackPrisoners = snapshot.BlackPrisoners;
        WhitePrisoners = snapshot.WhitePrisoners;

        if (_moves.Count > snapshot.MoveCount)
        {
            _moves.RemoveRange(snapshot.MoveCount, _moves.Count - snapshot.MoveCount);
        }

        // Возврат отменённого хода: снимок после хода хранит сам ход, потому что в списке
        // его уже нет. Не хватает ровно одного хода — восстанавливаем; иначе список
        // разошёлся со снимком, и молча продолжать партию нельзя.
        if (_moves.Count < snapshot.MoveCount)
        {
            if (snapshot.RedoMove is not { } redoMove || _moves.Count + 1 != snapshot.MoveCount)
            {
                throw new DomainException("Снимок партии не совпал со списком ходов: восстанавливать нечем.");
            }

            _moves.Add(redoMove);
        }
    }

    /// <summary>Состояние партии в момент снимка.</summary>
    /// <param name="Board">Позиция вместе с историей суперко.</param>
    /// <param name="ToMove">Чей был ход.</param>
    /// <param name="MoveNumber">Номер последнего хода.</param>
    /// <param name="Status">Состояние партии.</param>
    /// <param name="ConsecutivePlayerPasses">Сколько ручных пасов подряд было сделано.</param>
    /// <param name="Result">Итог партии, если она была завершена.</param>
    /// <param name="MoveCount">Сколько ходов было в списке.</param>
    /// <param name="BlackPrisoners">Сколько камней сняли чёрные к моменту снимка.</param>
    /// <param name="WhitePrisoners">Сколько камней сняли белые к моменту снимка.</param>
    /// <param name="RedoMove">Ход, который возвращает восстановление этого снимка; у снимков хода нет.</param>
    private readonly record struct Snapshot(
        Board Board,
        StoneColor ToMove,
        int MoveNumber,
        GameStatus Status,
        int ConsecutivePlayerPasses,
        GameResult? Result,
        int MoveCount,
        int BlackPrisoners,
        int WhitePrisoners,
        Move? RedoMove);

    /// <summary>Обновляет партию после успешного хода.</summary>
    /// <param name="move">Сделанный ход.</param>
    /// <param name="countsAsPlayerPass">Пас сделан игроком вручную; авто-пас завершить партию не может.</param>
    private void ApplyOutcome(Move move, bool countsAsPlayerPass)
    {
        if (move.Type == MoveType.Resign)
        {
            // Сдавшийся проигрывает: победитель — соперник, счёт не считается.
            ToMove = ToMove.Opponent();
            Status = GameStatus.FinishedByResign;
            _result = new GameResult(Status, null, ToMove, ResignReason);
            return;
        }

        _consecutivePlayerPasses = move.Type == MoveType.Pass
            ? (countsAsPlayerPass ? _consecutivePlayerPasses + 1 : 0)
            : 0;
        ToMove = ToMove.Opponent();

        if (_consecutivePlayerPasses >= PassesToFinish)
        {
            FinishByScore(GameStatus.FinishedByTwoPasses);
            return;
        }

        if (MoveLimit > 0 && MoveNumber >= MoveLimit)
        {
            FinishByScore(GameStatus.FinishedByMoveLimit);
        }
    }

    /// <summary>Завершает партию подсчётом очков.</summary>
    /// <param name="status">Способ завершения: два паса или лимит ходов.</param>
    /// <returns>Итог партии со счётом.</returns>
    private GameResult FinishByScore(GameStatus status)
    {
        Status = status;

        var score = Scorer.Calculate(Board, Komi);
        _result = new GameResult(status, score, score.Winner, null);

        return _result.Value;
    }
}

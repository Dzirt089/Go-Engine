using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.Core;

namespace GoEngine.App.ViewModels;

/// <summary>Оценка позиции, цена хода и подсказка хода в партии с ИИ.</summary>
/// <remarks>
/// <para>
/// Расчёт идёт строго в фоне (<see cref="Task.Run(Action)"/>), а состояние модели меняется
/// только в потоке интерфейса: захваченный контекст синхронизации с проверкой версии запроса
/// (D-129, тот же приём, что в <see cref="ReviewViewModel"/>). Отмена устаревшего расчёта —
/// <see cref="CancellationTokenSource"/> плюс номер версии: запоздавший результат не затирает
/// новую позицию.
/// </para>
/// <para>
/// Пока ходит ИИ (<see cref="IsThinking"/> или очередь не у игрока), фоновая оценка не запускается:
/// <c>OnnxEvaluator</c> сериализован замком, и второй проход сети конкурировал бы с MCTS.
/// Оценка корня идёт, когда очередь за игроком; цена хода игрока — после ответа ИИ, по снимку
/// позиции до хода (корень уже в кэше <see cref="PositionAdvisor"/>).
/// </para>
/// <para>
/// Область — только партия с ИИ (<c>!IsNetworkGame &amp;&amp; !IsLocalFriendGame</c>), пока она
/// идёт и экран партии активен. В сети, с другом, в обучении и после окончания партии строки
/// скрыты, кольцо подсказки снято, расчёт отменён.
/// </para>
/// </remarks>
public sealed partial class MainViewModel
{
    /// <summary>Свойства оценки и подсказки: уведомляются точечно и в общем пакете состояния.</summary>
    private static readonly string[] GameEvaluationPropertyNames =
    [
        nameof(IsGameEvaluationVisible),
        nameof(IsGameEvaluating),
        nameof(GameEvaluationText),
        nameof(MoveCostText),
        nameof(DetailsEvaluationText),
        nameof(DetailsBestMoveText),
        nameof(DetailsMoveCostText),
        nameof(HintAvailable),
        nameof(HintPoint),
        nameof(HintText),
        nameof(IsHintShown),
        nameof(HasGameEvaluationText),
        nameof(HasMoveCostText),
        nameof(HasHintText)
    ];

    /// <summary>Контекст интерфейса, захваченный при создании модели: в нём публикуется оценка.</summary>
    private readonly SynchronizationContext? _gameEvalUiContext;

    /// <summary>Замок рассылки уведомлений: фоновая публикация и экран не меняют вид одновременно.</summary>
    /// <remarks>
    /// В приложении публикация оценки приходит в UI-поток через захваченный контекст. Без контекста
    /// (тесты без окна) результат применяется в фоновом потоке: без общего замка подписчики вида
    /// получали бы <c>PropertyChanged</c> и <c>StateChanged</c> с двух потоков одновременно.
    /// </remarks>
    private readonly object _stateChangeGate = new();

    /// <summary>Хелпер оценки позиции поверх оценщика приложения.</summary>
    private readonly PositionAdvisor _gameAdvisor;

    /// <summary>Замок источника отмены фоновой оценки: отмена и освобождение не гоняются.</summary>
    private readonly object _gameEvalSync = new();

    /// <summary>Источник отмены текущего фонового расчёта оценки/цены.</summary>
    private CancellationTokenSource? _gameEvalCancellation;

    /// <summary>Версия запроса: растёт при каждом новом расчёте и сбросе; старая публикация отбрасывается.</summary>
    private int _gameEvalVersion;

    /// <summary>Экран партии активен: при уходе в меню/обучение/статистику оценка сбрасывается.</summary>
    private bool _gameEvaluationSuspended;

    /// <summary>Фоновый расчёт оценки/цены запущен и ещё не завершён.</summary>
    private bool _isGameEvalJobRunning;

    /// <summary>Идёт расчёт корневой оценки: строка показывает «Идёт расчёт».</summary>
    private bool _isGameEvaluating;

    /// <summary>Идёт расчёт цены последнего хода игрока.</summary>
    private bool _isMoveCostEvaluating;

    /// <summary>Позиция, для которой посчитана (или считается) корневая оценка.</summary>
    private GameEvalPosition? _gameEvalPosition;

    /// <summary>Готовая оценка корня текущей позиции или <c>null</c>.</summary>
    private RootEvaluation? _gameRootEvaluation;

    /// <summary>Ошибка расчёта для текущей позиции: повторно не долбим сеть до смены позиции.</summary>
    private bool _gameEvalFailure;

    /// <summary>Снимок позиции до последнего хода игрока для расчёта цены хода.</summary>
    private PendingMoveCost? _pendingMoveCost;

    /// <summary>Готовая цена последнего хода игрока или <c>null</c>.</summary>
    private MoveCost? _gameMoveCost;

    /// <summary>Расчёт цены хода не удался: в «Подробностях» честное «Недоступно».</summary>
    private bool _gameMoveCostFailed;

    /// <summary>Игрок попросил подсказку, и она ждёт окончания расчёта/хода ИИ.</summary>
    private bool _hintPending;

    /// <summary>Подсказка показана на доске и в тексте.</summary>
    private bool _hintShown;

    /// <summary>Подсказка недоступна: нет модели, оценщика или сеть не ответила.</summary>
    private bool _hintUnavailable;

    /// <summary>Показанный ход подсказки.</summary>
    private Move? _hintMove;

    /// <summary>Точка кольца подсказки: <c>null</c> для паса или скрытой подсказки.</summary>
    private Point? _hintPoint;

    /// <summary>Последняя запущенная фоновая задача оценки: по ней проверки ждут результат.</summary>
    private Task? _activeGameEvalTask;

    /// <summary>Идёт расчёт корневой оценки (для строки «Идёт расчёт»).</summary>
    public bool IsGameEvaluating => _isGameEvaluating;

    /// <summary>
    /// Оценка и подсказка доступны: партия с ИИ идёт, экран партии активен и не идёт жребий.
    /// </summary>
    public bool IsGameEvaluationVisible =>
        !_networkMode
        && !_localFriendMode
        && _gameStarted
        && _game.Status == GameStatus.InProgress
        && !_aiColorDrawActive
        && !_colorDrawActive
        && !_gameEvaluationSuspended;

    /// <summary>Оценщик и модель для текущей доски доступны.</summary>
    private bool IsGameEvaluationPossible =>
        _evaluator is not null
        && IsModelUsable(_game.Board.Size.Value, global::GoEngine.App.App.ModelsDirectory);

    /// <summary>Строка оценки позиции для карточки хода и мобильной карточки статуса.</summary>
    public string GameEvaluationText
    {
        get
        {
            if (!IsGameEvaluationVisible)
            {
                return string.Empty;
            }

            if (!IsGameEvaluationPossible || _gameEvalFailure)
            {
                return EvaluationTexts.GameEvaluationUnavailableText;
            }

            if (_gameRootEvaluation is { } root)
            {
                return EvaluationTexts.GameEvaluationLine(
                    root.BlackWinProbability,
                    root.WhiteWinProbability,
                    root.BestMove);
            }

            // Пока идёт расчёт и готовой оценки ещё нет, в месте оценки пишется «Идёт расчёт»:
            // так строка не меняет смысл и не пустует, пока считается корень или цена хода.
            return _isGameEvaluating || (_isMoveCostEvaluating && _gameRootEvaluation is null)
                ? EvaluationTexts.GameCalculationPendingText
                : string.Empty;
        }
    }

    /// <summary>Есть строка оценки для показа в карточке хода.</summary>
    public bool HasGameEvaluationText => GameEvaluationText.Length > 0;

    /// <summary>Строка цены последнего хода игрока для карточки хода.</summary>
    public string MoveCostText
    {
        get
        {
            if (!IsGameEvaluationVisible)
            {
                return string.Empty;
            }

            return _gameMoveCost is { } cost ? EvaluationTexts.GameMoveCostLine(cost) : string.Empty;
        }
    }

    /// <summary>Есть строка цены хода для показа в карточке хода.</summary>
    public bool HasMoveCostText => MoveCostText.Length > 0;

    /// <summary>Значение строки «Оценка позиции» в «Подробностях партии».</summary>
    public string DetailsEvaluationText
    {
        get
        {
            if (IsNetworkGame || IsLocalFriendGame)
            {
                return string.Empty;
            }

            if (!IsGameEvaluationPossible || _gameEvalFailure)
            {
                return EvaluationTexts.GameEvaluationUnavailableText;
            }

            if (_gameRootEvaluation is { } root)
            {
                return EvaluationTexts.LeadingSideLine(root.BlackWinProbability, root.WhiteWinProbability);
            }

            if (_isGameEvaluating)
            {
                return EvaluationTexts.GameCalculationPendingText;
            }

            return EvaluationTexts.NoValueMark;
        }
    }

    /// <summary>Значение строки «Лучший ход» в «Подробностях партии».</summary>
    public string DetailsBestMoveText
    {
        get
        {
            if (IsNetworkGame || IsLocalFriendGame)
            {
                return string.Empty;
            }

            if (!IsGameEvaluationPossible || _gameEvalFailure)
            {
                return EvaluationTexts.MoveCostUnavailableText;
            }

            if (_gameRootEvaluation is { } root)
            {
                return EvaluationTexts.MoveLabel(root.BestMove);
            }

            return EvaluationTexts.NoValueMark;
        }
    }

    /// <summary>Значение строки «Цена вашего хода» в «Подробностях партии».</summary>
    public string DetailsMoveCostText
    {
        get
        {
            if (IsNetworkGame || IsLocalFriendGame)
            {
                return string.Empty;
            }

            if (!IsGameEvaluationPossible || _gameEvalFailure || _gameMoveCostFailed)
            {
                return EvaluationTexts.MoveCostUnavailableText;
            }

            if (_gameMoveCost is { } cost)
            {
                var value = EvaluationTexts.GameMoveCostValue(cost);

                return value.Length > 0 ? value : EvaluationTexts.NoValueMark;
            }

            return _isMoveCostEvaluating ? EvaluationTexts.GameCalculationPendingText : EvaluationTexts.NoValueMark;
        }
    }

    /// <summary>Кнопка и пункт «Подсказка» доступны: партия с ИИ идёт.</summary>
    public bool HintAvailable => IsGameEvaluationVisible;

    /// <summary>Точка подсказки на доске; <c>null</c>, если подсказка скрыта или лучший ход — пас.</summary>
    public Point? HintPoint => _hintShown ? _hintPoint : null;

    /// <summary>Текст подсказки хода: «Подсказка: D4», «Идёт расчёт» или «Подсказка недоступна».</summary>
    public string HintText
    {
        get
        {
            if (!HintAvailable)
            {
                return string.Empty;
            }

            if (_hintShown && _hintMove is { } move)
            {
                return $"Подсказка: {EvaluationTexts.DescribeMove(move)}";
            }

            if (_hintPending)
            {
                return EvaluationTexts.GameCalculationPendingText;
            }

            return _hintUnavailable ? EvaluationTexts.HintUnavailableText : string.Empty;
        }
    }

    /// <summary>Есть текст подсказки для показа в карточке хода.</summary>
    public bool HasHintText => HintText.Length > 0;

    /// <summary>Подсказка хода показана.</summary>
    public bool IsHintShown => _hintShown;

    /// <summary>Фоновая задача оценки для проверок: завершается после публикации результата.</summary>
    internal Task? ActiveGameEvaluationTask => _activeGameEvalTask;

    /// <summary>Источник отмены активного расчёта оценки: проверка освобождения CTS.</summary>
    internal CancellationTokenSource? ActiveGameEvaluationCancellation
    {
        get
        {
            lock (_gameEvalSync)
            {
                return _gameEvalCancellation;
            }
        }
    }

    /// <summary>Переключает подсказку хода: показывает лучший ход или скрывает показанную.</summary>
    /// <remarks>
    /// Если оценка корня уже готова, подсказка показывается сразу из неё. Если расчёт идёт
    /// или ИИ ещё думает, запрос ждёт результата («Идёт расчёт»); сеть в момент MCTS
    /// не дёргается. Повторное нажатие при показанной подсказке скрывает её.
    /// </remarks>
    public void ToggleHint()
    {
        if (!HintAvailable)
        {
            return;
        }

        if (_hintShown)
        {
            _hintShown = false;
            _hintMove = null;
            _hintPoint = null;
            _hintPending = false;
            NotifyGameEvaluationChanged();

            return;
        }

        if (_hintPending)
        {
            return;
        }

        if (_gameRootEvaluation is { } root)
        {
            _hintUnavailable = false;
            _hintPending = false;
            ShowHintForMove(root.BestMove);
            NotifyGameEvaluationChanged();

            return;
        }

        if (_isGameEvaluating)
        {
            _hintUnavailable = false;
            _hintPending = true;
            NotifyGameEvaluationChanged();

            return;
        }

        if (!IsGameEvaluationPossible || _gameEvalFailure)
        {
            _hintShown = false;
            _hintMove = null;
            _hintPoint = null;
            _hintPending = false;
            _hintUnavailable = true;
            NotifyGameEvaluationChanged();

            return;
        }

        _hintUnavailable = false;
        _hintPending = true;
        _hintShown = false;
        _hintMove = null;
        _hintPoint = null;
        SyncGameEvaluation();
        NotifyGameEvaluationChanged();
    }

    /// <summary>Сообщает модели, показан ли экран партии с ИИ: при уходе оценка сбрасывается.</summary>
    /// <param name="active"><c>true</c> — экран партии на виду; <c>false</c> — игрок ушёл в другой раздел.</param>
    /// <remarks>
    /// Вызывается оболочкой при смене раздела: в обучении и статистике фоновая оценка не нужна,
    /// а вернувшись в партию, игрок сразу получает оценку текущей позиции.
    /// </remarks>
    public void SetGameScreenActive(bool active)
    {
        if (!active)
        {
            if (!_gameEvaluationSuspended)
            {
                _gameEvaluationSuspended = true;
                ResetGameEvaluation();
                NotifyGameEvaluationChanged();
            }

            return;
        }

        if (!_gameEvaluationSuspended)
        {
            return;
        }

        _gameEvaluationSuspended = false;
        SyncGameEvaluation();
        NotifyGameEvaluationChanged();
    }

    /// <summary>Сбрасывает оценку при смене позиции вручную (отмена/возврат хода, загрузка SGF).</summary>
    /// <param name="clearHint">Снять ли подсказку и ожидание подсказки.</param>
    private void ClearMoveCost(bool clearHint)
    {
        _pendingMoveCost = null;
        _gameMoveCost = null;
        _gameMoveCostFailed = false;

        if (clearHint)
        {
            ClearHintState();
        }
    }

    /// <summary>Запоминает позицию до хода игрока для будущего расчёта цены хода.</summary>
    /// <param name="boardBefore">Позиция до хода.</param>
    /// <param name="toMove">Цвет, сделавший ход (игрок).</param>
    /// <param name="movesBefore">История ходов до хода.</param>
    /// <param name="played">Сыгранный ход.</param>
    private void CapturePendingMoveCost(Board boardBefore, StoneColor toMove, IReadOnlyList<Move> movesBefore, Move played)
    {
        _pendingMoveCost = new PendingMoveCost(boardBefore, toMove, _game.Komi, movesBefore, played);
        _gameMoveCost = null;
        _gameMoveCostFailed = false;
        _isMoveCostEvaluating = false;
    }

    /// <summary>Очищает состояние подсказки (показ, ожидание и недоступность).</summary>
    private void ClearHintState()
    {
        _hintPending = false;
        _hintShown = false;
        _hintUnavailable = false;
        _hintMove = null;
        _hintPoint = null;
    }

    /// <summary>Скрывает показанную подсказку при ходе; ожидание подсказки сохраняется.</summary>
    private void HideShownHint()
    {
        _hintShown = false;
        _hintMove = null;
        _hintPoint = null;
    }

    /// <summary>Показывает подсказку по лучшему ходу или отмечает недоступность.</summary>
    /// <param name="move">Лучший ход или <c>null</c>.</param>
    private void ShowHintForMove(Move? move)
    {
        _hintPending = false;
        _hintUnavailable = false;
        _hintShown = false;
        _hintMove = null;
        _hintPoint = null;

        if (move is not { } best || best.Type is null)
        {
            _hintUnavailable = true;

            return;
        }

        _hintMove = best;
        _hintPoint = best.Type == MoveType.Play ? best.Point : null;
        _hintShown = true;
    }

    /// <summary>Синхронизирует фоновую оценку с текущим состоянием партии.</summary>
    /// <remarks>
    /// Вызывается из <see cref="NotifyAll"/> (после каждого изменения партии) и из мест, где
    /// состояние меняется без общего уведомления (конец хода ИИ, загрузка SGF, возврат экрана).
    /// Само по себе ничего не уведомляет: вызывающий либо в пакете <see cref="NotifyAll"/>,
    /// либо сам зовёт <see cref="NotifyGameEvaluationChanged"/>.
    /// </remarks>
    private void SyncGameEvaluation()
    {
        if (!IsGameEvaluationVisible)
        {
            ResetGameEvaluation();

            return;
        }

        var position = CaptureGameEvalPosition();
        var samePosition = _gameEvalPosition is { } current && current.Equals(position);

        if (!samePosition)
        {
            // Позиция сменилась: старая оценка и цена к ней не относятся. Ожидание подсказки
            // сохраняется: её могли попросить, пока ИИ ещё ходил.
            CancelGameEvaluationWork();
            _gameEvalPosition = position;
            _gameRootEvaluation = null;
            _gameEvalFailure = false;
            HideShownHint();
            _hintUnavailable = false;
        }

        if (!IsGameEvaluationPossible)
        {
            // Модель могла стать недоступной, пока расчёт для этой же позиции уже шёл:
            // отменяем и поднимаем версию, чтобы устаревший результат не опубликовался.
            CancelGameEvaluationWork();
            _gameRootEvaluation = null;

            if (_hintPending)
            {
                _hintPending = false;
                _hintUnavailable = true;
            }

            return;
        }

        // Пока ИИ думает или очередь за ним, сеть не трогаем: MCTS вызывает её на каждой итерации.
        if (_isThinking || _game.ToMove != _gamePlayerColor)
        {
            return;
        }

        if (_hintPending && _gameRootEvaluation is { } readyRoot)
        {
            ShowHintForMove(readyRoot.BestMove);
        }

        var needsRoot = _gameRootEvaluation is null && !_gameEvalFailure;
        var needsCost = _pendingMoveCost is not null && _gameMoveCost is null && !_gameMoveCostFailed;

        if ((!needsRoot && !needsCost) || _isGameEvalJobRunning)
        {
            return;
        }

        StartGameEvaluationWork(position, needsRoot, needsCost ? _pendingMoveCost : null);
    }

    /// <summary>Запускает фоновый расчёт корневой оценки и/или цены хода.</summary>
    /// <param name="position">Позиция на момент запуска.</param>
    /// <param name="includeRoot">Считать ли корневую оценку.</param>
    /// <param name="costOrigin">Снимок для цены хода или <c>null</c>.</param>
    private void StartGameEvaluationWork(GameEvalPosition position, bool includeRoot, PendingMoveCost? costOrigin)
    {
        var modelsDirectory = global::GoEngine.App.App.ModelsDirectory;
        var snapshot = new GameEvalSnapshot(
            SnapshotBoardForEvaluation(position.Board),
            position.ToMove,
            position.Komi,
            Array.AsReadOnly(_game.Moves.ToArray()),
            position.Board.Size.Value,
            modelsDirectory,
            includeRoot,
            costOrigin);

        var source = new CancellationTokenSource();
        int version;

        lock (_gameEvalSync)
        {
            version = Interlocked.Increment(ref _gameEvalVersion);
            _gameEvalCancellation = source;
        }

        _isGameEvalJobRunning = true;
        _isGameEvaluating = includeRoot;
        _isMoveCostEvaluating = costOrigin is not null;

        if (includeRoot)
        {
            _gameRootEvaluation = null;
        }

        var token = source.Token;
        var task = Task.Run(() => RunGameEvaluation(version, snapshot, source, token));
        _activeGameEvalTask = task;
    }

    /// <summary>Фоновый расчёт: загрузка модели, корневая оценка, цена хода и публикация в UI.</summary>
    /// <param name="version">Версия запроса.</param>
    /// <param name="snapshot">Неизменяемый снимок позиции и истории.</param>
    /// <param name="source">Источник отмены этого расчёта: освобождается в <c>finally</c>.</param>
    /// <param name="token">Токен отмены.</param>
    private void RunGameEvaluation(
        int version,
        GameEvalSnapshot snapshot,
        CancellationTokenSource source,
        CancellationToken token)
    {
        try
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            // Оценщик держит одну активную модель на приложение и подменяет её при загрузке
            // другого размера доски. Поэтому перед каждым расчётом подтверждаем модель именно
            // для этого размера: повторный вызов для уже загруженной модели дёшев (сравнение
            // нормализованного пути в OnnxEvaluator), а пропуск по кэшу оставлял бы оценку
            // без модели после смены доски 9×9 → 13×13 → 9×9 в одной сессии.
            var loaded = TryLoadGameModel(snapshot, token, out var loadError);

            if (!loaded)
            {
                if (!token.IsCancellationRequested)
                {
                    DispatchGameEvaluation(() => ApplyGameEvaluationUnavailable(version, snapshot, loadError, markModelUnavailable: true, token));
                }

                return;
            }

            if (snapshot.IncludeRoot && !token.IsCancellationRequested)
            {
                var root = _gameAdvisor.EvaluateRoot(
                    snapshot.Board,
                    snapshot.ToMove,
                    snapshot.Komi,
                    snapshot.Moves,
                    token);

                if (!token.IsCancellationRequested)
                {
                    DispatchGameEvaluation(() => ApplyRootEvaluation(version, root, token));
                }
            }

            if (snapshot.CostOrigin is { } origin && !token.IsCancellationRequested)
            {
                var cost = _gameAdvisor.EvaluateMoveCost(
                    origin.BoardBefore,
                    origin.ToMove,
                    origin.Komi,
                    origin.MovesBefore,
                    origin.Played,
                    token);

                if (!token.IsCancellationRequested)
                {
                    DispatchGameEvaluation(() => ApplyMoveCost(version, origin, cost, token));
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Отмена при смене позиции или выходе: результат больше не нужен.
        }
        catch (OutOfMemoryException exception)
        {
            AppLogMessages.GameEvaluationOutOfMemory(_log, exception.GetType().Name);
            DispatchGameEvaluation(() => ApplyGameEvaluationUnavailable(version, snapshot, null, markModelUnavailable: false, token));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            AppLogMessages.GameEvaluationFailed(_log, exception.GetType().Name);
            DispatchGameEvaluation(() => ApplyGameEvaluationUnavailable(version, snapshot, null, markModelUnavailable: false, token));
        }
        finally
        {
            FinishGameEvaluation(version, source);
        }
    }

    /// <summary>Загружает модель для размера доски в фоне; отказ — ожидаемый исход.</summary>
    /// <param name="snapshot">Снимок с размером доски и каталогом моделей.</param>
    /// <param name="token">Токен отмены.</param>
    /// <param name="error">Причина отказа без машинного пути.</param>
    /// <returns><c>true</c>, если модель загружена.</returns>
    private bool TryLoadGameModel(GameEvalSnapshot snapshot, CancellationToken token, out string? error)
    {
        error = null;
        var evaluator = _evaluator;
        var directory = snapshot.ModelsDirectory;

        if (evaluator is null || directory is null)
        {
            error = "модель не подключена";

            return false;
        }

        if (token.IsCancellationRequested)
        {
            error = PositionAdvisor.CancelledError;

            return false;
        }

        try
        {
            if (evaluator.LoadModelForBoardSize(snapshot.BoardSize, directory))
            {
                return true;
            }

            error = "загрузка вернула false";

            return false;
        }
        catch (OutOfMemoryException)
        {
            throw;
        }
        catch (Exception exception)
        {
            error = exception.GetType().Name;

            return false;
        }
    }

    /// <summary>Применяет оценку корня в потоке интерфейса, если запрос ещё актуален.</summary>
    /// <param name="version">Версия запроса.</param>
    /// <param name="result">Результат оценки.</param>
    /// <param name="token">Токен отмены.</param>
    private void ApplyRootEvaluation(int version, Result<RootEvaluation> result, CancellationToken token)
    {
        if (version != Volatile.Read(ref _gameEvalVersion) || token.IsCancellationRequested)
        {
            return;
        }

        _isGameEvaluating = false;

        if (result.IsSuccess)
        {
            _gameRootEvaluation = result.Value;
            _gameEvalFailure = false;

            if (_hintPending)
            {
                ShowHintForMove(result.Value.BestMove);
            }
        }
        else
        {
            _gameRootEvaluation = null;
            _gameEvalFailure = true;
            AppLogMessages.GameEvaluationFailed(_log, result.Error ?? "причина не указана");

            if (_hintPending)
            {
                _hintPending = false;
                _hintUnavailable = true;
            }
        }

        NotifyGameEvaluationChanged();
    }

    /// <summary>Применяет цену хода в потоке интерфейса, если запрос и ход ещё актуальны.</summary>
    /// <param name="version">Версия запроса.</param>
    /// <param name="origin">Снимок хода, для которого считалась цена.</param>
    /// <param name="result">Результат расчёта цены.</param>
    /// <param name="token">Токен отмены.</param>
    private void ApplyMoveCost(
        int version,
        PendingMoveCost origin,
        Result<MoveCost> result,
        CancellationToken token)
    {
        if (version != Volatile.Read(ref _gameEvalVersion) || token.IsCancellationRequested)
        {
            return;
        }

        if (!ReferenceEquals(_pendingMoveCost, origin))
        {
            return;
        }

        _pendingMoveCost = null;
        _isMoveCostEvaluating = false;

        if (result.IsSuccess && result.Value.IsAvailable)
        {
            _gameMoveCost = result.Value;
            _gameMoveCostFailed = false;
        }
        else
        {
            _gameMoveCost = null;
            _gameMoveCostFailed = true;

            if (!result.IsSuccess)
            {
                AppLogMessages.GameEvaluationFailed(_log, result.Error ?? "цена хода недоступна");
            }
        }

        NotifyGameEvaluationChanged();
    }

    /// <summary>Помечает оценку недоступной в потоке интерфейса (сбой модели или сети).</summary>
    /// <param name="version">Версия запроса.</param>
    /// <param name="snapshot">Снимок, для которого не удалась оценка.</param>
    /// <param name="error">Причина отказа загрузки модели или <c>null</c>.</param>
    /// <param name="markModelUnavailable">Запомнить ли пару «размер + каталог» недоступной.</param>
    /// <param name="token">Токен отмены.</param>
    private void ApplyGameEvaluationUnavailable(
        int version,
        GameEvalSnapshot snapshot,
        string? error,
        bool markModelUnavailable,
        CancellationToken token)
    {
        if (version != Volatile.Read(ref _gameEvalVersion) || token.IsCancellationRequested)
        {
            return;
        }

        _isGameEvaluating = false;
        _isMoveCostEvaluating = false;
        _isGameEvalJobRunning = false;
        _gameEvalFailure = true;
        _gameRootEvaluation = null;
        _gameMoveCost = null;
        _gameMoveCostFailed = _pendingMoveCost is not null;
        _pendingMoveCost = null;

        if (_hintPending)
        {
            _hintPending = false;
            _hintUnavailable = true;
        }

        if (markModelUnavailable && snapshot.ModelsDirectory is not null)
        {
            RememberModelUnavailable(snapshot.BoardSize, snapshot.ModelsDirectory, error ?? "оценка недоступна");
        }

        NotifyGameEvaluationChanged();
    }

    /// <summary>Отменяет текущий расчёт и сбрасывает всё состояние оценки и подсказки.</summary>
    /// <remarks>
    /// Вызывается из <see cref="NotifyAll"/> на каждом общем уведомлении, когда оценка невидима
    /// (до старта, во время жребия, после итога, при уходе с экрана). Если сбрасывать нечего,
    /// выходим сразу: иначе каждое уведомление брало замок и очищало кэш оценок впустую.
    /// </remarks>
    private void ResetGameEvaluation()
    {
        if (!HasGameEvaluationState())
        {
            return;
        }

        CancelGameEvaluationWork();
        _gameEvalPosition = null;
        _gameRootEvaluation = null;
        _gameEvalFailure = false;
        _pendingMoveCost = null;
        _gameMoveCost = null;
        _gameMoveCostFailed = false;
        ClearHintState();
        _gameAdvisor.ClearCache();
    }

    /// <summary>Есть ли что сбрасывать в состоянии оценки, цены или подсказки.</summary>
    /// <returns><c>true</c>, если есть активная работа или сохранённое состояние.</returns>
    private bool HasGameEvaluationState()
    {
        bool hasCancellation;

        lock (_gameEvalSync)
        {
            hasCancellation = _gameEvalCancellation is not null;
        }

        return hasCancellation
            || _isGameEvalJobRunning
            || _isGameEvaluating
            || _isMoveCostEvaluating
            || _gameEvalPosition is not null
            || _gameRootEvaluation is not null
            || _gameEvalFailure
            || _pendingMoveCost is not null
            || _gameMoveCost is not null
            || _gameMoveCostFailed
            || _hintPending
            || _hintShown
            || _hintUnavailable
            || _hintMove is not null
            || _hintPoint is not null;
    }

    /// <summary>Отменяет текущий фоновый расчёт: версия растёт, CTS отменяется, флаги снимаются.</summary>
    private void CancelGameEvaluationWork()
    {
        Interlocked.Increment(ref _gameEvalVersion);
        CancellationTokenSource? source;

        lock (_gameEvalSync)
        {
            source = _gameEvalCancellation;
            _gameEvalCancellation = null;

            if (source is not null)
            {
                source.Cancel();
            }
        }

        _isGameEvalJobRunning = false;
        _isGameEvaluating = false;
        _isMoveCostEvaluating = false;
    }

    /// <summary>Освобождает CTS завершённого расчёта и снимает признак работы, если запрос ещё актуален.</summary>
    /// <param name="version">Версия запроса.</param>
    /// <param name="source">Источник отмены этого расчёта.</param>
    private void FinishGameEvaluation(int version, CancellationTokenSource source)
    {
        lock (_gameEvalSync)
        {
            if (ReferenceEquals(_gameEvalCancellation, source))
            {
                _gameEvalCancellation = null;
            }

            source.Dispose();
        }

        DispatchGameEvaluation(() =>
        {
            if (Volatile.Read(ref _gameEvalVersion) != version)
            {
                return;
            }

            _isGameEvalJobRunning = false;

            if (_isGameEvaluating)
            {
                _isGameEvaluating = false;
            }

            if (_isMoveCostEvaluating)
            {
                _isMoveCostEvaluating = false;
            }
        });
    }

    /// <summary>Снимает неизменяемую подпись позиции для сравнения: та же ли это позиция.</summary>
    /// <returns>Позиция и её состояние.</returns>
    private GameEvalPosition CaptureGameEvalPosition() =>
        new(_game.Board, _game.ToMove, _game.MoveNumber, _game.Komi, _game.Moves.Count);

    /// <summary>Делает снимок доски с собственной копией истории суперко для фонового расчёта.</summary>
    /// <param name="board">Доска партии.</param>
    /// <returns>Копия доски, которую не меняют последующие ходы партии.</returns>
    /// <remarks>
    /// История суперко — общий изменяемый объект партии. Без копии сыгранный ход, уже попавший
    /// в историю партии после ответа ИИ, выглядел бы запрещённым повтором при расчёте цены хода.
    /// </remarks>
    private static Board SnapshotBoardForEvaluation(Board board) =>
        board.History is { } history
            ? board.WithHistory(history.CreateCopy())
            : board.WithoutHistory();

    /// <summary>Выполняет действие в потоке интерфейса, если модель создана с контекстом.</summary>
    /// <param name="action">Действие над состоянием модели.</param>
    /// <remarks>
    /// Захваченный контекст синхронизации — это контекст UI-потока; без контекста (тесты без окна)
    /// действие выполняется сразу, чтобы проверки были синхронными. Тот же приём, что в
    /// <see cref="ReviewViewModel"/> (D-129).
    /// </remarks>
    private void DispatchGameEvaluation(Action action)
    {
        if (_gameEvalUiContext is null || ReferenceEquals(SynchronizationContext.Current, _gameEvalUiContext))
        {
            RunGameEvaluationAction(action);

            return;
        }

        _gameEvalUiContext.Post(state => RunGameEvaluationAction((Action)state!), action);
    }

    /// <summary>Выполняет публикацию результата оценки, не роняя UI-поток ошибкой действия.</summary>
    /// <param name="action">Действие над состоянием модели.</param>
    private void RunGameEvaluationAction(Action action)
    {
        try
        {
            // Применение результата и рассылка уведомлений идут под общим замком: публикация
            // из фонового потока не должна пересекаться с NotifyAll на потоке экрана.
            lock (_stateChangeGate)
            {
                action();
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogGameEvaluationActionFailed(_log, exception.GetType().Name);
        }
    }

    /// <summary>Сообщает виду о смене оценки, цены или подсказки и пакетном состоянии.</summary>
    private void NotifyGameEvaluationChanged()
    {
        // Пакет свойств оценки и StateChanged рассылаются под общим замком уведомлений: так
        // рассылка из фонового потока не пересекается с NotifyAll на потоке экрана.
        lock (_stateChangeGate)
        {
            foreach (var name in GameEvaluationPropertyNames)
            {
                try
                {
                    OnPropertyChanged(name);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    LogGameEvaluationNotificationFailed(_log, exception.GetType().Name);
                }
            }

            try
            {
                NotifyStateChanged();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogGameEvaluationNotificationFailed(_log, exception.GetType().Name);
            }
        }
    }

    /// <summary>Неизменяемая подпись позиции для оценки.</summary>
    /// <param name="Board">Доска позиции (сама неизменяема).</param>
    /// <param name="ToMove">Цвет, который ходит.</param>
    /// <param name="MoveNumber">Номер последнего хода.</param>
    /// <param name="Komi">Коми партии.</param>
    /// <param name="MoveCount">Число ходов в истории.</param>
    private readonly record struct GameEvalPosition(
        Board Board,
        StoneColor ToMove,
        int MoveNumber,
        Komi Komi,
        int MoveCount);

    /// <summary>Неизменяемый снимок для фонового расчёта оценки и цены хода.</summary>
    /// <param name="Board">Позиция.</param>
    /// <param name="ToMove">Цвет, который ходит.</param>
    /// <param name="Komi">Коми партии.</param>
    /// <param name="Moves">Копия истории ходов.</param>
    /// <param name="BoardSize">Сторона доски.</param>
    /// <param name="ModelsDirectory">Каталог моделей на момент запуска.</param>
    /// <param name="IncludeRoot">Считать ли корневую оценку.</param>
    /// <param name="CostOrigin">Снимок хода игрока для цены или <c>null</c>.</param>
    private sealed record GameEvalSnapshot(
        Board Board,
        StoneColor ToMove,
        Komi Komi,
        IReadOnlyList<Move> Moves,
        int BoardSize,
        string? ModelsDirectory,
        bool IncludeRoot,
        PendingMoveCost? CostOrigin);

    /// <summary>Снимок позиции до хода игрока для расчёта цены хода после ответа ИИ.</summary>
    /// <param name="BoardBefore">Доска до хода.</param>
    /// <param name="ToMove">Цвет, сделавший ход.</param>
    /// <param name="Komi">Коми партии.</param>
    /// <param name="MovesBefore">История ходов до хода.</param>
    /// <param name="Played">Сыгранный ход.</param>
    private sealed record PendingMoveCost(
        Board BoardBefore,
        StoneColor ToMove,
        Komi Komi,
        IReadOnlyList<Move> MovesBefore,
        Move Played);
}

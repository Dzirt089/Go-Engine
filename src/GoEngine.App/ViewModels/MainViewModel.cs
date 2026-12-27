using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.Core;
using GoEngine.Multiplayer;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.ViewModels;

/// <summary>Состояние партии для окна: доска, панель статуса и ход AI.</summary>
/// <remarks>
/// Модель представления ничего не рисует и не знает про Avalonia: она показывает данные
/// <see cref="GameState"/> строками и играет за AI. Все правила (легальность хода, завершение
/// партии, подсчёт) выполняет <c>Core</c>, выбор хода — <c>AI</c>.
/// Ход AI считается в фоне. Синхронные <see cref="PlayMove"/> и <see cref="Pass"/> считают его
/// на месте и остаются для тестов, загрузки партии и смены настроек; интерфейс пользуется
/// <see cref="PlayMoveAsync"/> и <see cref="PassAsync"/>. Причина: синхронный поиск блокировал поток
/// интерфейса на время раздумий (на уровне с сетью — больше секунды), поэтому ход игрока появлялся
/// на доске одновременно с ответом соперника, а анимация успевала закончиться до первой отрисовки.
/// Отмена не прерывает уже начатый поиск, но его результат не применяется (см. <see cref="CancelThinking"/>).
/// </remarks>
public sealed partial class MainViewModel : INotifyPropertyChanged
{
    private readonly Random _random;
    private readonly IPositionEvaluator? _evaluator;
    private readonly IReadOnlySet<int> _modelSizes;

    /// <summary>Пары «размер доски + каталог», для которых модель уже не загрузилась.</summary>
    /// <remarks>
    /// Наличие файла ещё не значит, что модель загрузится: повреждённый файл должен откатывать
    /// уровень после отказа, а не давать <see cref="DomainException"/> на каждом ходу. Каталог
    /// входит в ключ: тесты и переезд могут поменять его в живом процессе, и для нового каталога
    /// модель снова проверяется ходом. Успешная загрузка не кэшируется: проверка наличия модели
    /// обязана оставаться дешёвой и не запускать ONNX-сессию из геттеров интерфейса.
    /// </remarks>
    private readonly HashSet<(int Size, string Directory)> _unavailableModels = [];

    /// <summary>Пары «размер доски + каталог», для которых модель уже загружена.</summary>
    /// <remarks>
    /// Успешная загрузка запоминается только после фактического вызова
    /// <see cref="IPositionEvaluator.LoadModelForBoardSize"/> (ход ИИ или оценка позиции):
    /// геттеры интерфейса обязаны оставаться дешёвыми и не запускать ONNX-сессию (W3/W6).
    /// Повторный вызов загрузки для той же пары не нужен и считался бы лишним обращением к сети.
    /// </remarks>
    private readonly HashSet<(int Size, string Directory)> _loadedModels = [];

    /// <summary>Замок кэша недоступности модели: его читают вид и расчёт хода.</summary>
    private readonly object _modelGate = new();

    /// <summary>Логгер партии: по нему после сбоя видно, что происходило перед ним.</summary>
    private readonly ILogger _log;
    /// <summary>Первый символ координатной буквы SGF.</summary>
    private const char FirstCoordinateLetter = 'a';

    /// <summary>Результат победы чёрных сдачей соперника (<c>B+R</c>).</summary>
    private const string BlackWinByResign = "B+R";

    /// <summary>Результат победы белых сдачей соперника (<c>W+R</c>).</summary>
    private const string WhiteWinByResign = "W+R";

    /// <summary>Пометка предварительного счёта: партия идёт, позиция недоиграна.</summary>
    private const string ProvisionalInGame =
        "Счёт пока примерный: партия идёт, числа изменятся.";

    /// <summary>Пометка непринятого счёта: партия закрыта, но позиция явно недоиграна.</summary>
    /// <remarks>
    /// Счёт не называется окончательным, пока одна сторона не поставила ни одного камня:
    /// на почти пустой доске наивный подсчёт отдаёт всю её одному цвету, и игрок видит
    /// «0 : 85.5» вместо честного «0 : коми» (N2 отчёта QA 2026-10-17).
    /// </remarks>
    internal const string UnfinishedScoreNotice =
        "Партия недоиграна: отметьте мёртвые камни или доиграйте — счёт не принят.";

    /// <summary>Итог закрытой, но недоигранной партии словами.</summary>
    /// <remarks>Победитель не называется: счёт не принят, и называть его не по чему.</remarks>
    internal const string UnfinishedOutcome = "Счёт не принят";

    private GameState _game;
    private AppSettings _settings;

    /// <summary>Фактический цвет игрока в текущей партии с ИИ или с другом.</summary>
    /// <remarks>
    /// В настройках может храниться выбор «Случайный»: этот цвет выпадает при розыгрыше и остаётся
    /// на всю партию, а настройки продолжают хранить «Случайный» для следующих партий.
    /// </remarks>
    private StoneColor _gamePlayerColor;

    /// <summary>Свойства корня загруженного дерева SGF или <c>null</c>, если партия начата заново.</summary>
    /// <remarks>
    /// Нужны сохранению: <see cref="SgfGame"/> не хранит фору, очередь и служебные свойства,
    /// поэтому загруженная из дерева партия пишется обратно деревом (регрессия ревью T-086).
    /// Ходы корня <c>B</c>/<c>W</c> не запоминаются: они уже есть в <see cref="GameState.Moves"/>.
    /// </remarks>
    private IReadOnlyList<SgfProperty>? _loadedRootProperties;

    /// <summary>Разметка территории показана: по умолчанию нет — доска чистая.</summary>
    /// <remarks>
    /// Крестики мёртвых групп и знаки территории рисуются только по кнопке (D-071): игрок сказал,
    /// что пиктограммы поверх камней мешают смотреть партию. По умолчанию доска чистая, а числа
    /// (счёт, пленные, территория, камни) считаются и показываются всегда — оценка позиции
    /// нажатий не требует, нажатий требует только картинка.
    /// </remarks>
    private bool _showTerritory;

    /// <summary>Часы партии: считают время, пока партия идёт, и замирают на паузе.</summary>
    private readonly GameClock _clock;

    /// <summary>Хранилище истории партий; <c>null</c> — не записывать (проверки без хранилища).</summary>
    private readonly GameHistoryStore? _historyStore;

    // Поле _activeGameStore объявлено в MainViewModel.ActiveGame.cs: там же сохранение и продолжение.

    /// <summary>Партия идёт с другом за одним устройством: ИИ за соперника не ходит.</summary>
    private bool _localFriendMode;

    /// <summary>Завершённая партия уже записана в историю: повторный итог не дублирует запись.</summary>
    private bool _finishedGameRecorded;

    /// <summary>Партия начата: время идёт или стоит на паузе.</summary>
    /// <remarks>
    /// Отдельно от состояния самой партии: свежезапущенное приложение и «Отменить партию» дают
    /// партию, которая ещё не начата, — время в ней не считается. Смена настроек, загрузка SGF
    /// и первый ход игрока, наоборот, означают игру: часы идут с этого мгновения.
    /// </remarks>
    private bool _gameStarted;

    /// <summary>Согласование подсчёта: пометки мёртвых групп и итог партии.</summary>
    /// <remarks>
    /// Пометки относятся к конкретной позиции, а не к партии вообще: любое изменение партии
    /// (ход, отмена, возврат, загрузка) начинает согласование заново — это делает
    /// <see cref="ScoringState.Sync"/>. Мёртвые камни не снимаются с доски молча: их помечает
    /// перебор <see cref="Endgame.ProposeDead(Board)"/> или игрок кликом. Пометки, счётчик ревизии,
    /// счётчик предложений и подтверждённый итог живут в службе: панель партии только читает их.
    /// </remarks>
    private readonly ScoringState _scoring;

    /// <summary>Отмена текущего поиска хода соперника: результат отменённого поиска не применяется.</summary>
    private CancellationTokenSource? _aiCancellation;

    /// <summary>Поиск сериализуется: <see cref="Random"/> не потокобезопасен, и двух «раздумий» быть не должно.</summary>
    private readonly object _aiLock = new();

    /// <summary>Состояние одного работника ИИ: заявка, поколение и признак работы цикла.</summary>
    private readonly object _aiGate = new();

    /// <summary>Поколение заявки ИИ: растёт при каждой новой заявке и отмене.</summary>
    private int _aiGeneration;

    /// <summary>Текущая заявка на ход соперника или <c>null</c>, если работник свободен.</summary>
    private AiRequest? _aiRequest;

    /// <summary>Цикл работника ИИ уже запущен: второй цикл не создаётся.</summary>
    private bool _aiWorkerRunning;

    /// <summary>Поиск хода соперника идёт прямо сейчас.</summary>
    private bool _isThinking;

    /// <summary>Кэш итога партии: один расчёт до следующего изменения состояния.</summary>
    private FinalScore? _cachedScore;

    /// <summary>Сколько раз итог партии действительно считался (для проверок кэша).</summary>
    private int _scoreCalculationCount;

    /// <summary>Победитель по способу завершения посчитан для текущего состояния.</summary>
    private bool _decisiveWinnerCached;

    /// <summary>Кэш победителя по способу завершения (сдача, лимит ходов).</summary>
    private StoneColor? _decisiveWinnerCache;

    /// <summary>Серийный номер сделанных ходов для анимации и звука вида.</summary>
    private int _moveRevision;

    /// <summary>Сообщение об отказе соперника сделать ход; <c>null</c> — отказа не было.</summary>
    /// <remarks>
    /// Отказ нейросети или нарушение инварианта AI раньше терялся в fire-and-forget задаче:
    /// партия оставалась на ходе соперника без объяснения. Теперь причина показывается игроку,
    /// а соперник делает безопасный пас, чтобы ход вернулся игроку.
    /// </remarks>
    private string? _aiErrorMessage;

    /// <summary>Подписи уровней. Список хранится полем намеренно: подмена <c>ItemsSource</c>
    /// на новом экземпляре заставляет список выбора сбросить выбранный индекс и вернуть его
    /// в модель представления — из-за этого партия начиналась не с выбранным уровнем.</summary>
    private IReadOnlyList<string> _levelLabels = [];

    /// <summary>Создаёт модель представления по настройкам.</summary>
    /// <param name="settings">Настройки партии.</param>
    /// <param name="random">Источник случайности для AI; в тестах — с фиксированным seed.</param>
    /// <param name="evaluator">Оценка позиции нейросетью; <c>null</c> — игра без сети.</param>
    /// <param name="modelSizes">Стороны доски, для которых есть модель; <c>null</c> — моделей нет.</param>
    /// <param name="time">Источник времени для часов партии; <c>null</c> — часы приложения.</param>
    /// <param name="networkOptions">Настройки сетевой партии; <c>null</c> — значения по умолчанию.</param>
    /// <param name="logger">Логгер модели; <c>null</c> — логгер приложения.</param>
    /// <param name="history">Хранилище истории партий; <c>null</c> — не записывать партии (проверки без хранилища).</param>
    /// <param name="activeGame">Хранилище снимка незавершённой партии; <c>null</c> — не сохранять и не читать (проверки без хранилища).</param>
    public MainViewModel(
        AppSettings settings,
        Random random,
        IPositionEvaluator? evaluator = null,
        IReadOnlySet<int>? modelSizes = null,
        TimeProvider? time = null,
        MultiplayerOptions? networkOptions = null,
        ILogger<MainViewModel>? logger = null,
        GameHistoryStore? history = null,
        ActiveGameStore? activeGame = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);

        _log = logger ?? AppLog.For<MainViewModel>();
        _historyStore = history;
        _activeGameStore = activeGame;
        _settings = settings;
        _gamePlayerColor = settings.ToPlayerColor();
        _random = random;
        _timeProvider = time ?? AppLog.Time;
        _networkOptions = networkOptions ?? new MultiplayerOptions { TimeProvider = _timeProvider };
        _evaluator = evaluator;
        _modelSizes = modelSizes ?? new HashSet<int>();
        _gameEvalUiContext = SynchronizationContext.Current;
        _gameAdvisor = new PositionAdvisor(evaluator);
        _game = CreateGame(settings);

        // Согласование подсчёта заводится вместе с партией: позиция нужна ему сразу, иначе счёт,
        // территория и пленные не ответили бы до первого хода. Итог по мёртвым считает партия —
        // пленных и коми знает она, а не служба согласования.
        // Согласование считает мёртвых для любой позиции: оценка постоянная (D-070).
        _scoring = new ScoringState(
            _game.Board,
            _game.Status,
            ScoreOf);
        _scoring.Changed += OnDeadChanged;

        // Часы создаются до первого хода соперника: партия ещё не начата, и время не идёт.
        _clock = new GameClock(time);
        _clock.Changed += OnClockChanged;

        RefreshLabels();
        LogNewGame();

        // AI не начинает партию из конструктора: приложение открывается на Home, и если
        // сохранён цвет «белые», ход соперника появлялся бы ещё до выбора режима.
        // Первый ход/старт партии запускает AI явно (PlayAiTurnAsync/StartGameAsync).
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Пакет изменений состояния партии завершён.</summary>
    /// <remarks>
    /// Поднимается один раз в конце <see cref="NotifyAll"/> и <see cref="NotifyScoringChanged"/>,
    /// а также после пакетной смены сетевых сообщений. Вид пересобирает панель по этому событию,
    /// а не на каждое из десятков свойств: иначе один ход вызывал десятки полных пересборок.
    /// </remarks>
    public event EventHandler? StateChanged;

    /// <summary>Текущая позиция.</summary>
    public Board Board => _game.Board;

    /// <summary>Точка последнего хода или <c>null</c>, если ходов ещё не было.</summary>
    public Point? LastMove
    {
        get
        {
            var last = _game.Moves.LastOrDefault(move => move.Type == MoveType.Play);

            return last.IsNone ? null : last.Point;
        }
    }

    /// <summary>Кто ходит: «Чёрные» или «Белые».</summary>
    public string ToMove => StoneColorLabels.Label(_game.ToMove);

    /// <summary>Очередь хода за чёрными.</summary>
    /// <remarks>Типизированный признак для вида: без сравнения локализованной подписи очереди.</remarks>
    public bool IsBlackTurn => _game.ToMove == StoneColor.Black;

    /// <summary>Партия идёт: не завершена пасами, сдачей, лимитом ходов или согласием.</summary>
    /// <remarks>Типизированный признак для вида: без сравнения строки состояния с «Идёт».</remarks>
    public bool IsGameInProgress => _game.Status == GameStatus.InProgress;

    /// <summary>Цвет стороны, которая сейчас ходит: им рисуется камень в руке, или <c>null</c>, если ход недоступен.</summary>
    /// <remarks>
    /// В сетевой партии, пока ход не мой, на паузе и после итога партии камень в руке
    /// не показывается: свойство отдаёт <c>null</c>, и доска не начинает перетаскивание.
    /// <see cref="StoneColor.Empty"/> для этого не используется — это цвет пустой точки доски (A6).
    /// </remarks>
    public StoneColor? ToMoveColor
    {
        get
        {
            if (!CanPlayMove || HasOutcome)
            {
                return null;
            }

            return _game.ToMove;
        }
    }

    /// <summary>Номер последнего хода.</summary>
    public string MoveNumber => _game.MoveNumber.ToString(CultureInfo.InvariantCulture);

    /// <summary>Пилюля хода в верхней полосе: «Ход 42 · Чёрные».</summary>
    /// <remarks>На спине жребия цвет ещё не выпал — остаётся только номер хода.</remarks>
    public string TurnPillText => IsAiColorDrawSpin ? $"Ход {MoveNumber}" : $"Ход {MoveNumber} · {ToMove}";

    /// <summary>Номер хода в карточке хода: «Ход 42».</summary>
    public string TurnNumberText => $"Ход {MoveNumber}";

    /// <summary>Крупный заголовок карточки хода: номер хода или признак конца партии.</summary>
    public string TurnHeadline => HasOutcome ? Views.GameStatusLines.FinishedMark : TurnNumberText;

    /// <summary>Надзаголовок карточки хода: тип партии прописными, как в макете.</summary>
    public string TurnEyebrowText => IsNetworkGame ? "ПАРТИЯ С ДРУГОМ" : "ПАРТИЯ С ИИ";

    /// <summary>Строка очереди хода в карточке хода: «● Чёрные ходят».</summary>
    public string TurnLineText
    {
        get
        {
            if (IsAiColorDrawSpin)
            {
                return "Розыгрыш цвета";
            }

            if (HasOutcome)
            {
                return Views.GameStatusLines.FinishedLine(true, Outcome);
            }

            if (IsGamePaused)
            {
                return "● Пауза";
            }

            return $"● {ToMove} ходят";
        }
    }

    /// <summary>Строка счёта чёрных в карточке счёта: «Чёрные — 4 пленных · 32 территории».</summary>
    /// <remarks>На спине жребия счёт ещё не показывается: цвет сторон не выпал.</remarks>
    public string BlackScoreText
    {
        get
        {
            if (IsAiColorDrawSpin)
            {
                return string.Empty;
            }

            var score = CurrentScore;

            return Views.GameStatusLines.ScoreRow("Чёрные", score.BlackPrisoners, score.BlackTerritory);
        }
    }

    /// <summary>Строка счёта белых в карточке счёта: «Белые — 2 пленных · 28 территории».</summary>
    /// <remarks>На спине жребия счёт ещё не показывается: цвет сторон не выпал.</remarks>
    public string WhiteScoreText
    {
        get
        {
            if (IsAiColorDrawSpin)
            {
                return string.Empty;
            }

            var score = CurrentScore;

            return Views.GameStatusLines.ScoreRow("Белые", score.WhitePrisoners, score.WhiteTerritory);
        }
    }

    /// <summary>Строка чёрных в карточке счёта выделена: сейчас ход чёрных.</summary>
    public bool IsBlackTurnActive => !HasOutcome && !IsAiColorDrawSpin && IsBlackTurn;

    /// <summary>Строка белых в карточке счёта выделена: сейчас ход белых.</summary>
    public bool IsWhiteTurnActive => !HasOutcome && !IsAiColorDrawSpin && !IsBlackTurn;

    /// <summary>Подпись параметров партии под карточкой действий: «9×9 · коми 5,5 · японская система».</summary>
    public string GameMetaText =>
        $"{BoardSizes.Label(_settings.ToBoardSize())} · коми {KomiText} · {ScoringSystemText}";

    /// <summary>Короткая подпись параметров в верхней полосе: «Вы: Ч · ИИ: Б · Коми 5,5 · 9×9».</summary>
    /// <remarks>Цвета сторон добавляются только в партии с ИИ: в сети у своих подписей свой язык.</remarks>
    public string TopMetaText => ShowsSideColors
        ? $"{SidesColorShortText} · Коми {KomiText} · {BoardSizes.Label(_settings.ToBoardSize())}"
        : $"Коми {KomiText} · {BoardSizes.Label(_settings.ToBoardSize())}";

    /// <summary>Первая строка телефонной карточки статуса: «Ход 42 · Чёрные · 12:48».</summary>
    public string MobileStatusLine
    {
        get
        {
            if (IsAiColorDrawSpin)
            {
                return $"Ход {MoveNumber}";
            }

            if (HasOutcome)
            {
                // После итога победитель назван во второй строке (FinalLine): первая строка
                // только сообщает, что партия окончена, и не дублирует исход.
                return Views.GameStatusLines.FinishedMark;
            }

            // В сетевой партии часы ИИ не идут: время хода показывает таймер в сети,
            // и второй таймер в карточке только путал бы (R-010).
            return IsNetworkGame
                ? $"Ход {MoveNumber} · {ToMove}"
                : $"Ход {MoveNumber} · {ToMove} · {ClockShortDisplay}";
        }
    }

    /// <summary>Вторая строка телефонной карточки статуса: «Коми 5,5 · 9×9 · Чёрные +4».</summary>
    public string MobileStatusSecondLine
    {
        get
        {
            if (IsAiColorDrawSpin)
            {
                return $"Коми {KomiText} · {BoardSizes.Label(_settings.ToBoardSize())}";
            }

            if (HasOutcome)
            {
                return Views.GameStatusLines.FinalLine(true, NeedsScoreConfirmation, Outcome, Status);
            }

            return $"Коми {KomiText} · {BoardSizes.Label(_settings.ToBoardSize())} · {LeadText}";
        }
    }

    /// <summary>Коми с запятой по-русски: «5,5».</summary>
    private string KomiText => NumberText(_game.Komi.Value);

    /// <summary>Название системы подсчёта словами.</summary>
    private string ScoringSystemText => ScoringRule == Core.ScoringRule.Chinese ? "китайская система" : "японская система";

    /// <summary>Чья сторона ведёт по текущей оценке: «Чёрные +4» или «Ничья».</summary>
    private string LeadText
    {
        get
        {
            var score = CurrentScore;
            var margin = Margin;

            if (score.Winner == StoneColor.Empty || margin <= 0)
            {
                return "Ничья";
            }

            var side = score.Winner == StoneColor.Black ? "Чёрные" : "Белые";

            return $"{side} +{NumberText(margin)}";
        }
    }

    /// <summary>Число для интерфейса: дробная часть через запятую, лишние нули не показываются.</summary>
    /// <param name="value">Число.</param>
    /// <returns>Например, «5,5» или «4».</returns>
    private static string NumberText(double value) =>
        value.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Серийный номер фактически сделанных ходов: растёт только в <c>TryPlay</c>.</summary>
    /// <remarks>
    /// Вид анимирует камень и играет звук только по этому номеру, а не по <see cref="LastMove"/>:
    /// <see cref="NotifyAll"/> поднимает <see cref="LastMove"/> и после отмены, возврата, новой партии
    /// и загрузки SGF, когда хода на самом деле не было. Номер не сбрасывается между партиями:
    /// новая партия не должна выглядеть новым ходом.
    /// </remarks>
    public int MoveRevision => _moveRevision;

    /// <summary>Коми партии.</summary>
    public string Komi => _game.Komi.ToString();

    /// <summary>Перевес победителя без знака: «7.5» или «0» при ровном счёте.</summary>
    /// <remarks>
    /// Берётся та же величина, что называет победителя (<see cref="FinalScore.TerritoryWinner"/>
    /// или <see cref="FinalScore.AreaWinner"/>): иначе баннер спорил бы со строкой счёта.
    /// </remarks>
    public double Margin
    {
        get
        {
            var score = CurrentScore;

            return ScoringRule == Core.ScoringRule.Chinese ? score.AreaMargin : score.TerritoryMargin;
        }
    }

    /// <summary>Текущие настройки партии — один источник значений для панели и экрана настроек.</summary>
    /// <remarks>
    /// Из них панель берёт уровень соперника, коми, цвет игрока и размер доски, их же обязан
    /// показать экран настроек при открытии. До этого свойства настройки жили тремя копиями
    /// (модель, вид партии, настольное окно) и обновлялись каждая сама по себе, поэтому диалог
    /// показывал «25 кю», когда панель играла «10 кю» (регрессия 2026-10-03 «не синхронизирован
    /// уровень AI»). Снимок отдаётся как есть: настройки — неизменяемая запись.
    /// </remarks>
    public AppSettings Settings => _settings;

    /// <summary>Материал доски: авто по теме, тёплый кедр или обсидиан и нефрит.</summary>
    /// <remarks>
    /// Оформление доски, а не свойство позиции: смена материала не пересоздаёт партию,
    /// а только перерисовывает доску. Хранится в настройках и переживает смену доски и загрузку SGF.
    /// </remarks>
    public GoEngine.App.Rendering.BoardMaterial BoardMaterial => _settings.ToBoardMaterial();

    /// <summary>Система подсчёта партии: японская (основная) или китайская.</summary>
    /// <remarks>
    /// Смена системы партию не пересоздаёт: она выбирает, по какой из двух посчитанных величин
    /// называется победитель. Обе величины Core считает всегда, поэтому переключение мгновенно
    /// и не может разойтись с разбором в <see cref="ScoreDetail"/>. Экран настроек пишет сюда же:
    /// так выбранная система попадает и в файл настроек, и в текущую партию.
    /// </remarks>
    public Core.ScoringRule ScoringRule
    {
        get => _settings.ToScoringRule();
        set
        {
            var rule = value ?? Core.ScoringRule.Japanese;

            if (rule == _settings.ToScoringRule())
            {
                return;
            }

            _settings = _settings with { ScoringRule = rule.Name };

            // Итог считается по системе из настроек: подтверждённого снимка нет, поэтому
            // переключение сразу называет победителя по новой системе (D-070).
            // Пересчёт полный, включая мёртвые группы: иначе завершённая партия оставалась
            // со счётом прежней системы (находка QA-дан5 2026-10-17).
            _scoring.Sync(_game.Board, _game.Status);
            InvalidateScoreCache();
            NotifyAll();
        }
    }

    /// <summary>Справка о подсчёте: системы, из чего складываются очки и какое коми типично в РФ.</summary>
    /// <remarks>
    /// Показывается рядом с выбором системы на экране настроек. Коми правилами не задаётся —
    /// его определяет регламент встречи, поэтому в справке названо типичное турнирное значение,
    /// а не выдуманное правило.
    /// </remarks>
    public string ScoringHint =>
        "Японская система (основная): очки = территория + пленные + камни, снятые как мёртвые, плюс коми белым. "
        + "Китайская система (показывается рядом): очки = свои камни на доске + территория, пленные не считаются. "
        + "Территория в обеих системах считается по доске без мёртвых камней. "
        + "Коми задаёт регламент встречи: в турнирах РФ на 19×19 типично 6,5.";

    /// <summary>Партия явно недоиграна: одна из сторон не поставила ни одного камня.</summary>
    /// <remarks>
    /// <para>
    /// Пока сторона не играла, пустые области граничат только с камнями соперника, и подсчёт
    /// территории отдаёт ей всю доску. Это не территория по правилам, а признак того, что
    /// партия не доиграна: территорию образуют окружённые области, а не пустое поле с одним
    /// камнем (<c>GO_RULES.md</c>, п. 9).
    /// </para>
    /// <para>
    /// Проверяется по истории ходов, а не по доске: снятые камни — законная часть партии,
    /// и сторона, все камни которой сняты, всё равно играла. Свойство считается на месте:
    /// история меняется вместе с позицией, а панель читает его на каждое изменение.
    /// </para>
    /// </remarks>
    public bool IsPositionUnfinished =>
        !HasPlayed(StoneColor.Black) || !HasPlayed(StoneColor.White);

    /// <summary>Счёт партии не принят: партия закрыта, но позиция явно недоиграна.</summary>
    /// <remarks>
    /// В этом состоянии победитель не называется, счёт показывается без территории (только
    /// пленные и коми), а игроку предлагается доиграть партию
    /// (<see cref="ResumeFinishedGame"/>). Иначе первый же «доигранный» конец на почти пустой
    /// доске выглядел бы ошибкой подсчёта (N2 отчёта QA 2026-10-17).
    /// </remarks>
    public bool NeedsScoreConfirmation =>
        IsPositionUnfinished
        && (_game.Status == GameStatus.FinishedByTwoPasses
            || _game.Status == GameStatus.FinishedByAgreement);

    /// <summary>Счёт партии строкой по основной системе: предварительный или окончательный.</summary>
    /// <remarks>
    /// Пока партия идёт, счёт предварительный: он считается по доске без помеченных мёртвых,
    /// поэтому пометка программы сразу видна в числе. Как только партия закончена, число —
    /// окончательный итог: подтверждать его не нужно (D-070). Исключение — явно недоигранная
    /// позиция: её счёт показывается без территории и окончательным не называется.
    /// </remarks>
    public string Score => CurrentScore.ToString();

    /// <summary>Разбор счёта: откуда взялось каждое число, по обеим системам и по мёртвым.</summary>
    /// <remarks>
    /// <para>
    /// Строка отвечает на вопрос «откуда что посчиталось»: у японской величины названы территория,
    /// пленные и коми, у китайской — камни, территория и коми, отдельной строкой — мёртвые группы
    /// и нейтральные точки. Числа берутся из того же итога, что и строка счёта
    /// (<see cref="CurrentScore"/>): второго подсчёта в проекте нет, разойтись им нечем.
    /// </para>
    /// <para>
    /// Пока партия идёт, счёт предварительный: позиция недоиграна (дамэ не заполнены), и числа
    /// ещё изменятся. Об этом говорит первая строка разбора — без неё игрок принимает счёт
    /// середины партии за окончательный (жалоба пользователя 2026-10-02).
    /// </para>
    /// <para>
    /// Мёртвые называются так, как они попадают в счёт: снятые белые камни — пленные чёрных.
    /// Нейтральные точки названы затем, что они не засчитаны никому, и без них сумма не сходится
    /// с площадью доски.
    /// </para>
    /// </remarks>
    public string ScoreDetail
    {
        get
        {
            var score = CurrentScore;
            List<string> lines = [];

            if (NeedsScoreConfirmation)
            {
                // Позиция закрыта, но не доиграна: счёт не принят, и территория в нём
                // не засчитана. Без этой строки игрок принял бы «0 : 5.5» за окончательный
                // итог партии (N2 отчёта QA 2026-10-17).
                lines.Add(UnfinishedScoreNotice);
            }
            else if (_game.Status == GameStatus.InProgress)
            {
                lines.Add(ProvisionalInGame);
            }

            lines.Add(ScoreJapanese);
            lines.Add(ScoreChinese);
            lines.Add(ScoreDeadGroups);

            return string.Join(Environment.NewLine, lines);
        }
    }

    /// <summary>Японская система: очки = территория + пленные + снятые как мёртвые, белым ещё коми.</summary>
    /// <remarks>
    /// Величины называются отдельными строками: раньше все три шли одним куском текста, и игрок
    /// читал «стену», в которой японская и китайская величины сливались (жалоба пользователя
    /// 2026-10-11). Каждую строку вид показывает своим блоком.
    /// </remarks>
    public string ScoreJapanese => JapaneseLine(CurrentScore);

    /// <summary>Китайская система: очки = свои камни на доске + территория, пленные не считаются.</summary>
    public string ScoreChinese => ChineseLine(CurrentScore);

    /// <summary>Мёртвые группы и нейтральные точки: что снято и что не засчитано никому.</summary>
    public string ScoreDeadGroups => DeadLine(CurrentScore);

    /// <summary>Состояние партии словами.</summary>
    public string Status => _game.Status switch
    {
        var status when status == GameStatus.FinishedByTwoPasses => "Завершена двумя пасами",
        var status when status == GameStatus.FinishedByResign => "Завершена сдачей",
        var status when status == GameStatus.FinishedByMoveLimit => "Завершена по лимиту ходов",
        var status when status == GameStatus.FinishedByAgreement => "Завершена по согласию сторон",
        _ => "Идёт"
    };

    /// <summary>Камни, снятые последним ходом.</summary>
    public IReadOnlyList<Point> LastCaptured => _game.Board.CapturedStones;

    /// <summary>Цвет снятых камней: это цвет соперника сделавшего ход.</summary>
    public StoneColor LastCapturedColor => LastCaptured.Count == 0 ? StoneColor.Empty : _game.ToMove;

    /// <summary>Ранг фактического уровня словами: «20 кю» или «5 дан».</summary>
    /// <remarks>
    /// Только ранг: по этой строке проверяют себя режимы приложения (<c>--state</c>, <c>--e2e</c>).
    /// Показывается фактический уровень <see cref="EffectiveLevel"/>: сохранённая ступень
    /// с обязательной сетью без модели для доски откатывается на 10 кю.
    /// Движок и бюджет называет <see cref="LevelDescription"/>.
    /// </remarks>
    public string Level => LevelChooser.Rank(EffectiveLevel());

    /// <summary>Уровень и движок одной строкой: «5 дан · нейросеть 9×9» или «20 кю · перебор».</summary>
    /// <remarks>
    /// Подпись собирает <see cref="LevelChooser.Describe"/>: движок называется фактический —
    /// тот, который сядет играть на этой доске, — а ранги откалиброваны под доску и модель
    /// (T-088, D-163; без модели это перебор и номинальная подпись — D-043, D-048).
    /// Ни аббревиатур, ни служебных чисел в подписи нет: игроку они ничего не объясняют.
    /// Своей копии слов про движок у модели представления нет: раньше здесь жило второе
    /// свойство <c>Engine</c>, и оно единственное во всём интерфейсе продолжало говорить
    /// «MCTS без сети».
    /// </remarks>
    public string LevelDescription =>
        LevelChooser.Describe(EffectiveLevel(), _settings.ToBoardSize(), HasModelFor(_settings.ToBoardSize()));

    /// <summary>Сохранённый уровень настроек партии: с ним сравнивает выбор <see cref="SelectedLevelIndex"/>.</summary>
    /// <remarks>
    /// Может отличаться от фактического <see cref="EffectiveLevel"/>, если для выбранной доски
    /// нет модели: сохранённый выбор остаётся, чтобы вернуть его при смене доски, а играет
    /// партия фактическим уровнем.
    /// </remarks>
    public DifficultyLevel CurrentLevel => _settings.ToDifficultyLevel();

    /// <summary>Цвет игрока словами: фактический цвет текущей партии.</summary>
    /// <remarks>
    /// После розыгрыша случайного цвета это выпавшая сторона, а не подстановка из настроек.
    /// Пока жребий ещё не показал исход, цвет не назван — «—».
    /// </remarks>
    public string PlayerColor => SideColorsRevealed ? StoneColorLabels.Label(PlayerSideColor) : EvaluationTexts.NoValueMark;

    /// <summary>Игрок играет чёрными в текущей партии.</summary>
    public bool IsPlayerBlack => PlayerSideColor == StoneColor.Black;

    /// <summary>Игрок играет белыми в текущей партии.</summary>
    public bool IsPlayerWhite => PlayerSideColor == StoneColor.White;

    /// <summary>Цвет соперника в партии с ИИ словами: противоположный цвету игрока.</summary>
    /// <remarks>Пока жребий ещё не показал исход, цвет не назван — «—».</remarks>
    public string OpponentColor => SideColorsRevealed ? StoneColorLabels.Label(OpponentSideColor) : EvaluationTexts.NoValueMark;

    /// <summary>
    /// Цвета сторон раскрыты: не идёт первая фаза розыгрыша случайного цвета.
    /// </summary>
    /// <remarks>
    /// На спине жребия цвет ещё не выпал, и подписи сторон не показываются ни в шапке, ни в карточках,
    /// ни в «Подробностях» — иначе под оверлеем мелькал бы прошлый или подстановочный цвет.
    /// На показе итога (<c>_aiColorDrawRevealed</c>) и после старта партии цвета настоящие.
    /// </remarks>
    private bool SideColorsRevealed => !_aiColorDrawActive || _aiColorDrawRevealed;

    /// <summary>Показывать подписи цветов сторон «Вы · ИИ»: в сети свои подписи «Ты · Соперник».</summary>
    public bool ShowsSideColors => !IsNetworkGame && !IsLocalFriendGame && SideColorsRevealed;

    /// <summary>Показывать цветовые индикаторы партии: камень хода, счёт и цвета очереди.</summary>
    /// <remarks>
    /// На спине жребия цвет ещё не выпал, и ни в шапке, ни в карточках, ни в «Подробностях» нельзя
    /// показывать подстановочные «Чёрные/Белые»: под оверлеем остаются нейтральные строки.
    /// На показе итога и после старта партии индикаторы показываются как обычно.
    /// </remarks>
    public bool ShowsColorIndicators => !IsAiColorDrawSpin;

    /// <summary>Идёт первая фаза жребия перед партией с ИИ: цвета сторон ещё не выпали.</summary>
    private bool IsAiColorDrawSpin => _aiColorDrawActive && !_aiColorDrawRevealed;

    /// <summary>Короткий чип цветов сторон для шапки: «Вы: Ч · ИИ: Б».</summary>
    /// <remarks>Слова без глифов ●/○: на Android полужирный шрифт их не рисует.</remarks>
    public string SidesColorShortText => ShowsSideColors
        ? $"Вы: {ShortColorLabel(PlayerSideColor)} · ИИ: {ShortColorLabel(OpponentSideColor)}"
        : string.Empty;

    /// <summary>Полная подпись цветов сторон: «Вы — Чёрные · ИИ — Белые».</summary>
    public string SidesColorFullText => ShowsSideColors
        ? SidesColorLine(PlayerSideColor)
        : string.Empty;

    /// <summary>Фактический цвет игрока в текущей партии.</summary>
    private StoneColor PlayerSideColor => _networkMode ? _networkPlayerColor : _gamePlayerColor;

    /// <summary>Цвет соперника в партии с ИИ: всегда противоположный цвету игрока.</summary>
    private StoneColor OpponentSideColor => OppositeColor(PlayerSideColor);

    /// <summary>Собирает полную подпись цветов сторон: «Вы — Чёрные · ИИ — Белые».</summary>
    /// <param name="playerColor">Цвет игрока.</param>
    /// <returns>Подпись с названием цвета каждой стороны.</returns>
    /// <remarks>Без глифов ●/○: в полужирной строке статуса Android они не прорисовываются.</remarks>
    internal static string SidesColorLine(StoneColor playerColor) =>
        $"Вы — {StoneColorLabels.Label(playerColor)} · ИИ — {StoneColorLabels.Label(OppositeColor(playerColor))}";

    /// <summary>Короткая буква цвета для чипа шапки: «Ч» или «Б».</summary>
    /// <param name="color">Цвет камня.</param>
    /// <returns>Первая буква названия цвета.</returns>
    private static string ShortColorLabel(StoneColor color) => color == StoneColor.White ? "Б" : "Ч";

    /// <summary>Противоположный цвет камня.</summary>
    /// <param name="color">Цвет камней.</param>
    /// <returns>Белый для чёрных и чёрный для белых.</returns>
    private static StoneColor OppositeColor(StoneColor color) =>
        color == StoneColor.Black ? StoneColor.White : StoneColor.Black;

    /// <summary>Сколько чёрных камней снято за партию.</summary>
    /// <remarks>
    /// Счёт ведёт партия (<see cref="GameState.WhitePrisoners"/>): снятые чёрные камни — добыча
    /// белых. Своего счётчика у модели представления нет: два счётчика разошлись бы после отмены.
    /// </remarks>
    public int CapturedBlack => _game.WhitePrisoners;

    /// <summary>Сколько белых камней снято за партию.</summary>
    public int CapturedWhite => _game.BlackPrisoners;

    /// <summary>Снятые камни одной строкой: «чёрные 3 : 1 белые».</summary>
    /// <remarks>Порядок тот же, что и в разборе счёта: сначала чёрные, потом белые.</remarks>
    public string Captures => $"чёрные {CapturedBlack} : {CapturedWhite} белые";

    /// <summary>Пленные одной строкой: сколько камней взяла каждая сторона и из чего это сложилось.</summary>
    /// <remarks>
    /// <para>
    /// Пленные называются по тому, кто их взял: «чёрные 5» — пять снятых чёрными камней. Это ровно
    /// та величина, которая входит в японскую систему слагаемым к территории
    /// (<see cref="FinalScore.BlackTerritoryPoints"/>), поэтому по строке игрок проверяет счёт,
    /// а не догадывается, что имелось в виду.
    /// </para>
    /// <para>
    /// Слагаемых два: камни, снятые ходами партии (<see cref="GameState.BlackPrisoners"/>), и камни,
    /// признанные мёртвыми в заключительной позиции (правила вида спорта «го», пп. 1.10 и 1.12).
    /// Второе слагаемое счётчик партии не знает — его снимает подсчёт, а не ход, — поэтому строка
    /// называет разложение в скобках. Без него игрок видел «пленные 0» рядом со счётом, в котором
    /// эти камни уже учтены (жалоба 2026-09-30). Пока пометок нет, слагаемое одно и скобки не нужны.
    /// </para>
    /// </remarks>
    public string PrisonersLine
    {
        get
        {
            var blackPlayed = _game.BlackPrisoners;
            var whitePlayed = _game.WhitePrisoners;
            var dead = _scoring.DeadStones;

            if (dead.Count == 0)
            {
                return $"Пленные: чёрные {blackPlayed} : {whitePlayed} белые";
            }

            // Пометка означает всю группу, поэтому точек с камнями каждого цвета достаточно:
            // список мёртвых всегда развёрнут по группам (Endgame.ProposeDead).
            var deadBlack = dead.Count(point => _game.Board.At(point) == StoneColor.Black);
            var deadWhite = dead.Count - deadBlack;

            return $"Пленные: чёрные {blackPlayed + deadWhite} : {whitePlayed + deadBlack} белые "
                + $"(в партии {blackPlayed} : {whitePlayed} · мертвыми {deadWhite} : {deadBlack})";
        }
    }

    /// <summary>Победитель, которого называет способ завершения, а не счёт доски.</summary>
    /// <remarks>Сдача и лимит ходов решают партию независимо от того, что стоит на доске.</remarks>
    private StoneColor? DecisiveWinner()
    {
        if (_game.Status != GameStatus.FinishedByResign
            && _game.Status != GameStatus.FinishedByMoveLimit)
        {
            return null;
        }

        if (_decisiveWinnerCached)
        {
            return _decisiveWinnerCache;
        }

        var finished = _game.Finish();
        _decisiveWinnerCache = finished.IsSuccess ? finished.Value.Winner : null;
        _decisiveWinnerCached = true;

        return _decisiveWinnerCache;
    }

    /// <summary>Итог завершённой партии или пустая строка, пока партия идёт.</summary>
    /// <remarks>
    /// У явно недоигранной позиции итог — «Счёт не принят»: победитель не называется,
    /// пока игрок не доиграет (<see cref="NeedsScoreConfirmation"/>).
    /// </remarks>
    public string Outcome
    {
        get
        {
            if (_game.Status == GameStatus.InProgress)
            {
                return string.Empty;
            }

            if (NeedsScoreConfirmation)
            {
                // Счёт не принят: победитель не называется, пока позиция не доиграна.
                return UnfinishedOutcome;
            }

            // Сдача и лимит ходов не проходят согласование, и победителя в них называет партия,
            // а не счёт доски: сдавшийся проигрывает независимо от того, что стоит на доске.
            // Раньше победитель брался только из счёта, и игрок, сдавшийся при перевесе,
            // объявлялся победителем (найдено разведкой 2026-10-02).
            if (DecisiveWinner() is { } taken)
            {
                return $"Победили {(taken == StoneColor.Black ? "чёрные" : "белые")}";
            }

            // Два паса: победителя называет та же величина, что стоит в строке счёта, иначе панель
            // спорила бы сама с собой. После подтверждения это зафиксированный итог, до него —
            // текущий счёт по доске без помеченных мёртвых камней.
            var winner = CurrentScore.Winner;

            return winner == StoneColor.Empty ? "Ничья" : $"Победили {(winner == StoneColor.Black ? "чёрные" : "белые")}";
        }
    }

    /// <summary>Показывать ли итог партии: он есть только у завершённой.</summary>
    public bool HasOutcome => Outcome.Length > 0;

    /// <summary>Крупная строка окна результата: «Победа чёрных», «Победа белых» или «Ничья».</summary>
    /// <remarks>
    /// Макет result называет сторону-победителя, а не обращается к игроку. Недоигранная позиция
    /// называется отдельно: победитель без территории не называется (N2 отчёта QA 2026-10-17).
    /// </remarks>
    public string ResultHeadline => NeedsScoreConfirmation
        ? "Партия недоиграна"
        : Views.GameStatusLines.ResultHeadline(HasOutcome, Outcome);

    /// <summary>Строка счёта окна результата: «Чёрные 36 : 35,5 Белые».</summary>
    /// <remarks>
    /// <para>
    /// Счёт берётся из того же итога, что и панель (<see cref="CurrentScore"/>), по выбранной системе
    /// подсчёта. Дробная часть печатается через запятую, как коми в подписи: «35,5».
    /// </para>
    /// <para>
    /// Сдача и лимит ходов решают партию независимо от счёта доски (<see cref="DecisiveWinner"/>):
    /// в этих случаях строка называет победителя по способу завершения, а не числа, которые могли бы
    /// указать на другую сторону. У недоигранной партии счёт не принят — строка пуста.
    /// </para>
    /// </remarks>
    public string ResultScoreLine
    {
        get
        {
            if (IsAiColorDrawSpin || NeedsScoreConfirmation)
            {
                return string.Empty;
            }

            if (DecisiveWinner() is { } decisive)
            {
                var side = decisive == StoneColor.Black ? "Чёрные" : "Белые";
                var reason = Views.GameStatusLines.FinishReason(Status);

                return string.IsNullOrEmpty(reason)
                    ? $"{side} победили"
                    : $"{side} победили · {reason}";
            }

            var score = CurrentScore;
            var chinese = ScoringRule == Core.ScoringRule.Chinese;
            var black = chinese ? score.BlackArea : score.BlackTerritoryPoints;
            var white = (chinese ? score.WhiteArea : score.WhiteTerritoryPoints) + score.Komi.Value;

            return $"Чёрные {NumberText(black)} : {NumberText(white)} Белые";
        }
    }

    /// <summary>Подпись окна результата: «Японская система · коми 5,5».</summary>
    public string ResultCaption => $"{ScoringRuleLabel} система · коми {KomiText}";

    /// <summary>Строка статуса окна «Подробности партии».</summary>
    /// <remarks>
    /// Для идущей партии — «Партия идёт · Ход 42 · Чёрные ходят»; после итога — «Партия окончена ·
    /// Ход 58 · Победили чёрные»; недоигранная позиция называется «Партия недоиграна» без победителя.
    /// </remarks>
    public string DetailsStatusLine
    {
        get
        {
            if (IsAiColorDrawSpin)
            {
                return "Розыгрыш цвета";
            }

            if (NeedsScoreConfirmation)
            {
                return $"{Views.GameStatusLines.UnfinishedMark} · Ход {MoveNumber} · {Outcome}";
            }

            if (HasOutcome)
            {
                return $"{Views.GameStatusLines.FinishedMark} · Ход {MoveNumber} · {Outcome}";
            }

            if (IsGamePaused)
            {
                return $"Партия идёт · Ход {MoveNumber} · Пауза";
            }

            return $"Партия идёт · Ход {MoveNumber} · {ToMove} ходят";
        }
    }

    /// <summary>Пары «поле — значение» окна «Подробности партии».</summary>
    /// <remarks>
    /// Порядок строк — как в макете details: ход, коми, размер доски, уровень соперника, мой цвет,
    /// система подсчёта. В сетевой партии вместо уровня ИИ называется соперник: уровень к человеку
    /// не относится, а имя соперника игроку нужно.
    /// </remarks>
    public IReadOnlyList<KeyValuePair<string, string>> DetailsFieldRows
    {
        get
        {
            List<KeyValuePair<string, string>> rows =
            [
                new("Ход", MoveNumber),
                new("Коми", KomiText),
                new("Размер доски", BoardSizes.Label(_settings.ToBoardSize())),
                IsNetworkGame
                    ? new("Соперник", NetworkAvatars.NameOf(NetworkOpponentAvatarId))
                    : new("Уровень соперника", Level),
                IsNetworkGame
                    ? new("Мой цвет", CapitalizeFirst(NetworkPlayerColorText))
                    : new("Мой цвет", CapitalizeFirst(PlayerColor))
            ];

            if (!IsNetworkGame)
            {
                rows.Add(new("Цвет ИИ", CapitalizeFirst(OpponentColor)));
            }

            rows.Add(new("Система подсчёта", ScoringRuleLabel));

            // Оценка позиции, лучший ход и цена последнего хода игрока есть только в идущей партии
            // с ИИ: в сети и с другом строк нет, до старта/жребия и после итога они не показываются
            // (раньше в этих состояниях стояли прочерки — замечание ревью задачи A).
            if (IsGameEvaluationVisible)
            {
                rows.Add(new("Оценка позиции", DetailsEvaluationText));
                rows.Add(new("Лучший ход", DetailsBestMoveText));
                rows.Add(new("Цена вашего хода", DetailsMoveCostText));
            }

            return rows.AsReadOnly();
        }
    }

    /// <summary>Строки предварительного счёта окна «Подробности партии».</summary>
    /// <remarks>
    /// <para>
    /// Каждая строка — «состав — итог»: у чёрных пленные и территория, у белых ещё коми, последняя
    /// строка называет итог по выбранной системе подсчёта. Числа берутся из <see cref="CurrentScore"/>:
    /// второго подсчёта в проекте нет. В китайской системе пленные не входят в очки, поэтому
    /// называются камни и территория.
    /// </para>
    /// <para>
    /// При сдаче или лимите ходов итог называет победителя по способу завершения: иначе рядом
    /// с «Победили чёрные» стоял бы перевес белых по доске.
    /// </para>
    /// </remarks>
    public IReadOnlyList<KeyValuePair<string, string>> DetailsScoreRows
    {
        get
        {
            if (IsAiColorDrawSpin)
            {
                return Array.Empty<KeyValuePair<string, string>>();
            }

            var score = CurrentScore;
            var chinese = ScoringRule == Core.ScoringRule.Chinese;
            var blackPoints = chinese ? score.BlackArea : score.BlackTerritoryPoints;
            var whitePoints = (chinese ? score.WhiteArea : score.WhiteTerritoryPoints) + score.Komi.Value;
            var blackLabel = chinese
                ? $"Чёрные · {score.BlackStones} {StoneCount(score.BlackStones)} + {score.BlackTerritory} {TerritoryCount(score.BlackTerritory)}"
                : $"Чёрные · {score.BlackPrisoners} {PrisonerCount(score.BlackPrisoners)} + {score.BlackTerritory} {TerritoryCount(score.BlackTerritory)}";
            var whiteLabel = chinese
                ? $"Белые · {score.WhiteStones} {StoneCount(score.WhiteStones)} + {score.WhiteTerritory} {TerritoryCount(score.WhiteTerritory)} + {KomiText} коми"
                : $"Белые · {score.WhitePrisoners} {PrisonerCount(score.WhitePrisoners)} + {score.WhiteTerritory} {TerritoryCount(score.WhiteTerritory)} + {KomiText} коми";
            var winner = score.Winner;
            var margin = Margin;
            var total = DecisiveWinner() is { } decisive
                ? $"Победа {(decisive == StoneColor.Black ? "чёрных" : "белых")}"
                : winner == StoneColor.Empty || margin <= 0
                    ? "Ничья"
                    : $"{(winner == StoneColor.Black ? "Чёрные" : "Белые")} +{NumberText(margin)}";

            List<KeyValuePair<string, string>> rows =
            [
                new(blackLabel, NumberText(blackPoints)),
                new(whiteLabel, NumberText(whitePoints)),
                new("Итог", total)
            ];

            return rows.AsReadOnly();
        }
    }

    /// <summary>Система подсчёта в родительном падеже для подписи окна результата.</summary>
    private string ScoringRuleLabel => ScoringRule == Core.ScoringRule.Chinese ? "Китайская" : "Японская";

    /// <summary>Делает первую букву прописной: в полях подробностей цвет пишется как «Чёрные».</summary>
    /// <param name="text">Текст; пустая строка остаётся пустой.</param>
    /// <returns>Текст с прописной первой буквой.</returns>
    private static string CapitalizeFirst(string text) =>
        text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>Склонение слова «пленный» по числу.</summary>
    /// <param name="count">Число пленных.</param>
    /// <returns>«пленный», «пленных» или «пленных».</returns>
    private static string PrisonerCount(int count) =>
        Views.GameStatusLines.Plural(count, "пленный", "пленных", "пленных");

    /// <summary>Склонение слова «камень» по числу для китайской системы.</summary>
    /// <param name="count">Число камней.</param>
    /// <returns>«камень», «камня» или «камней».</returns>
    private static string StoneCount(int count) =>
        Views.GameStatusLines.Plural(count, "камень", "камня", "камней");

    /// <summary>Склонение слова «территория» по числу.</summary>
    /// <param name="count">Число точек территории.</param>
    /// <returns>«территория», «территории» или «территорий».</returns>
    private static string TerritoryCount(int count) =>
        Views.GameStatusLines.Plural(count, "территория", "территории", "территорий");

    /// <summary>Строка под заголовком баннера: только исход словами, без счёта.</summary>
    /// <remarks>
    /// Счёт в подписи баннера убран: он дублировал строку счёта рядом с баннером (замечание 3
    /// пользователя 2026-10-02). Пока партия идёт, подписи нет: итог ещё не назван, и баннер
    /// в это время скрыт (<see cref="Views.GameStatusLines.ShowOutcome"/>).
    /// </remarks>
    public string ResultDetail => NeedsScoreConfirmation
        ? UnfinishedScoreNotice
        : Views.GameStatusLines.ResultDetail(Outcome);

    /// <summary>Итог глазами игрока: выиграл он, проиграл или ничья.</summary>
    /// <remarks>
    /// <para>
    /// Баннер красится по этому признаку: «победили чёрные» ничего не говорит игроку, который
    /// играет белыми. Сравнение идёт с цветом самого игрока, а не с цветом в настройках партии.
    /// </para>
    /// <para>
    /// Пока итог не назван, тон — <see cref="GameTone.None"/>. Раньше здесь всегда стоял цвет,
    /// и доска подсвечивалась рамкой выигрыша или проигрыша с первого хода: на пустой доске
    /// победитель по коми — белые, поэтому играющий чёрными сразу видел рамку проигрыша
    /// (жалоба пользователя 2026-10-02 «подсчёт на доске ведётся некорректно»). Это же правило
    /// действует и во время партии: победитель ещё не назван, и подсвечивать его нельзя —
    /// иначе вид спорил бы с баннером, который в это время молчит.
    /// </para>
    /// </remarks>
    public GameTone ResultTone
    {
        get
        {
            if (_game.Status == GameStatus.InProgress || NeedsScoreConfirmation)
            {
                return GameTone.None;
            }

            // Сдача/лимит: победителя называет партия, а не счёт доски. Иначе проигравший
            // по сдаче мог увидеть «Вы победили» только потому, что вёл по очкам.
            var winner = DecisiveWinner() ?? CurrentScore.Winner;

            if (winner == StoneColor.Empty)
            {
                return GameTone.Draw;
            }

            return winner == PlayerSideColor ? GameTone.Win : GameTone.Loss;
        }
    }

    /// <summary>Показывать ли разметку доски: крестики мёртвых групп и знаки территории.</summary>
    /// <remarks>
    /// <para>
    /// По умолчанию выключена (D-071): доска чистая, пиктограммы появляются только по кнопке.
    /// Переключатель не влияет ни на счёт, ни на оценку позиции — он показывает и прячет
    /// <b>картинку</b>. Мёртвых программа считает в любой момент, и числа видны всегда.
    /// </para>
    /// <para>
    /// Раньше разметка включалась сама в конце партии и была включена с запуска (D-070); игрок
    /// попросил вернуть её под кнопку: крестики поверх камней мешают смотреть доску
    /// (жалоба 2026-10-03).
    /// </para>
    /// </remarks>
    public bool ShowTerritory
    {
        get => _showTerritory;
        set
        {
            if (_showTerritory == value)
            {
                return;
            }

            _showTerritory = value;

            OnPropertyChanged();
            NotifyScoringChanged();
        }
    }

    /// <summary>Показывается ли разметка доски сейчас.</summary>
    /// <remarks>
    /// Ровно по переключателю (D-071): ни конец партии, ни согласование разметку не включают —
    /// иначе крестики появились бы сами, а игрок просил показывать их только по кнопке.
    /// </remarks>
    public bool HasTerritory => _showTerritory;

    /// <summary>Владение точками для разметки или <c>null</c>, если разметка выключена.</summary>
    /// <remarks>
    /// Считает <see cref="Scorer.Ownership"/> по доске без помеченных мёртвых камней
    /// (<see cref="ScoringBoard"/>): камень — своему цвету, пустая область — цвету окружения,
    /// спорная — нейтральна. Мёртвый камень внутри чужого владения не отменяет территорию
    /// соперника и не приносит очков своему цвету. Второго подсчёта территории в проекте нет.
    /// </remarks>
    public IReadOnlyList<StoneColor>? Territory => HasTerritory ? OwnershipOfScoringBoard() : null;

    /// <summary>Разбор площади: сколько у сторон камней и территории и сколько нейтральных точек.</summary>
    /// <remarks>
    /// Считает <see cref="Scorer.Breakdown"/>: разбор площади живёт в <c>Core</c> и используется
    /// и подсчётом очков, и панелью партии — второго подсчёта в проекте нет. Показывается всегда,
    /// независимо от разметки доски (D-071): это не подпись к картинке, а сами числа — оценка
    /// позиции, которую игрок видит без нажатий. Пустая строка возможна только при отсутствии
    /// данных, а не при выключенном переключателе.
    /// </remarks>
    public string ScoreBreakdown
    {
        get
        {
            var area = Scorer.Breakdown(ScoringBoard);

            // Недоигранная позиция территории не даёт: пустые области остаются нейтральными,
            // иначе один камень забирал бы всю доску (N2 отчёта QA 2026-10-17).
            if (IsPositionUnfinished)
            {
                area = new AreaBreakdown(
                    area.BlackStones,
                    0,
                    area.WhiteStones,
                    0,
                    area.BlackTerritory + area.WhiteTerritory + area.Neutral);
            }

            // Компактно и в две строки: панель партии — 320 точек, прежняя формулировка
            // («чёрные 8 (камни 4 + территория 4) · белые 2 (камни 2 + территория 0) · нейтрально 75»)
            // занимала четыре строки и вытесняла действия партии с экрана.
            // Нейтральные точки — это те, что не засчитаны никому: без них сумма не сходится
            // с площадью доски, и игрок принимает нейтраль за потерянную территорию.
            return $"Территория — чёрные {area.BlackTerritory} · белые {area.WhiteTerritory} · нейтрально {area.Neutral}"
                + Environment.NewLine
                + $"Камни — чёрные {area.BlackStones} · белые {area.WhiteStones}";
        }
    }

    /// <summary>Подписи сторон доски для списка выбора.</summary>
    /// <remarks>Список размеров и подписи собирает <see cref="BoardSizes"/> — один источник
    /// для панели партии и экрана настроек (D-051).</remarks>
    public IReadOnlyList<string> SizeLabels => BoardSizes.Labels;

    /// <summary>Выбранная сторона доски: смена начинает новую партию со стандартным коми.</summary>
    /// <remarks>
    /// Смена размера пересоздаёт партию: продолжать её на другой доске нельзя. Коми берётся
    /// стандартное для нового размера, иначе счёт был бы не по правилам (<c>GO_RULES.md</c>, п. 8).
    /// </remarks>
    public int SelectedSizeIndex
    {
        get => BoardSizes.IndexOf(_settings.ToBoardSize());
        set
        {
            if (_networkMode || value < 0 || value >= BoardSizes.All.Count || value == SelectedSizeIndex)
            {
                return;
            }

            var size = BoardSizes.At(value);

            StartWith(size, LevelChooser.Resolve(_settings.ToDifficultyLevel(), size, HasModelFor(size)));
        }
    }

    /// <summary>Уровни, доступные для выбранной доски.</summary>
    /// <remarks>Список собирает <see cref="LevelListView"/>, состав считает <see cref="LevelChooser"/>:
    /// он знает про наличие модели (D-038, D-039).</remarks>
    public IReadOnlyList<DifficultyLevel> LevelOptions =>
        LevelListView.ForGame(_settings.ToBoardSize(), HasModelFor(_settings.ToBoardSize())).Levels;

    /// <summary>Подписи доступных уровней.</summary>
    /// <remarks>
    /// Экземпляр списка меняется только вместе с содержимым: список выбора в интерфейсе подписан
    /// на это свойство, и лишняя подмена сбрасывала бы выбранный уровень.
    /// </remarks>
    public IReadOnlyList<string> LevelLabels => _levelLabels;

    /// <summary>Пересобирает подписи уровней, если их состав изменился.</summary>
    /// <remarks>
    /// Подпись собирает <see cref="LevelChooser.Describe"/> с размером текущей доски: список
    /// выбора обязан называть движок, который действительно сядет играть, а не тот, который
    /// уровень предпочёл бы (D-045).
    /// </remarks>
    private void RefreshLabels()
    {
        var size = _settings.ToBoardSize();
        var labels = LevelListView.ForGame(size, HasModelFor(size)).Labels;

        if (_levelLabels.SequenceEqual(labels, StringComparer.Ordinal))
        {
            return;
        }

        _levelLabels = labels;
        OnPropertyChanged(nameof(LevelLabels));
    }

    /// <summary>Выбранный уровень: смена начинает новую партию.</summary>
    public int SelectedLevelIndex
    {
        get
        {
            var options = LevelOptions;
            var current = _settings.ToDifficultyLevel();

            for (var index = 0; index < options.Count; index++)
            {
                if (options[index] == current)
                {
                    return index;
                }
            }

            // Сохранённого уровня нет в списке для этой доски — показываем фактический,
            // которым партия играет после отката (A1).
            var effective = EffectiveLevel();

            for (var index = 0; index < options.Count; index++)
            {
                if (options[index] == effective)
                {
                    return index;
                }
            }

            return 0;
        }
        set
        {
            if (_networkMode)
            {
                return;
            }

            var options = LevelOptions;

            if (value < 0 || value >= options.Count)
            {
                return;
            }

            // Сравниваем сами уровни, а не индексы: список мог быть пересобран, и тот же индекс
            // теперь указывает на другой уровень. Совпал с текущим — партию не пересоздаём.
            var level = options[value];

            // Сравниваем и с сохранённым, и с фактическим уровнем: при откате на Kyu10
            // список показывает именно его, и запись того же индекса иначе перезапускала бы
            // идущую партию (A8).
            if (level == CurrentLevel || level == EffectiveLevel())
            {
                return;
            }

            StartWith(_settings.ToBoardSize(), level);
        }
    }

    /// <summary>Подсказка, почему ступени с обязательной сетью недоступны, или <c>null</c>, если они доступны.</summary>
    public string? LevelHint
    {
        get
        {
            var size = _settings.ToBoardSize();

            if (HasModelFor(size))
            {
                return null;
            }

            return _evaluator is null
                ? "Модель нейросети не найдена: доступны уровни кю 30–8 и 1 дан"
                : $"Для доски {BoardSizes.Label(size)} нет модели: доступны уровни кю 30–8 и 1 дан";
        }
    }

    /// <summary>Показывать ли подсказку об уровнях.</summary>
    public bool HasLevelHint => LevelHint is not null;

    /// <summary>Есть ли загружаемая модель для этой доски.</summary>
    /// <param name="size">Сторона доски.</param>
    /// <returns><c>true</c>, если для доски есть оценщик, размер модели и каталог.</returns>
    /// <remarks>
    /// Открыт видам: экран настроек получает этот ответ вместо собственного чтения статических
    /// данных приложения, чтобы наличие модели считалось в одном месте. Проверка намеренно
    /// дешёвая — без создания ONNX-сессии: геттеры уровня зовут её на каждый ход и на потоке
    /// интерфейса. Повреждённый файл запоминается после фактического отказа загрузки в
    /// <see cref="ComputeAiMove"/>, и тогда пара «размер + каталог» считается недоступной.
    /// </remarks>
    public bool HasModelFor(BoardSize size)
    {
        var directory = global::GoEngine.App.App.ModelsDirectory;

        return IsModelUsable(size.Value, directory);
    }

    /// <summary>Проверяет по дешёвым признакам, можно ли пробовать модель для доски.</summary>
    /// <param name="size">Сторона доски.</param>
    /// <param name="directory">Каталог моделей на момент проверки.</param>
    /// <returns><c>false</c>, если модель нечем загрузить или эта пара уже отказывала.</returns>
    private bool IsModelUsable(int size, string? directory)
    {
        if (_evaluator is null || !_modelSizes.Contains(size) || string.IsNullOrEmpty(directory))
        {
            return false;
        }

        lock (_modelGate)
        {
            return !_unavailableModels.Contains((size, directory));
        }
    }

    /// <summary>Соперник думает: поиск идёт в фоне, интерфейс в это время живой.</summary>
    /// <remarks>
    /// Пока идёт поиск, ходы игрока не принимаются: иначе игрок сходил бы за соперника.
    /// Результат отменённого поиска не применяется — очередь остаётся за игроком.
    /// </remarks>
    public bool IsThinking => _isThinking;

    /// <summary>Текущий CTS поиска хода соперника или <c>null</c> (для проверок освобождения).</summary>
    internal CancellationTokenSource? ActiveAiCancellation
    {
        get
        {
            lock (_aiGate)
            {
                return _aiCancellation;
            }
        }
    }

    /// <summary>Сообщение игроку об отказе соперника сделать ход; <c>null</c> — отказа не было.</summary>
    /// <remarks>
    /// Заполняется, когда поиск хода сорвался (отказ нейросети, нарушение инварианта AI,
    /// непредвиденная ошибка). Виды показывают его подсказкой, чтобы игрок видел причину,
    /// а не зависшую партию на ходе соперника.
    /// </remarks>
    public string? AiErrorMessage => _aiErrorMessage;

    /// <summary>Начинает партию с выбранными доской и уровнем.</summary>
    /// <param name="size">Сторона доски.</param>
    /// <param name="level">Уровень AI.</param>
    private void StartWith(BoardSize size, DifficultyLevel level) =>
        ApplySettings(AppSettings.From(
            size,
            level,
            _settings.ToPlayerColor(),
            Core.Komi.For(size),
            _settings.ToScoringRule(),
            _settings.SoundEnabled,
            _settings.ToBoardMaterial(),
            randomColor: _settings.IsRandomPlayerColor));

    /// <summary>Играет ход игрока, затем ход AI, если очередь за ним.</summary>
    /// <param name="point">Точка хода.</param>
    /// <returns><c>true</c>, если ход принят.</returns>
    /// <remarks>На паузе ход отклоняется, а доска не меняется: пауза останавливает и время, и игру.</remarks>
    public bool PlayMove(Point point)
    {
        if (_networkMode)
        {
            // Сетевой ход отправляется асинхронно и применяется только после ответа хозяина.
            return false;
        }

        if (!CanPlayMove || _isThinking || !TryPlay(Move.Play(point, _game.ToMove)))
        {
            return false;
        }

        MarkStartedIfNeeded();
        ShowAiMoveIfNeeded();

        return true;
    }

    /// <summary>Играет ход игрока и считает ответ соперника в фоне.</summary>
    /// <param name="point">Точка хода.</param>
    /// <returns><c>true</c>, если ход игрока принят.</returns>
    /// <remarks>
    /// Ход игрока применяется сразу и сразу же сообщается виду, поэтому доска успевает
    /// перерисоваться и показать анимацию, пока соперник думает. Ответ соперника приходит фоном;
    /// если за время поиска партия изменилась (отмена, новая партия, смена режима), устаревший ход
    /// не играется.
    /// </remarks>
    public async Task<bool> PlayMoveAsync(Point point)
    {
        if (_networkMode)
        {
            return await PlayNetworkMoveAsync(Move.Play(point, _game.ToMove)).ConfigureAwait(true);
        }

        if (!CanPlayMove || _isThinking || !TryPlay(Move.Play(point, _game.ToMove), deferFinishedScoring: true))
        {
            return false;
        }

        MarkStartedIfNeeded();

        if (_game.Status != GameStatus.InProgress)
        {
            await CompleteFinishedScoringAsync().ConfigureAwait(true);
        }

        NotifyAll();
        await PlayAiTurnAsync().ConfigureAwait(true);

        return true;
    }

    /// <summary>Передаёт ход: пасует игрок, затем отвечает AI, если очередь за ним.</summary>
    /// <returns><c>true</c>, если пас принят.</returns>
    /// <remarks>
    /// Два паса подряд завершают партию (<c>GO_RULES.md</c>, п. 7): если после паса игрока
    /// пасует и AI, партия заканчивается, а статус и счёт обновляются в <see cref="NotifyAll"/>.
    /// </remarks>
    public bool Pass()
    {
        if (_networkMode)
        {
            return false;
        }

        if (!CanPlayMove || _isThinking || !TryPlay(Move.Pass(_game.ToMove)))
        {
            return false;
        }

        MarkStartedIfNeeded();
        ShowAiMoveIfNeeded();

        return true;
    }

    /// <summary>Передаёт ход и считает ответ соперника в фоне.</summary>
    /// <returns><c>true</c>, если пас игрока принят.</returns>
    public async Task<bool> PassAsync()
    {
        if (_networkMode)
        {
            return await PlayNetworkMoveAsync(Move.Pass(_game.ToMove)).ConfigureAwait(true);
        }

        if (!CanPlayMove || _isThinking || !TryPlay(Move.Pass(_game.ToMove), deferFinishedScoring: true))
        {
            return false;
        }

        MarkStartedIfNeeded();

        if (_game.Status != GameStatus.InProgress)
        {
            await CompleteFinishedScoringAsync().ConfigureAwait(true);
        }

        NotifyAll();
        await PlayAiTurnAsync().ConfigureAwait(true);

        return true;
    }

    /// <summary>Можно ли отменить ход игрока: отмена обязана вернуть очередь игроку.</summary>
    /// <remarks>Кнопка «Отменить» недоступна, когда отменять ход игрока нечего.</remarks>
    public bool CanUndo => !_networkMode && _game.CanUndoTo(_gamePlayerColor);

    /// <summary>Можно ли вернуть отменённый ход игрока.</summary>
    public bool CanRedo => !_networkMode && _game.CanRedoTo(_gamePlayerColor);

    /// <summary>Партия начата: время идёт или стоит на паузе.</summary>
    /// <remarks>
    /// Свежезапущенное приложение и «Отменить партию» оставляют партию неначатой: часы стоят
    /// на нуле, кнопка называется «Начать партию». Смена настроек, загрузка партии и первый ход
    /// игрока партию начинают — это и есть игра, и время в ней считается.
    /// </remarks>
    public bool IsGameStarted => _gameStarted;

    /// <summary>Партия идёт: начата и не на паузе.</summary>
    public bool IsGameRunning => _gameStarted && _clock.IsRunning;

    /// <summary>Партия на паузе: время стоит, ходы не принимаются.</summary>
    /// <remarks>
    /// Завершённая партия паузой не считается: её часы просто останавливаются
    /// (<see cref="GameClock.Stop"/>), поэтому «Пауза» в панели не показывается,
    /// а «Дальше» не предлагается.
    /// </remarks>
    public bool IsGamePaused => _clock.IsPaused;

    /// <summary>Время партии строкой: «ММ:СС», а после часа — «Ч:ММ:СС».</summary>
    public string ClockDisplay => _clock.Display;

    /// <summary>Время партии коротко: всегда «ММ:СС» — для узкой строки на телефоне.</summary>
    public string ClockShortDisplay => _clock.ShortDisplay;

    /// <summary>Сколько идёт партия: точное время, а не округлённая строка.</summary>
    /// <remarks>
    /// Нужно проверочному режиму <c>--clock</c> и тестам: строка времени округляет до секунд,
    /// а «идут ли часы» видно только по приросту времени.
    /// </remarks>
    public TimeSpan GameTime => _clock.Elapsed;

    /// <summary>Часы можно остановить: партия идёт прямо сейчас.</summary>
    public bool CanPauseClock => !_networkMode && IsGameRunning;

    /// <summary>Часы можно продолжить: партия стоит на паузе.</summary>
    public bool CanResumeClock => !_networkMode && _gameStarted && _clock.IsPaused;

    /// <summary>Кнопка часов доступна: есть что останавливать или продолжать.</summary>
    public bool CanTogglePause => !_networkMode && (CanPauseClock || CanResumeClock);

    /// <summary>Партию можно отменить: она начата.</summary>
    /// <remarks>
    /// До старта отменять нечего — партия и так в исходном состоянии. После «Отменить партию»
    /// кнопка снова недоступна, пока игрок не начнёт партию.
    /// </remarks>
    public bool CanAbortGame => !_networkMode && _gameStarted;

    /// <summary>Партию можно закончить: она начата и ещё идёт.</summary>
    /// <remarks>
    /// Кнопка «Закончить партию» нужна затем, что правило двух пасов требует паса от обеих
    /// сторон, а соперник-ИИ пасовать не обязан: игрок доигрывал партию и не мог увидеть счёт
    /// (блокер B1 отчёта QA 2026-10-17). До первого хода заканчивать нечего — партия ещё
    /// не начата, и итог по пустой доске был бы не итогом партии.
    /// </remarks>
    public bool CanFinishGame => !_networkMode && _gameStarted && _game.Status == GameStatus.InProgress;

    /// <summary>Ход разрешён: партия не на паузе.</summary>
    /// <remarks>Пауза — не украшение: на ней ходы отклоняются по-настоящему, а не только на вид.</remarks>
    public bool CanPlayMove => !_clock.IsPaused && !IsColorDrawActive && (!_networkMode || IsNetworkMyTurn);

    /// <summary>Пас доступен: партия идёт и ещё не окончена.</summary>
    /// <remarks>
    /// После конца партии пас ничего не делает — ходы не принимаются (дефект 2 QA 2026-10-17:
    /// «Пас», «Отменить» и «Территория» оставались активными без понятного смысла). Кнопка
    /// обязана это показывать, а не молчать по нажатию. Отмена и разметка территории после
    /// конца партии осмысленны: отмена возвращает сделанный пас, разметка показывает владение
    /// точками. Поэтому недоступен только пас.
    /// </remarks>
    public bool CanPass => CanPlayMove && !HasOutcome;

    /// <summary>Партия ещё не начата: на доске нет ни одного камня.</summary>
    /// <remarks>
    /// По этому признаку кнопка называется «Начать партию» до первого хода и «Новая партия» после
    /// него (жалоба 2026-09-30): игрок должен видеть, что партия ждёт его первого хода, а не что
    /// она уже идёт. Пас и сдача нового камня не ставят, но партию завершают — такие партии
    /// начатыми не считаются только до первого настоящего хода, поэтому проверяется и ход, и статус.
    /// </remarks>
    public bool IsFirstMove =>
        _game.Status == GameStatus.InProgress && !_game.Moves.Any(move => move.Type == MoveType.Play);

    /// <summary>Разметку территории можно включать и выключать в любой момент.</summary>
    /// <remarks>
    /// <para>
    /// Переключатель доступен и до первого хода, и в идущей партии, и после её конца. Разметка
    /// доски — крестики мёртвых групп и знаки территории — показывается только по нему
    /// и по умолчанию выключена (D-071): доска чистая, пока игрок не нажмёт кнопку. Числа
    /// (счёт, пленные, территория, камни) считаются и показываются без нажатий.
    /// </para>
    /// <para>
    /// Раньше до первого хода переключатель был недоступен: «на пустой доске территории не бывает».
    /// Новичок видел серую кнопку и не понимал, почему обещанный уроком 4 просмотр территории
    /// не работает ни в начале, ни после десятка ходов (находка QA L7: кнопка казалась всегда
    /// серой). Предпросмотр ничего не меняет в правилах и счёте: на пустой доске все точки
    /// просто нейтральны, и это честный ответ. Поэтому ограничение снято — доступна всегда.
    /// </para>
    /// </remarks>
    public bool CanToggleTerritory => true;

    /// <summary>Помеченные мёртвыми камни в порядке обхода доски.</summary>
    /// <remarks>
    /// Пометки ведёт <see cref="ScoringState"/> — их ставит перебор, а не игрок; здесь они под именем,
    /// которое знает вид.
    /// </remarks>
    public IReadOnlyList<Point> DeadPoints => _scoring.DeadPoints;

    /// <summary>Сколько раз менялись пометки мёртвых.</summary>
    /// <remarks>
    /// Вид перерисовывает доску по этому счётчику: список <see cref="DeadPoints"/> может остаться
    /// тем же объектом, и подписка на него одного изменения не заметит.
    /// </remarks>
    public int DeadRevision => _scoring.DeadRevision;

    /// <summary>Сколько раз перебор предлагал мёртвые группы за партию.</summary>
    /// <remarks>
    /// Открыт ради проверок: предложение мёртвых — самый дорогой перебор в подсчёте
    /// (<see cref="Endgame.ProposeDead(Board)"/>, до 20 000 позиций на группу), и он обязан считаться
    /// один раз на позицию. Тест читает счёт, территорию, разбор и пленных десятки раз и требует,
    /// чтобы счётчик не вырос, а проверочный режим печатает его рядом с разбором.
    /// </remarks>
    public int DeadProposalCount => _scoring.DeadProposalCount;

    /// <summary>Предохранитель перебора для текущего состояния партии.</summary>
    /// <remarks>
    /// Правило — в <see cref="ScoringState.DeadProposalBudget"/>: у оценки идущей партии
    /// предохранитель меньше, чем у окончательного предложения, потому что оценка считается по ходу
    /// игры и обязана быть отзывчивой. Открыт проверкам и проверочному режиму: по нему видно,
    /// какой предел действует в этой позиции.
    /// </remarks>
    public int DeadProposalBudget => _scoring.DeadProposalBudget;


    /// <summary>Начинает партию: новая позиция и часы с нуля.</summary>
    /// <remarks>
    /// Кнопка «Начать партию» до первого хода и «Новая партия» после него делает одно и то же:
    /// партия начинается заново, а время считается с этого мгновения. Первый ход соперника
    /// (когда игрок играет белыми) считается на месте; интерфейс пользуется
    /// <see cref="StartGameAsync"/>, чтобы окно не замирало на время поиска.
    /// </remarks>
    public void StartGame()
    {
        if (_networkMode)
        {
            return;
        }

        ApplySettings(_settings);
    }

    /// <summary>Начинает партию с другом за одним устройством: обе стороны ходят по очереди, ИИ не ходит.</summary>
    /// <remarks>
    /// Локальная партия с другом нужна истории партий (режим <see cref="GameMode.Friend"/>):
    /// исход записывается с точки зрения чёрных, как в общем журнале двоих игроков. Сетевой
    /// режим признак не переключает — для него есть отдельный вход.
    /// </remarks>
    public void StartFriendGame()
    {
        if (_networkMode)
        {
            return;
        }

        ApplySettingsCore(_settings, friendMode: true);
    }

    /// <summary>Идёт партия с другом за одним устройством: ИИ за соперника не играет.</summary>
    public bool IsLocalFriendGame => _localFriendMode && !_networkMode;

    /// <summary>Начинает партию и считает первый ход соперника в фоне.</summary>
    /// <returns>Задача, завершающаяся после ответа соперника.</returns>
    public Task StartGameAsync()
    {
        if (_networkMode)
        {
            return Task.CompletedTask;
        }

        return ApplySettingsAsync(_settings);
    }

    /// <summary>Ставит партию на паузу: время стоит, ходы не принимаются, соперник не думает.</summary>
    /// <remarks>
    /// Пауза настоящая, а не косметическая: ходы и пас отклоняются (<see cref="CanPlayMove"/>),
    /// а поиск хода соперника отменяется — его результат не должен прийти в остановленную партию.
    /// </remarks>
    public void PauseGame()
    {
        if (_networkMode || !IsGameRunning)
        {
            return;
        }

        CancelThinking();
        _clock.Pause();
        NotifyAll();
    }

    /// <summary>Снимает паузу: время идёт дальше, ходы снова принимаются.</summary>
    /// <remarks>
    /// Если пауза застала соперника за раздумьями, его ход отменён, и партия ждёт его ответа.
    /// Синхронный путь его не доигрывает: это делает фоновая версия метода, которой пользуется
    /// интерфейс, — иначе окно замирало бы на время поиска.
    /// </remarks>
    public void ResumeGame()
    {
        if (_networkMode || !CanResumeClock)
        {
            return;
        }

        _clock.Resume();
        NotifyAll();
    }

    /// <summary>Снимает паузу и считает ответ соперника в фоне.</summary>
    /// <returns>Задача, завершающаяся после ответа соперника.</returns>
    public async Task ResumeGameAsync()
    {
        if (!CanResumeClock)
        {
            return;
        }

        _clock.Resume();
        NotifyAll();
        await PlayAiTurnAsync().ConfigureAwait(true);
    }

    /// <summary>Отменяет партию: всё возвращается в состояние «партия не начата».</summary>
    /// <remarks>
    /// Партия начинается заново, но начатой не считается: часы обнулены и стоят, ходы очищены,
    /// доска пуста, а если игрок играет белыми — соперник снова делает первый ход, как при новой
    /// партии. Ходы при этом доступны: первый ход снова начнёт партию — ровно так же, как в только
    /// что запущенном приложении. Доигрывание хода соперника — в <see cref="AbortGameAsync"/>.
    /// </remarks>
    public void AbortGame()
    {
        PrepareAborted();
        ShowAiMoveIfNeeded();
        NotifyAll();
    }

    /// <summary>Отменяет партию и считает первый ход соперника в фоне.</summary>
    /// <returns>Задача, завершающаяся после ответа соперника.</returns>
    public async Task AbortGameAsync()
    {
        PrepareAborted();
        NotifyAll();
        await PlayAiTurnAsync().ConfigureAwait(true);
    }

    /// <summary>Завершает партию по согласию и подводит итог.</summary>
    /// <returns><c>true</c>, если партия завершена этим вызовом.</returns>
    /// <remarks>
    /// <para>
    /// Партия заканчивается там, где стоит позиция: ход не делается, доска не меняется, счёт
    /// считается по ней же. Это ответ на блокер B1 отчёта QA 2026-10-17: «пас три раза подряд —
    /// игра идёт дальше», потому что ИИ пасовать не обязан, а другого способа закрыть партию
    /// у игрока не было.
    /// </para>
    /// <para>
    /// Идущий поиск хода соперника отменяется: его результат не должен прийти в законченную
    /// партию. Часы останавливаются — время законченной партии не растёт.
    /// </para>
    /// </remarks>
    public bool FinishGame()
    {
        if (!CanFinishGame)
        {
            return false;
        }

        CancelThinking();

        if (!_game.FinishByAgreement().IsSuccess)
        {
            return false;
        }

        _scoring.Sync(_game.Board, _game.Status);
        InvalidateScoreCache();
        _clock.Stop();
        LogFinishedIfNeeded();
        NotifyAll();

        return true;
    }

    /// <summary>Завершает партию по согласию, считая мёртвые группы в фоне.</summary>
    /// <returns><c>true</c>, если партия завершена этим вызовом.</returns>
    /// <remarks>
    /// Путь интерфейса: полный перебор <see cref="Endgame.ProposeDead(Board)"/> на плотной доске
    /// 19×19 занимает заметное время, поэтому предложение мёртвых считается по неизменяемому
    /// снимку в <see cref="Task.Run(Action)"/> и применяется в потоке интерфейса, только если
    /// партия всё ещё на той же позиции. Синхронный <see cref="FinishGame"/> оставлен тестам и API.
    /// </remarks>
    public async Task<bool> FinishGameAsync()
    {
        if (!CanFinishGame)
        {
            return false;
        }

        CancelThinking();

        if (!_game.FinishByAgreement().IsSuccess)
        {
            return false;
        }

        var board = _game.Board;
        var status = _game.Status;

        _scoring.Sync(board, status);
        InvalidateScoreCache();
        _clock.Stop();

        var proposal = await Task.Run(() => ScoringState.ComputeProposal(board, status)).ConfigureAwait(true);

        if (!_scoring.TryStoreProposal(board, status, proposal))
        {
            // Пока считали, началась другая партия или сделан ход: старый итог не применяется.
            return false;
        }

        LogFinishedIfNeeded();
        NotifyAll();

        return true;
    }

    /// <summary>Возвращает партию в игру, если её счёт не принят: позиция недоиграна.</summary>
    /// <returns><c>true</c>, если партия снова идёт.</returns>
    /// <remarks>
    /// <para>
    /// Закрытая по пасам или согласию партия — не приговор позиции. Если одна сторона ещё
    /// не поставила ни камня, счёт не принят, и игрок возвращается к той же позиции, чтобы
    /// доиграть (<see cref="NeedsScoreConfirmation"/>): иначе первый же конец на почти пустой
    /// доске показывал бы «0 : 85.5» (N2 отчёта QA 2026-10-17).
    /// </para>
    /// <para>
    /// Позиция, ходы и очередь не меняются: <see cref="GameState.Resume"/> только снимает
    /// признак завершения. Часы продолжают идти с накопленного времени, как после отмены хода.
    /// </para>
    /// </remarks>
    public bool ResumeFinishedGame()
    {
        if (!NeedsScoreConfirmation)
        {
            return false;
        }

        CancelThinking();

        if (!_game.Resume().IsSuccess)
        {
            return false;
        }

        // Партия снова идёт: запись о ней появится, только когда она завершится по-настоящему.
        _finishedGameRecorded = false;
        _scoring.Sync(_game.Board, _game.Status);
        InvalidateScoreCache();
        SyncClockWithGame();
        NotifyAll();

        // Партия могла остаться на ходе соперника (второй пас сделал игрок): после возврата
        // он обязан ответить, иначе доска молча ждала бы хода, которого никто не делает.
        // Обёртка наблюдает задачу: нехватка памяти в fire-and-forget не должна теряться без следа.
        _ = PlayAiTurnInBackgroundAsync();

        return true;
    }

    /// <summary>Пульс часов: вид зовёт его раз в секунду, чтобы строка времени обновилась.</summary>
    /// <remarks>
    /// Время считается по запросу, поэтому пересчитывать нечего: тик лишь сообщает панели,
    /// что строку пора показать заново. У стоящих часов тика нет — панель не будится зря.
    /// </remarks>
    public void TickClock()
    {
        _clock.Tick();
        TickNetworkTimer();
    }

    /// <summary>Отменяет партию без хода соперника — общая часть синхронного и фонового путей.</summary>
    /// <remarks>
    /// <para>
    /// Отмена возвращает партию в исходное состояние целиком, включая показ доски: разметку
    /// территории тоже выключаем. Иначе знаки территории оставались на пустой доске, а переключатель
    /// до первого хода недоступен — снять разметку было нечем (жалоба пользователя 2026-10-10).
    /// </para>
    /// <para>
    /// Поле сбрасывается напрямую, а свойство <see cref="ShowTerritory"/> при этом не вызывается:
    /// о новом состоянии вида сообщает <see cref="NotifyAll"/>, и в его списке имя
    /// <c>ShowTerritory</c> обязано стоять — без него переключатель оставался нажатым
    /// на пустой доске (проверено живым прогоном).
    /// </para>
    /// </remarks>
    private void PrepareAborted()
    {
        CancelThinking();
        ClearActiveGame();
        _gameStarted = false;
        _showTerritory = false;
        _clock.Reset();
        BeginGame(_settings);
    }

    /// <summary>Отменяет ход игрока вместе с ответом AI.</summary>
    /// <returns><c>true</c>, если ход отменён.</returns>
    /// <remarks>
    /// Отмена идёт до тех пор, пока очередь не вернётся игроку. Если вернуть её не удалось
    /// (например, в истории только ход соперника), отмена не делается вовсе: иначе партия
    /// осталась бы ждать хода соперника, которого никто не делает, — ровно это ломало игру
    /// после нажатия «Отменить» (регрессия захода 1).
    /// </remarks>
    public bool Undo()
    {
        if (!UndoState())
        {
            return false;
        }

        ShowAiMoveIfNeeded();
        SyncClockWithGame();

        NotifyAll();

        return true;
    }

    /// <summary>Отменяет ход игрока и доигрывает ход соперника вне потока интерфейса.</summary>
    /// <returns><c>true</c>, если ход отменён.</returns>
    /// <remarks>
    /// Путь вида: синхронный <see cref="Undo"/> мог ждать фоновый поиск под общим замком
    /// в потоке интерфейса. Здесь отмена только запрещает применять старый результат,
    /// а возможный ответ соперника считается работником ИИ в фоне.
    /// </remarks>
    public async Task<bool> UndoAsync()
    {
        if (!UndoState())
        {
            return false;
        }

        SyncClockWithGame();
        NotifyAll();

        await PlayAiTurnAsync().ConfigureAwait(true);

        return true;
    }

    /// <summary>Возвращает отменённый ход вместе с ответом AI.</summary>
    /// <returns><c>true</c>, если ход возвращён.</returns>
    /// <remarks>Если возврат не доводит очередь до игрока, состояние не меняется.</remarks>
    public bool Redo()
    {
        if (!RedoState())
        {
            return false;
        }

        SyncClockWithGame();
        NotifyAll();

        return true;
    }

    /// <summary>Возвращает отменённый ход и считает ответ соперника в фоне.</summary>
    /// <returns><c>true</c>, если ход возвращён.</returns>
    /// <remarks>Путь вида: синхронный <see cref="Redo"/> оставлен тестам и API.</remarks>
    public async Task<bool> RedoAsync()
    {
        if (!RedoState())
        {
            return false;
        }

        SyncClockWithGame();
        NotifyAll();

        await PlayAiTurnAsync().ConfigureAwait(true);

        return true;
    }

    /// <summary>Откатывает ходы до очереди игрока — общая часть синхронного и фонового путей отмены.</summary>
    /// <returns><c>true</c>, если отмена удалась.</returns>
    private bool UndoState()
    {
        CancelThinking();

        if (!CanUndo || !TryUndo())
        {
            return false;
        }

        // Отмена возвращает прежнюю позицию: старая оценка, цена хода и подсказка к ней не относятся.
        ClearMoveCost(clearHint: true);
        _scoring.Sync(_game.Board, _game.Status);
        InvalidateScoreCache();

        return true;
    }

    /// <summary>Возвращает отменённые ходы до очереди игрока — общая часть путей возврата.</summary>
    /// <returns><c>true</c>, если возврат удался.</returns>
    private bool RedoState()
    {
        CancelThinking();

        if (!CanRedo || !TryRedo())
        {
            return false;
        }

        ClearMoveCost(clearHint: true);
        _scoring.Sync(_game.Board, _game.Status);
        InvalidateScoreCache();

        return true;
    }

    /// <summary>Отменяет ходы, пока очередь не вернётся игроку.</summary>
    /// <returns><c>true</c>, если очередь у игрока; <c>false</c> — состояние возвращено как было.</returns>
    private bool TryUndo()
    {
        var playerColor = _gamePlayerColor;
        var steps = 0;

        do
        {
            if (!_game.Undo().IsSuccess)
            {
                break;
            }

            steps++;
        }
        while (_game.CanUndo && _game.ToMove != playerColor);

        if (_game.ToMove == playerColor)
        {
            return true;
        }

        // Ход игрока вернуть не удалось: откатываем собственные отмены, партия не меняется.
        for (var index = 0; index < steps; index++)
        {
            _ = _game.Redo();
        }

        return false;
    }

    /// <summary>Возвращает ходы, пока очередь не вернётся игроку.</summary>
    /// <returns><c>true</c>, если очередь у игрока; <c>false</c> — состояние возвращено как было.</returns>
    private bool TryRedo()
    {
        var playerColor = _gamePlayerColor;
        var steps = 0;

        do
        {
            if (!_game.Redo().IsSuccess)
            {
                break;
            }

            steps++;
        }
        while (_game.CanRedo && _game.ToMove != playerColor);

        if (_game.ToMove == playerColor)
        {
            return true;
        }

        for (var index = 0; index < steps; index++)
        {
            _ = _game.Undo();
        }

        return false;
    }


    /// <summary>Возвращает партию для сохранения в SGF.</summary>
    /// <returns>Данные партии: размер доски, коми, ходы и результат сдачи.</returns>
    /// <remarks>
    /// Линейная модель не хранит фору и служебные свойства, но результат партии <c>RE</c> передаёт:
    /// иначе сдача терялась бы при сохранении. Для партии, загруженной из дерева, сохранение идёт
    /// через <see cref="ToSgfTree"/>: иначе <c>AB</c>/<c>AW</c>/<c>HA</c>/<c>PL</c> потерялись бы
    /// молча (регрессия ревью T-086).
    /// </remarks>
    public SgfGame ToSgfGame() => new(
        _game.Board.Size,
        _game.Komi,
        _game.Moves,
        null,
        null,
        SgfResultOf(_game));

    /// <summary>Возвращает результат сдачи партии для свойства SGF <c>RE</c>.</summary>
    /// <param name="game">Текущая партия.</param>
    /// <returns><c>B+R</c>/<c>W+R</c> или <c>null</c>, если партия не завершена сдачей.</returns>
    private static string? SgfResultOf(GameState game)
    {
        if (game.Status != GameStatus.FinishedByResign)
        {
            return null;
        }

        var finished = game.Finish();

        if (!finished.IsSuccess || finished.Value.Winner is not { } winner)
        {
            return null;
        }

        return winner == StoneColor.Black ? BlackWinByResign : WhiteWinByResign;
    }

    /// <summary>Партия загружена из SGF-дерева и сохраняется обратно деревом.</summary>
    public bool HasLoadedSgfTree => _loadedRootProperties is not null;

    /// <summary>Собирает дерево SGF из текущей партии: свойства корня и ходы главной линии.</summary>
    /// <returns>Дерево или причина отказа, если партия не загружалась из SGF.</returns>
    /// <remarks>
    /// <para>
    /// Свойства корня сохраняются в исходном порядке, включая неизвестные: <c>SZ</c>, <c>KM</c>,
    /// <c>C</c>, <c>RE</c>, <c>HA</c>, <c>PL</c>, <c>AB</c>, <c>AW</c>, <c>AE</c>, <c>TB</c>,
    /// <c>TW</c> и всё, чего модель не знает. Ходы главной линии дописываются узлами; сдача ходом
    /// не пишется, потому что в SGF её место — <c>RE</c>.
    /// </para>
    /// <para>
    /// Если партия завершилась сдачей уже после загрузки дерева, <c>RE</c> добавляется или
    /// обновляется значением <c>B+R</c>/<c>W+R</c>: иначе сдача терялась бы при сохранении
    /// загруженной партии, ведь ход-сдача в узлы не пишется.
    /// </para>
    /// <para>
    /// Варианты не восстанавливаются: партия играется по главной линии.
    /// </para>
    /// </remarks>
    public Result<SgfTree> ToSgfTree()
    {
        if (_loadedRootProperties is null)
        {
            return Result<SgfTree>.Fail("Партия не загружена из SGF-дерева: сохраняйте её как линейную партию.");
        }

        var root = new SgfNode();
        var result = SgfResultOf(_game);
        var hasResult = false;

        foreach (var property in _loadedRootProperties)
        {
            if (string.Equals(property.Name, SgfPropertyNames.Result, StringComparison.Ordinal))
            {
                if (result is null)
                {
                    root.AddProperty(new SgfProperty(property.Name, property.Values));
                }
                else if (!hasResult)
                {
                    root.AddProperty(SgfPropertyNames.Result, result);
                    hasResult = true;
                }

                continue;
            }

            root.AddProperty(new SgfProperty(property.Name, property.Values));
        }

        if (result is not null && !hasResult)
        {
            root.AddProperty(SgfPropertyNames.Result, result);
        }

        var node = root;

        foreach (var move in _game.Moves)
        {
            if (move.Type == MoveType.Resign)
            {
                // Сдача — не ход SGF: её место в RE, а B[]/W[] означали бы пас.
                continue;
            }

            var child = node.AddChild();
            child.AddProperty(
                move.Color == StoneColor.Black ? SgfPropertyNames.BlackMove : SgfPropertyNames.WhiteMove,
                MoveValue(move));
            node = child;
        }

        return Result<SgfTree>.Ok(new SgfTree(root));
    }

    /// <summary>Запоминает свойства корня дерева без ходов: они переживут сохранение.</summary>
    /// <param name="root">Корень загруженного дерева.</param>
    /// <returns>Свойства в порядке узла, кроме <c>B</c>/<c>W</c>.</returns>
    private static IReadOnlyList<SgfProperty> CopyRootProperties(SgfNode root)
    {
        List<SgfProperty> properties = [];

        foreach (var property in root.Properties)
        {
            if (string.Equals(property.Name, SgfPropertyNames.BlackMove, StringComparison.Ordinal)
                || string.Equals(property.Name, SgfPropertyNames.WhiteMove, StringComparison.Ordinal))
            {
                // Ход корня уже есть в GameState.Moves: второй раз его писать нельзя.
                continue;
            }

            properties.Add(new SgfProperty(property.Name, property.Values));
        }

        return properties.AsReadOnly();
    }

    /// <summary>Записывает ход в координатах SGF; пас — пустым значением.</summary>
    /// <param name="move">Ход партии.</param>
    /// <returns>Значение свойства <c>B</c>/<c>W</c>.</returns>
    private static string MoveValue(Move move) => move.Type == MoveType.Play
        ? $"{(char)(FirstCoordinateLetter + move.Point.X)}{(char)(FirstCoordinateLetter + move.Point.Y)}"
        : string.Empty;

    /// <summary>Загружает партию из SGF и продолжает её по текущим настройкам.</summary>
    /// <param name="game">Прочитанная партия.</param>
    /// <returns>Успех или причина отказа, если ходы не проходят по правилам.</returns>
    public Result LoadGame(SgfGame game)
    {
        if (IsNetworkGame)
        {
            return Result.Fail("Нельзя загрузить файл во время сетевой партии: выйдите из сети.");
        }

        var restored = game.ToGameState();

        return restored.IsSuccess ? FinishLoading(restored.Value!, null) : Result.Fail(restored.Error!);
    }

    /// <summary>Загружает партию из дерева SGF: с форой, вариантами и служебными свойствами.</summary>
    /// <param name="tree">Прочитанное дерево.</param>
    /// <returns>Успех или причина отказа, если расстановка или ходы не проходят по правилам.</returns>
    /// <remarks>
    /// Дерево — единственный путь для партии с <c>AB</c>/<c>AW</c>/<c>HA</c>/<c>PL</c>:
    /// <see cref="SgfGame"/> такие данные не хранит. Ошибка применения возвращается игроку,
    /// а не теряется.
    /// </remarks>
    public Result LoadGame(SgfTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);

        if (IsNetworkGame)
        {
            return Result.Fail("Нельзя загрузить файл во время сетевой партии: выйдите из сети.");
        }

        var restored = tree.ToGameState();
        var rootProperties = CopyRootProperties(tree.Root);

        return restored.IsSuccess ? FinishLoading(restored.Value!, rootProperties) : Result.Fail(restored.Error!);
    }

    /// <summary>Загружает партию и считает ответ соперника в фоне.</summary>
    /// <param name="game">Прочитанная партия.</param>
    /// <returns>Успех или причина отказа, если ходы не проходят по правилам.</returns>
    public async Task<Result> LoadGameAsync(SgfGame game)
    {
        if (IsNetworkGame)
        {
            return Result.Fail("Нельзя загрузить файл во время сетевой партии: выйдите из сети.");
        }

        var restored = game.ToGameState();

        if (!restored.IsSuccess)
        {
            return Result.Fail(restored.Error!);
        }

        return await FinishLoadingAsync(restored.Value!, null).ConfigureAwait(true);
    }

    /// <summary>Загружает дерево SGF и считает ответ соперника в фоне.</summary>
    /// <param name="tree">Прочитанное дерево.</param>
    /// <returns>Успех или причина отказа, если расстановка или ходы не проходят по правилам.</returns>
    public async Task<Result> LoadGameAsync(SgfTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);

        if (IsNetworkGame)
        {
            return Result.Fail("Нельзя загрузить файл во время сетевой партии: выйдите из сети.");
        }

        var restored = tree.ToGameState();
        var rootProperties = CopyRootProperties(tree.Root);

        if (!restored.IsSuccess)
        {
            return Result.Fail(restored.Error!);
        }

        return await FinishLoadingAsync(restored.Value!, rootProperties).ConfigureAwait(true);
    }

    /// <summary>Показывает позицию загрузки и, если нужно, отвечает ходом соперника.</summary>
    /// <param name="state">Восстановленная партия.</param>
    /// <param name="rootProperties">Свойства корня дерева SGF или <c>null</c> для линейной партии.</param>
    /// <returns>Успех или причина отказа.</returns>
    private Result FinishLoading(GameState state, IReadOnlyList<SgfProperty>? rootProperties)
    {
        var prepared = PrepareLoaded(state, rootProperties);

        if (!prepared.IsSuccess)
        {
            return prepared;
        }

        // После загрузки партия может стоять на ходе AI — он обязан ответить.
        ShowAiMoveIfNeeded();

        return Result.Ok();
    }

    /// <summary>Показывает позицию загрузки и считает ответ соперника в фоне.</summary>
    /// <param name="state">Восстановленная партия.</param>
    /// <param name="rootProperties">Свойства корня дерева SGF или <c>null</c> для линейной партии.</param>
    /// <returns>Успех или причина отказа.</returns>
    private async Task<Result> FinishLoadingAsync(GameState state, IReadOnlyList<SgfProperty>? rootProperties)
    {
        var prepared = PrepareLoaded(state, rootProperties);

        if (!prepared.IsSuccess)
        {
            return prepared;
        }

        if (_game.Status != GameStatus.InProgress)
        {
            // Загруженная из файла завершённая партия — просмотр/продолжение разбора, а не сыгранная
            // только что: журнал игрока она не пополняет.
            await CompleteFinishedScoringAsync(recordHistory: false).ConfigureAwait(true);
        }

        NotifyAll();
        await PlayAiTurnAsync().ConfigureAwait(true);

        return Result.Ok();
    }

    /// <summary>Готовит загруженную партию — общая часть синхронного и фонового путей.</summary>
    /// <param name="state">Восстановленная партия с расстановкой и очередью хода.</param>
    /// <param name="rootProperties">Свойства корня дерева SGF или <c>null</c> для линейной партии.</param>
    /// <returns>Успех или причина отказа.</returns>
    /// <remarks>
    /// Размер доски и коми берутся у самой партии: для форовой записи они уже применены
    /// в <see cref="SgfTree.ToGameState"/>, и повторный разбор SGF здесь не нужен.
    /// Свойства корня запоминаются для сохранения: <see cref="SgfGame"/> их не хранит.
    /// </remarks>
    private Result PrepareLoaded(GameState state, IReadOnlyList<SgfProperty>? rootProperties)
    {
        CancelThinking();

        // Загруженная партия заменяет текущую: старый снимок незавершённой больше не актуален.
        ClearActiveGame();
        _game = state;
        _finishedGameRecorded = false;
        _localFriendMode = false;
        _loadedRootProperties = rootProperties;
        _gamePlayerColor = _settings.ToPlayerColor();
        _settings = AppSettings.From(
            state.Board.Size,
            _settings.ToDifficultyLevel(),
            _gamePlayerColor,
            state.Komi,
            _settings.ToScoringRule(),
            _settings.SoundEnabled,
            _settings.ToBoardMaterial(),
            randomColor: _settings.IsRandomPlayerColor);

        _scoring.Sync(_game.Board, _game.Status);
        InvalidateScoreCache();

        // Загруженная партия — это игра: время в ней считается с этого мгновения. Если партия
        // в файле уже завершена, часы тут же остановятся на нуле (см. StopClockIfFinished).
        MarkStarted();

        // Загруженная позиция — новая для оценки: старые строки и кольцо подсказки сбрасываются,
        // а оценка новой позиции запускается, когда очередь за игроком.
        ResetGameEvaluation();
        SyncGameEvaluation();

        return Result.Ok();
    }

    /// <summary>Начинает новую партию по текущим настройкам.</summary>
    /// <remarks>
    /// То же, что <see cref="StartGame"/>: имя осталось ради окна и баннера итога,
    /// где кнопка называется «Новая партия».
    /// </remarks>
    public void StartNewGame() => StartGame();

    /// <summary>Начинает новую партию и считает первый ход соперника в фоне.</summary>
    /// <returns>Задача, завершающаяся после ответа соперника.</returns>
    public Task StartNewGameAsync() => StartGameAsync();

    /// <summary>Применяет настройки и начинает новую партию.</summary>
    /// <param name="settings">Новые настройки партии.</param>
    public void ApplySettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (_networkMode)
        {
            return;
        }

        ApplySettingsCore(settings, friendMode: false);
    }

    /// <summary>Начинает новую партию по настройкам с явным выбором режима «друг» или ИИ.</summary>
    /// <param name="settings">Настройки партии.</param>
    /// <param name="friendMode">Играть с другом за одним устройством без ходов ИИ.</param>
    /// <remarks>
    /// Режим сбрасывается при каждом новом входе в партию: раньше после <see cref="StartFriendGame"/>
    /// прямой <see cref="ApplySettings"/> или загрузка SGF оставляли признак друга, и ИИ молчал.
    /// </remarks>
    private void ApplySettingsCore(AppSettings settings, bool friendMode)
    {
        // Новая партия начинается с чистого листа: старый снимок незавершённой больше не нужен.
        ClearActiveGame();

        if (!friendMode && settings.IsRandomPlayerColor)
        {
            // Случайный цвет разыгрывается до начала партии: оверлей и две фазы жребия.
            _ = RunAiColorDrawInBackgroundAsync(settings);
            return;
        }

        if (CancelAiColorDrawCore())
        {
            NotifyColorDraw();
        }

        _gamePlayerColor = settings.ToPlayerColor();
        LogSettings(settings);
        BeginGame(settings);
        _localFriendMode = friendMode;

        // Смена настроек, доски и уровня означают игру: часы идут с этого мгновения, а не ждут
        // нажатия «Начать партию». Иначе игрок, поменявший доску, играл бы без счёта времени,
        // и «Пауза» была бы недоступна в идущей партии.
        MarkStarted();

        ShowAiMoveIfNeeded();
        NotifyAll();
    }

    /// <summary>Применяет настройки и считает первый ход соперника в фоне.</summary>
    /// <param name="settings">Новые настройки партии.</param>
    /// <returns>Задача, завершающаяся после ответа соперника.</returns>
    /// <remarks>Путь интерфейса: синхронный <see cref="ApplySettings"/> оставлен тестам и API.</remarks>
    public async Task ApplySettingsAsync(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (_networkMode)
        {
            return;
        }

        // Новая партия начинается с чистого листа: старый снимок незавершённой больше не нужен.
        ClearActiveGame();

        if (settings.IsRandomPlayerColor)
        {
            await RunAiColorDrawAsync(settings).ConfigureAwait(true);
            return;
        }

        if (CancelAiColorDrawCore())
        {
            NotifyColorDraw();
        }

        _gamePlayerColor = settings.ToPlayerColor();
        LogSettings(settings);
        BeginGame(settings);
        MarkStarted();
        NotifyAll();
        await PlayAiTurnAsync().ConfigureAwait(true);
    }

    /// <summary>Приводит партию в соответствие с настройками, выбранными на экране настроек.</summary>
    /// <param name="settings">Выбранные настройки партии.</param>
    /// <returns><c>true</c>, если начата новая партия; <c>false</c> — партия продолжается.</returns>
    /// <remarks>
    /// <para>
    /// Кнопка «Сохранить» обязана ответить на вопрос «кто будет играть»: панель партии и экран
    /// настроек не должны расходиться (регрессия 2026-10-03). Уровень соперника движок читает
    /// на каждом ходу, правило подсчёта и звук действуют сразу, поэтому из-за них партию
    /// не пересоздаём: новый уровень вступит в силу со следующего хода соперника.
    /// </para>
    /// <para>
    /// Размер доски, цвет игрока и коми — свойства самой позиции: продолжать партию на другой
    /// доске или тем же цветом с другим коми нельзя, поэтому такая смена начинает новую партию.
    /// </para>
    /// </remarks>
    public bool ApplyChosenSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.BoardSize != _settings.BoardSize
            || settings.PlayerColor != _settings.PlayerColor
            || settings.Komi != _settings.Komi)
        {
            ApplySettings(settings);

            return true;
        }

        RememberSettings(settings);
        NotifyAll();

        return false;
    }

    /// <summary>Приводит партию в соответствие с настройками и считает ответ соперника в фоне.</summary>
    /// <param name="settings">Выбранные настройки партии.</param>
    /// <returns><c>true</c>, если начата новая партия; <c>false</c> — партия продолжается.</returns>
    /// <remarks>Путь интерфейса: синхронный <see cref="ApplyChosenSettings"/> оставлен тестам и API.</remarks>
    public async Task<bool> ApplyChosenSettingsAsync(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.BoardSize != _settings.BoardSize
            || settings.PlayerColor != _settings.PlayerColor
            || settings.Komi != _settings.Komi)
        {
            await ApplySettingsAsync(settings).ConfigureAwait(true);

            return true;
        }

        RememberSettings(settings);
        NotifyAll();

        return false;
    }

    /// <summary>Запоминает настройки для следующей партии, не пересоздавая текущую.</summary>
    /// <param name="settings">Выбранные настройки партии.</param>
    /// <remarks>
    /// <para>
    /// Нужно закрытию настроек (жалоба 2026-10-03, правило H1b): игрок посмотрел и поправил
    /// настройки, а не попросил новую партию, — поэтому текущая партия обязана остаться как была.
    /// Но и «сохранить в файл» мало: без запоминания модель осталась бы со старыми размером,
    /// уровнем, цветом и коми, и следующая «Новая партия» началась бы по ним, а не по выбранным.
    /// </para>
    /// <para>
    /// Ничего не пересоздаётся: панель продолжает описывать ТЕКУЩУЮ партию (её коми, уровень
    /// и доска не меняются), а новая начнётся с этих значений, потому что <see cref="BeginGame"/>
    /// читает <c>_settings</c>. Материал доски — оформление, а не позиция, поэтому о его смене
    /// вид уведомляется сразу: привязка доски показывает новый выбор без новой партии. Правило
    /// подсчёта и звук в переданных настройках те же, что уже применены: в виде настроек они
    /// меняются на месте, поэтому откатить их этим вызовом нельзя.
    /// </para>
    /// </remarks>
    public void RememberSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _settings = settings;
        InvalidateScoreCache();
        OnPropertyChanged(nameof(BoardMaterial));
    }

    /// <summary>Начинает партию по настройкам — общая часть синхронного и фонового путей.</summary>
    /// <param name="settings">Настройки партии.</param>
    private void BeginGame(AppSettings settings)
    {
        ResetGameState(settings);
        LogNewGame();
    }

    /// <summary>Сбрасывает партию к чистой доске по настройкам, не отмечая её начатой.</summary>
    /// <param name="settings">Настройки партии.</param>
    /// <remarks>
    /// Нужен отложенному старту сетевой партии: доска и параметры готовы, но партия
    /// ещё не начата, пока не зафиксированы цвета сторон после нигири.
    /// </remarks>
    private void ResetGameState(AppSettings settings)
    {
        CancelThinking();
        _settings = settings;

        // Новая партия начинается с чистой доски: предпросмотр территории прошлой партии
        // на ней ничего не значит и оставался включённым (N5 отчёта QA 2026-10-17).
        // Поле сбрасывается напрямую, а о новом состоянии вида сообщает NotifyAll:
        // в его списке имя ShowTerritory есть, иначе переключатель остался бы нажатым.
        _showTerritory = false;

        _game = CreateGame(settings);
        _finishedGameRecorded = false;
        _localFriendMode = false;

        // Новая партия начинается с чистого листа: оценка, цена хода и подсказка прошлой партии
        // не относятся к новой позиции, расчёт прошлой партии отменяется.
        ResetGameEvaluation();

        // Новая партия не связана с загруженным файлом: сохранять её прежним деревом нельзя.
        _loadedRootProperties = null;

        _scoring.Sync(_game.Board, _game.Status);
        InvalidateScoreCache();
    }

    /// <summary>Отмечает партию начатой и запускает часы с нуля.</summary>
    /// <remarks>
    /// Единственное место, где партия становится начатой по воле приложения: кнопка «Начать
    /// партию», смена настроек, доски или уровня, загрузка партии. Первый ход игрока — тоже
    /// начало партии, но об этом просит <see cref="MarkStartedIfNeeded"/>.
    /// </remarks>
    private void MarkStarted()
    {
        _gameStarted = true;
        _clock.Start();
        StopClockIfFinished();
    }

    /// <summary>Начинает партию первым ходом игрока, если её ещё не начинали.</summary>
    /// <remarks>
    /// Игрок вправе начать играть, не нажимая «Начать партию»: щелчок по доске — тоже начало игры,
    /// и время партии обязано считаться с него. Кнопка нужна, чтобы начать партию явно и обнулить
    /// время, а не как единственный вход в игру: запрет ходов до нажатия сломал бы и проверочные
    /// режимы (<c>--state</c>, <c>--e2e</c>), которые ходят по доске сразу после создания модели.
    /// </remarks>
    private void MarkStartedIfNeeded()
    {
        if (!_gameStarted)
        {
            MarkStarted();
        }
    }

    /// <summary>Останавливает часы, если партия завершилась: время законченной партии не растёт.</summary>
    /// <remarks>
    /// Это не пауза: игрок партию не останавливал, и «Дальше» предлагать нечего
    /// (<see cref="GameClock.Stop"/>).
    /// </remarks>
    private void StopClockIfFinished()
    {
        if (_game.Status != GameStatus.InProgress)
        {
            _clock.Stop();
        }
    }

    /// <summary>Приводит часы в согласие с партией после отмены и возврата хода.</summary>
    /// <remarks>
    /// Партия завершилась — часы останавливаются. Отмена хода возвращает завершённую партию
    /// в игру, и время продолжает считаться с накопленного: игрок не теряет уже сыгранное время,
    /// а паузой это не считается — партия просто снова идёт.
    /// </remarks>
    private void SyncClockWithGame()
    {
        if (_game.Status != GameStatus.InProgress)
        {
            _clock.Stop();
            return;
        }

        if (_gameStarted && !_clock.IsRunning && !_clock.IsPaused)
        {
            _clock.Resume();
        }
    }

    /// <summary>Часы изменились: панель показывает новое время партии.</summary>
    private void OnClockChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(ClockDisplay));
        OnPropertyChanged(nameof(ClockShortDisplay));
        OnPropertyChanged(nameof(MobileStatusLine));
    }

    /// <summary>Пишет в лог смену настроек партии.</summary>
    /// <param name="settings">Применённые настройки.</param>
    private void LogSettings(AppSettings settings) => AppLogMessages.SettingsApplied(
        _log,
        settings.ToBoardSize().ToString(),
        LevelChooser.Describe(settings.ToDifficultyLevel(), settings.ToBoardSize(), HasModelFor(settings.ToBoardSize())),
        settings.IsRandomPlayerColor ? "случайный" : StoneColorLabels.Label(settings.ToPlayerColor()),
        settings.ToKomi().ToString());

    /// <summary>Пишет в лог начало партии: доска, уровень, цвет игрока и коми.</summary>
    private void LogNewGame() => AppLogMessages.NewGame(
        _log,
        _settings.ToBoardSize().ToString(),
        LevelChooser.Describe(EffectiveLevel(), _settings.ToBoardSize(), HasModelFor(_settings.ToBoardSize())),
        StoneColorLabels.Label(PlayerSideColor),
        _settings.ToKomi().ToString());

    /// <summary>Пишет в лог ход: точку подписывает так же, как доска.</summary>
    /// <param name="move">Сделанный ход.</param>
    /// <param name="milliseconds">Время поиска хода соперника; 0 — ход игрока или пас.</param>
    private void LogMove(Move move, double milliseconds = 0)
    {
        var color = StoneColorLabels.Label(move.Color);

        if (move.Type != MoveType.Play)
        {
            AppLogMessages.MovePassed(_log, _game.MoveNumber, color);
            return;
        }

        var point = BoardCoordinates.Label(move.Point, _game.Board.Size);

        if (milliseconds > 0)
        {
            // В журнал идёт точная подпись: движок, который сядет играть на этой доске (D-045).
            // Короткая подпись «нейросеть или перебор» годится для списка без доски, но в журнале
            // разбора она бесполезна — по ней не видно, чем уровень играл на самом деле.
            var level = EffectiveLevel();

            AppLogMessages.AiMovePlayed(
                _log,
                color,
                point,
                LevelChooser.Describe(level, _game.Board.Size, HasModelFor(_game.Board.Size)),
                milliseconds);
            return;
        }

        AppLogMessages.MovePlayed(_log, _game.MoveNumber, color, point);
    }

    /// <summary>Пишет в лог завершение партии и записывает её в историю, если она закончилась.</summary>
    /// <param name="recordHistory">
    /// Записывать ли партию в историю; <c>false</c> — просмотр загруженной завершённой партии,
    /// он журнал игрока не пополняет.
    /// </param>
    private void LogFinishedIfNeeded(bool recordHistory = true)
    {
        if (_game.Status == GameStatus.InProgress)
        {
            return;
        }

        AppLogMessages.GameFinished(_log, _game.Status.Name, Score, _game.MoveNumber);

        if (recordHistory)
        {
            RecordFinishedGameIfNeeded();
        }
    }

    /// <summary>Записывает завершённую живую партию в историю один раз.</summary>
    /// <remarks>
    /// Единая точка для всех режимов — с ИИ, с другом и по сети: запись попадает в <c>games.json</c>
    /// при первом завершении партии. Партия с непринятым счётом (<see cref="NeedsScoreConfirmation"/>)
    /// не записывается: её исход ещё не определён, а после «Доиграть» она завершится по-настоящему
    /// и попадёт в историю один раз. Повторный вызов дубликата не даёт: признак сбрасывается при
    /// новой, загруженной или возвращённой в игру партии. Ошибка записи не мешает играть — причина
    /// уходит в лог.
    /// </remarks>
    private void RecordFinishedGameIfNeeded()
    {
        if (_game.Status == GameStatus.InProgress)
        {
            return;
        }

        // Завершённая локальная партия к продолжению не предлагается: снимок очищается даже
        // при непринятом счёте и без хранилища истории. Сеть снимок не трогает.
        if (!_networkMode)
        {
            ClearActiveGame();
        }

        if (_historyStore is null
            || _finishedGameRecorded
            || NeedsScoreConfirmation)
        {
            return;
        }

        _finishedGameRecorded = true;

        var record = BuildGameRecord();
        var saved = _historyStore.Save(_historyStore.Load().Append(record));

        if (!saved.IsSuccess)
        {
            AppLogMessages.GameHistorySaveFailed(_log, saved.Error ?? "неизвестная причина");
        }
    }

    /// <summary>Собирает запись о текущей завершённой партии для истории.</summary>
    /// <returns>Запись с режимом, цветом игрока, исходом, ходами и длительностью.</returns>
    private GameRecord BuildGameRecord()
    {
        var mode = _networkMode ? GameMode.Network : _localFriendMode ? GameMode.Friend : GameMode.AI;
        var playerColor = mode == GameMode.Network
            ? _networkPlayerColor
            : mode == GameMode.Friend ? StoneColor.Black : _gamePlayerColor;

        // Сюда попадают только по-настоящему завершённые партии: счёт не принят — записи нет,
        // а после «Доиграть» исход считается уже по доигранной позиции.
        var winner = DecisiveWinner() ?? CurrentScore.Winner;
        var outcome = winner == StoneColor.Empty
            ? GameOutcome.Draw
            : winner == playerColor ? GameOutcome.Win : GameOutcome.Loss;

        var durationSeconds = (int)Math.Clamp(
            Math.Round(_clock.Elapsed.TotalSeconds, MidpointRounding.AwayFromZero),
            0,
            int.MaxValue);

        return new GameRecord
        {
            Id = Guid.NewGuid().ToString("N"),
            PlayedAt = _timeProvider.GetUtcNow(),
            Mode = mode,
            BoardSize = _game.Board.Size.Value,
            Komi = _game.Komi.Value,
            PlayerColor = playerColor,
            Outcome = outcome,
            MoveCount = _game.MoveNumber,
            DurationSeconds = durationSeconds,
            Difficulty = mode == GameMode.AI ? LevelChooser.Rank(EffectiveLevel()) : null,
            Notes = null
        };
    }

    /// <summary>Создаёт партию по настройкам.</summary>
    /// <param name="settings">Настройки партии.</param>
    /// <returns>Новая партия.</returns>
    private static GameState CreateGame(AppSettings settings) =>
        GameState.NewGame(settings.ToBoardSize(), settings.ToKomi());

    /// <summary>Играет ход AI, пока очередь за ним.</summary>
    private void ShowAiMoveIfNeeded()
    {
        if (_networkMode || _localFriendMode)
        {
            return;
        }

        var playerColor = _gamePlayerColor;

        while (_game.Status == GameStatus.InProgress && _game.ToMove != playerColor)
        {
            var from = AppLog.Time.GetTimestamp();
            var move = ComputeAiMove(CaptureAiPosition());
            var milliseconds = AppLog.Time.GetElapsedTime(from).TotalMilliseconds;

            if (TryPlay(move, milliseconds) || TryPlay(Move.Pass(_game.ToMove)))
            {
                continue;
            }

            // Партия не приняла ни ход селектора, ни пас: играть дальше нельзя (партия
            // завершена или состояние не даёт ходить). Пас как запасной вариант не даёт
            // партии остаться в состоянии «ходит соперник, но он не ходит».
            break;
        }

        NotifyAll();
    }

    /// <summary>Играет ходы соперника, пока очередь за ним; поиск идёт в фоне.</summary>
    /// <returns>Задача, завершающаяся, когда соперник ответил или поиск отменён.</returns>
    /// <remarks>
    /// <para>
    /// Один работник и одно поколение заявки: повторный вызов на той же позиции присоединяется
    /// к уже идущему поиску, а вызов на новой позиции отменяет прежнюю заявку и заменяет её.
    /// Так быстрые нажатия не накапливают задачи, ждущие общий замок <c>_aiLock</c>.
    /// </para>
    /// <para>
    /// Поиск вынесен в <see cref="Task.Run{TResult}(Func{TResult})"/>: селектор синхронный,
    /// а поток интерфейса занят отрисовкой. Отмена не прерывает уже начатый поиск — она
    /// запрещает применять его результат, поэтому перед применением проверяется актуальность
    /// заявки и номера хода.
    /// </para>
    /// </remarks>
    public Task PlayAiTurnAsync()
    {
        if (_networkMode || _localFriendMode)
        {
            return Task.CompletedTask;
        }

        var playerColor = _gamePlayerColor;

        // На паузе соперник не думает: его ход не должен прийти в остановленную партию.
        if (_clock.IsPaused || _game.Status != GameStatus.InProgress || _game.ToMove == playerColor)
        {
            return Task.CompletedTask;
        }

        AiRequest request;
        AiRequest? superseded = null;
        var startWorker = false;

        lock (_aiGate)
        {
            var key = CaptureAiRequestKey();

            // Тот же ход уже считается: второй вызов ждёт тот же поиск, а не заводит новый.
            if (_aiRequest is { Cancelled: false } current && current.Key == key)
            {
                return current.Completion.Task;
            }

            if (_aiRequest is { } old)
            {
                old.Cancelled = true;
                superseded = old;
            }

            _aiGeneration++;
            request = new AiRequest(_aiGeneration, key);
            _aiRequest = request;
            _aiCancellation = request.Cancellation;

            if (!_aiWorkerRunning)
            {
                _aiWorkerRunning = true;
                startWorker = true;
            }
        }

        SetAiErrorMessage(null);
        SetThinking(true);

        if (superseded is not null)
        {
            CancelAndDisposeRequest(superseded);
        }

        if (startWorker)
        {
            _ = RunAiWorkerAsync();
        }

        return request.Completion.Task;
    }

    /// <summary>Единственный цикл расчёта ходов соперника: следующий поиск после предыдущего.</summary>
    /// <returns>Задача цикла, завершающаяся, когда заявок больше нет.</returns>
    /// <remarks>
    /// Цикл ждёт окончания текущего <see cref="Task.Run(Action)"/> до запуска следующего,
    /// поэтому за замком <c>_aiLock</c> не выстраивается очередь задач. Устаревшая заявка
    /// не применяет свой результат и не трогает чужой CTS или признак раздумий.
    /// </remarks>
    private async Task RunAiWorkerAsync()
    {
        while (true)
        {
            AiRequest? request;

            lock (_aiGate)
            {
                request = _aiRequest;

                if (request is null || request.Cancelled)
                {
                    _aiWorkerRunning = false;
                    return;
                }

                request.Started = true;
            }

            Exception? failure = null;

            // Завершение заявки — в finally: исключение в post-processing (например, сбой
            // подписчика PropertyChanged/StateChanged) не должно оставлять работника занятым,
            // а ожидающий вызов — висеть без Completion.
            try
            {
                await ProcessAiRequestAsync(request).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                // Отмена — ожидаемый исход: результат поиска больше не нужен.
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                failure = exception;
            }
            catch (OutOfMemoryException exception)
            {
                failure = exception;
            }
            finally
            {
                FinishAiRequest(request, failure);
            }
        }
    }

    /// <summary>Завершает заявку: снимает её, освобождает CTS, будит ожидающих и сбрасывает раздумья.</summary>
    /// <param name="request">Завершаемая заявка.</param>
    /// <param name="failure">Ошибка обработки заявки или <c>null</c>.</param>
    /// <remarks>
    /// Уведомление <see cref="IsThinking"/> может бросить исключение из подписчика вида; оно
    /// логируется и не мешает очистке заявки и завершению <see cref="AiRequest.Completion"/>.
    /// Иначе следующий <see cref="PlayAiTurnAsync"/> не запустил бы работника и повис бы навсегда.
    /// </remarks>
    private void FinishAiRequest(AiRequest request, Exception? failure)
    {
        ArgumentNullException.ThrowIfNull(request);

        var wasCurrent = false;

        lock (_aiGate)
        {
            if (ReferenceEquals(_aiRequest, request))
            {
                _aiRequest = null;
                _aiCancellation = null;
                wasCurrent = true;
            }
        }

        try
        {
            DisposeRequestCancellation(request);
        }
        finally
        {
            try
            {
                if (wasCurrent)
                {
                    try
                    {
                        SetThinking(false);
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        LogAiNotificationFailed(_log, exception.GetType().Name);
                    }

                    // Ход ИИ закончился: очередь снова у игрока. Запускаем фоновую оценку
                    // позиции и цены последнего хода игрока (сеть MCTS больше не занята).
                    try
                    {
                        SyncGameEvaluation();
                        NotifyGameEvaluationChanged();
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        LogAiNotificationFailed(_log, exception.GetType().Name);
                    }
                }
            }
            finally
            {
                if (failure is not null)
                {
                    // Нехватку памяти ожидающий вызов обязан увидеть, как и раньше.
                    request.Completion.TrySetException(failure);
                }
                else
                {
                    request.Completion.TrySetResult();
                }
            }
        }
    }

    /// <summary>Играет ходы одной заявки, пока очередь за соперником и заявка актуальна.</summary>
    /// <param name="request">Заявка на ход соперника.</param>
    /// <returns>Задача, завершающаяся, когда соперник ответил, заявка отменена или партия изменилась.</returns>
    private async Task ProcessAiRequestAsync(AiRequest request)
    {
        var playerColor = _gamePlayerColor;

        try
        {
            // Пауза во время раздумий выходит из цикла: необязательно ждать, пока поиск заметит отмену.
            while (IsRequestCurrent(request)
                && _game.Status == GameStatus.InProgress
                && _game.ToMove != playerColor
                && !_clock.IsPaused)
            {
                var moveNumber = _game.MoveNumber;

                // Снимок берётся в потоке интерфейса до Task.Run: пока фон считает ход, партия
                // может быть отменена или пересоздана, и фон не имеет права читать живой _game.
                var position = CaptureAiPosition();
                var from = AppLog.Time.GetTimestamp();
                var move = await Task.Run(() => ComputeAiMove(position)).ConfigureAwait(true);
                var milliseconds = AppLog.Time.GetElapsedTime(from).TotalMilliseconds;

                if (!IsRequestCurrent(request) || _game.MoveNumber != moveNumber)
                {
                    // Партия изменилась, пока считали: устаревший ход не играем.
                    AppLogMessages.AiSearchCancelled(_log);
                    return;
                }

                if (!await TryPlayWithScoringAsync(move, milliseconds).ConfigureAwait(true)
                    && !await TryPlayWithScoringAsync(Move.Pass(_game.ToMove)).ConfigureAwait(true))
                {
                    break;
                }

                if (!IsRequestCurrent(request))
                {
                    return;
                }

                NotifyAll();
            }
        }
        catch (OperationCanceledException)
        {
            // Отмена — ожидаемый исход: результат поиска больше не нужен.
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Поздний отказ отменённого или устаревшего поиска относится к прошлой партии:
            // его ошибка и пас испортили бы новую партию, а сброс IsThinking — новую задачу.
            if (!IsRequestCurrent(request))
            {
                return;
            }

            // Регрессия G1#1/G3#3: отказ нейросети (AiException) или нарушение инварианта AI
            // раньше выходил из fire-and-forget задачи и терялся, а партия зависала на ходе
            // соперника. Причина попадает в лог и на экран, а безопасный пас возвращает ход
            // игроку, чтобы партия осталась играбельной.
            await HandleAiFailureAsync(exception, playerColor).ConfigureAwait(true);
        }
    }

    /// <summary>Считает ход соперника в фоне и наблюдает нехватку памяти.</summary>
    /// <returns>Задача, завершающаяся без исключения.</returns>
    /// <remarks>
    /// <see cref="PlayAiTurnAsync"/> намеренно пропускает <see cref="OutOfMemoryException"/>:
    /// ожидающий вызов должен увидеть катастрофический отказ. Но этот путь запускается
    /// fire-and-forget, и исключение необработанной задачи терялось бы до сборки мусора.
    /// Обёртка перехватывает OOM и пишет причину в лог.
    /// </remarks>
    private async Task PlayAiTurnInBackgroundAsync()
    {
        try
        {
            await PlayAiTurnAsync().ConfigureAwait(true);
        }
        catch (OutOfMemoryException exception)
        {
            LogAiTurnOutOfMemory(_log, exception.GetType().Name);
        }
    }

    /// <summary>Проверяет, что заявка всё ещё текущая и её результат можно применять.</summary>
    /// <param name="request">Проверяемая заявка.</param>
    /// <returns><c>true</c>, если заявка не отменена и остаётся единственной активной.</returns>
    private bool IsRequestCurrent(AiRequest request)
    {
        lock (_aiGate)
        {
            return ReferenceEquals(_aiRequest, request) && !request.Cancelled;
        }
    }

    /// <summary>Снимает неизменяемый ключ позиции для объединения одинаковых заявок ИИ.</summary>
    /// <returns>Ключ, по которому видно, что два вызова просят ход для одной и той же позиции.</returns>
    private AiRequestKey CaptureAiRequestKey() => new(
        _game,
        _game.Board,
        _game.ToMove,
        _game.MoveNumber,
        _game.Status,
        EffectiveLevel(),
        _settings.ToBoardSize(),
        global::GoEngine.App.App.ModelsDirectory);

    /// <summary>Обрабатывает сбой поиска хода соперника: лог, сообщение игроку и безопасный пас.</summary>
    /// <param name="exception">Исключение, которое сорвало поиск.</param>
    /// <param name="playerColor">Цвет игрока: пас делает соперник, пока очередь не у игрока.</param>
    /// <returns>Задача обработки отказа.</returns>
    private async Task HandleAiFailureAsync(Exception exception, StoneColor playerColor)
    {
        var expected = exception is AiException or DomainException;
        var reason = expected ? exception.Message : "внутренняя ошибка";

        if (expected)
        {
            LogAiTurnFailed(_log, exception.Message);
        }
        else
        {
            LogAiTurnCrashed(_log, exception.GetType().Name);
        }

        // Ожидаемые AiException/DomainException несут русский текст приложения — его и показываем;
        // непредвиденные исключения остаются за общей формулировкой, подробности уже в логе.
        SetAiErrorMessage($"Соперник не смог сделать ход: {reason}. Ход передан вам.");

        if (_game.Status == GameStatus.InProgress
            && _game.ToMove != playerColor
            && !_clock.IsPaused
            && await TryPlayWithScoringAsync(Move.Pass(_game.ToMove)).ConfigureAwait(true))
        {
            NotifyAll();
        }
    }

    /// <summary>Запрещает применять результат идущего поиска и освобождает отмену.</summary>
    /// <remarks>
    /// Сам поиск не прерывается: селектор синхронный и токена не принимает. Поэтому отмена
    /// означает «результат не применять» — очередь остаётся за игроком. CTS освобождается сразу,
    /// а работник при завершении проверяет, что его заявка всё ещё текущая, и не трогает чужую.
    /// </remarks>
    public void CancelThinking()
    {
        AiRequest? request;

        lock (_aiGate)
        {
            request = _aiRequest;
            _aiRequest = null;
            _aiCancellation = null;

            if (request is null)
            {
                return;
            }

            request.Cancelled = true;
        }

        CancelAndDisposeRequest(request);
        SetThinking(false);
    }

    /// <summary>Отменяет заявку, освобождает её CTS и завершает ожидающий вызов.</summary>
    /// <param name="request">Отменяемая заявка.</param>
    private void CancelAndDisposeRequest(AiRequest request)
    {
        bool cancel;

        lock (_aiGate)
        {
            cancel = !request.Disposed;

            if (cancel)
            {
                request.Disposed = true;
            }

            request.Cancelled = true;
        }

        if (cancel)
        {
            request.Cancellation.Cancel();
            request.Cancellation.Dispose();
        }

        // Уже считающуюся заявку завершит работник после возврата из Task.Run: ожидающий
        // вызов обязан увидеть конец расчёта, как и раньше. Заявка, которую работник ещё
        // не начинал, не запустится вовсе — её ожидание завершается сразу.
        if (!request.Started)
        {
            request.Completion.TrySetResult();
        }
    }

    /// <summary>Освобождает CTS заявки после нормального завершения поиска.</summary>
    /// <param name="request">Завершённая заявка.</param>
    private void DisposeRequestCancellation(AiRequest request)
    {
        bool dispose;

        lock (_aiGate)
        {
            dispose = !request.Disposed;

            if (dispose)
            {
                request.Disposed = true;
            }
        }

        if (dispose)
        {
            request.Cancellation.Dispose();
        }
    }

    /// <summary>Снимает неизменяемую копию позиции для расчёта хода, пока поток владеет партией.</summary>
    /// <returns>Копия доски с историей суперко, очередь, коми, ходы, уровень и каталог моделей.</returns>
    /// <remarks>
    /// Вызывается только в потоке интерфейса (или в синхронном пути под тем же владением):
    /// <see cref="GameState.Moves"/> — представление изменяемого списка, а доска делит с партией
    /// историю суперко. Копия отвязывает фоновый поиск от последующих ходов, отмены и новой партии.
    /// </remarks>
    private AiPositionSnapshot CaptureAiPosition()
    {
        Move[] moves = [.. _game.Moves];

        return new AiPositionSnapshot(
            _game.Board.WithHistory(_game.History.CreateCopy()),
            _game.ToMove,
            _game.Komi,
            Array.AsReadOnly(moves),
            EffectiveLevel(),
            _settings.ToBoardSize(),
            global::GoEngine.App.App.ModelsDirectory);
    }

    /// <summary>Считает ход соперника по снимку позиции; вызывается и из фона, поэтому поиски сериализуются.</summary>
    /// <param name="position">Неизменяемый снимок позиции, снятый до ухода в фон.</param>
    /// <returns>Ход селектора для позиции снимка.</returns>
    /// <remarks>
    /// Загрузка модели — тяжёлая операция (создание ONNX-сессии), поэтому она живёт здесь, а не
    /// в <see cref="HasModelFor"/>. Если модель для пары «размер + каталог» не загрузилась, пара
    /// запоминается недоступной, а ход для этой партии делает 10 кю без сети: игрок не должен
    /// получать пас на каждом ходу из-за повреждённого файла.
    /// </remarks>
    private Move ComputeAiMove(AiPositionSnapshot position)
    {
        // Random не потокобезопасен, а синхронный и фоновый пути не должны пересекаться.
        lock (_aiLock)
        {
            var evaluator = _evaluator;
            var modelsDirectory = position.ModelsDirectory;

            if (!IsModelUsable(position.BoardSize.Value, modelsDirectory))
            {
                evaluator = null;
                modelsDirectory = null;
            }

            IMoveSelector selector;

            try
            {
                selector = AiFactory.Create(
                    position.Level,
                    _random,
                    position.BoardSize,
                    evaluator,
                    modelsDirectory);

                // Уровни с необязательной сетью (кю и 1 дан) при отказе загрузки молча играют
                // перебором: AiFactory не бросает исключение, поэтому запоминаем отказ здесь.
                if (evaluator is not null
                    && modelsDirectory is not null
                    && selector is MctsMoveSelector { UsesNetwork: false })
                {
                    RememberModelUnavailable(position.BoardSize.Value, modelsDirectory, "загрузка вернула false");
                }
                else if (evaluator is not null
                    && modelsDirectory is not null
                    && selector is MctsMoveSelector { UsesNetwork: true })
                {
                    // Модель для этой доски уже загружена ходом ИИ: фоновой оценке не нужно
                    // повторно дёргать LoadModelForBoardSize.
                    RememberModelLoaded(position.BoardSize.Value, modelsDirectory);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                if (evaluator is null || modelsDirectory is null)
                {
                    // Отказ без попытки загрузки — не про повреждённую модель: пусть его
                    // обработает PlayAiTurnAsync с сообщением игроку и безопасным пасом.
                    throw;
                }

                RememberModelUnavailable(position.BoardSize.Value, modelsDirectory, exception.GetType().Name);

                // Откат на уровень без сети для этого хода: 10 кю играет перебором и модель не просит.
                selector = AiFactory.Create(
                    DifficultyLevel.Kyu10,
                    _random,
                    position.BoardSize,
                    evaluator: null,
                    modelsDirectory: null);
            }

            if (selector is not MctsMoveSelector mcts)
            {
                throw new AiException($"Селектор {selector.Name} не поддерживает выбор хода по снимку позиции.");
            }

            return mcts.SelectMove(position.Board, position.ToMove, position.Komi, position.Moves);
        }
    }

    /// <summary>Запоминает, что модель для пары «размер + каталог» не загрузилась.</summary>
    /// <param name="size">Сторона доски.</param>
    /// <param name="directory">Каталог, из которого грузили модель.</param>
    /// <param name="reason">Краткая причина отказа без машинного пути.</param>
    private void RememberModelUnavailable(int size, string directory, string reason)
    {
        bool added;

        lock (_modelGate)
        {
            added = _unavailableModels.Add((size, directory));
            _loadedModels.Remove((size, directory));
        }

        if (added)
        {
            AppLogMessages.ModelsUnavailable(
                _log,
                $"модель для доски {size} не загружена ({reason})");
        }
    }

    /// <summary>Запоминает, что модель для пары «размер + каталог» успешно загружена.</summary>
    /// <param name="size">Сторона доски.</param>
    /// <param name="directory">Каталог, из которого загружена модель.</param>
    private void RememberModelLoaded(int size, string directory)
    {
        lock (_modelGate)
        {
            _loadedModels.Add((size, directory));
        }
    }

    /// <summary>Известно ли, что модель для пары «размер + каталог» уже загружена.</summary>
    /// <param name="size">Сторона доски.</param>
    /// <param name="directory">Каталог моделей.</param>
    /// <returns><c>true</c>, если загрузка для этой пары уже подтверждена.</returns>
    private bool IsModelLoadedKnown(int size, string? directory)
    {
        if (directory is null)
        {
            return false;
        }

        lock (_modelGate)
        {
            return _loadedModels.Contains((size, directory));
        }
    }

    /// <summary>Уровень партии с оглядкой на доступность сети.</summary>
    /// <returns>Уровень, которым играет соперник.</returns>
    /// <remarks>
    /// Ступени с обязательной сетью (1 и 5 кю, 5 дан) играют только с моделью (D-038).
    /// Если модель не загружена, уровень заменяется на 10 кю: партия не должна срываться
    /// из-за настроек, которые интерфейс и так не предлагает. 1 дан сети не требует: без неё
    /// он играет перебором по времени и остаётся выбранным.
    /// </remarks>
    private DifficultyLevel EffectiveLevel()
    {
        var level = _settings.ToDifficultyLevel();
        var size = _settings.ToBoardSize();

        return level.NeedsNetwork && !HasModelFor(size)
            ? DifficultyLevel.Kyu10
            : level;
    }

    /// <summary>Отмечает начало и конец поиска хода соперника.</summary>
    /// <param name="thinking">Идёт поиск.</param>
    private void SetThinking(bool thinking)
    {
        if (_isThinking == thinking)
        {
            return;
        }

        _isThinking = thinking;
        OnPropertyChanged(nameof(IsThinking));
    }

    /// <summary>Меняет сообщение об отказе соперника и уведомляет виды только при изменении.</summary>
    /// <param name="message">Новое сообщение или <c>null</c>, если отказа нет.</param>
    private void SetAiErrorMessage(string? message)
    {
        if (_aiErrorMessage == message)
        {
            return;
        }

        _aiErrorMessage = message;
        OnPropertyChanged(nameof(AiErrorMessage));
    }

    /// <summary>Играет ход в партии и учитывает снятые камни.</summary>
    /// <param name="move">Ход.</param>
    /// <param name="aiMilliseconds">Время поиска хода соперника; 0 — ход игрока или пас.</param>
    /// <param name="autoPass">Вынужденный пас по таймеру: партию не завершает.</param>
    /// <param name="deferFinishedScoring">
    /// При завершении партии не писать итог в журнал и не считать мёртвые синхронно: вызывающий
    /// сначала подготовит предложение в фоне (<see cref="CompleteFinishedScoringAsync"/>).
    /// </param>
    /// <returns><c>true</c>, если правила его приняли.</returns>
    /// <remarks>Снятые камни всегда принадлежат сопернику ходившего: пас ничего не снимает.</remarks>
    private bool TryPlay(Move move, double aiMilliseconds = 0, bool autoPass = false, bool deferFinishedScoring = false)
    {
        // Ход игрока в партии с ИИ: запоминаем позицию до хода, чтобы после ответа ИИ
        // посчитать цену хода (по очкам или вероятности победы) в фоне.
        var captureCost = !_networkMode
            && !_localFriendMode
            && _game.Status == GameStatus.InProgress
            && move.Color == _gamePlayerColor
            && (move.Type == MoveType.Play || move.Type == MoveType.Pass);
        Board? boardBefore = null;
        IReadOnlyList<Move>? movesBefore = null;

        if (captureCost)
        {
            // История суперко у доски общая с партией и растёт вместе с ней: снимку нужна
            // собственная копия, иначе сыгранный ход после ответа ИИ выглядел бы повтором.
            boardBefore = SnapshotBoardForEvaluation(_game.Board);
            movesBefore = Array.AsReadOnly(_game.Moves.ToArray());
        }

        var played = autoPass ? _game.PlayAutoPass(move) : _game.Play(move);

        if (!played.IsSuccess)
        {
            AppLogMessages.MoveRejected(
                _log,
                StoneColorLabels.Label(move.Color),
                move.Type == MoveType.Play ? BoardCoordinates.Label(move.Point, _game.Board.Size) : "пас",
                played.Error ?? "правила не приняли ход");

            return false;
        }

        // Серийный номер растёт и уведомляет вид только здесь: так вид отличает настоящий ход
        // от отмены, возврата, новой партии и загрузки SGF (регрессия аудита W3 со звуком без хода).
        _moveRevision++;
        OnPropertyChanged(nameof(MoveRevision));

        if (captureCost)
        {
            CapturePendingMoveCost(boardBefore!, move.Color, movesBefore!, move);
            ClearHintState();
        }
        else
        {
            // Ход ИИ: показанная подсказка снимается, ожидание подсказки сохраняется до его хода.
            HideShownHint();
        }

        // Пленных ведёт партия (GameState), а пометки мёртвых относятся к прежней позиции: после
        // любого принятого хода согласование начинается заново. Заодно партия сама сообщает,
        // не завершилась ли она двумя пасами, — по этому признаку и включается согласование.
        _scoring.Sync(_game.Board, _game.Status);
        InvalidateScoreCache();

        LogMove(move, aiMilliseconds);

        // Асинхронный путь сначала считает мёртвые в фоне и только потом пишет итог в журнал
        // и уведомляет вид: иначе первый же Score запустил бы перебор в потоке интерфейса.
        if (!deferFinishedScoring || _game.Status == GameStatus.InProgress)
        {
            LogFinishedIfNeeded();
        }

        // Партия завершилась этим ходом — время партии больше не считается.
        StopClockIfFinished();

        return true;
    }

    /// <summary>Играет ход и при завершении партии готовит мёртвые в фоне.</summary>
    /// <param name="move">Ход.</param>
    /// <param name="aiMilliseconds">Время поиска хода соперника; 0 — ход игрока или пас.</param>
    /// <param name="autoPass">Вынужденный пас по таймеру: партию не завершает.</param>
    /// <returns><c>true</c>, если правила приняли ход.</returns>
    private async Task<bool> TryPlayWithScoringAsync(Move move, double aiMilliseconds = 0, bool autoPass = false)
    {
        if (!TryPlay(move, aiMilliseconds, autoPass, deferFinishedScoring: true))
        {
            return false;
        }

        if (_game.Status != GameStatus.InProgress)
        {
            await CompleteFinishedScoringAsync().ConfigureAwait(true);
        }

        return true;
    }

    /// <summary>Считает мёртвые для завершённой позиции в фоне и применяет результат в UI.</summary>
    /// <returns><c>true</c>, если результат применён к текущей партии.</returns>
    /// <remarks>
    /// Полный перебор мёртвых не выполняется в потоке интерфейса: снимок доски неизменяем,
    /// а результат принимается только при совпадении позиции и состояния — гонка с новой
    /// партией или отменой отбрасывает устаревшее предложение.
    /// </remarks>
    private async Task<bool> CompleteFinishedScoringAsync(bool recordHistory = true)
    {
        var board = _game.Board;
        var status = _game.Status;
        var proposal = await Task.Run(() => ScoringState.ComputeProposal(board, status)).ConfigureAwait(true);

        if (!_scoring.TryStoreProposal(board, status, proposal))
        {
            return false;
        }

        LogFinishedIfNeeded(recordHistory);
        return true;
    }

    /// <summary>Пометки мёртвых изменились: панель показывает новый счёт и разметку.</summary>
    /// <param name="sender">Согласование подсчёта.</param>
    /// <param name="e">Признак события; не используется.</param>
    private void OnDeadChanged(object? sender, EventArgs e) => NotifyScoringChanged();

    /// <summary>Сообщает виду обо всём, что зависит от пометок мёртвых.</summary>
    /// <remarks>
    /// Счёт и разметка территории считаются по доске без мёртвых камней, поэтому клик по группе
    /// меняет не только пометки: без этих уведомлений панель показывала бы старый счёт. Тот же
    /// список нужен и разметке территории: она показывает пометки и числа, а от оценки зависят
    /// ровно эти свойства — разойдись списки, панель показала бы разметку без чисел.
    /// </remarks>
    private void NotifyScoringChanged()
    {
        InvalidateScoreCache();

        foreach (var name in new[]
        {
            nameof(DeadPoints),
            nameof(DeadRevision),
            nameof(Territory),
            nameof(HasTerritory),
            nameof(ScoreBreakdown),
            nameof(Score),
            nameof(ScoreDetail),
            nameof(ScoreJapanese),
            nameof(ScoreChinese),
            nameof(ScoreDeadGroups),
            nameof(Outcome),
            nameof(HasOutcome),
            nameof(ResultHeadline),
            nameof(ResultDetail),
            nameof(ResultScoreLine),
            nameof(ResultCaption),
            nameof(ResultTone),
            nameof(Margin),
            nameof(PrisonersLine),
            nameof(IsPositionUnfinished),
            nameof(NeedsScoreConfirmation),
            nameof(DetailsStatusLine),
            nameof(DetailsFieldRows),
            nameof(DetailsScoreRows),
            nameof(BlackScoreText),
            nameof(WhiteScoreText),
            nameof(TurnLineText),
            nameof(MobileStatusLine),
            nameof(MobileStatusSecondLine),
            nameof(IsBlackTurnActive),
            nameof(IsWhiteTurnActive)
        })
        {
            OnPropertyChanged(name);
        }

        NotifyStateChanged();
    }

    /// <summary>Японская величина со слагаемыми: территория плюс пленные, у белых ещё коми.</summary>
    /// <param name="score">Итог подсчёта.</param>
    /// <returns>Например, «Японская: чёрные 18 (территория 11 + пленные 7) : 22.5 белые (территория 16 + пленные 1 + коми 5.5)».</returns>
    /// <remarks>
    /// Пленные берутся из самого итога, а не из счётчиков партии: в итог входят и камни, признанные
    /// мёртвыми, которых счётчики не знают. Без слагаемых соседняя строка разбора площади не
    /// сходилась со счётом и выглядела ошибкой подсчёта (жалоба пользователя 2026-10-02).
    /// </remarks>
    private static string JapaneseLine(FinalScore score) =>
        $"Японская: чёрные {score.BlackTerritoryPoints} (территория {score.BlackTerritory} + пленные {score.BlackPrisoners}) : "
        + $"{score.WhiteTerritoryPoints + score.Komi.Value} белые (территория {score.WhiteTerritory} + пленные {score.WhitePrisoners} + коми {score.Komi.Value})";

    /// <summary>Китайская величина со слагаемыми: камни плюс территория, у белых ещё коми.</summary>
    /// <param name="score">Итог подсчёта.</param>
    /// <returns>Например, «Китайская: чёрные 40 (камни 29 + территория 11) : 46.5 белые (камни 25 + территория 16 + коми 5.5)».</returns>
    /// <remarks>Пленные в китайской величине не считаются: снятый камень уже вернул своё очко
    /// территорией. Камни и территория названы отдельно — иначе число не проверить.</remarks>
    private static string ChineseLine(FinalScore score) =>
        $"Китайская: чёрные {score.BlackArea} (камни {score.BlackStones} + территория {score.BlackTerritory}) : "
        + $"{score.WhiteArea + score.Komi.Value} белые (камни {score.WhiteStones} + территория {score.WhiteTerritory} + коми {score.Komi.Value})";

    /// <summary>Мёртвые группы и нейтральные точки: что снято и что не засчитано никому.</summary>
    /// <param name="score">Итог подсчёта.</param>
    /// <returns>Например, «Мёртвые группы: белые 3 (в пленные чёрным) · чёрные 0 · нейтральных точек 0».</returns>
    /// <remarks>Пометка означает всю группу, поэтому точек с камнями каждого цвета довольно:
    /// список мёртвых всегда развёрнут по группам (клик и перебор разворачивают его сами).</remarks>
    private string DeadLine(FinalScore score)
    {
        var dead = _scoring.DeadStones;

        // Пометка означает всю группу, поэтому точек с камнями каждого цвета достаточно:
        // список мёртвых всегда развёрнут по группам (Endgame.ProposeDead).
        var deadBlack = dead.Count(point => _game.Board.At(point) == StoneColor.Black);
        var deadWhite = dead.Count - deadBlack;

        return $"Мёртвые группы: белые {deadWhite} (в пленные чёрным) · чёрные {deadBlack} · нейтральных точек {score.Neutral}";
    }

    /// <summary>Итог по текущему состоянию: считается по пометкам и меняется вместе с ними.</summary>
    /// <remarks>
    /// Итог кэшируется до следующего изменения состояния: панель читает его десятками свойств,
    /// а каждый расчёт обходит доску и суммирует территорию с пленными. Инвалидация — в начале
    /// <see cref="NotifyAll"/> и <see cref="NotifyScoringChanged"/>, а также сразу после
    /// синхронизации подсчёта с новой позицией или правилом.
    /// </remarks>
    private FinalScore CurrentScore
    {
        get
        {
            if (_cachedScore is { } cached)
            {
                return cached;
            }

            var score = _scoring.CurrentScore;
            _cachedScore = score;
            _scoreCalculationCount++;

            return score;
        }
    }

    /// <summary>Сколько раз итог партии считался по-настоящему (для проверок кэша).</summary>
    internal int ScoreCalculationCount => _scoreCalculationCount;

    /// <summary>Сбрасывает кэш итога и победителя по способу завершения.</summary>
    private void InvalidateScoreCache()
    {
        _cachedScore = null;
        _decisiveWinnerCached = false;
        _decisiveWinnerCache = null;
    }

    /// <summary>Доска подсчёта: без помеченных мёртвых камней.</summary>
    /// <remarks>Территория и владение считаются по ней, а не по игровой доске: иначе мёртвый камень
    /// внутри чужого владения отменял бы территорию соперника.</remarks>
    private Board ScoringBoard => _scoring.ScoringBoard;

    /// <summary>Считает итог по пометкам мёртвых и не принимает территорию на недоигранной позиции.</summary>
    /// <param name="dead">Помеченные мёртвыми камни.</param>
    /// <returns>Итог партии: на явно недоигранной позиции — без территории.</returns>
    /// <remarks>
    /// Территория — пустые точки, окружённые камнями одного цвета (<c>GO_RULES.md</c>, п. 9).
    /// На доске, где вторая сторона не поставила ни камня, «окружённой» оказывается вся доска:
    /// формально это следует из определения, но итогом партии не является. Поэтому на такой
    /// позиции пустые точки остаются нейтральными, а в счёте стоят только пленные и коми
    /// (N2 отчёта QA 2026-10-17). Камни при этом считаются как обычно — китайской величине
    /// они нужны.
    /// </remarks>
    private FinalScore ScoreOf(IReadOnlyCollection<Point> dead)
    {
        var score = _game.FinalScore(dead, ScoringRule);

        if (!IsPositionUnfinished)
        {
            return score;
        }

        return score with
        {
            BlackTerritory = 0,
            WhiteTerritory = 0,
            Neutral = score.BlackTerritory + score.WhiteTerritory + score.Neutral
        };
    }

    /// <summary>Владение точками для разметки: на недоигранной позиции пустые точки нейтральны.</summary>
    /// <returns>Цвет каждой точки доски в порядке обхода.</returns>
    /// <remarks>
    /// Считает <see cref="Scorer.Ownership"/> по доске подсчёта — второго подсчёта территории
    /// в проекте нет. Недоигранная позиция отличается только тем, что владение пустых точек
    /// снимается: доска, камни и пометки мёртвых остаются теми же, что и в счёте.
    /// </remarks>
    private IReadOnlyList<StoneColor> OwnershipOfScoringBoard()
    {
        var board = ScoringBoard;
        var ownership = Scorer.Ownership(board);

        if (!IsPositionUnfinished)
        {
            return ownership;
        }

        var neutral = new StoneColor[ownership.Count];
        Array.Fill(neutral, StoneColor.Empty);

        foreach (var point in board.AllPoints())
        {
            if (board.At(point) != StoneColor.Empty)
            {
                var index = (point.Y * board.Size.Value) + point.X;

                neutral[index] = ownership[index];
            }
        }

        return neutral;
    }

    /// <summary>Ставила ли сторона хотя бы один камень за партию.</summary>
    /// <param name="color">Цвет стороны.</param>
    /// <returns><c>true</c>, если в истории есть ход камнем этого цвета.</returns>
    /// <remarks>
    /// Пас ходом не считается: сторона, которая только пасовала, партию не играла.
    /// Снятые камни тоже игрались — поэтому смотреть надо на историю, а не на доску.
    /// </remarks>
    private bool HasPlayed(StoneColor color) =>
        _game.Moves.Any(move => move.Type == MoveType.Play && move.Color == color);

    /// <summary>Сообщает об изменении всех свойств партии.</summary>
    /// <remarks>Свойства выводятся из одной партии, поэтому после хода меняются все сразу.</remarks>
    private void NotifyAll()
    {
        // Оценка позиции и подсказка синхронизируются до рассылки свойств: вид в одном пакете
        // видит и новую позицию, и актуальное состояние оценки («Оценка…» или результат).
        SyncGameEvaluation();
        InvalidateScoreCache();
        RefreshLabels();

        foreach (var name in GameEvaluationPropertyNames)
        {
            OnPropertyChanged(name);
        }

        foreach (var name in new[]
        {
            nameof(Board),
            nameof(LastMove),
            nameof(LastCaptured),
            nameof(ToMove),
            nameof(IsBlackTurn),
            nameof(IsGameInProgress),
            nameof(ToMoveColor),
            nameof(MoveNumber),
            nameof(TurnPillText),
            nameof(TurnNumberText),
            nameof(TurnHeadline),
            nameof(TurnEyebrowText),
            nameof(TurnLineText),
            nameof(BlackScoreText),
            nameof(WhiteScoreText),
            nameof(IsBlackTurnActive),
            nameof(IsWhiteTurnActive),
            nameof(GameMetaText),
            nameof(TopMetaText),
            nameof(MobileStatusLine),
            nameof(MobileStatusSecondLine),
            nameof(Komi),
            nameof(BoardMaterial),
            nameof(ScoringRule),
            nameof(Score),
            nameof(ScoreDetail),
            nameof(ScoreJapanese),
            nameof(ScoreChinese),
            nameof(ScoreDeadGroups),
            nameof(DeadPoints),
            nameof(DeadRevision),
            nameof(Status),
            nameof(Level),
            nameof(LevelDescription),
            nameof(PlayerColor),
            nameof(IsPlayerBlack),
            nameof(IsPlayerWhite),
            nameof(OpponentColor),
            nameof(ShowsColorIndicators),
            nameof(ShowsSideColors),
            nameof(SidesColorShortText),
            nameof(SidesColorFullText),
            nameof(CapturedBlack),
            nameof(CapturedWhite),
            nameof(Captures),
            nameof(PrisonersLine),
            nameof(Outcome),
            nameof(HasOutcome),
            nameof(ResultHeadline),
            nameof(ResultDetail),
            nameof(ResultScoreLine),
            nameof(ResultCaption),
            nameof(ResultTone),
            nameof(Margin),
            nameof(IsPositionUnfinished),
            nameof(NeedsScoreConfirmation),
            nameof(DetailsStatusLine),
            nameof(DetailsFieldRows),
            nameof(DetailsScoreRows),
            nameof(IsGameStarted),
            nameof(IsGameRunning),
            nameof(IsGamePaused),
            nameof(ClockDisplay),
            nameof(ClockShortDisplay),
            nameof(CanPauseClock),
            nameof(CanResumeClock),
            nameof(CanTogglePause),
            nameof(CanAbortGame),
            nameof(CanFinishGame),
            nameof(CanPlayMove),
            nameof(CanPass),
            nameof(IsFirstMove),
            nameof(ShowTerritory),
            nameof(CanToggleTerritory),
            nameof(CanUndo),
            nameof(CanRedo),
            nameof(HasTerritory),
            nameof(Territory),
            nameof(ScoreBreakdown),
            nameof(CurrentLevel),
            nameof(SelectedLevelIndex),
            nameof(SelectedSizeIndex),
            nameof(LevelHint),
            nameof(HasLevelHint),
            nameof(IsNetworkGame),
            nameof(IsNetworkHost),
            nameof(CanStartNewGame),
            nameof(CanChangeGameSettings),
            nameof(IsNetworkMyTurn),
            nameof(NetworkStatusText),
            nameof(NetworkTurnText),
            nameof(NetworkOpponentAvatarId),
            nameof(NetworkPlayerColorText),
            nameof(NetworkOpponentColorText),
            nameof(CanLeaveNetwork),
            nameof(IsNetworkNoticeVisible),
            nameof(NetworkNoticeText),
            nameof(IsNetworkTimerWarningVisible),
            nameof(NetworkTimerWarningText),
            nameof(IsNetworkTimerUrgent),
            nameof(IsNetworkDisconnected),
            nameof(NetworkReconnectSecondsLeft),
            nameof(IsNetworkTerminal),
            nameof(NetworkBannerTitle),
            nameof(NetworkBannerText),
            nameof(NetworkBannerLeaveText),
            nameof(IsNetworkBannerVisible),
            nameof(IsNetworkBannerCanWait)
        })
        {
            OnPropertyChanged(name);
        }

        NotifyStateChanged();
    }

    /// <summary>Сообщает виду, что пакет изменений состояния завершён.</summary>
    private void NotifyStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Сообщает об изменении свойства.</summary>
    /// <param name="propertyName">Имя свойства.</param>
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    /// <summary>Пишет в лог ожидаемый отказ хода соперника.</summary>
    /// <param name="logger">Логгер партии.</param>
    /// <param name="reason">Причина отказа словами.</param>
    [LoggerMessage(EventId = 1095, Level = LogLevel.Warning, Message = "Ход соперника не выполнен: {Reason}")]
    private static partial void LogAiTurnFailed(ILogger logger, string reason);

    /// <summary>Пишет в лог непредвиденную ошибку хода соперника: тип исключения, без стека в тексте.</summary>
    /// <param name="logger">Логгер партии.</param>
    /// <param name="exceptionType">Тип исключения.</param>
    [LoggerMessage(EventId = 1096, Level = LogLevel.Error, Message = "Ход соперника не выполнен: непредвиденная ошибка {ExceptionType}")]
    private static partial void LogAiTurnCrashed(ILogger logger, string exceptionType);

    /// <summary>Пишет в лог нехватку памяти при фоновом ходе соперника: тип исключения, без стека в тексте.</summary>
    /// <param name="logger">Логгер партии.</param>
    /// <param name="exceptionType">Тип исключения.</param>
    [LoggerMessage(EventId = 1094, Level = LogLevel.Error, Message = "Ход соперника не выполнен: не хватило памяти ({ExceptionType})")]
    private static partial void LogAiTurnOutOfMemory(ILogger logger, string exceptionType);

    /// <summary>Пишет в лог сбой подписчика при завершении хода соперника: тип исключения, без стека.</summary>
    /// <param name="logger">Логгер партии.</param>
    /// <param name="exceptionType">Тип исключения.</param>
    [LoggerMessage(EventId = 1097, Level = LogLevel.Warning, Message = "Сбой подписчика после хода соперника: {ExceptionType}")]
    private static partial void LogAiNotificationFailed(ILogger logger, string exceptionType);

    /// <summary>Пишет в лог сбой подписчика при обновлении оценки: тип исключения, без стека.</summary>
    /// <param name="logger">Логгер модели.</param>
    /// <param name="exceptionType">Тип исключения.</param>
    [LoggerMessage(EventId = 1100, Level = LogLevel.Warning, Message = "Сбой подписчика при обновлении оценки: {ExceptionType}")]
    private static partial void LogGameEvaluationNotificationFailed(ILogger logger, string exceptionType);

    /// <summary>Неизменяемый снимок позиции для фонового расчёта хода соперника.</summary>
    /// <param name="Board">Копия доски с копией истории суперко.</param>
    /// <param name="ToMove">Цвет, который ходит.</param>
    /// <param name="Komi">Коми партии.</param>
    /// <param name="Moves">Копия сделанных ходов для плоскостей истории сети.</param>
    /// <param name="Level">Уровень соперника на момент снимка.</param>
    /// <param name="BoardSize">Сторона доски на момент снимка.</param>
    /// <param name="ModelsDirectory">Каталог моделей на момент снимка.</param>
    private sealed record AiPositionSnapshot(
        Board Board,
        StoneColor ToMove,
        Komi Komi,
        IReadOnlyList<Move> Moves,
        DifficultyLevel Level,
        BoardSize BoardSize,
        string? ModelsDirectory);

    /// <summary>Заявка на ход соперника: поколение, ключ позиции, отмена и ожидание.</summary>
    private sealed class AiRequest
    {
        /// <summary>Создаёт заявку с собственным CTS и ожиданием результата.</summary>
        /// <param name="generation">Поколение заявки.</param>
        /// <param name="key">Ключ позиции, для которой просят ход.</param>
        public AiRequest(int generation, AiRequestKey key)
        {
            Generation = generation;
            Key = key;
            Cancellation = new CancellationTokenSource();
            Completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        /// <summary>Поколение заявки.</summary>
        public int Generation { get; }

        /// <summary>Ключ позиции: совпадение позволяет присоединиться к идущему поиску.</summary>
        public AiRequestKey Key { get; }

        /// <summary>Отмена заявки: освобождается при отмене или завершении.</summary>
        public CancellationTokenSource Cancellation { get; }

        /// <summary>Ожидание вызывающего: завершается результатом, отменой или ошибкой.</summary>
        public TaskCompletionSource Completion { get; }

        /// <summary>Заявка отменена или заменена новой.</summary>
        public bool Cancelled { get; set; }

        /// <summary>Работник уже взял заявку в расчёт: её ожидание завершит он сам.</summary>
        public bool Started { get; set; }

        /// <summary>CTS уже освобождён.</summary>
        public bool Disposed { get; set; }
    }

    /// <summary>Ключ позиции заявки ИИ: одинаковые вызовы объединяются в один поиск.</summary>
    /// <param name="Game">Партия: новая партия — новая ссылка.</param>
    /// <param name="Board">Позиция доски.</param>
    /// <param name="ToMove">Цвет, который ходит.</param>
    /// <param name="MoveNumber">Номер последнего хода.</param>
    /// <param name="Status">Состояние партии.</param>
    /// <param name="Level">Уровень соперника.</param>
    /// <param name="BoardSize">Сторона доски.</param>
    /// <param name="ModelsDirectory">Каталог моделей.</param>
    private readonly record struct AiRequestKey(
        GameState Game,
        Board Board,
        StoneColor ToMove,
        int MoveNumber,
        GameStatus Status,
        DifficultyLevel Level,
        BoardSize BoardSize,
        string? ModelsDirectory);
}

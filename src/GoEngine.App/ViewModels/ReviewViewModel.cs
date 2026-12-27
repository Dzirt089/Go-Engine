using System.ComponentModel;
using System.Globalization;
using GoEngine.AI;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.Core;
using GoEngine.Problems;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.ViewModels;

/// <summary>Модель представления разбора партии: выбранная партия, её ход и вопросы.</summary>
/// <remarks>
/// <para>
/// Логика разбора не смешивается с уроками и партией: ходы партии и вопросы живут в
/// <see cref="ReviewSession"/> (проект <c>GoEngine.Problems</c>), а здесь только то, что нужно
/// виду, — тексты разбора, доступность кнопок и выбор партии. Партию ведёт запись: «Далее»
/// играет ход партии, а вопрос лишь даёт игроку найти этот ход самому.
/// </para>
/// <para>
/// Тексты разбора — на русском: обучение ведётся по-русски (замечание пользователя 2026-10-07).
/// </para>
/// </remarks>
public sealed class ReviewViewModel : INotifyPropertyChanged, IDisposable
{
    /// <summary>Что показать, когда партия просмотрена.</summary>
    public const string CompletedText = "Партия просмотрена";

    /// <summary>Честный текст, когда ни цены хода, ни оценки позиции нет: оценщика нет или сбой сети.</summary>
    public const string CostUnavailableText = "Оценка хода недоступна";

    /// <summary>Строка на время фонового расчёта цены и оценки хода.</summary>
    public const string EvaluatingText = "Оценка хода…";

    /// <summary>Пояснение к цене хода: короткое, в одну строку панели, что означает число.</summary>
    public const string CostHint = "Цена хода — хуже лучшего; меньше — лучше";

    /// <summary>Пояснение к оценке позиции: короткое, в одну строку панели, что показывает процент.</summary>
    public const string AssessmentHint = "Оценка — вероятность победы хода по ИИ";

    /// <summary>
    /// Порог дорогого хода в очках: ход с потерей не меньше 5,0 очка считается дорогим (C1).
    /// </summary>
    public const double ExpensiveThresholdPoints = 5.0;

    /// <remarks>
    /// Список ведётся руками, поэтому в нём обязаны быть <b>все</b> свойства, зависящие от хода:
    /// пропущенное имя — это застывшая надпись на экране (та же причина, что в модели уроков).
    /// </remarks>
    private static readonly string[] PropertyNames =
    [
        nameof(Labels), nameof(ListCaption), nameof(SelectedIndex), nameof(GameTitle), nameof(GameSummary), nameof(Players),
        nameof(CanGoPreviousGame), nameof(CanGoNextGame),
        nameof(Result), nameof(NoteTitle), nameof(NoteText), nameof(HasNote), nameof(MoveInfo), nameof(HasMoveInfo), nameof(IsQuiz),
        nameof(MoveCounter), nameof(Message), nameof(HasMessage), nameof(IsMessageGood), nameof(Board), nameof(ToMoveColor),
        nameof(HintPoint), nameof(CanHint), nameof(CanGoNext), nameof(CanGoBack), nameof(IsCompleted),
        nameof(MoveCount), nameof(MoveNumber), nameof(QuizPoints), nameof(Shapes), nameof(SelectedShape),
        nameof(SelectedShapeIndex), nameof(HasSeveralShapes), nameof(ShapePoints), nameof(ShapeBadges), nameof(ShapesSummary), nameof(HasShapesSummary),
        nameof(IsGameCompleted), nameof(Cost), nameof(CostText), nameof(HasCost), nameof(ShowsCost), nameof(IsEvaluating), nameof(EvaluationProgress), nameof(ExpensiveMoves),
        nameof(BestMoveText), nameof(HasBestMove), nameof(ExpensiveMoveLines), nameof(HasExpensiveMoves),
        nameof(ExpensiveMovesText), nameof(PositionScorePercent), nameof(PositionScoreValue), nameof(HasPositionScore),
        nameof(PositionAssessmentText), nameof(HasAssessmentText), nameof(CostHintText), nameof(AssessmentHintText)
    ];

    private readonly IReadOnlyList<ReviewGame> _games;
    private readonly StudyProgress _progress;
    private readonly IPositionEvaluator? _evaluator;

    /// <summary>Контекст интерфейса, захваченный при создании модели: в нём поднимаются события цены.</summary>
    /// <remarks>
    /// Фоновая оценка идёт в <see cref="Task.Run{TResult}(Func{TResult})"/>, и без перекладывания
    /// <c>PropertyChanged</c> прилетал бы в чужой поток (<c>backend.md</c> §6). В тестах без окна
    /// контекст может быть <c>null</c> — тогда вызов прямой, чтобы проверки были синхронными.
    /// </remarks>
    private readonly SynchronizationContext? _uiContext;

    private IReadOnlyList<string> _labels;
    private ReviewSession _session;

    private int _selectedIndex;
    private Point? _hint;
    private Point? _lastMove;
    private IReadOnlyList<Point> _lastCaptured = [];
    private StoneColor _lastCapturedColor = StoneColor.Empty;
    private CancellationTokenSource? _analysis;
    private readonly object _analysisSync = new();
    private int _analysisVersion;
    private ReviewCost? _cost;
    private bool _isEvaluating;
    private int _evaluationProgress;

    /// <summary>Логгер разбора: по нему видно, какая партия шла перед сбоем.</summary>
    private readonly ILogger _log = AppLog.For<ReviewViewModel>();

    /// <summary>Создаёт модель разбора со встроенной библиотекой партий.</summary>
    public ReviewViewModel()
        : this(ReviewLibrary.All, null, null)
    {
    }

    /// <summary>Создаёт модель разбора с готовым набором партий.</summary>
    /// <param name="games">Партии в порядке разбора.</param>
    /// <param name="progress">Прогресс обучения; <c>null</c> — начать с чистого листа.</param>
    /// <param name="evaluator">Оценщик позиции нейросетью; <c>null</c> — разбор без оценки.</param>
    /// <exception cref="DomainException">Набор партий пуст.</exception>
    public ReviewViewModel(IReadOnlyList<ReviewGame> games, StudyProgress? progress = null, IPositionEvaluator? evaluator = null)
    {
        ArgumentNullException.ThrowIfNull(games);

        if (games.Count == 0)
        {
            throw new DomainException("Библиотека обучающих партий пуста: разбирать нечего.");
        }

        _games = games;
        _progress = progress ?? StudyProgress.Empty;
        _evaluator = evaluator;
        _uiContext = SynchronizationContext.Current;
        _labels = BuildLabels();

        // Разбор продолжается с того же хода: партия идёт сотни ходов, и начинать её заново
        // каждый раз — потеря времени.
        _selectedIndex = Math.Max(IndexOf(_progress.LastGame), 0);
        _session = new ReviewSession(games[_selectedIndex], evaluator);

        _ = Resume(_progress.ForGame(games[_selectedIndex].Id));
    }


    /// <summary>Подсветка форм сыгранного хода: что построено и какая форма выбрана.</summary>
    /// <remarks>
    /// Замечание пользователя 2026-10-11: подсветка форм и в партиях раздела обучения. Форма
    /// считается по сыгранному ходу — одиночный камень формы не даёт, и подсветки не будет.
    /// </remarks>
    public ShapeHighlight ShapeMarks { get; } = new();

    /// <summary>Формы текущего хода: номерами, от крупной к мелкой.</summary>
    public IReadOnlyList<ShapeItem> Shapes => ShapeMarks.Shapes;

    /// <summary>Выбранная форма или <c>null</c>, когда форм нет.</summary>
    public ShapeItem? SelectedShape => ShapeMarks.Selected;

    /// <summary>Форм больше одной: тогда показываются номера и список.</summary>
    public bool HasSeveralShapes => ShapeMarks.HasSeveral;

    /// <summary>Камни выбранной формы: по ним рисуется подсветка.</summary>
    public IReadOnlyList<Point> ShapePoints => ShapeMarks.Points;

    /// <summary>Значки с номерами форм на доске.</summary>
    public IReadOnlyList<ShapeBadge> ShapeBadges => ShapeMarks.Badges;

    /// <summary>Строка о формах для разбора.</summary>
    public string ShapesSummary => ShapeMarks.Summary;

    /// <summary>Есть что сказать о формах.</summary>
    public bool HasShapesSummary => ShapesSummary.Length > 0;

    /// <summary>Номер выбранной формы в списке, начиная с нуля.</summary>
    /// <remarks>
    /// Свойство, а не только метод: полоса форм — общий элемент управления для задач, уроков
    /// и разбора партий, и её выбор приходит в модель двусторонней привязкой (D-116).
    /// </remarks>
    public int SelectedShapeIndex
    {
        get => ShapeMarks.SelectedIndex;
        set
        {
            // Формы не пересчитываются: выбор меняет только подсветку. Прежний вызов
            // RefreshShapes() сбрасывал выбор на первую форму — переключение чипа не работало
            // (регрессия 2026-11-06).
            if (ShapeMarks.Select(value))
            {
                NotifyShapeSelection();
            }
        }
    }

    /// <summary>Выбирает форму по номеру в списке: подсветка показывает только её.</summary>
    /// <param name="index">Номер формы, начиная с нуля.</param>
    public void SelectShape(int index) => SelectedShapeIndex = index;

    /// <summary>Пересчитывает формы по текущему ходу партии.</summary>
    private void RefreshShapes()
    {
        var move = _session.LastMove;

        if (move.Type != MoveType.Play)
        {
            _ = ShapeMarks.Clear();

            return;
        }

        _ = ShapeMarks.Refresh(_session.Board, move.Color, [move.Point]);
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Останавливает фоновую оценку хода при закрытии приложения.</summary>
    public void Dispose()
    {
        _ = Interlocked.Increment(ref _analysisVersion);

        // Источник только отменяется: его задача ещё может проверять токен. Освободит источник
        // та задача, когда закончится (FinishAnalysis), чтобы не отобрать CTS у живого расчёта.
        lock (_analysisSync)
        {
            _analysis?.Cancel();
            _analysis = null;
        }
    }

    /// <summary>Прогресс обучения изменился: оболочка записывает его в файл.</summary>
    public event EventHandler? ProgressChanged;

    /// <summary>Подписи партий для списка выбора: с отметкой разобранного и начатого.</summary>
    public IReadOnlyList<string> Labels => _labels;

    /// <summary>Подпись списка партий: сколько разобрано.</summary>
    public string ListCaption => $"Партия · разобрано {_progress.CompletedGames} из {_games.Count}";

    /// <summary>Текущая партия разобрана до конца.</summary>
    public bool IsGameCompleted => _progress.ForGame(_session.Game.Id)?.Completed ?? false;

    /// <summary>Номер выбранной партии.</summary>
    public int SelectedIndex => _selectedIndex;

    /// <summary>Название текущей партии.</summary>
    public string GameTitle => _session.Game.Title;

    /// <summary>Чему учит партия.</summary>
    public string GameSummary => _session.Game.Summary;

    /// <summary>Кто с кем играет: сторона игрока и соперник.</summary>
    public string Players => _session.Game.Players;

    /// <summary>Итог партии словами.</summary>
    public string Result => _session.Game.Result;

    /// <summary>Заголовок разбора текущей позиции.</summary>
    public string NoteTitle => _session.Note?.Title ?? string.Empty;

    /// <summary>Текст разбора текущей позиции.</summary>
    public string NoteText => _session.Note?.Text ?? string.Empty;

    /// <summary>В текущей позиции есть разбор.</summary>
    public bool HasNote => _session.Note is not null;

    /// <summary>Что произошло последним ходом: строка о ходе, когда своей заметки нет.</summary>
    /// <remarks>
    /// Панель не молчит между заметками (жалоба пользователя 2026-10-10): о ходе говорится
    /// координатой, линией и тем, что он дал по правилам.
    /// </remarks>
    public string MoveInfo => _session.MoveInfo;

    /// <summary>Есть что сказать о ходе.</summary>
    public bool HasMoveInfo => MoveInfo.Length > 0;

    /// <summary>В текущей позиции есть вопрос: ход ищет игрок.</summary>
    public bool IsQuiz => _session.Note?.Quiz is not null && !_session.IsCompleted;

    /// <summary>Принимаемые ходы вопроса: нужны проверкам и подсказке вида.</summary>
    public IReadOnlyList<Point> QuizPoints => _session.Note?.Quiz is { } quiz
        ? quiz.Answer.Select(move => move.Point).ToList().AsReadOnly()
        : [];

    /// <summary>Номер хода: «Ход 12 из 87» или «Партия просмотрена».</summary>
    public string MoveCounter => _session.IsCompleted
        ? CompletedText
        : $"Ход {_session.MoveNumber} из {_session.MoveCount}";

    /// <summary>Что сказать игроку об его ходе.</summary>
    public string Message => _session.IsCompleted
        ? "Партия просмотрена целиком. Выберите следующую в списке."
        : _session.Message;

    /// <summary>Есть что сказать игроку.</summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>Сообщение — похвала, а не отказ: по нему вид выбирает цвет строки.</summary>
    public bool IsMessageGood => _session.Verdict == LessonVerdict.Correct || _session.IsCompleted;

    /// <summary>Доска текущей позиции разбора.</summary>
    public Board Board => _session.Board;

    /// <summary>Цвет стороны, которая сейчас ходит: им рисуется камень в руке, или <c>null</c> вне вопроса.</summary>
    /// <remarks>Партию ведёт запись: ход игрок ищет только в вопросе разбора, и предпросмотр есть только там (A6).</remarks>
    public StoneColor? ToMoveColor => IsQuiz ? _session.ToMove : null;

    /// <summary>Подсказка: точка на доске.</summary>
    public Point? HintPoint => _hint;

    /// <summary>Можно перейти к следующему ходу партии.</summary>
    public bool CanGoNext => _session.CanGoNext;

    /// <summary>Можно вернуться на ход назад.</summary>
    public bool CanGoBack => _session.MoveNumber > 0;

    /// <summary>Есть что подсказать.</summary>
    public bool CanHint => _session.CanHint;

    /// <summary>Партия просмотрена до конца.</summary>
    public bool IsCompleted => _session.IsCompleted;

    /// <summary>Сколько ходов в партии.</summary>
    public int MoveCount => _session.MoveCount;

    /// <summary>Сколько ходов партии сыграно.</summary>
    public int MoveNumber => _session.MoveNumber;

    /// <summary>Точка последнего сыгранного хода: по ней доска рисует метку.</summary>
    public Point? LastMove => _lastMove;

    /// <summary>Камни, снятые последним ходом партии.</summary>
    public IReadOnlyList<Point> LastCaptured => _lastCaptured;

    /// <summary>Цвет снятых камней.</summary>
    public StoneColor LastCapturedColor => _lastCapturedColor;

    /// <summary>Цена последнего сыгранного хода или <c>null</c>, если она ещё не считалась.</summary>
    public ReviewCost? Cost => _cost;

    /// <summary>Цена хода посчитана и содержит число (очки или потерю вероятности победы).</summary>
    public bool HasCost => _cost is { LossPoints: not null } or { LossWinProbability: not null };

    /// <summary>Есть что показать в строке цены: число, «недоступно» или идёт расчёт.</summary>
    /// <remarks>
    /// Пустая панель до первого расчёта хуже скрытой строки: «оценка недоступна» до нажатия
    /// «Далее» читалась как поломка, а не как честное «ещё не считали». На 9×9, где есть только
    /// оценка позиции, строки цены нет вовсе — блок скрыт, работает полоса оценки.
    /// </remarks>
    public bool ShowsCost => CostText.Length > 0;

    /// <summary>Текст цены хода для панели разбора.</summary>
    /// <remarks>
    /// Отрицательная потеря — прирост, а не «-3,0»; около нуля — «ход оптимален» / «без потерь»;
    /// малая потеря вероятности показывается с двумя знаками (0,04%), а не «0,0%». Когда очков
    /// и вероятности нет, но оценка позиции есть (9×9), строка цены пуста: цену не показываем,
    /// чтобы не выдумывать числа (C2). Честное «оценка хода недоступна» остаётся только там,
    /// где нет ни цены, ни оценки позиции.
    /// </remarks>
    public string CostText => _cost switch
    {
        { LossPoints: { } points } => FormatPointsCost(points),
        { LossWinProbability: { } probability } => FormatWinProbabilityCost(probability),
        { PositionWinProbability: not null } => string.Empty,
        not null => CostUnavailableText,
        null when _isEvaluating => EvaluatingText,
        _ => string.Empty
    };

    /// <summary>Пояснение к «Цене хода»: показывается, только когда есть число цены.</summary>
    public string CostHintText => CostHint;

    /// <summary>Пояснение к оценке позиции: показывается вместе с полосой оценки.</summary>
    public string AssessmentHintText => AssessmentHint;

    /// <summary>Оценка позиции после хода в процентах от 0 до 100; <c>null</c> — оценки нет.</summary>
    public int? PositionScorePercent => _cost?.PositionWinProbability is { } win
        ? (int)Math.Round(Math.Clamp(win, 0.0, 1.0) * 100.0, MidpointRounding.AwayFromZero)
        : null;

    /// <summary>Значение полосы оценки от 0 до 100 для привязки <c>ProgressBar</c>; без оценки — 0.</summary>
    public double PositionScoreValue => PositionScorePercent ?? 0;

    /// <summary>Есть ли оценка позиции для постоянной полосы.</summary>
    public bool HasPositionScore => _cost?.PositionWinProbability is not null;

    /// <summary>
    /// Подпись полосы оценки: «Оценка хода 18 из 25 · 54% за чёрных» или пустая, когда оценки нет.
    /// </summary>
    /// <remarks>
    /// Номер хода берётся из самой цены (<c>MoveNumber + 1</c>): подпись обязана относиться
    /// к тому же ходу, который оценён, а не к счётчику разбора. Процент — вероятность победы
    /// стороны, сделавшей ход; поэтому сторона названа словами.
    /// </remarks>
    public string PositionAssessmentText => _cost is { PositionWinProbability: not null } cost
        ? $"Оценка хода {cost.MoveNumber + 1} из {MoveCount} · {PositionScorePercent ?? 0}% {SideInWords(cost.PlayedMove.Color)}"
        : string.Empty;

    /// <summary>Есть подпись оценки для показа в панели.</summary>
    public bool HasAssessmentText => PositionAssessmentText.Length > 0;

    /// <summary>Идёт фоновая оценка хода.</summary>
    public bool IsEvaluating => _isEvaluating;

    /// <summary>Ход оценки в процентах от 0 до 100.</summary>
    public int EvaluationProgress => _evaluationProgress;

    /// <summary>
    /// Дорогие ходы партии: потеря в очках не меньше порога
    /// <see cref="ExpensiveThresholdPoints"/> (5,0 очка).
    /// </summary>
    /// <remarks>
    /// Список ведётся по уже посчитанным ценам сессии: на 9×9, без модели и без головы владения
    /// числа нет, и таких ходов здесь нет (C2). Обновляется вместе с ценой хода.
    /// </remarks>
    public IReadOnlyList<ReviewCost> ExpensiveMoves => _session.ExpensiveCosts(ExpensiveThresholdPoints);

    /// <summary>Строка «Лучший ход: …» для панели цены или пустая, если лучший ход неизвестен.</summary>
    /// <remarks>
    /// Показывается по <see cref="ReviewCost.BestMove"/>, когда оценка уже есть: на 9×9 число
    /// в очках не считается, но лучший ход политики остаётся полезным (C2).
    /// </remarks>
    public string BestMoveText => _cost is { BestMove: { } move }
        && move.Type is not null
        && move.Type == MoveType.Play
        ? $"Лучший ход {DescribeMove(move)}"
        : string.Empty;

    /// <summary>Есть лучший ход для показа в панели цены.</summary>
    public bool HasBestMove => BestMoveText.Length > 0;

    /// <summary>Строки списка дорогих ходов для панели разбора.</summary>
    /// <remarks>
    /// Формат строки по макету — «E5 (−8,1)»: координата сыгранного хода и потеря со знаком
    /// минус и десятичной запятой; список строится по тем же ценам, что и
    /// <see cref="ExpensiveMoves"/>, с порогом <see cref="ExpensiveThresholdPoints"/>.
    /// </remarks>
    public IReadOnlyList<string> ExpensiveMoveLines =>
        _session.ExpensiveCosts(ExpensiveThresholdPoints)
            // ExpensiveCosts отбирает только ходы с числом в очках: строки по вероятности
            // победы здесь нет и не появится без смены порога (ревью фазы C).
            .Select(static cost => $"{DescribeMove(cost.PlayedMove)} (−{FormatNumber(Math.Abs(cost.LossPoints!.Value))} очка)")
            .ToList()
            .AsReadOnly();

    /// <summary>Строка блока «Дорогие ходы» по макету: «Дорогие ходы: E5 (−8,1)».</summary>
    public string ExpensiveMovesText => ExpensiveMoveLines.Count == 0
        ? string.Empty
        : $"Дорогие ходы: {string.Join(", ", ExpensiveMoveLines)}";

    /// <summary>Есть дорогие ходы для показа строкой.</summary>
    public bool HasExpensiveMoves => ExpensiveMoveLines.Count > 0;

    /// <summary>Форматирует число с одним знаком после запятой по-русски.</summary>
    /// <param name="value">Число.</param>
    /// <returns>Строка вида «12,4».</returns>
    private static string FormatNumber(double value) =>
        value.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Форматирует число с двумя знаками после запятой: для малых долей процента.</summary>
    /// <param name="value">Число.</param>
    /// <returns>Строка вида «0,04».</returns>
    private static string FormatNumber2(double value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Собирает строку «Цена хода» по потере в очках.</summary>
    /// <param name="points">Потеря в очках: положительная — сыгранный ход хуже лучшего.</param>
    /// <returns>Текст для панели разбора.</returns>
    private static string FormatPointsCost(double points)
    {
        if (Math.Abs(points) < 0.05)
        {
            return "Цена хода: 0,0 — ход оптимален";
        }

        return points < 0
            ? $"Цена хода: +{FormatNumber(Math.Abs(points))} очка"
            : $"Цена хода: {FormatNumber(points)} очка";
    }

    /// <summary>Собирает строку «Цена хода» по потере вероятности победы.</summary>
    /// <param name="probability">Потеря доли вероятности победы от 0 до 1.</param>
    /// <returns>Текст для панели разбора.</returns>
    private static string FormatWinProbabilityCost(double probability)
    {
        var percent = probability * 100;

        if (Math.Abs(percent) < 0.005)
        {
            return "Цена хода: без потерь";
        }

        var number = Math.Abs(percent) < 0.1 ? FormatNumber2(Math.Abs(percent)) : FormatNumber(Math.Abs(percent));

        return percent < 0
            ? $"Цена хода: +{number}% — шансы на победу выросли"
            : $"Цена хода: {number}% — потеря шансов на победу";
    }

    /// <summary>Называет сторону, чьи шансы на победу показывает оценка.</summary>
    /// <param name="color">Цвет стороны, сделавшей оценённый ход.</param>
    /// <returns>«за чёрных», «за белых» или нейтральная формулировка.</returns>
    private static string SideInWords(StoneColor? color) => color == StoneColor.Black
        ? "за чёрных"
        : color == StoneColor.White
            ? "за белых"
            : "за сторону, сделавшую ход";

    /// <summary>Описывает ход словами: координата точки, «пас» или имя другого типа хода.</summary>
    /// <param name="move">Ход партии.</param>
    /// <returns>Координата точки, «пас» или имя типа хода.</returns>
    private static string DescribeMove(Move move)
    {
        if (move.Type == MoveType.Play)
        {
            return move.Point.ToString();
        }

        return move.Type == MoveType.Pass ? "пас" : move.Type?.Name ?? "—";
    }

    /// <summary>Считает цену последнего сыгранного хода в фоне.</summary>
    /// <param name="cancellationToken">Токен отмены: отмена не меняет позицию разбора.</param>
    /// <returns>Цена хода или причина отказа.</returns>
    /// <remarks>
    /// Тяжёлый вызов сети уходит с потока интерфейса (<see cref="Task.Run{TResult}(Func{TResult})"/>):
    /// разбор обязан оставаться отзывчивым (C1). Задача возвращается вызывающему — по ней видно
    /// исход; <c>async void</c> и <c>.Result</c> здесь не используются. Прежний расчёт отменяется:
    /// два параллельных посчитали бы одну позицию дважды и гонялись за публикацию.
    /// </remarks>
    public Task<Result<ReviewCost>> EvaluateAsync(CancellationToken cancellationToken = default)
    {
        var moveNumber = _session.MoveNumber - 1;

        if (moveNumber < 0)
        {
            return Task.FromResult(Result<ReviewCost>.Fail("Ход ещё не сыгран: оценивать нечего."));
        }

        return AnalyzeAsync(moveNumber, cancellationToken);
    }

    /// <summary>Принимает ход игрока в точке доски: ответ на вопрос разбора.</summary>
    /// <param name="point">Точка, по которой щёлкнул игрок.</param>
    /// <remarks>
    /// Промах по занятой точке и невозможный ход не считаются ходами — как в партии, задачах
    /// и уроках: ругать игрока за промах нельзя.
    /// </remarks>
    public void Play(Point point)
    {
        if (_session.IsCompleted)
        {
            return;
        }

        // Ход без вопроса принимает сессия: она же объясняет игроку, что здесь искать нечего,
        // — молчаливое «ничего не произошло» путает сильнее, чем короткая подсказка.
        var board = _session.Board;
        var move = Move.Play(point, _session.ToMove);

        if (!board.IsEmpty(point) || !board.IsLegal(move).IsSuccess)
        {
            return;
        }

        _hint = null;

        var number = _session.MoveNumber;
        var verdict = _session.Play(move);

        if (verdict == LessonVerdict.Correct)
        {
            Remember();
            AppLogMessages.ReviewQuizPassed(_log, _session.Game.Id, number + 1);
        }

        // Формы пересчитываются только когда позиция сменилась: отклонённый клик по доске
        // не двигает партию и не должен сбрасывать выбранную форму (находка тестера D-116).
        if (_session.MoveNumber != number)
        {
            RefreshShapes();
            StartCostAnalysis();
        }

        SaveProgress();
        NotifyAll();
    }

    /// <summary>Показывает подсказку к вопросу.</summary>
    public void ShowHint()
    {
        if (_session.ShowHint() is { } hint)
        {
            _hint = hint;

            // Формы не пересчитываются: подсказка не меняет позицию, а пересчёт сбросил бы
            // выбранную форму (регрессия 2026-11-06).
            NotifyAll();
        }
    }

    /// <summary>Играет следующий ход партии.</summary>
    public void Next()
    {
        if (!_session.CanGoNext)
        {
            return;
        }

        if (!_session.Next())
        {
            return;
        }

        Remember();

        if (_session.IsCompleted)
        {
            AppLogMessages.ReviewCompleted(_log, _session.Game.Id, _session.MoveCount);
        }

        SaveProgress();
        RefreshShapes();
        StartCostAnalysis();
        NotifyAll();
    }

    /// <summary>Возвращает разбор на ход назад.</summary>
    public void Back()
    {
        if (_session.Back())
        {
            // Возврат на ход назад снова показывает метку последнего сыгранного хода: позиция
            // стала прежней, и старая анимация к ней не относится. На 0-м ходе Remember сам
            // сбрасывает метку.
            _hint = null;
            Remember();
            SaveProgress();

            // Возврат на ход назад тоже смена позиции: цена нового последнего хода должна
            // считаться так же, как после «Далее» (C1). На 0-м ходе StartCostAnalysis только
            // сбрасывает старую цену.
            StartCostAnalysis();
        }

        RefreshShapes();
        NotifyAll();
    }

    /// <summary>Начинает разбор партии заново.</summary>
    public void Restart()
    {
        _session.Restart();
        ResetMove();
        SaveProgress();
        StartCostAnalysis();
        RefreshShapes();
        NotifyAll();
    }

    /// <summary>Можно открыть предыдущую партию списка.</summary>
    public bool CanGoPreviousGame => _selectedIndex > 0;

    /// <summary>Можно открыть следующую партию списка.</summary>
    public bool CanGoNextGame => _selectedIndex < _games.Count - 1;

    /// <summary>Открывает предыдущую партию списка.</summary>
    /// <remarks>
    /// Стрелки рядом со списком партий — как в задачах (замечание пользователя 2026-10-10).
    /// Разбор новой партии начинается с сохранённого места: путь тот же, что при выборе из списка.
    /// </remarks>
    public void PreviousGame() => SelectGame(_selectedIndex - 1);

    /// <summary>Открывает следующую партию списка.</summary>
    public void NextGame() => SelectGame(_selectedIndex + 1);

    /// <summary>Открывает партию по номеру в списке.</summary>
    /// <param name="index">Номер партии.</param>
    public void SelectGame(int index)
    {
        if (index < 0 || index >= _games.Count || index == _selectedIndex)
        {
            return;
        }

        _selectedIndex = index;
        _session = new ReviewSession(_games[index], _evaluator);
        ResetMove();

        // Выбранная партия открывается с сохранённого места — тем же путём, что и при запуске.
        // Без сохранённого хода StartCostAnalysis сбрасывает цену прежней партии и ничего
        // не запускает, пока ход не сыгран.
        if (!Resume(_progress.ForGame(_session.Game.Id)))
        {
            StartCostAnalysis();
        }

        AppLogMessages.ReviewStarted(_log, _session.Game.Id);

        SaveProgress();
        RefreshShapes();
        NotifyAll();
    }

    /// <summary>Продолжает партию с сохранённого хода.</summary>
    /// <param name="saved">Сохранённый прогресс партии или <c>null</c>.</param>
    /// <returns><c>true</c>, если партия восстановлена на сохранённом ходе.</returns>
    /// <remarks>
    /// Общий путь для запуска и выбора партии: иначе переключение партии создавало сессию
    /// с нулевого хода и записывало <c>SaveGame(id, 0, false)</c>, затирая место и отметку «✓».
    /// Пройденная партия начинается заново: отметка о прохождении хранится отдельно.
    /// </remarks>
    private bool Resume(StudyItemProgress? saved)
    {
        if (saved is null || saved.Completed || saved.Step <= 0 || !_session.GoTo(saved.Step))
        {
            return false;
        }

        // Восстановленный ход тоже оставляет метку последнего хода: иначе после перезапуска
        // приложения доска открывается без отметки хода до первого «Далее»/«Назад».
        Remember();

        // Формы восстанавливаются сразу: иначе после перезапуска приложения разбор
        // открывается на сохранённом ходе без чипов и подсветки до первого «Далее»/«Назад»
        // (находка живой проверки D-116).
        RefreshShapes();

        // Цена хода на восстановленной позиции нужна сразу, как после «Далее»: иначе
        // панель пуста до первого перехода и требование C1 нарушено (аудит перепроверки).
        StartCostAnalysis();

        return true;
    }

    /// <summary>Запоминает, где игрок остановился, и сообщает об этом оболочке.</summary>
    /// <remarks>
    /// Записывается каждый ход: файл крошечный, а «продолжить разбор» обязано работать даже
    /// после внезапного закрытия приложения. Отметка «✓» не снимается при повторном открытии
    /// пройденной партии — как в <c>LessonViewModel.SaveProgress</c>.
    /// </remarks>
    private void SaveProgress()
    {
        var game = _session.Game;
        var alreadyCompleted = _progress.ForGame(game.Id)?.Completed ?? false;

        _progress.SaveGame(game.Id, _session.MoveNumber, _session.IsCompleted || alreadyCompleted);

        _labels = BuildLabels();
        ProgressChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Собирает подписи партий с отметками: разобрана, начата или ещё нет.</summary>
    /// <remarks>
    /// В подписи только номер и название: ни служебного идентификатора, ни слова «Партия»
    /// (замечания пользователя 2026-10-10: «названия ts-00, game-00 из списков удали» и
    /// «Партия 1 - Партия… — это не годится, у нас и так не хватает места»).
    /// </remarks>
    private IReadOnlyList<string> BuildLabels() =>
        _games
            .Select((game, index) => Mark(Fit($"{index + 1}. {game.Title}"), _progress.ForGame(game.Id)))
            .ToList()
            .AsReadOnly();

    /// <summary>Сколько знаков подписи помещается в поле выбора.</summary>
    private const int LabelLength = 34;

    /// <summary>Укорачивает подпись до поля выбора, ставя многоточие.</summary>
    /// <param name="text">Полная подпись.</param>
    /// <returns>Подпись, которая помещается в поле.</returns>
    /// <remarks>
    /// Находка QA 2026-10-17 (B5): длинное название обрезалось посреди слова без многоточия
    /// («…сняти»), и было непонятно, что текст вообще обрезан.
    /// </remarks>
    private static string Fit(string text)
    {
        if (text.Length <= LabelLength)
        {
            return text;
        }

        // Режем по границе слова: «…9×9: углы, расширение…» читается, «…снят…» — нет
        // (нюанс из отчёта QA 2026-10-17).
        var cut = text.LastIndexOf(' ', LabelLength - 1);

        if (cut < LabelLength / 2)
        {
            cut = LabelLength - 1;
        }

        return string.Concat(text.AsSpan(0, cut).TrimEnd(), "…");
    }

    /// <summary>Отмечает партию в списке: «✓» — разобрана, «▸» — начата.</summary>
    private static string Mark(string name, StudyItemProgress? saved) => saved switch
    {
        { Completed: true } => $"✓ {name}",
        { Step: > 0 } => $"▸ {name}",
        _ => name
    };

    /// <summary>Номер партии в списке по идентификатору.</summary>
    private int IndexOf(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return 0;
        }

        for (var index = 0; index < _games.Count; index++)
        {
            if (string.Equals(_games[index].Id, id, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return 0;
    }

    /// <summary>Запоминает последний ход: доска рисует по нему метку и снятые камни.</summary>
    /// <remarks>
    /// Решение принимается по сыгранному ходу, а не по сравнению досок: доска позиции неизменяема,
    /// но сравнивать её с прежней незачем — пас метки не оставляет, а обычный ход оставляет.
    /// </remarks>
    private void Remember()
    {
        if (_session.LastMove.Type != MoveType.Play)
        {
            ResetMove();

            return;
        }

        _lastMove = _session.LastMove.Point;
        _lastCaptured = _session.Board.CapturedStones;
        _lastCapturedColor = _session.LastMove.Color.Opponent();
        NotifyLastMove();
    }

    /// <summary>Снимает метку последнего хода: позиция сменилась, старая метка к ней не относится.</summary>
    private void ResetMove()
    {
        _hint = null;
        _lastMove = null;
        _lastCaptured = [];
        _lastCapturedColor = StoneColor.Empty;
        NotifyLastMove();
    }

    /// <summary>Сообщает виду о смене последнего хода: только тогда вид перезапускает анимацию.</summary>
    /// <remarks>
    /// Отдельный набор, а не <see cref="NotifyAll"/>: иначе подсказка и прочие действия,
    /// не менявшие позицию, заново анимировали камень (регрессия аудита режимов обучения).
    /// </remarks>
    private void NotifyLastMove()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastMove)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastCaptured)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastCapturedColor)));
    }

    /// <summary>Запускает оценку последнего хода в новой позиции.</summary>
    /// <remarks>
    /// <para>
    /// Предыдущий расчёт отменяется: игрок ушёл с позиции, и её цена больше не нужна.
    /// Вызывается после каждого перехода на позицию — «Далее», ход вопроса, «Назад», «Заново»,
    /// выбор партии и восстановление сохранённого хода, — чтобы на каждом ходу была цена (C1).
    /// На 0-м ходе оценивать нечего: остаётся только сброс.
    /// </para>
    /// <para>
    /// Без оценщика цену отдаём синхронно: вычислять нечего, а фоновая задача сделала бы
    /// «оценка недоступна» недетерминированной для теста и экрана (C2). С оценщиком тяжёлый
    /// вызов сети уходит в фон, как и раньше.
    /// </para>
    /// </remarks>
    private void StartCostAnalysis()
    {
        ResetCost();

        if (_session.MoveNumber == 0)
        {
            return;
        }

        var moveNumber = _session.MoveNumber - 1;

        if (_evaluator is null)
        {
            // Сессия без оценщика возвращает недоступную цену и запоминает её; на всякий случай
            // при отказе подставляем ту же недоступную цену, чтобы экран не остался пустым.
            var result = _session.EvaluateCost(moveNumber);
            _cost = result.IsSuccess ? result.Value : UnavailableCost(_session, moveNumber);

            // Прогресс доводим до 100 при успехе, как AnalyzeAsync: значение скрыто, пока
            // IsEvaluating == false, но оба пути заканчиваются одинаково. Отдельный NotifyCost
            // здесь не нужен — это инвариант: все вызовы StartCostAnalysis после старта экрана
            // всегда завершаются NotifyAll(), а PropertyNames уже содержит свойства цены;
            // конструктор же вызывает метод до появления подписчиков.
            _evaluationProgress = result.IsSuccess ? 100 : 0;

            if (!result.IsSuccess)
            {
                AppLogMessages.ReviewCostFailed(_log, _session.Game.Id, moveNumber + 1, result.Error ?? "причина не указана");
            }

            return;
        }

        // Задача не ожидается видом, но и не теряется: AnalyzeAsync сам ловит отказы
        // и кладёт их в Result, поэтому необработанных исключений не остаётся.
        _ = AnalyzeAsync(moveNumber, CancellationToken.None);
    }

    /// <summary>Собирает цену «оценка недоступна» по сыгранному ходу партии.</summary>
    /// <param name="session">Сессия разбора, в которой сыгран ход.</param>
    /// <param name="moveNumber">Номер сыгранного хода с нуля.</param>
    /// <returns>Цена хода без чисел и без лучшего хода.</returns>
    /// <remarks>
    /// Нужна при отсутствии оценщика, отказе ONNX и исключении: экран обязан показать честный
    /// текст «Оценка недоступна», а не скрыть строку из-за <c>null</c> (C2).
    /// </remarks>
    private static ReviewCost UnavailableCost(ReviewSession session, int moveNumber) =>
        new(moveNumber, session.Game.Moves[moveNumber], null, null, null);

    /// <summary>Сбрасывает цену хода: позиция сменилась, старая цена к ней не относится.</summary>
    /// <remarks>
    /// Вместе с отменой растёт версия запроса: запоздавшая публикация старого расчёта
    /// увидит чужую версию и не тронет новую позицию.
    /// </remarks>
    private void ResetCost()
    {
        _ = Interlocked.Increment(ref _analysisVersion);

        // Источник отмены только отменяется: его задача ещё жива и сама освободит CTS
        // в FinishAnalysis. Dispose здесь отобрал бы токен у работающего расчёта.
        lock (_analysisSync)
        {
            _analysis?.Cancel();
            _analysis = null;
        }

        _cost = null;
        _isEvaluating = false;
        _evaluationProgress = 0;
    }

    /// <summary>Считает цену хода в фоне.</summary>
    /// <param name="moveNumber">Номер хода партии с нуля.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Цена хода или причина отказа.</returns>
    /// <remarks>
    /// <para>
    /// Прежний расчёт отменяется и заменяется новым: новый расчёт и оценка после перехода не должны
    /// идти параллельно. Версия запроса, сессия и номер хода запоминаются до ухода в фон и
    /// сверяются после <c>await</c>: отменённый или устаревший расчёт не затирает новую цену.
    /// </para>
    /// <para>
    /// Прогресс и публикация идут через <see cref="Dispatch"/>: <c>EvaluateCost</c> выполняется
    /// в <see cref="Task.Run{TResult}(Func{TResult})"/>, и без этого <c>PropertyChanged</c>
    /// поднимался бы с фонового потока (<c>backend.md</c> §6, D-129).
    /// </para>
    /// </remarks>
    private async Task<Result<ReviewCost>> AnalyzeAsync(
        int moveNumber,
        CancellationToken cancellationToken)
    {
        CancellationTokenSource source;

        lock (_analysisSync)
        {
            // Прежний расчёт только отменяется: его задача ещё проверяет токен и освободит
            // свой CTS сама, когда закончится (FinishAnalysis). Dispose здесь опасен.
            _analysis?.Cancel();
            source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _analysis = source;
        }

        var token = source.Token;
        var version = Interlocked.Increment(ref _analysisVersion);
        var session = _session;

        _isEvaluating = true;
        _evaluationProgress = 0;
        NotifyCost();

        var progress = new InlineProgress(value => Dispatch(() =>
        {
            if (!IsCurrentAnalysis(version, session, moveNumber, token) || !_isEvaluating)
            {
                return;
            }

            _evaluationProgress = value;
            NotifyCost();
        }));

        try
        {
            var result = await Task.Run(
                () => session.EvaluateCost(moveNumber, progress, token)).ConfigureAwait(true);

            if (!result.IsSuccess && !token.IsCancellationRequested)
            {
                // Отказ оценки — техническая подробность: текст для игрока не меняется, причина
                // видна в логе (backend.md §3). Штатная отмена при переходе по ходам или закрытии
                // экрана ожидаема и не должна засорять лог предупреждениями.
                AppLogMessages.ReviewCostFailed(_log, session.Game.Id, moveNumber + 1, result.Error ?? "причина не указана");
            }

            Dispatch(() =>
            {
                if (!IsCurrentAnalysis(version, session, moveNumber, token))
                {
                    ResetExternalCancellation(version, session, moveNumber, token);
                    return;
                }

                _isEvaluating = false;
                _evaluationProgress = result.IsSuccess ? 100 : _evaluationProgress;

                // При отказе сети оставляем недоступную цену, а не null: иначе ShowsCost
                // становится false и строка «Оценка недоступна» исчезает с экрана (C2).
                _cost = result.IsSuccess ? result.Value : UnavailableCost(session, moveNumber);
                NotifyCost();
            });

            return result;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (exception is not OperationCanceledException && !token.IsCancellationRequested)
            {
                AppLogMessages.ReviewCostFailed(_log, session.Game.Id, moveNumber + 1, exception.Message);
            }

            // Фоновая задача обязана оставить исход, а не упасть молча: иначе исключение
            // уходит в никуда и игрок видит вечное «идёт оценка».
            Dispatch(() =>
            {
                if (!IsCurrentAnalysis(version, session, moveNumber, token))
                {
                    ResetExternalCancellation(version, session, moveNumber, token);
                    return;
                }

                _isEvaluating = false;

                // Исключение оценщика — тоже честное «оценка недоступна», а не пустая строка (C2).
                _cost = UnavailableCost(session, moveNumber);
                NotifyCost();
            });

            return Result<ReviewCost>.Fail($"Оценка хода не удалась: {exception.Message}");
        }
        finally
        {
            FinishAnalysis(source);
        }
    }

    /// <summary>Освобождает источник отмены завершённого расчёта.</summary>
    /// <param name="source">Источник отмены этого расчёта.</param>
    /// <remarks>
    /// Вызывается в <c>finally</c> своей задачи, когда проверять токен больше некому: под замком
    /// смены источника, чтобы новая задача не отменила уже освобождённый CTS.
    /// </remarks>
    private void FinishAnalysis(CancellationTokenSource source)
    {
        lock (_analysisSync)
        {
            if (ReferenceEquals(_analysis, source))
            {
                _analysis = null;
            }

            source.Dispose();
        }
    }

    /// <summary>Тот же ли это расчёт, что сейчас актуален.</summary>
    /// <param name="version">Версия запроса на момент запуска.</param>
    /// <param name="session">Сессия разбора на момент запуска.</param>
    /// <param name="moveNumber">Номер оцениваемого хода.</param>
    /// <param name="token">Токен расчёта.</param>
    /// <returns><c>true</c>, если результат ещё относится к текущей позиции.</returns>
    private bool IsCurrentAnalysis(int version, ReviewSession session, int moveNumber, CancellationToken token) =>
        !token.IsCancellationRequested && IsSameAnalysis(version, session, moveNumber);

    /// <summary>Относится ли расчёт к той же версии, сессии и ходу (без учёта токена).</summary>
    /// <param name="version">Версия запроса на момент запуска.</param>
    /// <param name="session">Сессия разбора на момент запуска.</param>
    /// <param name="moveNumber">Номер оцениваемого хода.</param>
    /// <returns><c>true</c>, если запрос не заменён новым анализом или переходом.</returns>
    private bool IsSameAnalysis(int version, ReviewSession session, int moveNumber) =>
        Volatile.Read(ref _analysisVersion) == version
        && ReferenceEquals(session, _session)
        && _session.MoveNumber - 1 == moveNumber;

    /// <summary>Сбрасывает «идёт оценка», если актуальный расчёт отменён внешним токеном.</summary>
    /// <param name="version">Версия запроса на момент запуска.</param>
    /// <param name="session">Сессия разбора на момент запуска.</param>
    /// <param name="moveNumber">Номер оцениваемого хода.</param>
    /// <param name="token">Токен расчёта.</param>
    /// <remarks>
    /// Отмена внешним токеном не меняет версию и позицию, поэтому <see cref="IsCurrentAnalysis"/>
    /// ложно из-за одного токена. Если же версия, сессия или ход уже другие, расчёт заменён
    /// новым анализом или переходом: его состояние не трогаем, иначе сбросили бы чужой расчёт.
    /// </remarks>
    private void ResetExternalCancellation(int version, ReviewSession session, int moveNumber, CancellationToken token)
    {
        if (!token.IsCancellationRequested || !IsSameAnalysis(version, session, moveNumber))
        {
            return;
        }

        _isEvaluating = false;
        _evaluationProgress = 0;
        NotifyCost();
    }

    /// <summary>Выполняет действие в потоке интерфейса, если модель создана с контекстом.</summary>
    /// <param name="action">Действие над состоянием модели.</param>
    /// <remarks>
    /// Захваченный контекст синхронизации — это контекст UI-потока (`AvaloniaSynchronizationContext`),
    /// тот же приём, что в сетевых моделях. Если контекста нет (тесты без окна), действие
    /// выполняется сразу — проверки синхронны. На том же контексте тоже сразу: повторный Post
    /// менял бы порядок уведомлений.
    /// </remarks>
    private void Dispatch(Action action)
    {
        if (_uiContext is null || ReferenceEquals(SynchronizationContext.Current, _uiContext))
        {
            action();
            return;
        }

        _uiContext.Post(static state => ((Action)state!)(), action);
    }

    /// <summary>Сообщает виду о смене цены хода и ходе оценки.</summary>
    private void NotifyCost()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Cost)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CostText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasCost)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowsCost)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEvaluating)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EvaluationProgress)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BestMoveText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasBestMove)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ExpensiveMoves)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ExpensiveMoveLines)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ExpensiveMovesText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasExpensiveMoves)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PositionScorePercent)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PositionScoreValue)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasPositionScore)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PositionAssessmentText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasAssessmentText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CostHintText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AssessmentHintText)));
    }

    /// <summary>Приёмник прогресса без контекста синхронизации: обновляет модель сразу.</summary>
    /// <remarks>
    /// <see cref="Progress{T}"/> откладывает вызов на захваченный контекст: в тестах без окна
    /// он может выполниться позже, и тест увидел бы прогресс не вовремя. Разбору нужен
    /// точный и предсказуемый отчёт — поэтому приёмник прямой.
    /// </remarks>
    private sealed class InlineProgress : IProgress<int>
    {
        private readonly Action<int> _report;

        /// <summary>Создаёт приёмник прогресса.</summary>
        /// <param name="report">Действие над процентом хода.</param>
        internal InlineProgress(Action<int> report) => _report = report;

        /// <inheritdoc />
        public void Report(int value) => _report(value);
    }

    /// <summary>Сообщает виду о смене выбранной формы: только свойства формы, без хода и позиции.</summary>
    /// <remarks>
    /// Последний ход поднимается только при реальной смене позиции (<see cref="NotifyLastMove"/>),
    /// а не в <see cref="NotifyAll"/>: нажатие чипа не должно заново анимировать последний ход (D-116).
    /// </remarks>
    private void NotifyShapeSelection()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedShapeIndex)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedShape)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShapePoints)));
    }

    /// <summary>Сообщает виду обо всех свойствах позиции.</summary>
    private void NotifyAll()
    {
        foreach (var name in PropertyNames)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}

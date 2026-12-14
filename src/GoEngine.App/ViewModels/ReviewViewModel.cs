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

    /// <summary>Честный текст, когда цену хода посчитать нечем: нет модели, доска 9×9 или сбой сети.</summary>
    public const string CostUnavailableText = "Оценка недоступна";

    /// <remarks>
    /// Список ведётся руками, поэтому в нём обязаны быть <b>все</b> свойства, зависящие от хода:
    /// пропущенное имя — это застывшая надпись на экране (та же причина, что в модели уроков).
    /// </remarks>
    private static readonly string[] PropertyNames =
    [
        nameof(Labels), nameof(ListCaption), nameof(SelectedIndex), nameof(GameTitle), nameof(GameSummary), nameof(Players),
        nameof(CanGoPreviousGame), nameof(CanGoNextGame),
        nameof(Result), nameof(NoteTitle), nameof(NoteText), nameof(HasNote), nameof(MoveInfo), nameof(HasMoveInfo), nameof(IsQuiz),
        nameof(MoveCounter), nameof(Message), nameof(HasMessage), nameof(IsMessageGood), nameof(Board),
        nameof(HintPoint), nameof(CanHint), nameof(CanGoNext), nameof(CanGoBack), nameof(IsCompleted),
        nameof(MoveCount), nameof(MoveNumber), nameof(QuizPoints), nameof(Shapes), nameof(SelectedShape),
        nameof(SelectedShapeIndex), nameof(HasSeveralShapes), nameof(ShapePoints), nameof(ShapeBadges), nameof(ShapesSummary), nameof(HasShapesSummary),
        nameof(LastMove), nameof(LastCaptured), nameof(LastCapturedColor),
        nameof(CostText), nameof(HasCost), nameof(IsEvaluating), nameof(EvaluationProgress)
    ];

    private readonly IReadOnlyList<ReviewGame> _games;
    private readonly StudyProgress _progress;
    private readonly IPositionEvaluator? _evaluator;
    private IReadOnlyList<string> _labels;
    private ReviewSession _session;

    private int _selectedIndex;
    private Point? _hint;
    private Point? _lastMove;
    private IReadOnlyList<Point> _lastCaptured = [];
    private StoneColor _lastCapturedColor = StoneColor.Empty;
    private CancellationTokenSource? _analysis;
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
        _labels = BuildLabels();

        // Разбор продолжается с того же хода: партия идёт сотни ходов, и начинать её заново
        // каждый раз — потеря времени.
        _selectedIndex = Math.Max(IndexOf(_progress.LastGame), 0);
        _session = new ReviewSession(games[_selectedIndex], evaluator);

        var saved = _progress.ForGame(games[_selectedIndex].Id);

        if (saved is { Step: > 0 } && !saved.Completed)
        {
            _ = _session.GoTo(saved.Step);

            // Формы восстанавливаются сразу: иначе после перезапуска приложения разбор
            // открывается на сохранённом ходе без чипов и подсветки до первого «Далее»/«Назад»
            // (находка живой проверки D-116).
            RefreshShapes();
        }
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
        _analysis?.Cancel();
        _analysis?.Dispose();
        _analysis = null;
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

    /// <summary>Цена хода посчитана и содержит число.</summary>
    public bool HasCost => _cost is { IsAvailable: true };

    /// <summary>Текст цены хода для панели разбора.</summary>
    /// <remarks>
    /// На 9×9, без модели и при сбое сети числа нет — показывается честное «оценка недоступна»:
    /// выдуманное число хуже молчания (C2).
    /// </remarks>
    public string CostText => _cost switch
    {
        { LossPoints: { } points } =>
            $"Цена хода: {points.ToString("0.0", CultureInfo.InvariantCulture)} очка",
        { LossWinProbability: { } probability } =>
            $"Цена хода: {(probability * 100).ToString("0.0", CultureInfo.InvariantCulture)}% вероятности победы",
        _ => CostUnavailableText
    };

    /// <summary>Идёт фоновая оценка хода.</summary>
    public bool IsEvaluating => _isEvaluating;

    /// <summary>Ход оценки в процентах от 0 до 100.</summary>
    public int EvaluationProgress => _evaluationProgress;

    /// <summary>Считает цену последнего сыгранного хода в фоне.</summary>
    /// <param name="cancellationToken">Токен отмены: отмена не меняет позицию разбора.</param>
    /// <returns>Цена хода или причина отказа.</returns>
    /// <remarks>
    /// Тяжёлый вызов сети уходит с потока интерфейса (<see cref="Task.Run{TResult}(Func{TResult})"/>):
    /// разбор обязан оставаться отзывчивым (C1). Задача возвращается вызывающему — по ней видно
    /// исход; <c>async void</c> и <c>.Result</c> здесь не используются.
    /// </remarks>
    public Task<Result<ReviewCost>> EvaluateAsync(CancellationToken cancellationToken = default)
    {
        var moveNumber = _session.MoveNumber - 1;

        if (moveNumber < 0)
        {
            return Task.FromResult(Result<ReviewCost>.Fail("Ход ещё не сыгран: оценивать нечего."));
        }

        return AnalyzeAsync(moveNumber, refresh: false, cancellationToken);
    }

    /// <summary>Пересчитывает цену хода на текущей позиции («ещё раз»).</summary>
    /// <param name="cancellationToken">Токен отмены: отмена не меняет позицию разбора.</param>
    /// <returns>Цена хода или причина отказа.</returns>
    public Task<Result<ReviewCost>> RetryAsync(CancellationToken cancellationToken = default)
    {
        var moveNumber = _session.MoveNumber - 1;

        if (moveNumber < 0)
        {
            return Task.FromResult(Result<ReviewCost>.Fail("Ход ещё не сыгран: оценивать нечего."));
        }

        _session.ForgetCost(moveNumber);

        return AnalyzeAsync(moveNumber, refresh: true, cancellationToken);
    }

    /// <summary>Экспортирует главную линию партии в SGF с комментариями-делтами.</summary>
    /// <returns>Текст SGF одной строкой.</returns>
    public string ExportSgf() => _session.ExportSgf();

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
            ResetMove();
            SaveProgress();
            ResetCost();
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
        ResetCost();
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
        ResetCost();
        AppLogMessages.ReviewStarted(_log, _session.Game.Id);

        SaveProgress();
        RefreshShapes();
        NotifyAll();
    }

    /// <summary>Запоминает, где игрок остановился, и сообщает об этом оболочке.</summary>
    /// <remarks>
    /// Записывается каждый ход: файл крошечный, а «продолжить разбор» обязано работать даже
    /// после внезапного закрытия приложения.
    /// </remarks>
    private void SaveProgress()
    {
        _progress.SaveGame(_session.Game.Id, _session.MoveNumber, _session.IsCompleted);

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
    }

    /// <summary>Снимает метку последнего хода: позиция сменилась, старая метка к ней не относится.</summary>
    private void ResetMove()
    {
        _hint = null;
        _lastMove = null;
        _lastCaptured = [];
        _lastCapturedColor = StoneColor.Empty;
    }

    /// <summary>Запускает фоновую оценку последнего хода в новой позиции.</summary>
    /// <remarks>
    /// Предыдущий расчёт отменяется: игрок ушёл с позиции, и её цена больше не нужна. Без
    /// оценщика ничего не запускается — разбор работает как раньше, с честным «недоступно».
    /// </remarks>
    private void StartCostAnalysis()
    {
        ResetCost();

        if (_evaluator is null || _session.MoveNumber == 0)
        {
            return;
        }

        _analysis = new CancellationTokenSource();

        // Задача не ожидается видом, но и не теряется: AnalyseAsync сам ловит отказы
        // и кладёт их в Result, поэтому необработанных исключений не остаётся.
        _ = AnalyzeAsync(_session.MoveNumber - 1, refresh: false, _analysis.Token);
    }

    /// <summary>Сбрасывает цену хода: позиция сменилась, старая цена к ней не относится.</summary>
    private void ResetCost()
    {
        _analysis?.Cancel();
        _analysis?.Dispose();
        _analysis = null;
        _cost = null;
        _isEvaluating = false;
        _evaluationProgress = 0;
    }

    /// <summary>Считает цену хода в фоне.</summary>
    /// <param name="moveNumber">Номер хода партии с нуля.</param>
    /// <param name="refresh">Пересчитывать ли цену заново («ещё раз»).</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Цена хода или причина отказа.</returns>
    private async Task<Result<ReviewCost>> AnalyzeAsync(
        int moveNumber,
        bool refresh,
        CancellationToken cancellationToken)
    {
        _isEvaluating = true;
        _evaluationProgress = 0;
        NotifyCost();

        var session = _session;
        var progress = new InlineProgress(value =>
        {
            _evaluationProgress = value;
            NotifyCost();
        });

        try
        {
            var result = await Task.Run(
                () => session.EvaluateCost(moveNumber, progress, cancellationToken)).ConfigureAwait(true);

            _isEvaluating = false;
            _evaluationProgress = result.IsSuccess ? 100 : _evaluationProgress;
            _cost = result.IsSuccess ? result.Value : null;
            NotifyCost();

            return result;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Фоновая задача обязана оставить исход, а не упасть молча: иначе исключение
            // уходит в никуда и игрок видит вечное «идёт оценка».
            _ = refresh;
            _isEvaluating = false;
            _cost = null;
            NotifyCost();

            return Result<ReviewCost>.Fail($"Оценка хода не удалась: {exception.Message}");
        }
    }

    /// <summary>Сообщает виду о смене цены хода и ходе оценки.</summary>
    private void NotifyCost()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CostText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasCost)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEvaluating)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EvaluationProgress)));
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
    /// <see cref="NotifyAll"/> поднимает и <see cref="LastMove"/> — вид на него перезапускает
    /// анимацию камня. Нажатие чипа не должно заново анимировать последний ход (D-116).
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

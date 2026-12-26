using System.ComponentModel;
using GoEngine.App.Rendering;
using System.Globalization;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.Core;
using GoEngine.Problems;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.ViewModels;

/// <summary>Модель представления режима задач: одна задача библиотеки и ход игрока в ней.</summary>
/// <remarks>
/// Логика задач не смешивается с партией: состояние решения живёт в <see cref="ProblemSession"/>
/// (проект <c>GoEngine.Problems</c>), а здесь только то, что нужно виду, — тексты, доступность
/// кнопок и переходы между задачами. Ходы применяет сессия: неверный ход позицию не меняет,
/// ответ соперника приходит автоматически (<c>DECISIONS.md</c>, D-061).
/// </remarks>
public sealed class ProblemViewModel : INotifyPropertyChanged
{
    /// <summary>Ход принят, решение продолжается.</summary>
    public const string CorrectText = "Верно";

    /// <summary>Ход не решает задачу; позиция при этом не меняется.</summary>
    /// <remarks>
    /// Не «неверно»: за заявленным горизонтом задача может не принять более медленный выигрыш,
    /// и объявлять такой ход ошибкой игрока нельзя.
    /// </remarks>
    public const string WrongText = "Это не решает задачу";

    /// <summary>Задача решена.</summary>
    public const string SolvedText = "Задача решена";

    /// <summary>Текст чипа вердикта при верном ходе.</summary>
    public const string ChipCorrectText = "Верно!";

    /// <summary>Текст чипа вердикта при отклонённом ходе.</summary>
    public const string ChipWrongText = "Пока не то";

    /// <summary>Категория задач на жизнь и смерть по макету.</summary>
    public const string LifeAndDeathCategory = "Жизнь и смерть";

    /// <summary>Категория задач на ко-борьбу по макету.</summary>
    public const string KoCategory = "Ко-борьба";

    /// <summary>Категория задач на атари по макету.</summary>
    public const string AtariCategory = "Атари";

    /// <remarks>
    /// Список ведётся руками, поэтому в нём обязаны быть <b>все</b> свойства, зависящие от задачи:
    /// пропущенное имя — это застывшая надпись на экране. Так уже было с текстом цели: после
    /// перехода к следующей задаче панель продолжала показывать формулировку предыдущей.
    /// </remarks>
    private static readonly string[] PropertyNames =
    [
        nameof(Current), nameof(Board), nameof(Title), nameof(GoalText), nameof(ToMoveText), nameof(ToMoveColor),
        nameof(SizeText), nameof(Verdict), nameof(HasVerdict), nameof(Explanation), nameof(HasExplanation), nameof(ShapePoints), nameof(ShapeIsGood), nameof(Shapes), nameof(SelectedShape), nameof(SelectedShapeIndex), nameof(HasSeveralShapes),
            nameof(ShapeBadges), nameof(ShapesSummary), nameof(HasShapesSummary),
        nameof(IsSolved), nameof(CanBack), nameof(CanHint), nameof(HintPoint), nameof(CanGoPrevious),
        nameof(CanGoNext), nameof(StatusText), nameof(SelectedIndex),
        nameof(ProblemCategory), nameof(ProblemHeading), nameof(ProblemEyebrow),
        nameof(AttemptCount), nameof(AttemptCountText),
        nameof(HasAttempt), nameof(HasVerdictChip), nameof(IsVerdictCorrect), nameof(IsCorrect),
        nameof(VerdictChipText)
    ];

    private readonly IReadOnlyList<Problem> _problems;
    private readonly IReadOnlyList<string> _labels;
    private ProblemSession _session;

    private int _index;
    private string _verdict = string.Empty;
    private string _explanation = string.Empty;
    private int _attempts;
    private VerdictChipState _verdictChip = VerdictChipState.None;


    /// <summary>Логгер задач: по нему видно, какие задачи решались перед сбоем.</summary>
    private readonly ILogger _log = AppLog.For<ProblemViewModel>();
    private Point? _lastMove;
    private IReadOnlyList<Point> _lastCaptured = [];
    private StoneColor _lastCapturedColor = StoneColor.Empty;
    private Point? _hint;

    /// <summary>Создаёт модель по всей встроенной библиотеке задач.</summary>
    public ProblemViewModel() : this(ProblemLibrary.All)
    {
    }

    /// <summary>Создаёт модель по заданному списку задач.</summary>
    /// <param name="problems">Задачи; список не должен быть пустым.</param>
    /// <exception cref="ArgumentException">Список задач пуст — решать нечего.</exception>
    public ProblemViewModel(IReadOnlyList<Problem> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);

        if (problems.Count == 0)
        {
            throw new ArgumentException("Библиотека задач пуста: решать нечего.", nameof(problems));
        }

        _problems = problems;
        _labels = [.. problems.Select((problem, index) => LabelOf(problem, index + 1))];
        _session = new ProblemSession(problems[0]);
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Все задачи, доступные в режиме задач.</summary>
    public IReadOnlyList<Problem> Problems => _problems;

    /// <summary>Текущая задача.</summary>
    public Problem Current => _session.Problem;

    /// <summary>Позиция текущей задачи.</summary>
    public Board Board => _session.Board;

    /// <summary>Последний поставленный камень: и ход игрока, и ответ соперника.</summary>
    /// <remarks>
    /// После неверного хода метка не двигается: позиция не изменилась, и подсвечивать нечего.
    /// Ответ соперника сессия ставит сама, поэтому камень ищется сравнением досок до и после хода.
    /// </remarks>
    public Point? LastMove => _lastMove;

    /// <summary>Камни, снятые последним ходом: игрока или ответа соперника.</summary>
    /// <remarks>
    /// Сессия применяет ответ соперника сразу за ходом игрока, поэтому «последний ход» — это пара.
    /// Анимация показывает важнейшее из пары: если было снятие, показывается снятие, иначе —
    /// появление последнего поставленного камня.
    /// </remarks>
    public IReadOnlyList<Point> LastCaptured => _lastCaptured;

    /// <summary>Цвет снятых камней: такой был у них до снятия.</summary>
    public StoneColor LastCapturedColor => _lastCapturedColor;

    /// <summary>Название задачи.</summary>
    public string Title => Current.Name;

    /// <summary>Цель задачи словами: формулировка задачи так, как она записана в источнике или автором.</summary>
    /// <remarks>
    /// Формулировка задачи (<see cref="Problem.Description"/>) и есть цель для игрока, поэтому она
    /// показывается целиком и в одном месте. Отдельной строки «условие» в панели нет: два текста
    /// об одном и том же читались как две разные вещи, а «целью» при этом называлось служебное
    /// слово о происхождении решения, которое о задаче не говорило ничего (замечание пользователя
    /// 2026-10-04). Если формулировки у задачи нет, цель называется словами самого движка:
    /// «убить группу», «обеспечить жизнь группы», «убить группу, не снимая…». Пояснения о правилах
    /// режима в панель не выводятся: они повторяются от задачи к задаче и решать не помогают.
    /// </remarks>
    public string GoalText
    {
        get
        {
            var condition = Current.Description.Length > 0
                ? Current.Description
                : Current.Goal.Descriptions ?? Current.Goal.Name;

            // К формулировке добавляется точная часть: какая именно группа, её камни точками
            // и сколько у неё дыханий. Раньше в цели не было ни одной координаты, и игрок
            // не понимал, о какой группе речь (жалоба пользователя 2026-10-11). Точка решения
            // не называется: это предмет задачи, а не ответ.
            return $"{condition} {ProblemTexts.Goal(Current, _session.StartBoard)}";
        }
    }

    /// <summary>Разбор решения: почему оно работает и что это даёт дальше.</summary>
    /// <remarks>
    /// Появляется, когда задача решена. Замечание пользователя 2026-10-11: «я всё сделал
    /// с подсказками, но так и не понял суть задачи. А задача должна в конце дать этот ответ».
    /// </remarks>
    public string Explanation => _explanation;

    /// <summary>Хорошая ли форма решения: цвет подсветки.</summary>
    /// <remarks>
    /// Пока всегда <c>true</c>: предупреждающий цвет на живой форме противоречил вердикту (проверено
    /// на задаче «обеспечить жизнь», где пустой треугольник оказался формой жизни). Плохая форма
    /// называется словами в разборе, а цвет остаётся знаком «это ваша форма».
    /// </remarks>
    public bool ShapeIsGood => true;


    /// <summary>Подсветка форм: что построено и какая форма выбрана.</summary>
    public ShapeHighlight Highlight { get; } = new();

    /// <summary>Формы позиции: номерами, от крупной к мелкой.</summary>
    public IReadOnlyList<ShapeItem> Shapes => Highlight.Shapes;

    /// <summary>Выбранная форма или <c>null</c>, когда форм нет.</summary>
    public ShapeItem? SelectedShape => Highlight.Selected;

    /// <summary>Форм больше одной: тогда показываются номера и список.</summary>
    public bool HasSeveralShapes => Highlight.HasSeveral;

    /// <summary>Камни выбранной формы: по ним рисуется подсветка.</summary>
    public IReadOnlyList<Point> ShapePoints => Highlight.Points;

    /// <summary>Значки с номерами форм на доске.</summary>
    public IReadOnlyList<ShapeBadge> ShapeBadges => Highlight.Badges;

    /// <summary>Строка о формах для разбора: «Формы: 1) пасть тигра · 2) ноби».</summary>
    public string ShapesSummary => Highlight.Summary;

    /// <summary>Есть что сказать о формах.</summary>
    public bool HasShapesSummary => ShapesSummary.Length > 0;

    /// <summary>Номер выбранной формы в списке, начиная с нуля.</summary>
    /// <remarks>
    /// Свойство, а не только метод: полоса форм — общий элемент управления для задач, уроков
    /// и разбора партий, и её выбор приходит в модель двусторонней привязкой (D-116).
    /// </remarks>
    public int SelectedShapeIndex
    {
        get => Highlight.SelectedIndex;
        set
        {
            if (Highlight.Select(value))
            {
                NotifyShapeSelection();
            }
        }
    }

    /// <summary>Выбирает форму по номеру в списке: подсветка показывает только её.</summary>
    /// <param name="index">Номер формы, начиная с нуля.</param>
    public void SelectShape(int index) => SelectedShapeIndex = index;


    /// <summary>Есть что объяснить после решения.</summary>
    public bool HasExplanation => Explanation.Length > 0;

    /// <summary>Чей ход в текущей позиции.</summary>
    public string ToMoveText => StoneColorLabels.Label(_session.ToMove);

    /// <summary>Цвет стороны, которая сейчас ходит: им рисуется камень в руке, или <c>null</c> в решённой задаче.</summary>
    /// <remarks>Решённая задача ходов не принимает — предпросмотра в ней нет (A6).</remarks>
    public StoneColor? ToMoveColor => !IsSolved ? _session.ToMove : null;

    /// <summary>Размер доски задачи.</summary>
    public string SizeText => BoardSizes.Label(Current.Size);

    /// <summary>Словами о результате последнего хода; пусто, пока ходов не было.</summary>
    public string Verdict => _verdict;

    /// <summary>Есть ли что показать игроку про последний ход.</summary>
    public bool HasVerdict => _verdict.Length > 0;

    /// <summary>Задача решена.</summary>
    public bool IsSolved => _session.State == ProblemState.Solved;

    /// <summary>Есть что отменить.</summary>
    public bool CanBack => _session.CanBack;

    /// <summary>Есть подсказка: в текущей позиции известен принимаемый ход.</summary>
    public bool CanHint => _session.Hint is not null;

    /// <summary>Точка подсказки: показывается на доске, а не только словами.</summary>
    /// <remarks>
    /// Игрок должен видеть подсказанный ход на доске: текст «Подсказка: D9» заставляет искать
    /// пересечение глазами, а на телефоне координаты вообще не читаются с доски. Точка снимается
    /// первым же ходом, отменой, сбросом и переходом к другой задаче — подсказка относится
    /// к позиции, а не к задаче вообще.
    /// </remarks>
    public Point? HintPoint => _hint;

    /// <summary>Принимаемые ходы текущей позиции: их считает сессия решения.</summary>
    /// <remarks>Нужны проверкам режима и подсказке вида: своего списка ходов модель не ведёт.</remarks>
    public IReadOnlyList<Move> AcceptedMoves => _session.AcceptedMoves;

    /// <summary>Можно перейти к предыдущей задаче.</summary>
    public bool CanGoPrevious => _index > 0;

    /// <summary>Можно перейти к следующей задаче.</summary>
    public bool CanGoNext => _index < _problems.Count - 1;

    /// <summary>Какая задача по счёту: «Задача 3 из 19».</summary>
    public string StatusText =>
        string.Create(CultureInfo.InvariantCulture, $"Задача {_index + 1} из {_problems.Count}");

    /// <summary>Русская категория задачи для надзаголовка по макету.</summary>
    /// <remarks>
    /// Цель <see cref="ProblemGoal.Reference"/> не несёт жанра: встроенные задачи из источника
    /// все помечены reference, поэтому категория выводится из названия и формулировки задачи.
    /// Английские технические имена целей в русский интерфейс не попадают.
    /// </remarks>
    public string ProblemCategory => CategoryOf(Current);

    /// <summary>Заголовок карточки задачи по макету: «Задача 7».</summary>
    public string ProblemHeading =>
        string.Create(CultureInfo.InvariantCulture, $"Задача {_index + 1}");

    /// <summary>Надзаголовок задачи по макету: «ЗАДАЧА 7 · ЖИЗНЬ И СМЕРТЬ» (верхний регистр текстом).</summary>
    public string ProblemEyebrow =>
        $"ЗАДАЧА {_index + 1} · {ProblemCategory}".ToUpperInvariant();

    /// <summary>Сколько ходов игрок уже попробовал в текущей задаче.</summary>
    /// <remarks>
    /// Считаются только настоящие ходы по доске: подсказка и промах по занятой точке попыткой
    /// не считаются. Сбрасывается при отмене хода, перезапуске и смене задачи — счётчик
    /// относится к текущей попытке решить позицию.
    /// </remarks>
    public int AttemptCount => _attempts;

    /// <summary>Число попыток строкой для панели задачи.</summary>
    public string AttemptCountText => _attempts.ToString(CultureInfo.InvariantCulture);

    /// <summary>Была ли в текущей задаче хотя бы одна попытка хода.</summary>
    public bool HasAttempt => _attempts > 0;

    /// <summary>Есть настоящий вердикт хода: «Верно!» или «Пока не то».</summary>
    /// <remarks>
    /// Отдельный признак, а не <see cref="HasVerdict"/>: подсказка тоже пишет строку вердикта,
    /// но чип вердикта показывать нельзя — он означает исход настоящей попытки.
    /// </remarks>
    public bool HasVerdictChip => _verdictChip != VerdictChipState.None;

    /// <summary>Вердикт чипа — верный ход.</summary>
    public bool IsVerdictCorrect => _verdictChip == VerdictChipState.Correct;

    /// <summary>Вердикт чипа — верный ход (для совместимости привязок).</summary>
    public bool IsCorrect => _verdictChip == VerdictChipState.Correct;

    /// <summary>Текст вердикта-чипа по макету: «Верно!» или «Пока не то».</summary>
    public string VerdictChipText => _verdictChip switch
    {
        VerdictChipState.Correct => ChipCorrectText,
        VerdictChipState.Wrong => ChipWrongText,
        _ => string.Empty
    };

    /// <summary>Подписи задач для списка выбора: номер и название задачи.</summary>
    public IReadOnlyList<string> Labels => _labels;

    /// <summary>Выбранная задача в списке; установка переключает задачу.</summary>
    public int SelectedIndex
    {
        get => _index;
        set
        {
            if (value == _index || value < 0 || value >= _problems.Count)
            {
                return;
            }

            Select(value);
        }
    }

    /// <summary>Играет ход игрока в точку доски.</summary>
    /// <param name="point">Точка, по которой щёлкнул игрок.</param>
    /// <remarks>
    /// Промах по занятой точке и самоубийственный ход ходом не считаются: в партии такой щелчок
    /// тоже ничего не делает, и ругать игрока за промах нельзя.
    /// </remarks>
    public void Play(Point point)
    {
        if (_session.State == ProblemState.Solved)
        {
            // Решённая задача ходов не принимает: иначе щелчок по доске «ставил» бы метку хода
            // на произвольной точке и выглядел бы как сделанный ход.
            return;
        }

        var before = _session.Board;
        var mover = _session.ToMove;

        if (!before.IsEmpty(point) || !before.IsLegal(Move.Play(point, _session.ToMove)).IsSuccess)
        {
            // Промах по занятой точке и самоубийственный ход ходом не считаются: подсказка
            // остаётся на доске, игрок ещё решает задачу.
            return;
        }

        _hint = null;

        var verdict = _session.Play(point);
        _attempts++;

        if (verdict == ProblemVerdict.Solved)
        {
            // Разбор считается один раз: внутри перебор жизни, и на каждое чтение свойства
            // его считать нельзя (вид спрашивает строку при каждом обновлении).
            _explanation = ProblemTexts.Solution(Current, _session.Board, _session.SolverMoves, _session.Replies);

            var played = _session.SolverMoves.Where(move => move.Type == MoveType.Play).ToList();
            // Независимые формы считает домен: он же отбрасывает вложенные (пасть тигра включает
            // камни косыми — показывать обе формы на доске нельзя). Плохие формы в список решения
            // не попадают: «пустой треугольник» и «кирпич» — не то, что подаётся как правильная
            // форма (находка QA 2026-10-17; подсветка и чипы показывают только хорошие).
            _ = Highlight.Refresh(
                _session.Board,
                Current.SolverColor,
                [.. played.Select(move => move.Point)],
                goodOnly: true);
        }

        if (verdict == ProblemVerdict.Wrong || verdict == ProblemVerdict.Failed)
        {
            // Позиция не изменилась — метку последнего хода не трогаем, доска выглядит как прежде.
            _verdictChip = VerdictChipState.Wrong;
            _verdict = verdict == ProblemVerdict.Wrong ? WrongText : verdict.Descriptions ?? verdict.Name;
            AppLogMessages.ProblemMoveRejected(_log, Current.Id, BoardCoordinates.Label(point, Current.Size));
        }
        else
        {
            _verdictChip = VerdictChipState.Correct;
            UpdateAnimation(before, _session.Board, point);
            // К «верно» добавляется разбор хода: координата и что она дала группе. Игрок должен
            // понимать, что произошло, а не только что ход принят (жалоба пользователя 2026-10-11).
            // Служебная оговорка домена про «линию решения источника» игроку ничего не говорит
            // и только удлиняет строку: снимаем её перед показом (N6 отчёта QA 2026-10-17).
            var feedback = ProblemVerdictText.Shorten(
                ProblemTexts.Feedback(Current, before, Move.Play(point, mover), _session.Board));

            _verdict = verdict == ProblemVerdict.Solved
                ? $"{SolvedText}: {feedback}"
                : $"{CorrectText}: {feedback}";

            if (verdict == ProblemVerdict.Solved)
            {
                AppLogMessages.ProblemSolved(_log, Current.Id, _session.SolverMoveCount);
            }
        }

        NotifyAll();
    }

    /// <summary>Показывает подсказку: первый правильный ход в текущей позиции.</summary>
    public void ShowHint()
    {
        if (_session.Hint is not { } hint)
        {
            return;
        }

        _hint = hint.Point;
        _verdict = string.Create(
            CultureInfo.InvariantCulture,
            $"Подсказка: {BoardCoordinates.Label(hint.Point, Current.Size)}");
        // Подсказка — не вердикт попытки: прежний чип «Пока не то» противоречил бы строке подсказки.
        _verdictChip = VerdictChipState.None;

        NotifyAll();
    }

    /// <summary>Отменяет последний ход игрока вместе с ответом соперника.</summary>
    public void Back()
    {
        if (!_session.Back())
        {
            return;
        }

        _verdict = string.Empty;
        _verdictChip = VerdictChipState.None;
        _attempts = Math.Max(0, _attempts - 1);
        _explanation = string.Empty;
        _ = Highlight.Clear();
        _hint = null;
        ClearAnimation();
        NotifyAll();
    }

    /// <summary>Возвращает задачу в начальную позицию.</summary>
    public void Reset()
    {
        _session.Reset();
        _verdict = string.Empty;
        _verdictChip = VerdictChipState.None;
        _attempts = 0;
        _explanation = string.Empty;
        _ = Highlight.Clear();
        _hint = null;
        ClearAnimation();
        NotifyAll();
    }

    /// <summary>Переходит к следующей задаче, если она есть.</summary>
    public void Next()
    {
        if (CanGoNext)
        {
            Select(_index + 1);
        }
    }

    /// <summary>Переходит к предыдущей задаче, если она есть.</summary>
    public void Previous()
    {
        if (CanGoPrevious)
        {
            Select(_index - 1);
        }
    }

    /// <summary>Переключает модель на задачу по индексу списка.</summary>
    /// <param name="index">Индекс задачи в списке.</param>
    public void Select(int index)
    {
        if (index < 0 || index >= _problems.Count)
        {
            return;
        }

        _index = index;

        // Новая задача — новая сессия: состояние решения не переносится между задачами.
        _session = new ProblemSession(_problems[index]);
        _verdict = string.Empty;
        _verdictChip = VerdictChipState.None;
        _attempts = 0;
        _explanation = string.Empty;
        _ = Highlight.Clear();
        _hint = null;
        ClearAnimation();

        NotifyAll();
    }

    /// <summary>Русская категория задачи по цели и формулировке.</summary>
    /// <param name="problem">Задача.</param>
    /// <returns>«Жизнь и смерть», «Ко-борьба» или «Атари».</returns>
    private static string CategoryOf(Problem problem)
    {
        if (problem.Goal == ProblemGoal.Ko)
        {
            return KoCategory;
        }

        if (problem.Goal != ProblemGoal.Reference)
        {
            return LifeAndDeathCategory;
        }

        // Категорию задаёт название листа, а не описание: в описании встречаются слова
        // «атари» и «ко-борьба» как часть условия («белые не должны добиться ко-борьбы»),
        // и эвристика по описанию ошибалась на ts-003, ts-005, ts-006, ts-018.
        var name = problem.Name;

        if (name.Contains("ко-борьб", StringComparison.OrdinalIgnoreCase))
        {
            return KoCategory;
        }

        if (name.Contains("атари", StringComparison.OrdinalIgnoreCase))
        {
            return AtariCategory;
        }

        return LifeAndDeathCategory;
    }

    /// <summary>Состояние вердикта-чипа: нет попытки, верный ход или отказ.</summary>
    private enum VerdictChipState
    {
        /// <summary>Вердикта ещё нет: чип скрыт.</summary>
        None,

        /// <summary>Последняя попытка принята: чип «Верно!».</summary>
        Correct,

        /// <summary>Последняя попытка отклонена: чип «Пока не то».</summary>
        Wrong
    }

    /// <summary>Собирает данные анимации: что появилось и что снято.</summary>
    /// <param name="before">Позиция до хода игрока.</param>
    /// <param name="after">Позиция после хода игрока и ответа соперника.</param>
    /// <param name="played">Точка хода игрока.</param>
    /// <remarks>
    /// Если снятие было у хода игрока — показываем его: игрок должен видеть, что его ход сработал.
    /// Иначе показываем снятие ответа соперника вместе с его камнем, а если снятий не было —
    /// просто последний поставленный камень.
    /// </remarks>
    private void UpdateAnimation(Board before, Board after, Point played)
    {
        var solver = Current.SolverColor;
        var takenBySolver = CapturedBy(before, after, solver.Opponent());

        if (takenBySolver.Count > 0)
        {
            _lastMove = played;
            _lastCaptured = takenBySolver;
            _lastCapturedColor = solver.Opponent();
            NotifyLastMove();

            return;
        }

        var takenByReply = CapturedBy(before, after, solver);
        var reply = NewStone(before, after);

        _lastMove = reply is { } stone && stone != played ? stone : played;
        _lastCaptured = takenByReply;
        _lastCapturedColor = takenByReply.Count > 0 ? solver : StoneColor.Empty;
        NotifyLastMove();
    }

    /// <summary>Точки цвета, которые были заняты до хода и опустели после него.</summary>
    /// <param name="before">Позиция до хода.</param>
    /// <param name="after">Позиция после хода.</param>
    /// <param name="color">Цвет камней, которые могли быть сняты.</param>
    /// <returns>Снятые точки в порядке обхода доски.</returns>
    private static IReadOnlyList<Point> CapturedBy(Board before, Board after, StoneColor color)
    {
        List<Point> captured = [];

        foreach (var point in before.AllPoints())
        {
            if (before.At(point) == color && after.IsEmpty(point))
            {
                captured.Add(point);
            }
        }

        return captured.AsReadOnly();
    }

    /// <summary>Сбрасывает данные анимации: доска выглядит как прежде.</summary>
    private void ClearAnimation()
    {
        _lastMove = null;
        _lastCaptured = [];
        _lastCapturedColor = StoneColor.Empty;
        NotifyLastMove();
    }

    /// <summary>Сообщает виду о смене последнего хода: анимация запускается только при смене позиции.</summary>
    /// <remarks>
    /// Отдельный набор, а не <see cref="NotifyAll"/>: иначе подсказка и отклонённый ход
    /// перезапускали анимацию прежнего камня (регрессия аудита режимов обучения).
    /// </remarks>
    private void NotifyLastMove()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastMove)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastCaptured)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastCapturedColor)));
    }

    /// <summary>Ищет камень, появившийся на доске после хода.</summary>
    /// <param name="before">Позиция до хода.</param>
    /// <param name="after">Позиция после хода.</param>
    /// <returns>Точка нового камня или <c>null</c>, если новых камней нет.</returns>
    private static Point? NewStone(Board before, Board after)
    {
        foreach (var point in after.AllPoints())
        {
            if (before.At(point) == StoneColor.Empty && after.At(point) != StoneColor.Empty)
            {
                return point;
            }
        }

        return null;
    }

    /// <summary>Подпись задачи для списка: номер и название.</summary>
    /// <param name="problem">Задача.</param>
    /// <returns>Например, «ts-001 · Спасти пять камней».</returns>
    /// <remarks>
    /// В подписи только то, что различает задачи, — номер и название. Ни вида задачи, ни кю здесь
    /// нет: кю у всех встроенных задач одно и то же, а служебная пометка о виде повторялась
    /// у каждой задачи и цели игрока не называла (замечание пользователя 2026-10-04). Слабая задача
    /// помечается: это характеристика качества контента, а не служебное слово о происхождении.
    /// </remarks>
    /// <param name="number">Номер задачи в списке: первый — единица.</param>
    private static string LabelOf(Problem problem, int number)
    {
        // Ни служебного идентификатора, ни слова «Задача»: место в списке дорого, а раздел
        // и так понятен (замечание пользователя 2026-10-10).
        var label = string.Create(CultureInfo.InvariantCulture, $"{number}. {problem.Name}");

        return problem.IsWeak ? label + " · слабая" : label;
    }

    /// <summary>Сообщает виду о смене выбранной формы: только свойства формы, без хода и позиции.</summary>
    /// <remarks>
    /// Последний ход поднимается только при реальной смене позиции (<see cref="NotifyLastMove"/>),
    /// а не в <see cref="NotifyAll"/>: нажатие чипа не должно заново анимировать
    /// последний ход (находка ревью D-116).
    /// </remarks>
    private void NotifyShapeSelection()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedShapeIndex)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedShape)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShapePoints)));
    }

    /// <summary>Сообщает виду, что изменились все свойства задачи.</summary>
    private void NotifyAll()
    {
        foreach (var name in PropertyNames)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}

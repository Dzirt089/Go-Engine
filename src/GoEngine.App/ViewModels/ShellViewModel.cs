using System.ComponentModel;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.Problems;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.ViewModels;

/// <summary>Подраздел обучения: уроки, разбор партий или задачи.</summary>
/// <remarks>
/// Задачи — не отдельный режим приложения, а третий подраздел обучения: после уроков и разбора
/// партий (уточнение интерфейса 2026-11-09). Так у ребёнка один вход «Обучение», а виды практики
/// не спорят за место в нижней навигации.
/// </remarks>
public enum StudyPart
{
    /// <summary>Уроки шаг за шагом.</summary>
    Lessons,

    /// <summary>Разбор партий: практика после уроков.</summary>
    Reviews,

    /// <summary>Задачи на решение: позиции с целью.</summary>
    Problems
}

/// <summary>Оболочка приложения: главный экран, партия с ИИ и обучение.</summary>
/// <remarks>
/// <para>
/// Режимы не смешиваются: партия живёт в <see cref="MainViewModel"/> и своём виде, обучение —
/// в <see cref="LessonViewModel"/>, <see cref="ReviewViewModel"/> и <see cref="ProblemViewModel"/>.
/// Оболочка только показывает один из экранов и владеет всеми моделями, поэтому переключение
/// режима партию не пересоздаёт: вернувшись в «Партию», игрок видит ту же позицию
/// (<c>DECISIONS.md</c>, D-061).
/// </para>
/// <para>
/// Первый экран приложения — <see cref="IsHomeMode"/>: выбор режима крупными карточками. Партия
/// с ИИ при запуске не начинается сама — только после явного выбора и первого хода игрока
/// (замечание пользователя 2026-11-09).
/// </para>
/// <para>
/// Разделов нижней навигации телефона четыре: «Партия с ИИ», «Партия с другом», «Обучение» и
/// «Меню». Партия с другом — сетевое лобби, его показывает вид (<see cref="GoEngine.App.Views.ShellView"/>),
/// а не режим оболочки: лобби перекрывает содержимое и возвращает игрока туда, откуда он пришёл.
/// Настройка партии в навигации не стоит: она принадлежит партии и живёт в её разделе (D-075).
/// </para>
/// <para>
/// Меню режим не меняет: <see cref="IsGameMode"/> и родственные свойства говорят, какой режим
/// выбран, а <see cref="IsGameSection"/> и родственные — какой раздел показан сейчас. Поэтому,
/// закрыв «Меню», игрок возвращается туда же, где был (D-075).
/// </para>
/// </remarks>
public sealed class ShellViewModel : INotifyPropertyChanged
{
    /// <summary>Слово состояния для экранного диктора: элемент выбран.</summary>
    private const string SelectedStatus = "выбрано";

    /// <summary>Слово состояния для экранного диктора: элемент не выбран.</summary>
    private const string NotSelectedStatus = "не выбрано";

    private static readonly string[] PropertyNames =
    [
        nameof(IsHomeMode), nameof(IsGameMode), nameof(IsLessonMode), nameof(ModeHint),
        nameof(Reviews), nameof(SelectedStudy), nameof(IsLessonsStudy), nameof(IsReviewsStudy),
        nameof(IsProblemsStudy), nameof(Progress),
        nameof(IsHomeSection), nameof(IsGameSection), nameof(IsLessonSection), nameof(IsMenuSection),
        nameof(IsAiSetupSection),
        nameof(IsGameSectionActive), nameof(IsLessonSectionActive), nameof(IsMenuSectionActive),
        nameof(Theme), nameof(IsSystemTheme), nameof(IsLightTheme), nameof(IsDarkTheme),
        nameof(HomeModeStatus), nameof(GameModeStatus), nameof(LessonModeStatus),
        nameof(GameSectionStatus), nameof(LessonSectionStatus), nameof(MenuSectionStatus),
        nameof(IsNetworkSection), nameof(NetworkSectionStatus),
        nameof(SystemThemeStatus), nameof(LightThemeStatus), nameof(DarkThemeStatus),
        nameof(RecoveryNotice), nameof(HasRecoveryNotice)
    ];

    /// <summary>Свойства, зависящие от открытого сетевого слоя и требующие точечного уведомления.</summary>
    /// <remarks>
    /// Полный <c>NotifyAll</c> при открытии лобби заставил бы вид перечитать раскладку и сбросить
    /// слой, поэтому перечислены только зависящие от <see cref="IsNetworkSection"/> свойства (D-159).
    /// </remarks>
    private static readonly string[] NetworkSelectionNames =
    [
        nameof(IsNetworkSection), nameof(NetworkSectionStatus),
        nameof(IsGameSectionActive), nameof(IsLessonSectionActive), nameof(IsMenuSectionActive),
        nameof(HomeModeStatus), nameof(GameModeStatus), nameof(LessonModeStatus),
        nameof(GameSectionStatus), nameof(LessonSectionStatus), nameof(MenuSectionStatus)
    ];

    /// <summary>Выбранный режим: то, что вернётся на экран после закрытия общего меню.</summary>
    private Mode _mode = Mode.Home;

    /// <summary>Подраздел обучения, выбранный переключателем: уроки, партии или задачи.</summary>
    private StudyPart _study = StudyPart.Lessons;

    /// <summary>Открыт раздел общего меню: режим при этом не меняется, содержимое уступает ему место.</summary>
    private bool _menuSection;

    /// <summary>Открыт экран настройки партии с ИИ: он заменяет главный экран и доску.</summary>
    private bool _aiSetupSection;

    /// <summary>Открыт полноэкранный слой «Партия с другом»: выбранный раздел навигации — сетевой.</summary>
    /// <remarks>
    /// Сетевая игра — не режим оболочки, а слой поверх содержимого (D-075), поэтому состояние
    /// живёт отдельно от <see cref="_mode"/>: оболочка сообщает его сюда, когда лобби открыто
    /// или закрыто, чтобы экранный диктор слышал выбранный раздел «Партия с другом» (D-159).
    /// </remarks>
    private bool _networkSection;

    /// <summary>Выбранное оформление: светлое, тёмное или системное.</summary>
    private ThemeChoice _theme;

    /// <summary>Проверка обновления при запуске уже начата: второй раз она не идёт.</summary>
    private bool _updateCheckStarted;

    /// <summary>Уведомление о восстановлении повреждённых данных; пусто — всё в порядке.</summary>
    private string _recoveryNotice;

    /// <summary>Логгер режимов: в логе видно, чем игрок занимался до сбоя.</summary>
    private readonly ILogger _log = AppLog.For<ShellViewModel>();

    /// <summary>Создаёт оболочку с готовыми моделями режимов.</summary>
    /// <param name="settings">Настройки партии: их же получает вид партии.</param>
    /// <param name="game">Модель представления партии.</param>
    /// <param name="problems">Модель представления задач: третий подраздел обучения.</param>
    /// <param name="updates">Модель обновления: приглашение и ход загрузки.</param>
    /// <param name="lessons">Модель представления обучения.</param>
    /// <param name="reviews">Разбор партий: практика после уроков.</param>
    /// <param name="random">Источник случайности для сетевого лобби; приходит снаружи или из DI.</param>
    /// <param name="theme">Выбранное оформление; <c>null</c> — системная тема.</param>
    /// <param name="progress">Прогресс обучения; <c>null</c> — начать с чистого листа.</param>
    /// <param name="recovery">Уведомления о восстановлении повреждённых данных; <c>null</c> — не было.</param>
    /// <param name="history">Хранилище истории партий; <c>null</c> — путь по умолчанию.</param>
    /// <param name="activeGame">Хранилище снимка незавершённой партии; <c>null</c> — предложение продолжить не показывать.</param>
    /// <remarks>
    /// Все модели и генератор случайности приходят снаружи: оболочка не собирает их сама
    /// и не читает статические <c>App.*</c>. Зависимости собирает композиционный корень
    /// (<c>AppComposition</c>).
    /// </remarks>
    public ShellViewModel(
        AppSettings settings,
        MainViewModel game,
        ProblemViewModel problems,
        UpdateViewModel updates,
        LessonViewModel lessons,
        ReviewViewModel reviews,
        Random random,
        ThemeChoice? theme = null,
        StudyProgress? progress = null,
        DataRecoveryNotice? recovery = null,
        GameHistoryStore? history = null,
        ActiveGameStore? activeGame = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(problems);
        ArgumentNullException.ThrowIfNull(updates);
        ArgumentNullException.ThrowIfNull(lessons);
        ArgumentNullException.ThrowIfNull(reviews);
        ArgumentNullException.ThrowIfNull(random);

        Settings = settings;
        Game = game;
        Problems = problems;
        Progress = progress ?? StudyProgress.Empty;
        Lessons = lessons;
        Reviews = reviews;
        Updates = updates;
        Random = random;
        History = history ?? new GameHistoryStore();
        ActiveGame = activeGame;
        _theme = theme ?? ThemeChoice.System;
        _recoveryNotice = RecoveryText(recovery);

        // Прогресс обучения пишет вид: оболочка только сообщает, что он изменился.
        Lessons.ProgressChanged += OnStudyProgressChanged;
        Reviews.ProgressChanged += OnStudyProgressChanged;
    }

    /// <summary>Создаёт оболочку для тестов и дизайнера: уроки и разбор партий собираются по умолчанию.</summary>
    /// <param name="settings">Настройки партии.</param>
    /// <param name="game">Модель представления партии.</param>
    /// <param name="problems">Модель представления задач.</param>
    /// <param name="updates">Модель обновления: приглашение и ход загрузки.</param>
    /// <param name="random">Источник случайности для сетевого лобби.</param>
    /// <param name="recovery">Уведомления о восстановлении повреждённых данных; <c>null</c> — не было.</param>
    /// <remarks>
    /// Внутренний и только для проверок: продукт собирает оболочку композиционным корнем.
    /// Модель обновления приходит явно: модель не читает статические данные приложения
    /// (<c>backend.md</c>, п. 10).
    /// </remarks>
    internal ShellViewModel(
        AppSettings settings,
        MainViewModel game,
        ProblemViewModel problems,
        UpdateViewModel updates,
        Random random,
        DataRecoveryNotice? recovery = null)
        : this(
            settings,
            game,
            problems,
            updates,
            new LessonViewModel(LessonLibrary.All, StudyProgress.Empty),
            new ReviewViewModel(ReviewLibrary.All, StudyProgress.Empty),
            random,
            recovery: recovery)
    {
    }

    /// <summary>Игрок выбрал другое оформление.</summary>
    /// <remarks>
    /// Событие, а не прямая смена темы: тему применяет приложение (<c>App.ApplyTheme</c>),
    /// а модель оболочки только хранит выбор — так правило «кто что делает» не размывается,
    /// и модель остаётся проверяемой без окна.
    /// </remarks>
    public event EventHandler<ThemeChoice>? ThemeChanged;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Настройки партии: их показывает «Настройка партии».</summary>
    public AppSettings Settings { get; }

    /// <summary>Генератор случайности для сетевого лобби: один на оболочку и её вид.</summary>
    internal Random Random { get; }

    /// <summary>Модель представления партии: живёт, пока приложение открыто.</summary>
    public MainViewModel Game { get; }

    /// <summary>Модель представления задач: третий подраздел обучения.</summary>
    public ProblemViewModel Problems { get; }

    /// <summary>Модель представления обучения: уроки и их прохождение.</summary>
    public LessonViewModel Lessons { get; }

    /// <summary>Прогресс обучения: что пройдено и где игрок остановился.</summary>
    /// <remarks>
    /// Общий для уроков и разбора партий: файл прогресса один, и оболочка записывает его целиком.
    /// </remarks>
    public StudyProgress Progress { get; }

    /// <summary>Хранилище истории партий: из него читает статистика и в него пишет модель партии.</summary>
    /// <remarks>
    /// Одно хранилище на приложение передаётся через композиционный корень; в тестах и у
    /// дизайнера путь по умолчанию не читается до явного открытия статистики.
    /// </remarks>
    public GameHistoryStore History { get; }

    /// <summary>Хранилище снимка незавершённой партии; <c>null</c> — без предложения продолжить.</summary>
    /// <remarks>
    /// Оболочка читает снимок при старте партии из настройки и удаляет неактуальный;
    /// сохраняет и восстанавливает партию модель партии. В продукте экземпляр один на приложение
    /// (композиционный корень), в проверках без диска остаётся <c>null</c>.
    /// </remarks>
    public ActiveGameStore? ActiveGame { get; }

    /// <summary>Прогресс обучения изменился: вид записывает его в файл.</summary>
    /// <remarks>
    /// Запись — дело вида (как оформление и настройки): модель только сообщает о смене состояния,
    /// поэтому её поведение проверяется без диска.
    /// </remarks>
    public event EventHandler? ProgressChanged;

    /// <summary>Модель представления разбора партий: практика после уроков.</summary>
    /// <remarks>
    /// Разбор живёт в разделе «Обучение» рядом с уроками: уроки объясняют приём, партии показывают,
    /// как он работает в целой игре, — это две ступени одного обучения (замечание 2026-10-09).
    /// </remarks>
    public ReviewViewModel Reviews { get; }

    /// <summary>Приглашение обновления и ход загрузки: общее с экраном «О программе» состояние.</summary>
    /// <remarks>
    /// Модель приходит снаружи явно: в <c>AppComposition</c> она одна на приложение, поэтому
    /// проверка из «О программе» и приглашение в оболочке говорят об одном обновлении, а не о двух.
    /// </remarks>
    public UpdateViewModel Updates { get; }

    /// <summary>Выбран главный экран: приложение открывается на выборе режима.</summary>
    public bool IsHomeMode => _mode == Mode.Home;

    /// <summary>Выбран режим партии с ИИ.</summary>
    public bool IsGameMode => _mode == Mode.Game;

    /// <summary>Выбран режим обучения.</summary>
    public bool IsLessonMode => _mode == Mode.Lessons;

    /// <summary>Показан главный экран — выбор режима.</summary>
    public bool IsHomeSection => _mode == Mode.Home && !_menuSection && !_aiSetupSection;

    /// <summary>Показан раздел партии.</summary>
    public bool IsGameSection => _mode == Mode.Game && !_menuSection && !_aiSetupSection;

    /// <summary>Показан раздел обучения.</summary>
    public bool IsLessonSection => _mode == Mode.Lessons && !_menuSection && !_aiSetupSection;

    /// <summary>Показан экран настройки партии с ИИ.</summary>
    public bool IsAiSetupSection => _aiSetupSection && !_menuSection;

    /// <summary>В обучении открыты уроки: первый подраздел.</summary>
    public bool IsLessonsStudy => _study == StudyPart.Lessons;

    /// <summary>В обучении открыт разбор партий: практика после уроков.</summary>
    public bool IsReviewsStudy => _study == StudyPart.Reviews;

    /// <summary>В обучении открыты задачи: третий подраздел, после уроков и партий.</summary>
    public bool IsProblemsStudy => _study == StudyPart.Problems;

    /// <summary>Выбранный подраздел обучения: его показывает переключатель раздела.</summary>
    public StudyPart SelectedStudy => _study;

    /// <summary>Открыт раздел общего меню: режим, «О программе» и выход.</summary>
    public bool IsMenuSection => _menuSection;

    /// <summary>Открыт раздел «Партия с другом»: полноэкранный слой сетевого лобби.</summary>
    public bool IsNetworkSection => _networkSection;

    /// <summary>Раздел «Партия с ИИ» подсвечен в нижней навигации: сетевой слой забирает выбор себе.</summary>
    public bool IsGameSectionActive => IsGameSection && !IsNetworkSection;

    /// <summary>Раздел «Обучение» подсвечен в нижней навигации: сетевой слой забирает выбор себе.</summary>
    public bool IsLessonSectionActive => IsLessonSection && !IsNetworkSection;

    /// <summary>Раздел «Меню» подсвечен в нижней навигации: сетевой слой забирает выбор себе.</summary>
    public bool IsMenuSectionActive => IsMenuSection && !IsNetworkSection;

    /// <summary>Выбранное оформление.</summary>
    public ThemeChoice Theme => _theme;

    /// <summary>Тема следует за системой.</summary>
    public bool IsSystemTheme => _theme == ThemeChoice.System;

    /// <summary>Выбрана светлая тема.</summary>
    public bool IsLightTheme => _theme == ThemeChoice.Light;

    /// <summary>Выбрана тёмная тема.</summary>
    public bool IsDarkTheme => _theme == ThemeChoice.Dark;

    /// <summary>Уведомление о восстановлении повреждённых файлов данных; пусто — всё в порядке.</summary>
    /// <remarks>
    /// Текст собирается из фактов восстановления, собранных хранилищами при запуске: только имена
    /// файлов и расширение копии, без машинных путей. Уведомление неблокирующее — его закрывает игрок.
    /// </remarks>
    public string RecoveryNotice => _recoveryNotice;

    /// <summary>Есть ли уведомление о восстановлении повреждённых данных.</summary>
    public bool HasRecoveryNotice => _recoveryNotice.Length > 0;

    /// <summary>Состояние строки «Главная» для экранного диктора: «выбрано» или «не выбрано».</summary>
    /// <remarks>
    /// Галочка на выбранной строке меню диктору не видна: состояние обязано быть словом
    /// (<c>AutomationProperties.ItemStatus</c>, D-159).
    /// </remarks>
    public string HomeModeStatus => StatusOf(IsHomeMode && !IsNetworkSection);

    /// <summary>Состояние строки «Партия с ИИ» для экранного диктора.</summary>
    public string GameModeStatus => StatusOf(IsGameMode && !IsNetworkSection);

    /// <summary>Состояние строки «Обучение» для экранного диктора.</summary>
    public string LessonModeStatus => StatusOf(IsLessonMode && !IsNetworkSection);

    /// <summary>Состояние раздела «Партия с ИИ» в нижней навигации для экранного диктора.</summary>
    public string GameSectionStatus => StatusOf(IsGameSectionActive);

    /// <summary>Состояние раздела «Обучение» в нижней навигации для экранного диктора.</summary>
    public string LessonSectionStatus => StatusOf(IsLessonSectionActive);

    /// <summary>Состояние раздела «Меню» в нижней навигации для экранного диктора.</summary>
    public string MenuSectionStatus => StatusOf(IsMenuSectionActive);

    /// <summary>Состояние раздела «Партия с другом» в нижней навигации для экранного диктора.</summary>
    public string NetworkSectionStatus => StatusOf(IsNetworkSection);

    /// <summary>Состояние строки «Как в системе» для экранного диктора.</summary>
    public string SystemThemeStatus => StatusOf(IsSystemTheme);

    /// <summary>Состояние строки «Светлая» для экранного диктора.</summary>
    public string LightThemeStatus => StatusOf(IsLightTheme);

    /// <summary>Состояние строки «Тёмная» для экранного диктора.</summary>
    public string DarkThemeStatus => StatusOf(IsDarkTheme);

    /// <summary>Подсказка о текущем экране — чтобы игрок понимал, где он находится.</summary>
    /// <remarks>
    /// Одна короткая строка: полное описание режима занимало пол-экрана и повторяло то, что
    /// и так видно (жалоба 2026-09-30 — «очень много старого текста»).
    /// </remarks>
    public string ModeHint => _aiSetupSection
        ? "Партия с ИИ: выберите размер доски, уровень соперника и начните партию."
        : _mode switch
    {
        Mode.Home => "Выберите, во что играть: партия с ИИ, партия с другом или обучение.",
        Mode.Lessons => _study switch
        {
            StudyPart.Reviews => "Обучение: разберите партию ход за ходом — в отмеченных местах ход ищете вы.",
            StudyPart.Problems => "Задачи: решите позицию, подсказка покажет ход.",
            _ => "Обучение: пройдите урок на доске — шаг за шагом."
        },
        _ => "Партия с ИИ: щёлкните по доске, чтобы сделать ход."
    };

    /// <summary>Собирает оболочку для тестов и дизайнера с настройками партии и оценкой сети.</summary>
    /// <param name="settings">Настройки партии.</param>
    /// <param name="random">Источник случайности: передаётся партии и сетевому лобби явно.</param>
    /// <param name="updates">Модель обновления: приглашение и ход загрузки.</param>
    /// <param name="evaluator">Оценка позиции нейросетью для уровней Дан; <c>null</c> — без сети.</param>
    /// <param name="problems">Задачи; <c>null</c> — взять встроенную библиотеку.</param>
    /// <param name="lessons">Уроки; <c>null</c> — встроенная библиотека уроков.</param>
    /// <param name="theme">Выбранное оформление; <c>null</c> — системная тема.</param>
    /// <param name="reviews">Разбор партий; <c>null</c> — встроенная библиотека.</param>
    /// <param name="progress">Прогресс обучения; <c>null</c> — начать с чистого листа, общий для всех разделов.</param>
    /// <param name="modelSizes">Стороны доски, для которых загружена модель; <c>null</c> — моделей нет.</param>
    /// <param name="recovery">Уведомления о восстановлении повреждённых данных; <c>null</c> — не было.</param>
    /// <param name="history">Хранилище истории партий; <c>null</c> — путь по умолчанию.</param>
    /// <param name="activeGame">Хранилище снимка незавершённой партии; <c>null</c> — без продолжения.</param>
    /// <returns>Оболочку с главным экраном, партией и обучением.</returns>
    /// <remarks>
    /// В продукте не используется: зависимости собирает <c>AppComposition</c>, а оболочка
    /// приходит из контейнера. Метод оставлен для тестов и дизайнера; генератор случайности
    /// и модель обновления передаются снаружи явно — скрытых общих значений нет.
    /// </remarks>
    public static ShellViewModel Create(
        AppSettings settings,
        Random random,
        UpdateViewModel updates,
        IPositionEvaluator? evaluator = null,
        IReadOnlyList<Problem>? problems = null,
        IReadOnlyList<Lesson>? lessons = null,
        ThemeChoice? theme = null,
        IReadOnlyList<ReviewGame>? reviews = null,
        StudyProgress? progress = null,
        IReadOnlySet<int>? modelSizes = null,
        DataRecoveryNotice? recovery = null,
        GameHistoryStore? history = null,
        ActiveGameStore? activeGame = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(updates);

        // Один экземпляр прогресса на все разделы: иначе при progress: null уроки, разбор
        // и оболочка получали бы разные «пустые» прогрессы и не видели бы изменения друг друга.
        var study = progress ?? StudyProgress.Empty;

        return new(
            settings,
            new MainViewModel(settings, random, evaluator, modelSizes, history: history, activeGame: activeGame),
            problems is null ? new ProblemViewModel() : new ProblemViewModel(problems),
            updates,
            lessons is null ? new LessonViewModel(LessonLibrary.All, study) : new LessonViewModel(lessons, study),
            reviews is null
                ? new ReviewViewModel(ReviewLibrary.All, study, evaluator)
                : new ReviewViewModel(reviews, study, evaluator),
            random,
            theme,
            study,
            recovery,
            history,
            activeGame);
    }

    /// <summary>Проверяет обновление при первом показе оболочки: один раз, в фоне и молча.</summary>
    /// <returns>Задача проверки; повторные вызовы ничего не делают.</returns>
    /// <remarks>
    /// Приложение offline-first: проверка не задерживает ни запуск, ни первый ход игрока, а её
    /// отказ (нет сети, нет манифеста) — обычное дело, которое видно в логе, а не на экране.
    /// Приглашение появляется, только если обновление действительно есть. Возвращаемая задача
    /// нужна проверкам: они ждут её, чтобы утверждать об исходе; вид её не ожидает.
    /// </remarks>
    public async Task CheckUpdatesOnStartAsync()
    {
        if (_updateCheckStarted)
        {
            return;
        }

        _updateCheckStarted = true;

        await Updates.CheckAsync(silent: true).ConfigureAwait(true);
    }

    /// <summary>Закрывает уведомление о восстановлении повреждённых данных.</summary>
    /// <remarks>
    /// Уведомление неблокирующее: игрок закрывает его, когда прочитал, а остальные экраны
    /// продолжают работать. Точечное уведомление об изменении — без полного <c>NotifyAll</c>.
    /// </remarks>
    public void DismissRecoveryNotice()
    {
        if (_recoveryNotice.Length == 0)
        {
            return;
        }

        _recoveryNotice = string.Empty;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RecoveryNotice)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasRecoveryNotice)));
    }

    /// <summary>Сообщает виду, что прогресс обучения изменился.</summary>
    /// <param name="sender">Модель уроков или разбора партий.</param>
    /// <param name="e">Событие изменения.</param>
    private void OnStudyProgressChanged(object? sender, EventArgs e)
    {
        _ = sender;

        ProgressChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Показывает экран настройки партии с ИИ.</summary>
    /// <remarks>
    /// Экран занимает место главного, пока игрок не начнёт партию или не вернётся «Назад»:
    /// разделы Home и Game при этом не показываются, а переключение раздела сбрасывает флаг.
    /// </remarks>
    public void ShowAiSetup()
    {
        if (_mode == Mode.Home && !_menuSection && _aiSetupSection)
        {
            return;
        }

        AppLogMessages.ModeChanged(_log, "Настройка партии с ИИ");

        _mode = Mode.Home;
        _menuSection = false;
        _aiSetupSection = true;

        // Экран настройки партии — не экран партии: фоновая оценка и подсказка сбрасываются.
        Game.SetGameScreenActive(false);
        NotifyAll();
    }

    /// <summary>Показывает главный экран — выбор режима.</summary>
    public void ShowHome() => SetSection(Mode.Home, menu: false);

    /// <summary>Показывает режим партии с ИИ.</summary>
    public void ShowGame() => SetSection(Mode.Game, menu: false);

    /// <summary>Показывает режим обучения: тот подраздел, который был выбран.</summary>
    public void ShowLessons() => SetSection(Mode.Lessons, menu: false);

    /// <summary>Открывает подраздел обучения: уроки, разбор партий или задачи.</summary>
    /// <param name="part">Подраздел обучения.</param>
    /// <remarks>
    /// Задачи — третий подраздел обучения, а не отдельный режим. При выборе задач поиск хода
    /// соперника отменяется: доска уходит с экрана, и результат поиска не должен применяться,
    /// пока игрок решает позицию (то же правило, что было у прежнего режима задач).
    /// </remarks>
    public void ShowStudy(StudyPart part)
    {
        if (!Enum.IsDefined(part))
        {
            throw new ArgumentOutOfRangeException(nameof(part), part, "Неизвестный подраздел обучения.");
        }

        var studyChanged = _study != part;
        var sectionChanged = _mode != Mode.Lessons || _menuSection || _aiSetupSection;

        if (!studyChanged && !sectionChanged)
        {
            return;
        }

        if (part == StudyPart.Problems)
        {
            Game.CancelThinking();
        }

        if (studyChanged)
        {
            _study = part;

            AppLogMessages.StudySelected(_log, StudyName(part));
        }

        if (sectionChanged)
        {
            _mode = Mode.Lessons;
            _menuSection = false;
            _aiSetupSection = false;

            AppLogMessages.ModeChanged(_log, SectionName(Mode.Lessons, menu: false));
        }

        NotifyAll();
    }

    /// <summary>Сообщает, открыт ли полноэкранный слой «Партия с другом».</summary>
    /// <param name="open"><c>true</c> — лобби открыто, раздел выбран; <c>false</c> — закрыто.</param>
    /// <remarks>
    /// Зовёт вид оболочки при показе и скрытии сетевого лобби. Состояние нужно только для
    /// озвучки выбранного раздела навигации (D-159): на правила и переключение режимов оно
    /// не влияет — режим по-прежнему хранит <see cref="Mode"/>.
    /// </remarks>
    public void SetNetworkSection(bool open)
    {
        if (_networkSection == open)
        {
            return;
        }

        _networkSection = open;

        // Уведомляем точечно: свойства внесены в PropertyNames и приходят в общем NotifyAll,
        // но полный NotifyAll здесь заставил бы оболочку перечитать раскладку и заново
        // вычислить сетевое состояние из ещё не обновлённого вида — обратная связь сбросила бы
        // только что открытый слой (проверено headless-тестом). Статусы и подсветка остальных
        // разделов и режимов тоже зависят от сетевого слоя: при открытии они «не выбрано»,
        // при закрытии возвращаются активному разделу.
        foreach (var name in NetworkSelectionNames)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>Открывает общее меню: режим, «О программе» и выход из игры.</summary>
    /// <remarks>
    /// Режим меню не меняет: закрыв его, игрок возвращается туда же, где был. Так «Меню» остаётся
    /// разделом приложения, а не игровым режимом, и выбор режима внутри него — обычный переход.
    /// </remarks>
    public void ShowMenu() => SetSection(_mode, menu: true);

    /// <summary>Закрывает общее меню и возвращает игрока в текущий раздел.</summary>
    public void CloseMenu() => SetSection(_mode, menu: false);

    /// <summary>Меняет оформление и сообщает об этом виду.</summary>
    /// <param name="theme">Новое оформление.</param>
    /// <remarks>
    /// Повторный выбор той же темы ничего не делает: иначе вид перерисовывался бы и файл
    /// оформления переписывался на каждое нажатие уже выбранной строки.
    /// </remarks>
    public void SelectTheme(ThemeChoice theme)
    {
        ArgumentNullException.ThrowIfNull(theme);

        if (_theme == theme)
        {
            return;
        }

        AppLogMessages.ThemeChanged(_log, theme.Name);

        _theme = theme;

        ThemeChanged?.Invoke(this, theme);

        NotifyAll();
    }

    /// <summary>Переключает раздел и сообщает об этом виду.</summary>
    /// <param name="mode">Режим, который показывается.</param>
    /// <param name="menu">Показать общее меню вместо содержимого режима.</param>
    /// <remarks>
    /// Повторный выбор того же раздела ничего не меняет и ни о чём не сообщает: иначе вид
    /// перерисовывался бы на каждое нажатие выбранной кнопки.
    /// </remarks>
    private void SetSection(Mode mode, bool menu)
    {
        if (_mode == mode && _menuSection == menu && !_aiSetupSection)
        {
            return;
        }

        AppLogMessages.ModeChanged(_log, SectionName(mode, menu));

        _mode = mode;
        _menuSection = menu;
        _aiSetupSection = false;

        if (mode == Mode.Lessons && _study == StudyPart.Problems)
        {
            // Партия уходит с экрана: поиск хода соперника больше не нужен, а его результат
            // не должен примениться, пока игрок решает задачи.
            Game.CancelThinking();
        }

        // Оценка позиции и подсказка живут только на экране партии с ИИ: в меню, обучении
        // и статистике фоновая оценка отменяется и сбрасывается, а при возврате в партию
        // запускается заново для текущей позиции.
        Game.SetGameScreenActive(mode == Mode.Game && !menu);

        NotifyAll();
    }

    /// <summary>Собирает текст уведомления о восстановлении повреждённых данных.</summary>
    /// <param name="recovery">Накопитель уведомлений; <c>null</c> — повреждений не было.</param>
    /// <returns>Текст для игрока или пустая строка.</returns>
    /// <remarks>
    /// Только имена файлов и расширение резервной копии: машинные пути игроку не показываются.
    /// </remarks>
    private static string RecoveryText(DataRecoveryNotice? recovery)
    {
        var items = recovery?.Items;

        if (items is null || items.Count == 0)
        {
            return string.Empty;
        }

        List<string> names = [];
        var allBackupsSaved = true;

        foreach (var item in items)
        {
            names.Add(item.FileName);
            allBackupsSaved &= item.BackupSaved;
        }

        var single = items.Count == 1;
        var list = string.Join(", ", names);
        var backup = allBackupsSaved
            ? single ? "копия сохранена рядом (.corrupt)" : "копии сохранены рядом (.corrupt)"
            : "резервную копию сохранить не удалось (подробности в логе)";

        return single
            ? $"Файл {list} повреждён — данные сброшены к значениям по умолчанию, {backup}."
            : $"Файлы {list} повреждены — данные сброшены к значениям по умолчанию, {backup}.";
    }

    /// <summary>Слово состояния выбора для экранного диктора.</summary>
    /// <param name="selected">Выбран ли элемент.</param>
    /// <returns>«выбрано» для выбранного, «не выбрано» для остальных.</returns>
    private static string StatusOf(bool selected) => selected ? SelectedStatus : NotSelectedStatus;

    /// <summary>Называет подраздел обучения для журнала.</summary>
    /// <param name="part">Подраздел обучения.</param>
    /// <returns>Название подраздела.</returns>
    private static string StudyName(StudyPart part) => part switch
    {
        StudyPart.Reviews => "разбор партий",
        StudyPart.Problems => "задачи",
        _ => "уроки"
    };

    /// <summary>Называет раздел для журнала: в логе видно, что игрок открыл перед сбоем.</summary>
    /// <param name="mode">Режим.</param>
    /// <param name="menu">Показано общее меню.</param>
    /// <returns>Название раздела.</returns>
    private static string SectionName(Mode mode, bool menu) => menu
        ? "Меню"
        : mode switch
        {
            Mode.Home => "Главная",
            Mode.Lessons => "Обучение",
            _ => "Партия с ИИ"
        };

    /// <summary>Сообщает виду обо всех свойствах оболочки.</summary>
    /// <remarks>
    /// Сообщаем обо всех: разделы нижней навигации зависят и от режима, и от общего меню,
    /// а вычислять, что именно изменилось, здесь нечего — свойств немного.
    /// </remarks>
    private void NotifyAll()
    {
        foreach (var name in PropertyNames)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>Режим оболочки: что показывается, когда общее меню закрыто.</summary>
    private enum Mode
    {
        /// <summary>Главный экран — выбор режима.</summary>
        Home,

        /// <summary>Партия с ИИ.</summary>
        Game,

        /// <summary>Обучение: уроки, разбор партий и задачи.</summary>
        Lessons
    }
}

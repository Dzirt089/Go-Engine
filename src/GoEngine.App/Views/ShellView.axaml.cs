using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Views;

/// <summary>Оболочка приложения: главный экран, партия с ИИ и обучение.</summary>
/// <remarks>
/// <para>
/// Все разделы живут одновременно: виды не пересоздаются, меняется только видимость. Поэтому
/// переключение раздела не сбрасывает партию — вернувшись в «Партию», игрок видит ту же позицию.
/// Тот же вид используется настольным окном и мобильной головой (<c>GoEngine.App.Android</c>).
/// Единственный хаб навигации — главный экран с четырьмя карточками (<see cref="HomeView"/>);
/// на остальных экранах возврат идёт стрелкой «←» в их шапках. Дублирующих полос навигации
/// и нативного меню окна нет.
/// </para>
/// <para>
/// При запуске оболочка открывается на главном экране — выборе режима крупными карточками.
/// Партия с ИИ сама не начинается: ребёнок сначала выбирает, во что играть. Настройки и меню
/// партии принадлежат партии и открываются из её шапки (<see cref="BoardView"/>). Общее меню —
/// раздел приложения (<see cref="AppMenuView"/>): оформление, «О программе» и выход;
/// выбор оформления живёт только там. Словарь терминов открывается кнопкой в шапке обучения.
/// </para>
/// <para>
/// Сетевая игра — не режим оболочки, а полноэкранный слой (<see cref="ShowNetworkLobby"/>).
/// Закрыв лобби, игрок возвращается туда, откуда пришёл: на главный экран, в обучение или в меню.
/// </para>
/// </remarks>
public sealed partial class ShellView : UserControl
{
    private readonly Panel? _content;
    private readonly Border? _studyHeader;
    private readonly Border? _studyTabs;
    private readonly Grid? _studyTabsGrid;
    private readonly Button? _studyLessonsTab;
    private readonly Button? _studyReviewsTab;
    private readonly Button? _studyProblemsTab;
    private readonly Border? _aboutOverlay;
    private readonly Border? _glossaryOverlay;
    private readonly Border? _glossaryTopBar;
    private readonly TextBlock? _glossaryTitle;
    private readonly GlossaryView? _glossaryArea;
    private readonly Border? _statsOverlay;
    private readonly Border? _statsTopBar;
    private readonly TextBlock? _statsTitle;
    private readonly Border? _networkOverlay;
    private NetworkLobbyView? _networkArea;
    private bool _networkReturnMenu;
    private bool _networkReturnHome;
    private StudyPart? _networkReturnStudy;
    private readonly Panel? _networkHostPanel;
    private readonly Border? _exitOverlay;
    private readonly Border? _networkLeaveConfirmOverlay;
    private readonly Border? _gameExitOverlay;
    private readonly Border? _continueGameOverlay;
    private readonly Border? _exitDialog;
    private readonly Border? _networkLeaveDialog;
    private readonly Border? _gameExitDialog;
    private readonly Border? _continueGameDialog;
    private readonly Grid? _exitButtons;
    private readonly Grid? _networkLeaveButtons;
    private readonly Grid? _gameExitButtons;
    private readonly Grid? _continueGameButtons;
    private readonly TextBlock? _exitTitle;
    private readonly TextBlock? _networkLeaveTitle;
    private readonly TextBlock? _gameExitTitle;
    private readonly TextBlock? _continueGameTitle;
    private readonly TextBlock? _gameExitText;
    private readonly TextBlock? _continueGameText;

    /// <summary>Фокус подтверждения выхода из игры: захват, удержание и возврат.</summary>
    private readonly ModalFocus _exitFocus = new();

    /// <summary>Фокус подтверждения выхода из сети: захват, удержание и возврат.</summary>
    private readonly ModalFocus _networkLeaveFocus = new();

    /// <summary>Фокус подтверждения выхода из локальной партии.</summary>
    private readonly ModalFocus _gameExitFocus = new();

    /// <summary>Фокус предложения продолжить партию.</summary>
    private readonly ModalFocus _continueGameFocus = new();

    /// <summary>Ожидание выбора в предложении «Продолжить партию?»; <c>null</c> — вопрос не открыт.</summary>
    private TaskCompletionSource<ContinueGameChoice>? _continueGameChoice;

    /// <summary>Фокус экрана «О программе»: захват на крестике, удержание и возврат в меню.</summary>
    private readonly ModalFocus _aboutFocus = new();

    /// <summary>Фокус экрана «Статистика»: захват на «Назад», удержание и возврат в меню.</summary>
    private readonly ModalFocus _statsFocus = new();
    private readonly AboutView? _aboutArea;
    private readonly UpdateBanner? _updateBanner;

    /// <summary>Применённая раскладка: <c>null</c> — ещё не выбрана.</summary>
    private LayoutMode? _layout;

    /// <summary>Старт партии с экрана настройки уже идёт: повторное нажатие не запускает второй.</summary>
    private bool _aiSetupStarting;

    /// <summary>Подписки на модели и виды частей активны.</summary>
    /// <remarks>Конструктор подписывает сразу: проверки оболочки работают без окна и подключения к дереву.</remarks>
    private bool _lifecycleSubscribed;

    /// <summary>Поколение старта с экрана настройки: уход с экрана отменяет поздний переход на доску.</summary>
    private int _aiSetupStartVersion;

    /// <summary>Логгер оболочки: сюда попадают отказы сохранения оформления.</summary>
    private readonly ILogger _log = AppLog.For<ShellView>();

    /// <summary>Сохранение оформления: по умолчанию в файл, в тестах подменяется.</summary>
    internal Func<ThemeChoice, Result> SaveTheme { get; set; } = static theme => ThemeStore.Save(theme);

    /// <summary>Сохранение настроек новой партии: по умолчанию в файл, в тестах подменяется.</summary>
    internal Func<AppSettings, Result> SaveSettings { get; set; } = static settings => SettingsStore.Save(settings);

    /// <summary>Применение настроек новой партии: по умолчанию в модель партии, в тестах подменяется.</summary>
    internal Func<AppSettings, Task>? ApplySettings { get; set; }

    /// <summary>Фоновая остановка лобби, закрытого кнопкой «Назад»: проверка без окна ждёт её.</summary>
    internal Task NetworkCloseTask { get; private set; } = Task.CompletedTask;

    /// <summary>Задача старта партии с экрана настройки: проверка без окна ждёт её завершения.</summary>
    internal Task AiSetupStartTask { get; private set; } = Task.CompletedTask;

    /// <summary>Создаёт оболочку с готовой моделью.</summary>
    /// <param name="shell">Модель оболочки: модели режимов, настройки партии и модель обновления.</param>
    /// <param name="stats">Модель статистики; <c>null</c> — построить из хранилища и прогресса оболочки.</param>
    public ShellView(ShellViewModel shell, StatsViewModel? stats = null)
    {
        ArgumentNullException.ThrowIfNull(shell);

        Shell = shell;

        AvaloniaXamlLoader.Load(this);

        DataContext = shell;

        if (OperatingSystem.IsAndroid())
        {
            // Fullscreen на Android рисует под вырезом камеры (36 dp в центре сверху):
            // продолжаем фон шапки и опускаем содержимое, чтобы кнопки и пилюля хода
            // не оказались под объективом.
            if (this.FindControl<Grid>("Root") is { } root)
            {
                root.Margin = new Thickness(0, 36, 0, 0);
            }

            if (this.FindControl<Border>("AndroidSafeTop") is { } safeTop)
            {
                safeTop.IsVisible = true;
            }
        }

        _content = this.FindControl<Panel>("ModeContent");
        _studyHeader = this.FindControl<Border>("StudyHeader");
        _studyTabs = this.FindControl<Border>("StudyTabs");
        _studyTabsGrid = this.FindControl<Grid>("StudyTabsGrid");
        _studyLessonsTab = this.FindControl<Button>("LessonsTab");
        _studyReviewsTab = this.FindControl<Button>("ReviewsTab");
        _studyProblemsTab = this.FindControl<Button>("ProblemsTab");
        _aboutOverlay = this.FindControl<Border>("AboutOverlay");
        _glossaryOverlay = this.FindControl<Border>("GlossaryOverlay");
        _glossaryTopBar = this.FindControl<Border>("GlossaryTopBar");
        _glossaryTitle = this.FindControl<TextBlock>("GlossaryTitle");
        _glossaryArea = this.FindControl<GlossaryView>("GlossaryArea");
        _statsOverlay = this.FindControl<Border>("StatsOverlay");
        _statsTopBar = this.FindControl<Border>("StatsTopBar");
        _statsTitle = this.FindControl<TextBlock>("StatsTitle");
        _networkOverlay = this.FindControl<Border>("NetworkOverlay");
        _networkHostPanel = this.FindControl<Panel>("NetworkHost");
        _exitOverlay = this.FindControl<Border>("ExitOverlay");
        _networkLeaveConfirmOverlay = this.FindControl<Border>("NetworkLeaveConfirmOverlay");
        _gameExitOverlay = this.FindControl<Border>("GameExitConfirmOverlay");
        _continueGameOverlay = this.FindControl<Border>("ContinueGameOverlay");
        _exitDialog = this.FindControl<Border>("ExitDialog");
        _networkLeaveDialog = this.FindControl<Border>("NetworkLeaveDialog");
        _gameExitDialog = this.FindControl<Border>("GameExitDialog");
        _continueGameDialog = this.FindControl<Border>("ContinueGameDialog");
        _exitButtons = this.FindControl<Grid>("ExitButtons");
        _networkLeaveButtons = this.FindControl<Grid>("NetworkLeaveButtons");
        _gameExitButtons = this.FindControl<Grid>("GameExitButtons");
        _continueGameButtons = this.FindControl<Grid>("ContinueGameButtons");
        _exitTitle = this.FindControl<TextBlock>("ExitTitle");
        _networkLeaveTitle = this.FindControl<TextBlock>("NetworkLeaveTitle");
        _gameExitTitle = this.FindControl<TextBlock>("GameExitTitle");
        _continueGameTitle = this.FindControl<TextBlock>("ContinueGameTitle");
        _gameExitText = this.FindControl<TextBlock>("GameExitText");
        _continueGameText = this.FindControl<TextBlock>("ContinueGameText");
        _aboutArea = this.FindControl<AboutView>("AboutArea");

        // Экран «О программе» получает модель обновления оболочки явно: статический сервис-локатор
        // в виде запрещён (backend.md, п. 10), а оболочка передаёт переданную ей модель (A11).
        if (_aboutArea is not null)
        {
            _aboutArea.Attach(shell.Updates);
        }

        if (this.FindControl<Panel>("HomeHost") is { } homeHost)
        {
            // Главный экран не зависит от моделей: он только поднимает события выбора.
            HomeArea = new HomeView();
            homeHost.Children.Add(HomeArea);
        }

        if (this.FindControl<Panel>("AiSetupHost") is { } aiSetupHost)
        {
            // Экран настройки партии с ИИ получает модель с текущими настройками партии, общим
            // генератором случайности оболочки (цвет «Случайно» выбирается им же при старте)
            // и проверкой наличия нейросети для выбранной доски: без модели колесо показывает
            // только доступные уровни, а не позволяет выбрать падающий при старте партии.
            AiSetupArea = new AiSetupView(
                new AiSetupViewModel(shell.Settings, shell.Random, shell.Game.HasModelFor));
            AiSetupArea.SetTheme(shell.Theme);
            aiSetupHost.Children.Add(AiSetupArea);
        }

        if (_content is not null)
        {
            // Модели берутся у оболочки: у видов партии, задач, обучения и меню они те же,
            // что в модели оболочки.
            // Оценщик виду не передаётся: модель партии уже собрана композиционным корнем
            // и несёт его в себе. Раньше здесь читался App.Evaluator, хотя при готовой модели
            // аргумент не использовался.
            GameArea = new BoardView(shell.Settings, shell.Game);

            ProblemArea = new ProblemView(shell.Problems);
            LessonArea = new LessonView(shell.Lessons);
            ReviewArea = new ReviewView(shell.Reviews);
            MenuArea = new AppMenuView(shell);

            _content.Children.Add(GameArea);
            _content.Children.Add(ProblemArea);
            _content.Children.Add(LessonArea);
            _content.Children.Add(ReviewArea);
            _content.Children.Add(MenuArea);
        }

        if (this.FindControl<Panel>("StatsHost") is { } statsHost)
        {
            // Модель статистики одна на оболочку: хранилище истории и прогресс обучения те же,
            // что у модели партии и оболочки. Готовую модель передаёт композиционный корень.
            StatsArea = new StatsView(stats ?? new StatsViewModel(shell.History, shell.Progress));
            statsHost.Children.Add(StatsArea);
        }

        if (this.FindControl<Panel>("UpdateHost") is { } updateHost)
        {
            // Приглашение обновления — общее для обеих раскладок: карточка показывает состояние
            // той же модели, что и экран «О программе», поэтому проверка в них одна.
            _updateBanner = new UpdateBanner(shell.Updates);

            updateHost.Children.Add(_updateBanner);
        }

        WireButton("GlossaryBackButton", OnGlossaryBackClick);
        WireButton("StatsBackButton", OnStatsBackClick);
        WireButton("ExitCancelButton", OnExitCancelClick);
        WireButton("ExitConfirmButton", OnExitConfirmClick);
        WireButton("NetworkLeaveCancelButton", OnNetworkLeaveCancelClick);
        WireButton("NetworkLeaveConfirmButton", OnNetworkLeaveConfirmClick);
        WireButton("GameExitCancelButton", OnGameExitCancelClick);
        WireButton("GameExitConfirmButton", OnGameExitConfirmClick);
        WireButton("ContinueGameContinueButton", OnContinueGameContinueClick);
        WireButton("ContinueGameNewButton", OnContinueGameNewClick);
        WireButton("RecoveryDismissButton", OnRecoveryDismissClick);

        // Клик по затемнению вне карточки закрывает вопрос, не меняя партию и не начиная новую.
        if (_gameExitOverlay is not null)
        {
            _gameExitOverlay.PointerPressed += OnGameExitBackdropPressed;
        }

        if (_continueGameOverlay is not null)
        {
            _continueGameOverlay.PointerPressed += OnContinueGameBackdropPressed;
        }

        WireButton("StudyBackButton", OnStudyBackClick);
        WireButton("GlossaryButton", OnGlossaryButtonClick);
        WireButton("LessonsTab", OnStudyLessonsClick);
        WireButton("ReviewsTab", OnStudyReviewsClick);
        WireButton("ProblemsTab", OnStudyProblemsClick);

        SubscribeLifecycle();

        // Раскладка применяется здесь: до первого измерения Bounds пуст, и решать по нулю нельзя
        // (см. комментарий в ApplyLayout).
        UpdateMode();
        ApplyLayout(Bounds.Width, Bounds.Height);

        // Проверка обновления при первом показе оболочки: приложение offline-first, поэтому она
        // идёт в фоне и при отказе молчит — игрок в это время уже может ходить по доске.
        _ = ViewTasks.RunAsync(Shell.CheckUpdatesOnStartAsync, _log, "Проверка обновлений при запуске");
    }

    /// <summary>Подписывает оболочку на модели, виды частей и изменение размеров.</summary>
    /// <remarks>
    /// Вызывается из конструктора и при возврате в дерево видов. Повторный вызов ничего не делает:
    /// иначе повторное подключение удвоило бы обработчики и переходы.
    /// </remarks>
    private void SubscribeLifecycle()
    {
        if (_lifecycleSubscribed)
        {
            return;
        }

        _lifecycleSubscribed = true;

        if (_aboutArea is not null)
        {
            _aboutArea.CloseRequested += OnAboutCloseRequested;
        }

        if (HomeArea is not null)
        {
            // Главный экран только сообщает о выборе: раздел показывает оболочка, у неё же
            // сетевое лобби и общее меню — вторых путей к ним быть не должно.
            HomeArea.GameRequested += OnHomeGameRequested;
            HomeArea.NetworkRequested += OnHomeNetworkRequested;
            HomeArea.LessonsRequested += OnHomeLessonsRequested;
            HomeArea.MenuRequested += OnHomeMenuRequested;
        }

        if (AiSetupArea is not null)
        {
            // Экран настройки партии только сообщает о возврате и начале партии: применяет
            // настройки и переключает раздел оболочка — так же, как у остальных экранов.
            AiSetupArea.BackRequested += OnAiSetupBackRequested;
            AiSetupArea.StartRequested += OnAiSetupStartRequested;
        }

        if (MenuArea is not null)
        {
            // «←» всегда возвращает на главную, а «О программе» и выход — действия
            // раздела «Меню»: показывает их оболочка, потому что они перекрывают её целиком,
            // а не только содержимое.
            MenuArea.HomeRequested += OnHomeRequested;
            MenuArea.StatsRequested += OnStatsRequested;
            MenuArea.AboutRequested += OnAboutRequested;
            MenuArea.ExitRequested += OnExitRequested;
        }

        if (GameArea is not null)
        {
            // Терминальный сетевой обрыв и «В меню» на карточке: сеть уже закрыта, игрок уходит
            // на главный экран. Навигацию решает оболочка, модель партии про разделы не знает.
            GameArea.NetworkReturnHomeRequested += OnNetworkReturnHomeRequested;
            GameArea.HomeRequested += OnGameHomeRequested;

            // «Разбор партии» и «Новая партия» в окне результата: вид партии про разделы
            // приложения не знает, навигацию решает оболочка. «Новая партия» ведёт на экран
            // настройки ИИ с текущими настройками партии, а не перезапускает её молча.
            if (GameArea.ResultBannerView is { } resultBanner)
            {
                resultBanner.ReviewRequested += OnGameReviewRequested;
                resultBanner.NewGameRequested += OnGameNewGameRequested;
            }
        }

        // Смену оформления применяет приложение: оболочка только сообщает о выборе игрока.
        Shell.ThemeChanged += OnThemeChanged;

        // Системная тема меняется и сама, без выбора игрока: предпросмотр настройки партии
        // обязан следовать за фактической темой приложения (кедр для светлой, обсидиан для тёмной).
        ActualThemeVariantChanged += OnActualThemeVariantChanged;

        // Прогресс обучения записывает вид: модели уроков и разбора только сообщают об изменениях.
        Shell.ProgressChanged += OnStudyProgressChanged;

        Shell.PropertyChanged += OnShellPropertyChanged;
        Shell.Game.PropertyChanged += OnGamePropertyChanged;
        SizeChanged += OnViewSizeChanged;
    }

    /// <summary>Снимает подписки оболочки на модели, виды частей и изменение размеров.</summary>
    private void UnsubscribeLifecycle()
    {
        if (!_lifecycleSubscribed)
        {
            return;
        }

        _lifecycleSubscribed = false;

        if (_aboutArea is not null)
        {
            _aboutArea.CloseRequested -= OnAboutCloseRequested;
        }

        if (HomeArea is not null)
        {
            HomeArea.GameRequested -= OnHomeGameRequested;
            HomeArea.NetworkRequested -= OnHomeNetworkRequested;
            HomeArea.LessonsRequested -= OnHomeLessonsRequested;
            HomeArea.MenuRequested -= OnHomeMenuRequested;
        }

        if (AiSetupArea is not null)
        {
            AiSetupArea.BackRequested -= OnAiSetupBackRequested;
            AiSetupArea.StartRequested -= OnAiSetupStartRequested;
        }

        if (MenuArea is not null)
        {
            MenuArea.HomeRequested -= OnHomeRequested;
            MenuArea.StatsRequested -= OnStatsRequested;
            MenuArea.AboutRequested -= OnAboutRequested;
            MenuArea.ExitRequested -= OnExitRequested;
        }

        if (GameArea is not null)
        {
            GameArea.NetworkReturnHomeRequested -= OnNetworkReturnHomeRequested;
            GameArea.HomeRequested -= OnGameHomeRequested;

            if (GameArea.ResultBannerView is { } resultBanner)
            {
                resultBanner.ReviewRequested -= OnGameReviewRequested;
                resultBanner.NewGameRequested -= OnGameNewGameRequested;
            }
        }

        Shell.ThemeChanged -= OnThemeChanged;
        ActualThemeVariantChanged -= OnActualThemeVariantChanged;
        Shell.ProgressChanged -= OnStudyProgressChanged;
        Shell.PropertyChanged -= OnShellPropertyChanged;
        Shell.Game.PropertyChanged -= OnGamePropertyChanged;
        SizeChanged -= OnViewSizeChanged;
    }

    /// <summary>Модель оболочки.</summary>
    public ShellViewModel Shell { get; }

    /// <summary>Подписки жизненного цикла оболочки сейчас активны (для проверок повторного подключения).</summary>
    internal bool IsLifecycleSubscribed => _lifecycleSubscribed;

    /// <summary>Главный экран: выбор режима крупными карточками.</summary>
    public HomeView? HomeArea { get; }

    /// <summary>Экран настройки партии с ИИ: параметры новой партии перед доской.</summary>
    public AiSetupView? AiSetupArea { get; }

    /// <summary>Вид партии: его же использует меню окна.</summary>
    public BoardView? GameArea { get; }

    /// <summary>Вид задач: третий подраздел обучения.</summary>
    public ProblemView? ProblemArea { get; }

    /// <summary>Вид обучения: уроки шаг за шагом.</summary>
    public LessonView? LessonArea { get; }

    /// <summary>Вид разбора партий: практика раздела «Обучение».</summary>
    public ReviewView? ReviewArea { get; }

    /// <summary>Раздел общего меню: оформление, «Статистика», «О программе» и выход.</summary>
    public AppMenuView? MenuArea { get; }

    /// <summary>Экран статистики игрока: открывается из общего меню.</summary>
    public StatsView? StatsArea { get; }

    /// <summary>Открытое сетевое лобби или <c>null</c>, если слой закрыт.</summary>
    /// <remarks>
    /// Лобби создаётся при каждом открытии и снимается при закрытии; свойство нужно проверкам
    /// шапки, раскладки и скина без поиска по визуальному дереву.
    /// </remarks>
    public NetworkLobbyView? NetworkArea => _networkArea;

    /// <summary>Показан ли сейчас экран «О программе».</summary>
    public bool IsAboutShown => _aboutOverlay?.IsVisible == true;

    /// <summary>Показано ли подтверждение выхода.</summary>
    public bool IsExitConfirmShown => _exitOverlay?.IsVisible == true;

    /// <summary>Показано ли подтверждение выхода из сетевой партии.</summary>
    public bool IsNetworkLeaveConfirmShown => _networkLeaveConfirmOverlay?.IsVisible == true;

    /// <summary>Показано ли подтверждение выхода из локальной партии.</summary>
    public bool IsGameExitConfirmShown => _gameExitOverlay?.IsVisible == true;

    /// <summary>Показано ли предложение продолжить незавершённую партию.</summary>
    public bool IsContinueGameConfirmShown => _continueGameOverlay?.IsVisible == true;

    /// <summary>Показан ли словарь терминов.</summary>
    public bool IsGlossaryShown => _glossaryOverlay?.IsVisible == true;

    /// <summary>Показан ли экран «Статистика».</summary>
    public bool IsStatsShown => _statsOverlay?.IsVisible == true;

    /// <summary>Показывает «О программе» модальным оверлеем раздела «Меню».</summary>
    /// <remarks>
    /// Сведения перечитываются при каждом показе: экран создан один раз при запуске, а модели
    /// к тому моменту могли быть ещё не загружены.
    /// </remarks>
    public void ShowAbout()
    {
        _aboutArea?.Refresh();

        // Слой показываем до захвата фокуса, а содержимое под ним прячем после: иначе строка
        // меню с фокусом исчезает из кадра раньше, чем ModalFocus запомнит её для возврата.
        if (_aboutOverlay is not null)
        {
            _aboutOverlay.IsVisible = true;
        }

        _aboutFocus.Show(_aboutOverlay, _aboutArea?.FindControl<Button>("AboutCloseIconButton"));
        UpdateContentVisibility();
    }

    /// <summary>Закрывает экран «О программе»: игрок возвращается в раздел «Меню».</summary>
    public void HideAbout()
    {
        // Сначала возвращаем содержимое раздела в кадр, потом фокус — строке «О программе».
        HideOverlay(_aboutOverlay);
        _aboutFocus.Hide(_aboutOverlay);
    }

    /// <summary>Показывает словарь терминов вложенным экраном раздела «Обучение».</summary>
    public void ShowGlossary() => ShowOverlay(_glossaryOverlay);

    /// <summary>Закрывает словарь: игрок возвращается в обучение на прежнюю вкладку.</summary>
    public void HideGlossary() => HideOverlay(_glossaryOverlay);

    /// <summary>Показывает «Статистику» полноэкранным слоем поверх меню.</summary>
    /// <remarks>
    /// История партий перечитывается при каждом открытии: экран создан один раз при запуске,
    /// а партии могли завершиться после этого.
    /// </remarks>
    public void ShowStats()
    {
        StatsArea?.ViewModel.Refresh();

        // Как у «О программе»: слой показываем и забираем фокус на «Назад» до того, как содержимое
        // меню уйдёт из кадра. Иначе строка «Статистика» исчезала вместе с фокусом, и Esc не доходил
        // до HandleBack (регрессия UI/UX задачи 8).
        if (_statsOverlay is not null)
        {
            _statsOverlay.IsVisible = true;
        }

        _statsFocus.Show(_statsOverlay, this.FindControl<Button>("StatsBackButton"));
        UpdateContentVisibility();
    }

    /// <summary>Закрывает «Статистику»: игрок возвращается в раздел «Меню».</summary>
    public void HideStats()
    {
        // Сначала возвращаем содержимое раздела в кадр, потом фокус — строке «Статистика».
        HideOverlay(_statsOverlay);
        _statsFocus.Hide(_statsOverlay);
    }

    /// <summary>Показывает полноэкранный слой и убирает из кадра содержимое раздела.</summary>
    /// <param name="overlay">Слой или <c>null</c>, если его нет в разметке.</param>
    /// <remarks>
    /// Пока открыт «О программе» или словарь, содержимое раздела под ними не рисуется: на телефоне
    /// это заметная доля кадра, а на экране 120 Гц лишняя работа видна как рывки прокрутки
    /// (замечание пользователя 2026-10-07). Раскладка при этом не меняется: оба слоя и содержимое
    /// стоят в одной строке сетки.
    /// </remarks>
    private void ShowOverlay(Border? overlay)
    {
        if (overlay is not null)
        {
            overlay.IsVisible = true;
        }

        UpdateContentVisibility();
    }

    /// <summary>Прячет полноэкранный слой и возвращает содержимое раздела в кадр.</summary>
    /// <param name="overlay">Слой или <c>null</c>, если его нет в разметке.</param>
    private void HideOverlay(Border? overlay)
    {
        if (overlay is not null)
        {
            overlay.IsVisible = false;
        }

        UpdateContentVisibility();
    }

    /// <summary>Показывает содержимое раздела только тогда, когда его не закрывает полный экран.</summary>
    private void UpdateContentVisibility()
    {
        if (_content is not null)
        {
            _content.IsVisible = !IsAboutShown && !IsGlossaryShown && !IsStatsShown;
        }
    }

    /// <summary>Показывает подтверждение выхода из игры.</summary>
    public void ShowExitConfirm()
    {
        if (_exitOverlay is null)
        {
            return;
        }

        _exitFocus.Show(_exitOverlay, this.FindControl<Button>("ExitCancelButton"));
        SetConfirmBackgroundEnabled(false);
    }

    /// <summary>Закрывает подтверждение выхода: игра продолжается.</summary>
    public void HideExitConfirm()
    {
        if (_exitOverlay is null)
        {
            return;
        }

        SetConfirmBackgroundEnabled(true);
        _exitFocus.Hide(_exitOverlay);
    }

    /// <summary>Показывает подтверждение выхода из сетевой партии.</summary>
    public void ShowNetworkLeaveConfirm()
    {
        if (_networkLeaveConfirmOverlay is null)
        {
            return;
        }

        _networkLeaveFocus.Show(_networkLeaveConfirmOverlay, this.FindControl<Button>("NetworkLeaveCancelButton"));
        SetConfirmBackgroundEnabled(false);
    }

    /// <summary>Закрывает подтверждение выхода из сети: партия продолжается.</summary>
    public void HideNetworkLeaveConfirm()
    {
        if (_networkLeaveConfirmOverlay is null)
        {
            return;
        }

        SetConfirmBackgroundEnabled(true);
        _networkLeaveFocus.Hide(_networkLeaveConfirmOverlay);
    }

    /// <summary>Показывает подтверждение выхода из локальной партии (с ИИ или с другом).</summary>
    /// <remarks>
    /// Текст зависит от того, есть ли что сохранять и есть ли у партии сложность ИИ:
    /// у партии без ходов снимок не пишется, у друга нет ранга соперника.
    /// </remarks>
    public void ShowGameExitConfirm()
    {
        if (_gameExitOverlay is null)
        {
            return;
        }

        if (_gameExitText is not null)
        {
            _gameExitText.Text = Shell.Game.HasLoadedSgfTree
                ? "Эта партия не сохранится: она загружена из файла."
                : !Shell.Game.CanSaveActiveGame
                    ? "Партия ещё не начата — сохранять нечего."
                    : Shell.Game.IsLocalFriendGame
                        ? "Партия сохранится — вы сможете продолжить её позже, выбрав тот же размер доски."
                        : "Партия сохранится — вы сможете продолжить её позже, выбрав те же размер доски и сложность.";
        }

        _gameExitFocus.Show(_gameExitOverlay, this.FindControl<Button>("GameExitCancelButton"));
        SetConfirmBackgroundEnabled(false);
    }

    /// <summary>Закрывает подтверждение выхода из локальной партии: партия продолжается.</summary>
    public void HideGameExitConfirm()
    {
        if (_gameExitOverlay is null)
        {
            return;
        }

        SetConfirmBackgroundEnabled(true);
        _gameExitFocus.Hide(_gameExitOverlay);
    }

    /// <summary>Спрашивает, продолжить ли сохранённую партию, и возвращает выбор игрока.</summary>
    /// <param name="snapshot">Снимок, который предлагается продолжить.</param>
    /// <returns>Выбор игрока; закрытие вопроса (Esc, «Назад», клик вне) даёт отказ от старта.</returns>
    private Task<ContinueGameChoice> AskContinueGameAsync(ActiveGameSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (_continueGameOverlay is null)
        {
            return Task.FromResult(ContinueGameChoice.Dismissed);
        }

        if (_continueGameText is not null)
        {
            _continueGameText.Text = snapshot.Description;
        }

        // Продолжение после выбора идёт тем же потоком, что нажал кнопку: без синхронного
        // продолжения тест без окна и живой UI ведут себя одинаково (UI-поток — тот же).
        var choice = new TaskCompletionSource<ContinueGameChoice>();
        _continueGameChoice = choice;
        _continueGameFocus.Show(_continueGameOverlay, this.FindControl<Button>("ContinueGameContinueButton"));
        SetConfirmBackgroundEnabled(false);

        return choice.Task;
    }

    /// <summary>Закрывает вопрос о продолжении и передаёт выбор ожидающему старту.</summary>
    /// <param name="choice">Выбор игрока.</param>
    private void ResolveContinueGame(ContinueGameChoice choice)
    {
        var pending = _continueGameChoice;
        _continueGameChoice = null;

        if (_continueGameOverlay is not null)
        {
            _continueGameFocus.Hide(_continueGameOverlay);
            SetConfirmBackgroundEnabled(true);
        }

        pending?.TrySetResult(choice);
    }

    /// <summary>Закрывает вопрос о продолжении без старта партии.</summary>
    private void DismissContinueGame() => ResolveContinueGame(ContinueGameChoice.Dismissed);

    /// <summary>Игрок выбрал «Продолжить» в предложении продолжить партию.</summary>
    private void OnContinueGameContinueClick(object? sender, RoutedEventArgs e) =>
        ResolveContinueGame(ContinueGameChoice.Continue);

    /// <summary>Игрок выбрал «Новая партия» в предложении продолжить партию.</summary>
    private void OnContinueGameNewClick(object? sender, RoutedEventArgs e) =>
        ResolveContinueGame(ContinueGameChoice.NewGame);

    /// <summary>Клик по затемнению предложения о продолжении закрывает вопрос без старта.</summary>
    private void OnContinueGameBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(e.Source, _continueGameOverlay))
        {
            DismissContinueGame();
        }
    }

    /// <summary>Клик по затемнению подтверждения выхода оставляет игрока в партии.</summary>
    private void OnGameExitBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(e.Source, _gameExitOverlay))
        {
            HideGameExitConfirm();
        }
    }

    /// <summary>Игрок остался в локальной партии: подтверждение закрывается.</summary>
    private void OnGameExitCancelClick(object? sender, RoutedEventArgs e) => HideGameExitConfirm();

    /// <summary>Игрок подтвердил выход из локальной партии: партия сохраняется, игрок на главной.</summary>
    private void OnGameExitConfirmClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(ExitGameAndReturnHomeAsync, _log, "Выход из партии");

    /// <summary>Сохраняет незавершённую партию, останавливает часы и возвращает на главный экран.</summary>
    /// <returns>Задача выхода.</returns>
    /// <remarks>
    /// Отдельным методом, а не телом обработчика: проверка без окна ждёт именно его. Ошибка
    /// сохранения не оставляет игрока в партии после подтверждённого выхода — она показывается
    /// подсказкой и уже записана в лог хранилищем.
    /// </remarks>
    internal Task ExitGameAndReturnHomeAsync()
    {
        HideGameExitConfirm();

        if (IsNetworkContextActive)
        {
            // Сеть выходит только своим подтверждением и не трогает снимок локальной партии.
            ShowNetworkLeaveConfirm();

            return Task.CompletedTask;
        }

        var saved = Shell.Game.SaveAndStopActiveGame();

        if (!saved.IsSuccess)
        {
            GameArea?.ShowHint(saved.Error ?? "Не удалось сохранить партию.");
        }

        ReturnToHome();

        return Task.CompletedTask;
    }

    /// <summary>Включает и выключает фон под модальным подтверждением оболочки.</summary>
    /// <param name="enabled"><c>false</c> — фон не принимает фокус и нажатия.</param>
    /// <remarks>
    /// Отключаются содержимое раздела и шапка подразделов обучения. Сами подтверждения —
    /// соседи этих элементов в корне оболочки, поэтому остаются активными, а Tab и указатель
    /// не уходят на фон (G1#6).
    /// </remarks>
    private void SetConfirmBackgroundEnabled(bool enabled)
    {
        if (_content is not null)
        {
            _content.IsEnabled = enabled;
        }

        if (_studyHeader is not null)
        {
            _studyHeader.IsEnabled = enabled;
        }
    }

    /// <summary>Возвращает игрока на главный экран из шапки обучения.</summary>
    /// <param name="sender">Кнопка «Назад».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnStudyBackClick(object? sender, RoutedEventArgs e) => ReturnToHome();

    /// <summary>Открывает в обучении уроки.</summary>
    /// <param name="sender">Кнопка «Уроки».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnStudyLessonsClick(object? sender, RoutedEventArgs e) => Shell.ShowStudy(StudyPart.Lessons);

    /// <summary>Открывает в обучении разбор партий: практику после уроков.</summary>
    /// <param name="sender">Кнопка «Партии».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnStudyReviewsClick(object? sender, RoutedEventArgs e) => Shell.ShowStudy(StudyPart.Reviews);

    /// <summary>Открывает в обучении задачи: третий подраздел, после уроков и партий.</summary>
    /// <param name="sender">Кнопка «Задачи».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnStudyProblemsClick(object? sender, RoutedEventArgs e) => Shell.ShowStudy(StudyPart.Problems);

    /// <summary>Игрок выбрал партию с ИИ на главном экране.</summary>
    /// <param name="sender">Главный экран.</param>
    /// <param name="e">Признак выбора.</param>
    /// <remarks>
    /// Сначала открывается экран настройки партии с ИИ с текущими настройками партии:
    /// партия начинается только после «Начать партию».
    /// </remarks>
    private void OnHomeGameRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        ShowAiSetupWithCurrentSettings();
    }

    /// <summary>Открывает экран настройки ИИ с текущими настройками партии.</summary>
    /// <remarks>
    /// Один путь для карточки главного экрана и для «Новой партии» из карточки итога: экран
    /// настройки сбрасывается к текущим настройкам, чтобы не показать устаревший выбор.
    /// </remarks>
    private void ShowAiSetupWithCurrentSettings()
    {
        CancelAiSetupStart();
        AiSetupArea?.Reset(Shell.Game.Settings);
        Shell.ShowAiSetup();
    }

    /// <summary>Игрок вернулся с экрана настройки партии на главный экран.</summary>
    /// <param name="sender">Экран настройки партии.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnAiSetupBackRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        CancelAiSetupStart();
        Shell.ShowHome();
    }

    /// <summary>Игрок начал партию с выбранными на экране настройками.</summary>
    /// <param name="sender">Экран настройки партии.</param>
    /// <param name="settings">Выбранные настройки новой партии.</param>
    /// <remarks>
    /// Обработчик только запускает асинхронный путь: пока настройки применяются и сохраняются,
    /// доска не показывается, а повторные нажатия «Начать партию» игнорируются.
    /// </remarks>
    private void OnAiSetupStartRequested(object? sender, AppSettings settings)
    {
        _ = sender;

        if (_aiSetupStarting)
        {
            return;
        }

        _aiSetupStarting = true;
        var version = ++_aiSetupStartVersion;
        AiSetupStartTask = ViewTasks.RunAsync(
            () => StartGameFromSetupAsync(settings, version),
            _log,
            "Новая партия по настройкам");
    }

    /// <summary>Применяет выбранные настройки, сохраняет их и только потом показывает доску.</summary>
    /// <param name="settings">Выбранные настройки новой партии.</param>
    /// <param name="version">Поколение старта: уход с экрана делает поздний переход на доску недействительным.</param>
    /// <returns>Задача старта.</returns>
    /// <remarks>
    /// Отдельным методом, а не телом обработчика: проверка без окна ждёт именно его. Переход на
    /// доску публикуется через <c>Dispatcher.UIThread.Post</c>:
    /// продолжение после <c>await</c> в UI-контексте гарантией не считается (D-129). Раньше доска
    /// показывалась сразу, а настройки применялись в фоне — игрок видел партию до применения выбора.
    /// Назад/Esc во время применения настроек отменяет старт: файл настроек не пишется, доска
    /// не открывается. Уже начатую внутри <see cref="MainViewModel.ApplySettingsAsync"/> партию
    /// не откатываем — её прежние настройки и позиция не сохраняются в виде, а откат в модели
    /// партии менял бы контракт применения настроек.
    /// </remarks>
    internal async Task StartGameFromSetupAsync(AppSettings settings, int version)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var completed = false;

        try
        {
            if (IsNetworkContextActive)
            {
                // В сетевой партии или лобби настройка ИИ не стартует: снимок и настройки
                // не читаются и не перезаписываются, пока сеть не закрыта своим выходом.
                return;
            }

            var snapshot = Shell.ActiveGame?.Load();
            var resumed = false;

            if (snapshot is not null)
            {
                if (snapshot.Matches(GameMode.AI, settings))
                {
                    var choice = await AskContinueGameAsync(snapshot).ConfigureAwait(true);

                    if (version != _aiSetupStartVersion || IsNetworkContextActive)
                    {
                        return;
                    }

                    if (choice == ContinueGameChoice.Dismissed)
                    {
                        // Вопрос закрыт без старта: настройка остаётся открытой.
                        return;
                    }

                    if (choice == ContinueGameChoice.Continue)
                    {
                        var restored = await Shell.Game.RestoreActiveGameAsync(snapshot, settings).ConfigureAwait(true);

                        if (version != _aiSetupStartVersion)
                        {
                            return;
                        }

                        if (restored.IsSuccess)
                        {
                            if (Shell.IsAiSetupSection && !IsNetworkContextActive)
                            {
                                SaveChosenSettings(Shell.Game.Settings);
                            }

                            resumed = true;
                        }
                        else
                        {
                            // Снимок не восстановился (например, ходы не проходят по правилам):
                            // он больше не актуален, начинаем новую партию обычным потоком.
                            ClearActiveGameOutsideNetwork();
                        }
                    }
                    else
                    {
                        ClearActiveGameOutsideNetwork();
                    }
                }
                else
                {
                    // Другой размер или сложность: старый снимок больше не актуален.
                    ClearActiveGameOutsideNetwork();
                }
            }

            if (IsNetworkContextActive)
            {
                return;
            }

            if (!resumed)
            {
                var applying = ApplySettings is { } apply
                    ? apply(settings)
                    : Shell.Game.ApplySettingsAsync(settings);

                // Розыгрыш случайного цвета идёт на экране партии: показываем доску и сохраняем выбор
                // сразу, как только модель вошла в розыгрыш, не дожидаясь анимации и первого хода ИИ.
                if (version == _aiSetupStartVersion
                    && Shell.Game.IsColorDrawActive
                    && Shell.IsAiSetupSection)
                {
                    SaveChosenSettings(settings);
                    Shell.ShowGame();
                }

                await applying.ConfigureAwait(true);

                // Пока настройки применялись и считался первый ход, игрок мог нажать «Назад»/Esc:
                // тогда старт отменён — не сохраняем выбор и не показываем доску.
                if (version != _aiSetupStartVersion || IsNetworkContextActive)
                {
                    return;
                }

                if (Shell.IsAiSetupSection)
                {
                    SaveChosenSettings(settings);
                }
            }

            completed = true;
        }
        finally
        {
            // Исключение не должно навсегда оставить экран в состоянии «старт уже идёт».
            if (!completed && version == _aiSetupStartVersion)
            {
                _aiSetupStarting = false;
            }
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (version != _aiSetupStartVersion)
            {
                return;
            }

            _aiSetupStarting = false;

            // Игрок мог уйти с экрана настройки, пока настройки применялись: тогда не уводим его на доску.
            if (Shell.IsAiSetupSection)
            {
                Shell.ShowGame();
            }
        });
    }

    /// <summary>Начинает локальную партию с другом по текущим настройкам с предложением продолжить.</summary>
    /// <returns>Задача старта: завершается после начала партии или закрытия вопроса.</returns>
    /// <remarks>
    /// UI-входа для локального друга сейчас нет (карточка «Партия с другом» открывает сетевое
    /// лобби), поэтому путь доступен API и проверкам. Снимок друга совпадает по размеру доски:
    /// сложности у такой партии нет. Вопрос тот же, что у партии с ИИ, с общими текстами.
    /// </remarks>
    internal async Task StartFriendGameFromSetupAsync()
    {
        if (IsNetworkContextActive)
        {
            return;
        }

        var version = ++_aiSetupStartVersion;
        _aiSetupStarting = true;

        try
        {
            var snapshot = Shell.ActiveGame?.Load();

            if (snapshot is not null)
            {
                if (snapshot.Matches(GameMode.Friend, Shell.Game.Settings))
                {
                    var choice = await AskContinueGameAsync(snapshot).ConfigureAwait(true);

                    if (version != _aiSetupStartVersion || IsNetworkContextActive)
                    {
                        return;
                    }

                    if (choice == ContinueGameChoice.Dismissed)
                    {
                        return;
                    }

                    if (choice == ContinueGameChoice.Continue)
                    {
                        var restored = await Shell.Game.RestoreActiveGameAsync(snapshot, Shell.Game.Settings).ConfigureAwait(true);

                        if (version != _aiSetupStartVersion || IsNetworkContextActive)
                        {
                            return;
                        }

                        if (restored.IsSuccess)
                        {
                            Shell.ShowGame();

                            return;
                        }

                        ClearActiveGameOutsideNetwork();
                    }
                    else
                    {
                        ClearActiveGameOutsideNetwork();
                    }
                }
                else
                {
                    ClearActiveGameOutsideNetwork();
                }
            }

            if (IsNetworkContextActive)
            {
                return;
            }

            Shell.Game.StartFriendGame();
            Shell.ShowGame();
        }
        finally
        {
            if (version == _aiSetupStartVersion)
            {
                _aiSetupStarting = false;
            }
        }
    }

    /// <summary>Выбор игрока в предложении продолжить партию.</summary>
    private enum ContinueGameChoice
    {
        /// <summary>Восстановить партию из снимка.</summary>
        Continue,

        /// <summary>Удалить снимок и начать новую партию.</summary>
        NewGame,

        /// <summary>Закрыть вопрос и не начинать партию.</summary>
        Dismissed
    }

    /// <summary>Отменяет отложенный переход на доску, если игрок ушёл с экрана настройки.</summary>
    private void CancelAiSetupStart()
    {
        _aiSetupStartVersion++;
        _aiSetupStarting = false;
        DismissContinueGame();
    }

    /// <summary>Сетевая партия или открытое сетевое лобби владеют игрой прямо сейчас.</summary>
    /// <remarks>
    /// В этом состоянии снимок незавершённой локальной партии и файл настроек партии не читаются
    /// и не меняются: сетевой старт и выход идут своим путём, а локальный старт из настройки
    /// не должен затирать чужие данные в фоне.
    /// </remarks>
    private bool IsNetworkContextActive => Shell.Game.IsNetworkGame || _networkOverlay?.IsVisible == true;

    /// <summary>Удаляет снимок, только когда игра не во власти сети.</summary>
    private void ClearActiveGameOutsideNetwork()
    {
        if (!IsNetworkContextActive)
        {
            Shell.ActiveGame?.Clear();
        }
    }

    /// <summary>Сохраняет выбранные настройки и показывает причину отказа, если запись не удалась.</summary>
    /// <param name="chosen">Выбранные настройки партии.</param>
    /// <returns><c>true</c>, если файл настроек записан.</returns>
    private bool SaveChosenSettings(AppSettings chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);

        if (IsNetworkContextActive)
        {
            // Сетевой сценарий не перезаписывает файл настроек локальной партии.
            return false;
        }

        var saved = SaveSettings(chosen);

        if (saved.IsSuccess)
        {
            return true;
        }

        var reason = saved.Error ?? "Не удалось сохранить настройки.";
        ViewLogMessages.SettingsSaveFailed(_log, reason);
        GameArea?.ShowHint(reason);

        return false;
    }

    /// <summary>Игрок выбрал партию с другом на главном экране.</summary>
    /// <param name="sender">Главный экран.</param>
    /// <param name="e">Признак выбора.</param>
    private void OnHomeNetworkRequested(object? sender, EventArgs e) => ShowNetworkLobby();

    /// <summary>Игрок выбрал обучение на главном экране.</summary>
    /// <param name="sender">Главный экран.</param>
    /// <param name="e">Признак выбора.</param>
    private void OnHomeLessonsRequested(object? sender, EventArgs e) => Shell.ShowLessons();

    /// <summary>Игрок открыл общее меню на главном экране.</summary>
    /// <param name="sender">Главный экран.</param>
    /// <param name="e">Признак выбора.</param>
    private void OnHomeMenuRequested(object? sender, EventArgs e)
    {
        HideAbout();
        HideGlossary();
        HideStats();
        HideExitConfirm();
        Shell.ShowMenu();
    }

    /// <summary>Возвращает игрока на главный экран из общего меню.</summary>
    /// <param name="sender">Вид общего меню.</param>
    /// <param name="e">Признак запроса.</param>
    /// <remarks>
    /// Перед показом главного экрана закрывается всё, что могло быть открыто поверх: лобби,
    /// «О программе», словарь и шторка меню партии. Так главный экран всегда открывается чистым.
    /// </remarks>
    private void OnHomeRequested(object? sender, EventArgs e) => ReturnToHome();

    /// <summary>Возвращает игрока на главный экран, закрывая всё открытое поверх.</summary>
    /// <remarks>
    /// Один путь для настольного меню окна, для «Назад» из раздела и для выхода из сетевой
    /// партии: иначе очистка слоёв и флага «экран не гаснет» разъехалась бы в трёх местах.
    /// </remarks>
    private void ReturnToHome()
    {
        CancelAiSetupStart();
        DismissContinueGame();
        Shell.Game.CancelAiColorDraw();
        CloseNetworkLobby();
        HideAbout();
        HideGlossary();
        HideStats();
        HideExitConfirm();
        HideNetworkLeaveConfirm();
        HideGameExitConfirm();
        GameArea?.HideDetails();
        GameArea?.HideAbortConfirm();
        GameArea?.HideFinishConfirm();
        GameArea?.CloseSettingsScreen();
        GameArea?.CloseMenu();
        global::GoEngine.App.App.KeepScreenOn = false;
        Shell.ShowHome();
    }

    /// <summary>Вид партии вышел из сети и просит вернуть игрока на главный экран.</summary>
    /// <param name="sender">Вид партии.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnNetworkReturnHomeRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        ReturnToHome();
    }

    /// <summary>Вид партии нажал «←» и просит вернуть игрока на главный экран.</summary>
    /// <param name="sender">Вид партии.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnGameHomeRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        if (Shell.IsGameSection && Shell.Game.IsNetworkGame)
        {
            // «←» в сетевой партии — тот же путь, что Esc и системная «Назад»: спрашиваем
            // подтверждение выхода из сети, а не уводим на главную и не трогаем снимок.
            ShowNetworkLeaveConfirm();

            return;
        }

        if (Shell.IsGameSection && Shell.Game.NeedsExitConfirmation)
        {
            ShowGameExitConfirm();

            return;
        }

        ReturnToHome();
    }

    /// <summary>Игрок нажал «Разбор партии» в окне результата: открывает раздел разбора партий.</summary>
    /// <param name="sender">Окно результата.</param>
    /// <param name="e">Признак запроса.</param>
    /// <remarks>
    /// Разбор текущей партии пока недоступен, поэтому открывается существующий раздел обучения
    /// «Разбор партий» тем же путём, что и кнопка «Партии» в переключателе обучения.
    /// </remarks>
    private void OnGameReviewRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        GameArea?.CloseMenu();
        Shell.ShowStudy(StudyPart.Reviews);
    }

    /// <summary>Игрок нажал «Новая партия» в итоге: открывает настройку ИИ с текущими настройками.</summary>
    /// <param name="sender">Окно результата.</param>
    /// <param name="e">Признак запроса.</param>
    /// <remarks>
    /// Так «Новая партия» из партии и итога возвращает на экран настройки ИИ, а не перезапускает
    /// партию со старыми настройками; для сетевой игры остаётся «Выйти из сетевой игры».
    /// </remarks>
    private void OnGameNewGameRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        GameArea?.CloseMenu();
        GameArea?.HideDetails();
        GameArea?.HideAbortConfirm();
        GameArea?.HideFinishConfirm();
        ShowAiSetupWithCurrentSettings();
    }

    /// <summary>Открывает «Статистику» из раздела «Меню».</summary>
    /// <param name="sender">Вид общего меню.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnStatsRequested(object? sender, EventArgs e) => ShowStats();

    /// <summary>Закрывает «Статистику» кнопкой «Назад» в её шапке.</summary>
    /// <param name="sender">Кнопка «Назад».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnStatsBackClick(object? sender, RoutedEventArgs e) => HideStats();

    /// <summary>Открывает «О программе» из раздела «Меню».</summary>
    /// <param name="sender">Вид общего меню.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnAboutRequested(object? sender, EventArgs e) => ShowAbout();

    /// <summary>Закрывает «О программе» по кнопке карточки и возвращает раздел «Меню».</summary>
    /// <param name="sender">Карточка «О программе».</param>
    /// <param name="e">Признак запроса закрытия; не используется.</param>
    private void OnAboutCloseRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        HideAbout();
    }

    /// <summary>Открывает словарь терминов кнопкой в общей шапке обучения.</summary>
    /// <param name="sender">Кнопка «Словарь терминов».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnGlossaryButtonClick(object? sender, RoutedEventArgs e) => ShowGlossary();

    /// <summary>Закрывает словарь и возвращает в обучение на прежнюю вкладку.</summary>
    /// <param name="sender">Кнопка «Назад».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnGlossaryBackClick(object? sender, RoutedEventArgs e) => HideGlossary();

    /// <summary>Спрашивает подтверждение выхода из игры.</summary>
    /// <param name="sender">Вид общего меню.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnExitRequested(object? sender, EventArgs e) => ShowExitConfirm();

    /// <summary>Отменяет выход: игра продолжается, раздел «Меню» остаётся открытым.</summary>
    /// <param name="sender">Кнопка «Отмена».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnExitCancelClick(object? sender, RoutedEventArgs e) => HideExitConfirm();

    /// <summary>Закрывает программу средствами платформы.</summary>
    /// <param name="sender">Кнопка «Выйти».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Чем именно закрывается программа, решает голова: у настольной системы это остановка цикла
    /// сообщений, у Android — завершение задачи приложения (<see cref="global::GoEngine.App.App.RequestExit"/>).
    /// </remarks>
    private void OnExitConfirmClick(object? sender, RoutedEventArgs e) => global::GoEngine.App.App.RequestExit();

    /// <summary>Игрок остался в сетевой партии: подтверждение закрывается.</summary>
    private void OnNetworkLeaveCancelClick(object? sender, RoutedEventArgs e) => HideNetworkLeaveConfirm();

    /// <summary>Игрок прочитал уведомление о восстановлении данных и закрывает его.</summary>
    /// <param name="sender">Кнопка «Понятно».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnRecoveryDismissClick(object? sender, RoutedEventArgs e) => Shell.DismissRecoveryNotice();

    /// <summary>Игрок подтвердил выход из сетевой партии.</summary>
    /// <remarks>
    /// Выход ждёт закрытия сети, поэтому обработчик не блокирует интерфейс: он запускает
    /// задачу и сразу возвращается. Ошибки выхода не роняют экран — их видит модель партии.
    /// </remarks>
    private void OnNetworkLeaveConfirmClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(LeaveNetworkAndReturnHomeAsync, _log, "Выход из сети");

    /// <summary>Выходит из сетевой партии и возвращает игрока на главный экран.</summary>
    /// <returns>Задача выхода.</returns>
    /// <remarks>
    /// Отдельным методом, а не телом обработчика: проверка без окна ждёт именно его,
    /// а обработчик только запускает задачу.
    /// </remarks>
    internal async Task LeaveNetworkAndReturnHomeAsync()
    {
        HideNetworkLeaveConfirm();

        try
        {
            await Shell.Game.LeaveNetworkGameAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            // Выход из сети — не повод оставить игрока на экране партии с уже закрытым диалогом:
            // ошибку пишем в лог, а на главную уводим всё равно (finally).
            AppLogMessages.NetworkError(
                AppLog.For<ShellView>(),
                GoEngine.Multiplayer.LanErrorCodes.Stalled,
                $"Не удалось выйти из сетевой игры: {exception.Message}");
        }
        finally
        {
            ReturnToHome();
        }
    }

    /// <summary>Применяет выбранное оформление и запоминает выбор.</summary>
    /// <param name="sender">Модель оболочки.</param>
    /// <param name="choice">Новая тема.</param>
    /// <remarks>
    /// Тема применяется сразу — перезапуск не нужен; отказ записи в файл не мешает играть:
    /// выбор уже действует, а файл перепишется при следующей смене темы.
    /// </remarks>
    private void OnThemeChanged(object? sender, ThemeChoice choice)
    {
        _ = sender;

        global::GoEngine.App.App.ApplyTheme(choice);

        // Выбор оформления живёт только в общем меню; предпросмотру настройки партии тема
        // нужна, чтобы доска до первого хода выглядела материалом выбранного скина.
        AiSetupArea?.SetTheme(choice);

        // Тема применена, но отказ записи в файл игрок обязан увидеть в меню: иначе после
        // перезапуска выбор пропадёт, и он не поймёт почему (G1#2).
        var saved = SaveTheme(choice);

        if (saved.IsSuccess)
        {
            MenuArea?.ShowThemeError(null);
            return;
        }

        var reason = saved.Error ?? "Не удалось сохранить оформление.";
        ViewLogMessages.ThemeSaveFailed(_log, reason);
        MenuArea?.ShowThemeError(reason);
    }

    /// <summary>Обновляет предпросмотр партии, если тема следует за системой.</summary>
    /// <param name="sender">Вид оболочки.</param>
    /// <param name="e">Признак смены темы.</param>
    /// <remarks>
    /// Системная тема меняется по расписанию ОС, и об этом сообщает только это событие.
    /// </remarks>
    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        if (Shell.IsSystemTheme)
        {
            AiSetupArea?.SetTheme(Shell.Theme);
        }
    }

    /// <summary>Слово выбранного подраздела обучения для экранного диктора.</summary>
    /// <param name="selected">Выбран ли подраздел.</param>
    /// <returns>«выбрано» или «не выбрано».</returns>
    private static string StudyStatus(bool selected) => selected ? "выбрано" : "не выбрано";

    /// <summary>Записывает прогресс обучения в файл.</summary>
    /// <remarks>
    /// Отказ записи не мешает учиться: прогресс уже в памяти, а в лог попадает причина — тем же
    /// способом обрабатывается выбор оформления.
    /// </remarks>
    private void OnStudyProgressChanged(object? sender, EventArgs e)
    {
        _ = sender;

        var saved = ProgressStore.Save(Shell.Progress);

        if (!saved.IsSuccess)
        {
            AppLogMessages.ProgressSaveFailed(AppLog.For<ShellView>(), saved.Error ?? "неизвестная причина");
        }
    }

    /// <summary>Обновляет видимость разделов, когда модель сообщает о переключении.</summary>
    /// <param name="sender">Модель оболочки.</param>
    /// <param name="e">Имя изменившегося свойства.</param>
    private void OnShellPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ShellViewModel.IsHomeSection)
            or nameof(ShellViewModel.IsGameSection)
            or nameof(ShellViewModel.IsLessonSection)
            or nameof(ShellViewModel.IsMenuSection)
            or nameof(ShellViewModel.IsAiSetupSection)
            or nameof(ShellViewModel.IsLessonsStudy)
            or nameof(ShellViewModel.IsReviewsStudy)
            or nameof(ShellViewModel.IsProblemsStudy))
        {
            UpdateMode();
        }
    }

    /// <summary>Перестраивает раскладку при изменении размера вида.</summary>
    /// <param name="sender">Вид.</param>
    /// <param name="e">Новый размер.</param>
    private void OnViewSizeChanged(object? sender, SizeChangedEventArgs e) =>
        ApplyLayout(e.NewSize.Width, e.NewSize.Height);

    /// <summary>Передаёт видам раскладку по ширине вида и переключает общие компактные классы.</summary>
    /// <param name="width">Ширина вида.</param>
    /// <param name="height">Высота вида.</param>
    /// <remarks>
    /// Содержимое у раскладок общее: меняется только плотность шапок, вкладок и форм
    /// подтверждений. Поэтому переключение раскладки не пересоздаёт виды разделов и не сбрасывает
    /// партию. Раскладку главного экрана выбирает та же ширина: у экрана нет своего измерения,
    /// чтобы пороги не разошлись.
    /// </remarks>
    private void ApplyLayout(double width, double height)
    {
        // Карточки главного экрана и экран настройки партии раскладываются по настоящей ширине
        // вида. Делается до проверки раскладки: при изменении ширины в пределах одной раскладки
        // она та же, а столбцы обязаны перестроиться.
        HomeArea?.ApplyLayout(width);
        AiSetupArea?.ApplyLayout(width);
        MenuArea?.ApplyLayout(width);
        _glossaryArea?.ApplyLayout(width);
        StatsArea?.ApplyLayout(width);
        _aboutArea?.ApplyLayout(width, height);
        _networkArea?.ApplyLayout(width);

        var layout = BoardLayoutRules.DecideLayoutFor(width, height, OperatingSystem.IsAndroid());

        if (_layout == layout)
        {
            return;
        }

        _layout = layout;

        var compact = layout == LayoutMode.Mobile;
        _studyHeader?.Classes.Set("compact", compact);
        _studyTabs?.Classes.Set("compact", compact);
        _studyLessonsTab?.Classes.Set("compact", compact);
        _studyReviewsTab?.Classes.Set("compact", compact);
        _studyProblemsTab?.Classes.Set("compact", compact);
        _glossaryTopBar?.Classes.Set("compact", compact);
        _glossaryTitle?.Classes.Set("compact", compact);
        _statsTopBar?.Classes.Set("compact", compact);
        _statsTitle?.Classes.Set("compact", compact);

        // Подтверждения выхода по макету confirm: на телефоне шторка снизу и кнопки поровну,
        // на столе — карточка 400 по центру с кнопками справа.
        ApplyConfirmShape(_exitDialog, _exitButtons, _exitTitle, compact);
        ApplyConfirmShape(_networkLeaveDialog, _networkLeaveButtons, _networkLeaveTitle, compact);
        ApplyConfirmShape(_gameExitDialog, _gameExitButtons, _gameExitTitle, compact);
        ApplyConfirmShape(_continueGameDialog, _continueGameButtons, _continueGameTitle, compact);

        // На телефоне вкладки обучения растянуты равными сегментами на всю ширину
        // (learn-tabs width:100%; flex:1), на столе — компактная группа по центру.
        if (_studyTabs is not null)
        {
            _studyTabs.HorizontalAlignment = compact
                ? Avalonia.Layout.HorizontalAlignment.Stretch
                : Avalonia.Layout.HorizontalAlignment.Center;
        }

        if (_studyTabsGrid is not null)
        {
            // Звёздные колонки растягивают группу на всю доступную ширину; на столе нужны
            // авто-колонки, чтобы группа оставалась компактной и центрировалась по макету.
            _studyTabsGrid.ColumnDefinitions = compact
                ? new ColumnDefinitions("*,*,*")
                : new ColumnDefinitions("Auto,Auto,Auto");
        }

        if (_updateBanner is not null)
        {
            // На телефоне кнопки приглашения крупнее: цель нажатия там — палец, а не курсор.
            _updateBanner.IsTouch = layout == LayoutMode.Mobile;
        }
    }

    /// <summary>Ставит подтверждению выхода форму макета confirm по раскладке.</summary>
    /// <param name="dialog">Карточка подтверждения.</param>
    /// <param name="buttons">Сетка кнопок.</param>
    /// <param name="title">Заголовок карточки.</param>
    /// <param name="compact">Мобильная раскладка: шторка снизу, кнопки поровну.</param>
    private static void ApplyConfirmShape(Border? dialog, Grid? buttons, TextBlock? title, bool compact)
    {
        if (dialog is not null)
        {
            dialog.Classes.Set("bottom-sheet", compact);
            dialog.HorizontalAlignment = compact
                ? Avalonia.Layout.HorizontalAlignment.Stretch
                : Avalonia.Layout.HorizontalAlignment.Center;
            dialog.VerticalAlignment = compact
                ? Avalonia.Layout.VerticalAlignment.Bottom
                : Avalonia.Layout.VerticalAlignment.Center;
            dialog.Margin = compact ? new Thickness(0) : new Thickness(12);
        }

        if (buttons is not null)
        {
            buttons.ColumnDefinitions = compact
                ? new ColumnDefinitions("*,*")
                : new ColumnDefinitions("Auto,Auto");
            buttons.HorizontalAlignment = compact
                ? Avalonia.Layout.HorizontalAlignment.Stretch
                : Avalonia.Layout.HorizontalAlignment.Right;
        }

        title?.Classes.Set("compact", compact);
    }

    /// <summary>Показывает выбранный раздел и обновляет состояние оболочки.</summary>
    private void UpdateMode()
    {
        if (HomeArea is not null)
        {
            HomeArea.IsVisible = Shell.IsHomeSection;
        }

        if (AiSetupArea is not null)
        {
            AiSetupArea.IsVisible = Shell.IsAiSetupSection;
        }

        if (GameArea is not null)
        {
            GameArea.IsVisible = Shell.IsGameSection;
        }

        // В обучении показывается тот подраздел, который выбран переключателем:
        // уроки, разбор партий или задачи.
        if (LessonArea is not null)
        {
            LessonArea.IsVisible = Shell.IsLessonSection && Shell.IsLessonsStudy;
        }

        if (ReviewArea is not null)
        {
            ReviewArea.IsVisible = Shell.IsLessonSection && Shell.IsReviewsStudy;
        }

        if (ProblemArea is not null)
        {
            ProblemArea.IsVisible = Shell.IsLessonSection && Shell.IsProblemsStudy;
        }

        if (_studyHeader is not null)
        {
            _studyHeader.IsVisible = Shell.IsLessonSection;
        }

        if (_studyLessonsTab is not null)
        {
            _studyLessonsTab.Classes.Set("selected", Shell.IsLessonsStudy);
            AutomationProperties.SetItemStatus(_studyLessonsTab, StudyStatus(Shell.IsLessonsStudy));
        }

        if (_studyReviewsTab is not null)
        {
            _studyReviewsTab.Classes.Set("selected", Shell.IsReviewsStudy);
            AutomationProperties.SetItemStatus(_studyReviewsTab, StudyStatus(Shell.IsReviewsStudy));
        }

        if (_studyProblemsTab is not null)
        {
            _studyProblemsTab.Classes.Set("selected", Shell.IsProblemsStudy);
            AutomationProperties.SetItemStatus(_studyProblemsTab, StudyStatus(Shell.IsProblemsStudy));
        }

        SyncKeepScreen();

        if (MenuArea is not null)
        {
            MenuArea.IsVisible = Shell.IsMenuSection;
        }

        SyncModeButtons();
    }

    /// <summary>Подписывается на системную кнопку «Назад», пока вид показан.</summary>
    /// <param name="e">Признак подключения к дереву видов.</param>
    /// <remarks>
    /// На телефоне «Назад» — системный жест и кнопка: он обязан закрывать то, что открыто поверх,
    /// а не выходить из приложения сразу (DECISIONS.md, D-075). Верхний уровень у вида появляется
    /// только при подключении к дереву — в конструкторе его ещё нет.
    /// </remarks>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        var wasSubscribed = _lifecycleSubscribed;
        SubscribeLifecycle();

        if (TopLevel.GetTopLevel(this) is { } top)
        {
            top.BackRequested -= OnBackRequested;
            top.BackRequested += OnBackRequested;

            // Esc на верхнем уровне: после скрытия экрана настройки фокус может остаться
            // на скрытой кнопке или потеряться на окне, и ключ до ShellView.OnKeyDown не доходит.
            top.RemoveHandler(InputElement.KeyDownEvent, OnTopLevelKeyDown);
            top.AddHandler(InputElement.KeyDownEvent, OnTopLevelKeyDown);
        }

        if (!wasSubscribed)
        {
            // После повторного подключения вид догоняет состояние модели: пока он был отсоединён,
            // подписки сняты и переключения разделов его не обновляли.
            UpdateMode();
            ApplyLayout(Bounds.Width, Bounds.Height);
        }
    }

    /// <summary>Снимает подписки на системную кнопку «Назад» и события моделей.</summary>
    /// <param name="e">Признак отключения от дерева видов.</param>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            top.BackRequested -= OnBackRequested;
            top.RemoveHandler(InputElement.KeyDownEvent, OnTopLevelKeyDown);
        }

        UnsubscribeLifecycle();

        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Закрывает верхний открытый слой: «Назад» идёт снаружи внутрь.</summary>
    /// <param name="sender">Верхний уровень.</param>
    /// <param name="e">Событие запроса.</param>
    private void OnBackRequested(object? sender, RoutedEventArgs e) => e.Handled = HandleBack();

    /// <summary>Esc, пришедший на верхний уровень, когда фокус не внутри оболочки.</summary>
    /// <param name="sender">Верхний уровень.</param>
    /// <param name="e">Событие клавиши.</param>
    /// <remarks>
    /// Так Esc работает сразу после перехода с экрана настройки на доску: фокус оставался
    /// на скрытой кнопке «Начать партию» и не доходил до <see cref="OnKeyDown"/>.
    /// </remarks>
    private void OnTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        _ = sender;

        if (!e.Handled && e.Key == Key.Escape && HandleBack())
        {
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // Esc — та же «Назад», что системный жест на телефоне: закрывает словарь, подтверждение
        // и возвращает из обучения и задач. Окна и шторки партии закрывает сам BoardView,
        // и его обработанное событие сюда не доходит.
        if (!e.Handled && e.Key == Key.Escape && HandleBack())
        {
            e.Handled = true;
        }
    }

    /// <summary>Закрывает верхний открытый слой и говорит, был ли он.</summary>
    /// <returns><c>true</c> — «Назад» обработан видом; <c>false</c> — закрывать нечего.</returns>
    /// <remarks>
    /// <para>
    /// Порядок обратный открытию: сетевое лобби, подтверждения оболочки (выход из игры, выход
    /// из сети), словарь, «Статистика», «О программе», окна и шторка партии (<see cref="BoardView.TryHandleBack"/>:
    /// подробности, настройки, отмена, конец, меню, карточка итога), выпадающий список и только
    /// потом раздел «Меню» уступает текущему экрану. Дальше «Назад» идёт вверх по иерархии
    /// экранов, а не закрывает приложение:
    /// с экрана настройки партии с ИИ — на главный экран, из обучения и партии — на главный
    /// экран, с экрана сетевой партии — вопрос «Выйти из сетевой игры?», на главном —
    /// подтверждение выхода из игры. Сеть, идущая в фоне с другого раздела, иерархию не
    /// перебивает. Раньше из раздела кнопка завершала активность Android: игрок терял партию,
    /// а следующий запуск мог упасть на пересоздании активности.
    /// </para>
    /// <para>
    /// Отдельным методом, а не телом обработчика: оконной платформы в тестах нет, верхнего уровня
    /// тоже, а порядок «Назад» обязан проверяться тестом, а не живым прогоном
    /// (<c>AGENTS.md</c>, п. 14).
    /// </para>
    /// </remarks>
    public bool HandleBack()
    {
        if (_networkOverlay?.IsVisible == true)
        {
            // Системная «Назад» на телефоне должна закрывать лобби, а не «ничего не делать»:
            // экранная стрелка для этого есть, но ребёнок жмёт системную.
            CloseNetworkLobbyByBack();

            return true;
        }

        if (IsExitConfirmShown)
        {
            HideExitConfirm();

            return true;
        }

        if (IsContinueGameConfirmShown)
        {
            // Esc/«Назад» в вопросе о продолжении закрывают вопрос и не начинают партию:
            // настройка остаётся открытой, игрок может выбрать другие параметры.
            DismissContinueGame();

            return true;
        }

        if (IsGameExitConfirmShown)
        {
            HideGameExitConfirm();

            return true;
        }

        if (IsNetworkLeaveConfirmShown)
        {
            HideNetworkLeaveConfirm();

            return true;
        }

        if (IsGlossaryShown)
        {
            HideGlossary();

            return true;
        }

        if (IsStatsShown)
        {
            HideStats();

            return true;
        }

        if (IsAboutShown)
        {
            HideAbout();

            return true;
        }

        if (GameArea?.TryHandleBack() == true)
        {
            return true;
        }

        // Открытый список (выбор партии, урока или задачи) закрывается первым: иначе системная
        // «Назад» закрывала приложение вместе со списком (находка QA 2026-10-17, B12).
        foreach (var combo in this.GetVisualDescendants().OfType<ComboBox>())
        {
            if (combo.IsDropDownOpen)
            {
                combo.IsDropDownOpen = false;

                return true;
            }
        }

        if (Shell.IsMenuSection)
        {
            // «Меню» — не экран приложения: закрываем его и возвращаем игрока туда, где он был.
            Shell.CloseMenu();

            return true;
        }

        if (Shell.IsAiSetupSection)
        {
            // Настройка партии — шаг перед главным экраном: «Назад» не должен начинать партию
            // со старыми настройками, а возвращает к выбору карточек.
            ReturnToHome();

            return true;
        }

        // «Назад» — шаг вверх по иерархии экранов, а не выход из приложения: раньше из партии
        // и обучения кнопка закрывала программу, и игрок терял партию (даже не начатую).
        // Подтверждение выхода из сети показывается только на экране самой сетевой партии:
        // на «Обучении» и главной «Назад» идёт по иерархии, а сеть продолжает идти в фоне.
        if (Shell.IsGameSection && Shell.Game.IsNetworkGame)
        {
            // Сетевую партию нельзя бросить молча с её экрана: друг ждал бы её до минуты.
            ShowNetworkLeaveConfirm();

            return true;
        }

        if (Shell.IsGameSection && Shell.Game.NeedsExitConfirmation)
        {
            // Локальная идущая партия сохраняется при подтверждённом выходе: случайное «Назад»
            // не должно терять её, а продолжить можно при том же размере и сложности.
            ShowGameExitConfirm();

            return true;
        }

        if (!Shell.IsHomeSection)
        {
            ReturnToHome();

            return true;
        }

        // На главном экране закрывать нечего: выход из приложения спрашиваем, чтобы случайное
        // нажатие не закрывало программу (и не приводило к пересозданию активности).
        ShowExitConfirm();

        return true;
    }

    /// <summary>Подписывает кнопку на обработчик нажатия.</summary>
    /// <param name="name">Имя кнопки в разметке.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void WireButton(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click += handler;
        }
    }

    /// <summary>Открывает сетевое лобби карточкой главного экрана.</summary>
    /// <remarks>
    /// Лобби — не режим оболочки, а слой поверх содержимого: игрок может открыть его с любого
    /// экрана, а закрыв — вернуться туда, откуда пришёл (<see cref="OnNetworkClosed"/>).
    /// </remarks>
    public void ShowNetworkLobby()
    {
        if (_networkOverlay is null || _networkOverlay.IsVisible)
        {
            return;
        }

        if (_aboutOverlay is not null)
        {
            _aboutOverlay.IsVisible = false;
        }

        if (_glossaryOverlay is not null)
        {
            _glossaryOverlay.IsVisible = false;
        }

        if (_statsOverlay is not null)
        {
            _statsOverlay.IsVisible = false;
        }

        _ = DetachNetworkArea();

        if (_networkHostPanel is not null)
        {
            // Зависимости явные: модель партии и генератор оболочки, без скрытого общего генератора.
            _networkArea = new NetworkLobbyView(new NetworkLobbyViewModel(Shell.Game, Shell.Random));
            _networkArea.ApplyLayout(Bounds.Width);
            _networkArea.Closed += OnNetworkClosed;
            _networkArea.BackRequested += OnNetworkBackRequested;
            _networkHostPanel.Children.Add(_networkArea);
        }

        _networkReturnMenu = Shell.IsMenuSection;
        _networkReturnHome = Shell.IsHomeSection;
        _networkReturnStudy = Shell.IsLessonMode ? Shell.SelectedStudy : null;
        _networkOverlay.IsVisible = true;
        SyncModeButtons();

        if (_networkArea is { } networkArea)
        {
            _ = ViewTasks.RunAsync(networkArea.ActivateAsync, _log, "Открытие сетевого лобби");
        }
    }

    /// <summary>Лобби попросило закрыться кнопкой «←» в своей шапке.</summary>
    /// <param name="sender">Вид лобби.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnNetworkBackRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        CloseNetworkLobbyByBack();
    }

    /// <summary>Лобби закрылось: партия началась или игрок вышел.</summary>
    /// <param name="sender">Лобби.</param>
    /// <param name="e">Событие закрытия.</param>
    private void OnNetworkClosed(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(sender, _networkArea))
        {
            // Поздний сигнал от уже заменённой или отписанной области: новое состояние не трогаем.
            return;
        }

        _ = DetachNetworkArea();

        var started = Shell.Game.IsNetworkGame;
        var returnMenu = _networkReturnMenu;
        var returnHome = _networkReturnHome;
        var returnStudy = _networkReturnStudy;
        _networkReturnMenu = false;
        _networkReturnHome = false;
        _networkReturnStudy = null;

        HideNetwork();

        // Лобби закрыли по «Назад», а игрок успел уйти в другой раздел или открыть новое:
        // запоздалый возврат не должен перекрывать выбранное им состояние.
        if (!IsAtNetworkReturnSection(returnMenu, returnHome, returnStudy))
        {
            return;
        }

        // Началась партия — показываем доску. Игрок отменил лобби — возвращаем его туда,
        // откуда он пришёл, а не всегда в «Партию» (D-075).
        if (started)
        {
            Shell.ShowGame();
        }
        else if (returnMenu)
        {
            Shell.ShowMenu();
        }
        else if (returnHome)
        {
            Shell.ShowHome();
        }
        else if (returnStudy is { } study)
        {
            Shell.ShowStudy(study);
        }
        else
        {
            Shell.ShowGame();
        }
    }

    /// <summary>Закрывает лобби кнопкой «Назад»: оверлей скрывается сразу, сеть освобождается в фоне.</summary>
    /// <remarks>
    /// Ждать асинхронной остановки наблюдателя до скрытия нельзя: кнопка обязана отвечать сразу,
    /// а ожидание циклов сети делало момент скрытия плавающим. Возврат к прежнему разделу
    /// выполняет <see cref="OnNetworkClosed"/>, когда освободятся сокеты; если игрок успел
    /// открыть лобби заново или сменить раздел, старое закрытие уже отписано.
    /// </remarks>
    private void CloseNetworkLobbyByBack()
    {
        var wasVisible = _networkOverlay?.IsVisible == true;

        HideNetwork();

        if (!wasVisible || _networkArea is not { } area)
        {
            return;
        }

        NetworkCloseTask = ViewTasks.RunAsync(area.CancelAsync, _log, "Закрытие сетевого лобби");
    }

    /// <summary>Снимает текущую область лобби с панели и отписывает от события закрытия.</summary>
    /// <returns>Снятая область или <c>null</c>, если лобби не открыто.</returns>
    private NetworkLobbyView? DetachNetworkArea()
    {
        var area = _networkArea;
        if (area is null)
        {
            return null;
        }

        _networkArea = null;
        area.Closed -= OnNetworkClosed;
        area.BackRequested -= OnNetworkBackRequested;
        _networkHostPanel?.Children.Remove(area);
        return area;
    }

    /// <summary>Проверяет, что игрок всё ещё в разделе, откуда открыли лобби.</summary>
    /// <param name="returnMenu">Лобби открыли из общего меню.</param>
    /// <param name="returnHome">Лобби открыли с главного экрана.</param>
    /// <param name="returnStudy">Подраздел обучения, откуда открыли лобби.</param>
    /// <returns><c>true</c> — раздел не сменился и возврат уместен.</returns>
    private bool IsAtNetworkReturnSection(bool returnMenu, bool returnHome, StudyPart? returnStudy)
    {
        if (returnMenu)
        {
            return Shell.IsMenuSection;
        }

        if (returnHome)
        {
            return Shell.IsHomeSection;
        }

        if (returnStudy is { } study)
        {
            return Shell.IsLessonMode && Shell.SelectedStudy == study;
        }

        return Shell.IsGameSection;
    }

    private void HideNetwork()
    {
        if (_networkOverlay is not null)
        {
            _networkOverlay.IsVisible = false;
        }

        SyncModeButtons();
    }

    /// <summary>Согласует подсветку режимов: открытое лобби — отдельный режим, а не партия.</summary>
    private void OnGamePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsNetworkGame))
        {
            if (!Shell.Game.IsNetworkGame)
            {
                // Из сети вышли другим путём (меню/итог): подтверждение выхода
                // больше не актуально и не должно висеть поверх экрана.
                HideNetworkLeaveConfirm();
            }

            SyncModeButtons();
        }

        if (e.PropertyName is nameof(MainViewModel.IsGameStarted)
            or nameof(MainViewModel.HasOutcome)
            or nameof(MainViewModel.IsNetworkGame))
        {
            SyncKeepScreen();
        }
    }

    /// <summary>Держит экран включённым на экране партии, пока она не окончена.</summary>
    /// <remarks>
    /// Владелец флага — оболочка, а не скрытая доска: Home, меню и обучение экран не держат;
    /// после итога и при уходе с экрана партии флаг снимается. Так экран не гаснет и до первого
    /// хода, когда ребёнок только обдумывает ход.
    /// </remarks>
    private void SyncKeepScreen() =>
        global::GoEngine.App.App.KeepScreenOn = Shell.IsGameSection && !Shell.Game.HasOutcome;

    private void SyncModeButtons()
    {
        // Состояние сетевого раздела читают модель и проверки: лобби открыто или идёт сетевая
        // партия. Дублирующих кнопок режимов в оболочке больше нет — навигация только с главной.
        var networkOpen = _networkOverlay?.IsVisible == true || Shell.Game.IsNetworkGame;
        Shell.SetNetworkSection(networkOpen);
    }

    /// <summary>Уходит из лобби перед переключением на другой раздел.</summary>
    private void CloseNetworkLobby()
    {
        var wasVisible = _networkOverlay?.IsVisible == true;
        if (!wasVisible && _networkArea is null)
        {
            return;
        }

        if (_networkArea is not null)
        {
            // Отписываемся до CancelAsync: иначе поздний Closed вернёт прежний раздел
            // и перекроет тот, куда игрок уже переключился. Если лобби уже скрыто по «Назад»,
            // остановка сети идёт в фоне — второй раз её не запускаем.
            var area = DetachNetworkArea();
            if (wasVisible && area is not null)
            {
                _ = ViewTasks.RunAsync(area.CancelAsync, _log, "Закрытие сетевого лобби");
            }
        }

        _networkReturnMenu = false;
        _networkReturnHome = false;
        _networkReturnStudy = null;

        if (wasVisible)
        {
            HideNetwork();
        }
    }

    /// <summary>Возвращает на главный экран из настольного меню окна и системы «Назад».</summary>
    public void NavigateHome() => OnHomeRequested(null, EventArgs.Empty);
}

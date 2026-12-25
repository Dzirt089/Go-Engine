using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Avalonia.Controls.Primitives;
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
/// Раскладка выбирается по ширине вида (<see cref="BoardLayoutRules.DecideLayout"/>): на широком
/// экране — строка режимов сверху, на телефоне — нижняя навигация с четырьмя разделами.
/// </para>
/// <para>
/// При запуске оболочка открывается на главном экране — выборе режима крупными карточками
/// (<see cref="HomeView"/>); полоса режимов сверху на нём скрыта, чтобы не дублировать выбор
/// (замечание пользователя по скриншоту 2026-11-09). Партия с ИИ сама не начинается: ребёнок
/// сначала выбирает, во что играть. Настройки и меню партии в навигации не стоят:
/// они принадлежат партии и открываются из её шапки (<see cref="BoardView"/>). Общее меню —
/// раздел приложения (<see cref="AppMenuView"/>): выбор экрана, оформление, «О программе» и выход.
/// </para>
/// <para>
/// Сетевая игра — не режим оболочки, а полноэкранный слой (<see cref="ShowNetworkLobby"/>).
/// Закрыв лобби, игрок возвращается туда, откуда пришёл: на главный экран, в обучение или в меню.
/// </para>
/// </remarks>
public sealed partial class ShellView : UserControl
{
    private readonly Panel? _content;
    private readonly ToggleButton? _gameButton;
    private readonly ToggleButton? _lessonButton;
    private readonly ToggleButton? _networkModeButton;
    private readonly Border? _studyHeader;
    private readonly Border? _studyTabs;
    private readonly Grid? _studyTabsGrid;
    private readonly Button? _studyLessonsTab;
    private readonly Button? _studyReviewsTab;
    private readonly Button? _studyProblemsTab;
    private readonly Button? _studyThemeCedarButton;
    private readonly Button? _studyThemeObsidianButton;
    private readonly Border? _desktopBar;
    private readonly Border? _mobileNav;
    private readonly Border? _aboutOverlay;
    private readonly Border? _glossaryOverlay;
    private readonly Border? _glossaryTopBar;
    private readonly TextBlock? _glossaryTitle;
    private readonly Button? _glossaryThemeCedarButton;
    private readonly Button? _glossaryThemeObsidianButton;
    private readonly GlossaryView? _glossaryArea;
    private readonly Border? _networkOverlay;
    private NetworkLobbyView? _networkArea;
    private bool _networkReturnMenu;
    private bool _networkReturnHome;
    private StudyPart? _networkReturnStudy;
    private readonly Panel? _networkHostPanel;
    private readonly Border? _exitOverlay;
    private readonly Border? _networkLeaveConfirmOverlay;
    private readonly Border? _exitDialog;
    private readonly Border? _networkLeaveDialog;
    private readonly Grid? _exitButtons;
    private readonly Grid? _networkLeaveButtons;
    private readonly TextBlock? _exitTitle;
    private readonly TextBlock? _networkLeaveTitle;

    /// <summary>Фокус подтверждения выхода из игры: захват, удержание и возврат.</summary>
    private readonly ModalFocus _exitFocus = new();

    /// <summary>Фокус подтверждения выхода из сети: захват, удержание и возврат.</summary>
    private readonly ModalFocus _networkLeaveFocus = new();
    private readonly AboutView? _aboutArea;
    private readonly UpdateBanner? _updateBanner;

    /// <summary>Применённая раскладка: <c>null</c> — ещё не выбрана.</summary>
    private LayoutMode? _layout;

    /// <summary>Логгер оболочки: сюда попадают отказы сохранения оформления.</summary>
    private readonly ILogger _log = AppLog.For<ShellView>();

    /// <summary>Сохранение оформления: по умолчанию в файл, в тестах подменяется.</summary>
    internal Func<ThemeChoice, Result> SaveTheme { get; set; } = static theme => ThemeStore.Save(theme);

    /// <summary>Сохранение настроек новой партии: по умолчанию в файл, в тестах подменяется.</summary>
    internal Func<AppSettings, Result> SaveSettings { get; set; } = static settings => SettingsStore.Save(settings);

    /// <summary>Фоновая остановка лобби, закрытого кнопкой «Назад»: проверка без окна ждёт её.</summary>
    internal Task NetworkCloseTask { get; private set; } = Task.CompletedTask;

    /// <summary>Создаёт оболочку с готовой моделью.</summary>
    /// <param name="shell">Модель оболочки: модели режимов, настройки партии и модель обновления.</param>
    public ShellView(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);

        Shell = shell;

        AvaloniaXamlLoader.Load(this);

        DataContext = shell;

        _content = this.FindControl<Panel>("ModeContent");
        _gameButton = this.FindControl<ToggleButton>("GameModeButton");
        _lessonButton = this.FindControl<ToggleButton>("LessonModeButton");
        _networkModeButton = this.FindControl<ToggleButton>("NetworkModeButton");
        _studyHeader = this.FindControl<Border>("StudyHeader");
        _studyTabs = this.FindControl<Border>("StudyTabs");
        _studyTabsGrid = this.FindControl<Grid>("StudyTabsGrid");
        _studyLessonsTab = this.FindControl<Button>("LessonsTab");
        _studyReviewsTab = this.FindControl<Button>("ReviewsTab");
        _studyProblemsTab = this.FindControl<Button>("ProblemsTab");
        _studyThemeCedarButton = this.FindControl<Button>("StudyThemeCedarButton");
        _studyThemeObsidianButton = this.FindControl<Button>("StudyThemeObsidianButton");
        _desktopBar = this.FindControl<Border>("DesktopBar");
        _mobileNav = this.FindControl<Border>("MobileNav");
        _aboutOverlay = this.FindControl<Border>("AboutOverlay");
        _glossaryOverlay = this.FindControl<Border>("GlossaryOverlay");
        _glossaryTopBar = this.FindControl<Border>("GlossaryTopBar");
        _glossaryTitle = this.FindControl<TextBlock>("GlossaryTitle");
        _glossaryThemeCedarButton = this.FindControl<Button>("GlossaryThemeCedarButton");
        _glossaryThemeObsidianButton = this.FindControl<Button>("GlossaryThemeObsidianButton");
        _glossaryArea = this.FindControl<GlossaryView>("GlossaryArea");
        _networkOverlay = this.FindControl<Border>("NetworkOverlay");
        _networkHostPanel = this.FindControl<Panel>("NetworkHost");
        _exitOverlay = this.FindControl<Border>("ExitOverlay");
        _networkLeaveConfirmOverlay = this.FindControl<Border>("NetworkLeaveConfirmOverlay");
        _exitDialog = this.FindControl<Border>("ExitDialog");
        _networkLeaveDialog = this.FindControl<Border>("NetworkLeaveDialog");
        _exitButtons = this.FindControl<Grid>("ExitButtons");
        _networkLeaveButtons = this.FindControl<Grid>("NetworkLeaveButtons");
        _exitTitle = this.FindControl<TextBlock>("ExitTitle");
        _networkLeaveTitle = this.FindControl<TextBlock>("NetworkLeaveTitle");
        _aboutArea = this.FindControl<AboutView>("AboutArea");

        // Экран «О программе» получает модель обновления оболочки явно: статический сервис-локатор
        // в виде запрещён (backend.md, п. 10), а оболочка передаёт переданную ей модель (A11).
        if (_aboutArea is not null)
        {
            _aboutArea.Attach(shell.Updates);
            _aboutArea.CloseRequested += OnAboutCloseRequested;
        }

        if (this.FindControl<Panel>("HomeHost") is { } homeHost)
        {
            // Главный экран не зависит от моделей: он только поднимает события выбора.
            HomeArea = new HomeView();
            HomeArea.SetTheme(shell.Theme);
            homeHost.Children.Add(HomeArea);
        }

        if (this.FindControl<Panel>("AiSetupHost") is { } aiSetupHost)
        {
            // Экран настройки партии с ИИ получает модель с текущими настройками партии и общим
            // генератором случайности оболочки: цвет «Случайно» выбирается им же при старте.
            AiSetupArea = new AiSetupView(new AiSetupViewModel(shell.Settings, shell.Random));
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
            GameArea = new BoardView(shell.Settings, viewModel: shell.Game, shell: shell);

            // Тема в настройках партии применяется сразу, как и в настольном окне: подписка
            // одна на оба хозяина вида и живёт в помощнике вида настроек.
            if (GameArea.Settings is { } settings)
            {
                SettingsView.ApplyThemeOnChange(settings, shell);
            }

            ProblemArea = new ProblemView(shell.Problems);
            LessonArea = new LessonView(shell.Lessons);
            ReviewArea = new ReviewView(shell.Reviews);
            MenuArea = new AppMenuView(shell);
            MenuArea.SetTheme(shell.Theme);

            _content.Children.Add(GameArea);
            _content.Children.Add(ProblemArea);
            _content.Children.Add(LessonArea);
            _content.Children.Add(ReviewArea);
            _content.Children.Add(MenuArea);
        }

        if (this.FindControl<Panel>("UpdateHost") is { } updateHost)
        {
            // Приглашение обновления — общее для обеих раскладок: карточка показывает состояние
            // той же модели, что и экран «О программе», поэтому проверка в них одна.
            _updateBanner = new UpdateBanner(shell.Updates);

            updateHost.Children.Add(_updateBanner);
        }

        if (_gameButton is not null)
        {
            _gameButton.Click += OnGameClick;
        }

        if (_lessonButton is not null)
        {
            _lessonButton.Click += OnLessonClick;
        }

        if (_networkModeButton is not null)
        {
            _networkModeButton.Click += OnNetworkModeClick;
        }

        WireButton("NavGameButton", OnNavGameClick);
        WireButton("NavLessonButton", OnNavLessonClick);
        WireButton("NavMenuButton", OnNavMenuClick);
        WireButton("GlossaryBackButton", OnGlossaryBackClick);
        WireButton("ExitCancelButton", OnExitCancelClick);
        WireButton("ExitConfirmButton", OnExitConfirmClick);
        WireButton("NetworkLeaveCancelButton", OnNetworkLeaveCancelClick);
        WireButton("NetworkLeaveConfirmButton", OnNetworkLeaveConfirmClick);
        WireButton("RecoveryDismissButton", OnRecoveryDismissClick);

        if (HomeArea is not null)
        {
            // Главный экран только сообщает о выборе: раздел показывает оболочка, у неё же
            // сетевое лобби и общее меню — вторых путей к ним быть не должно.
            HomeArea.GameRequested += OnHomeGameRequested;
            HomeArea.NetworkRequested += OnHomeNetworkRequested;
            HomeArea.LessonsRequested += OnHomeLessonsRequested;
            HomeArea.MenuRequested += OnHomeMenuRequested;
            HomeArea.ThemeRequested += OnHomeThemeRequested;
        }

        if (AiSetupArea is not null)
        {
            // Экран настройки партии только сообщает о возврате и начале партии: применяет
            // настройки и переключает раздел оболочка — так же, как у остальных экранов.
            AiSetupArea.BackRequested += OnAiSetupBackRequested;
            AiSetupArea.StartRequested += OnAiSetupStartRequested;
            AiSetupArea.ThemeRequested += OnAiSetupThemeRequested;
        }

        if (MenuArea is not null)
        {
            // «←» всегда возвращает на главную, а «О программе», словарь и выход — действия
            // раздела «Меню»: показывает их оболочка, потому что все они перекрывают её целиком,
            // а не только содержимое.
            MenuArea.HomeRequested += OnHomeRequested;
            MenuArea.AboutRequested += OnAboutRequested;
            MenuArea.GlossaryRequested += OnGlossaryRequested;
            MenuArea.ExitRequested += OnExitRequested;
        }

        if (GameArea is not null)
        {
            // Терминальный сетевой обрыв и «В меню» на карточке: сеть уже закрыта, игрок уходит
            // на главный экран. Навигацию решает оболочка, модель партии про разделы не знает.
            GameArea.NetworkReturnHomeRequested += OnNetworkReturnHomeRequested;
            GameArea.HomeRequested += OnGameHomeRequested;

            // «Разбор партии» в окне результата открывает существующий раздел разбора:
            // вид партии про разделы приложения не знает, навигацию решает оболочка.
            if (GameArea.ResultBannerView is { } resultBanner)
            {
                resultBanner.ReviewRequested += OnGameReviewRequested;
            }
        }

        if (LessonArea is not null)
        {
            // Словарь терминов — отдельный экран раздела «Обучение»: его показывает оболочка,
            // как «О программе» у раздела «Меню».
            LessonArea.GlossaryRequested += OnGlossaryRequested;
        }

        if (ReviewArea is not null)
        {
            ReviewArea.GlossaryRequested += OnGlossaryRequested;
        }

        WireButton("StudyBackButton", OnStudyBackClick);
        WireButton("LessonsTab", OnStudyLessonsClick);
        WireButton("ReviewsTab", OnStudyReviewsClick);
        WireButton("ProblemsTab", OnStudyProblemsClick);
        WireButton("StudyThemeCedarButton", OnStudyCedarThemeClick);
        WireButton("StudyThemeObsidianButton", OnStudyObsidianThemeClick);
        WireButton("GlossaryThemeCedarButton", OnGlossaryCedarThemeClick);
        WireButton("GlossaryThemeObsidianButton", OnGlossaryObsidianThemeClick);

        // Смену оформления применяет приложение: оболочка только сообщает о выборе игрока.
        shell.ThemeChanged += OnThemeChanged;

        // Системная тема меняется и сама, без выбора игрока: отметка скина обязана следовать
        // за фактической темой приложения (кедр для светлой системы, обсидиан для тёмной).
        ActualThemeVariantChanged += OnActualThemeVariantChanged;

        // Прогресс обучения записывает вид: модели уроков и разбора только сообщают об изменениях.
        shell.ProgressChanged += OnStudyProgressChanged;

        shell.PropertyChanged += OnShellPropertyChanged;
        shell.Game.PropertyChanged += OnGamePropertyChanged;
        SizeChanged += OnViewSizeChanged;

        UpdateStudyThemeState();

        // Раскладка применяется здесь: до первого измерения Bounds пуст, и решать по нулю нельзя
        // (см. комментарий в ApplyLayout).
        UpdateMode();
        ApplyLayout(Bounds.Width, Bounds.Height);

        // Проверка обновления при первом показе оболочки: приложение offline-first, поэтому она
        // идёт в фоне и при отказе молчит — игрок в это время уже может ходить по доске.
        _ = ViewTasks.RunAsync(Shell.CheckUpdatesOnStartAsync, _log, "Проверка обновлений при запуске");
    }

    /// <summary>Модель оболочки.</summary>
    public ShellViewModel Shell { get; }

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

    /// <summary>Раздел общего меню: оформление, «О программе», словарь и выход.</summary>
    public AppMenuView? MenuArea { get; }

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

    /// <summary>Показан ли словарь терминов.</summary>
    public bool IsGlossaryShown => _glossaryOverlay?.IsVisible == true;

    /// <summary>Показывает «О программе» модальным оверлеем раздела «Меню».</summary>
    /// <remarks>
    /// Сведения перечитываются при каждом показе: экран создан один раз при запуске, а модели
    /// к тому моменту могли быть ещё не загружены.
    /// </remarks>
    public void ShowAbout()
    {
        _aboutArea?.Refresh();

        ShowOverlay(_aboutOverlay);
    }

    /// <summary>Закрывает экран «О программе»: игрок возвращается в раздел «Меню».</summary>
    public void HideAbout() => HideOverlay(_aboutOverlay);

    /// <summary>Показывает словарь терминов вложенным экраном раздела «Обучение».</summary>
    public void ShowGlossary() => ShowOverlay(_glossaryOverlay);

    /// <summary>Закрывает словарь: игрок возвращается к уроку.</summary>
    public void HideGlossary() => HideOverlay(_glossaryOverlay);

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
            _content.IsVisible = !IsAboutShown && !IsGlossaryShown;
        }

        // Оболочка перестраивает обрамление при смене слоя: на телефоне нижняя навигация обязана
        // уйти под модальную карточку «О программе», иначе остаётся видимой и кликабельной поверх
        // затемнения, а шторка снизу перекрыта. Словарь — вложенный экран, навигация остаётся.
        UpdateChrome();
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

    /// <summary>Включает и выключает фон под модальным подтверждением оболочки.</summary>
    /// <param name="enabled"><c>false</c> — фон не принимает фокус и нажатия.</param>
    /// <remarks>
    /// Отключаются содержимое раздела, верхняя полоса режимов, нижняя навигация и переключатель
    /// подразделов обучения. Сами подтверждения — соседи этих элементов в корне оболочки,
    /// поэтому остаются активными, а Tab и указатель не уходят на фон (G1#6).
    /// </remarks>
    private void SetConfirmBackgroundEnabled(bool enabled)
    {
        if (_content is not null)
        {
            _content.IsEnabled = enabled;
        }

        if (_desktopBar is not null)
        {
            _desktopBar.IsEnabled = enabled;
        }

        if (_mobileNav is not null)
        {
            _mobileNav.IsEnabled = enabled;
        }

        if (_studyHeader is not null)
        {
            _studyHeader.IsEnabled = enabled;
        }
    }

    /// <summary>Показывает режим партии с ИИ.</summary>
    /// <param name="sender">Кнопка режима.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnGameClick(object? sender, RoutedEventArgs e)
    {
        CloseNetworkLobby();
        Shell.ShowGame();
    }

    /// <summary>Показывает режим обучения.</summary>
    /// <param name="sender">Кнопка режима.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnLessonClick(object? sender, RoutedEventArgs e)
    {
        CloseNetworkLobby();
        Shell.ShowLessons();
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

    /// <summary>Игрок выбрал светлый скин в шапке обучения.</summary>
    /// <param name="sender">Кнопка-капля кедра.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnStudyCedarThemeClick(object? sender, RoutedEventArgs e) => Shell.SelectTheme(ThemeChoice.Light);

    /// <summary>Игрок выбрал тёмный скин в шапке обучения.</summary>
    /// <param name="sender">Кнопка-капля обсидиана.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnStudyObsidianThemeClick(object? sender, RoutedEventArgs e) => Shell.SelectTheme(ThemeChoice.Dark);

    /// <summary>Игрок выбрал светлый скин в шапке словаря.</summary>
    /// <param name="sender">Кнопка-капля кедра.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnGlossaryCedarThemeClick(object? sender, RoutedEventArgs e) => Shell.SelectTheme(ThemeChoice.Light);

    /// <summary>Игрок выбрал тёмный скин в шапке словаря.</summary>
    /// <param name="sender">Кнопка-капля обсидиана.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnGlossaryObsidianThemeClick(object? sender, RoutedEventArgs e) => Shell.SelectTheme(ThemeChoice.Dark);

    /// <summary>Открывает раздел партии из нижней навигации.</summary>
    /// <param name="sender">Кнопка раздела.</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Уход из раздела закрывает то, что партии не принадлежит: шторку меню партии и «О программе».
    /// </remarks>
    private void OnNavGameClick(object? sender, RoutedEventArgs e)
    {
        CloseNetworkLobby();
        HideAbout();
        HideGlossary();
        GameArea?.HideAbortConfirm();
        GameArea?.CloseMenu();
        Shell.ShowGame();
    }

    /// <summary>Открывает раздел обучения из нижней навигации.</summary>
    /// <param name="sender">Кнопка раздела.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnNavLessonClick(object? sender, RoutedEventArgs e)
    {
        CloseNetworkLobby();
        HideAbout();
        HideGlossary();
        GameArea?.HideAbortConfirm();
        GameArea?.CloseSettingsScreen();
        GameArea?.CloseMenu();
        Shell.ShowLessons();
    }

    /// <summary>Открывает раздел общего меню.</summary>
    /// <param name="sender">Кнопка «Меню».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Раздел занимает место содержимого: партия и обучение остаются в памяти и не сбрасываются,
    /// а «О программе» и подтверждение выхода закрываются, чтобы раздел открывался с начала.
    /// </remarks>
    private void OnNavMenuClick(object? sender, RoutedEventArgs e)
    {
        CloseNetworkLobby();
        HideAbout();
        HideGlossary();
        HideExitConfirm();
        GameArea?.HideAbortConfirm();
        GameArea?.CloseMenu();
        Shell.ShowMenu();
    }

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

        AiSetupArea?.Reset(Shell.Game.Settings);
        Shell.ShowAiSetup();
    }

    /// <summary>Игрок выбрал скин на экране настройки партии с ИИ.</summary>
    /// <param name="sender">Экран настройки партии.</param>
    /// <param name="choice">Светлый кедр или тёмный обсидиан.</param>
    /// <remarks>
    /// Тему применяет и запоминает модель оболочки (<see cref="ShellViewModel.SelectTheme"/>):
    /// она же поднимает <see cref="ShellViewModel.ThemeChanged"/>, а <see cref="OnThemeChanged"/>
    /// перекрашивает приложение, экраны и пишет файл оформления. Второго пути смены темы нет.
    /// </remarks>
    private void OnAiSetupThemeRequested(object? sender, ThemeChoice choice)
    {
        _ = sender;

        Shell.SelectTheme(choice);
    }

    /// <summary>Игрок вернулся с экрана настройки партии на главный экран.</summary>
    /// <param name="sender">Экран настройки партии.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnAiSetupBackRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        Shell.ShowHome();
    }

    /// <summary>Игрок начал партию с выбранными на экране настройками.</summary>
    /// <param name="sender">Экран настройки партии.</param>
    /// <param name="settings">Выбранные настройки новой партии.</param>
    /// <remarks>
    /// Путь тот же, что у «Новой партии» из настроек: выбор записывается в файл, партия
    /// применяет настройки и начинает первый ход соперника в фоне, а оболочка показывает доску.
    /// </remarks>
    private void OnAiSetupStartRequested(object? sender, AppSettings settings)
    {
        _ = sender;

        SaveChosenSettings(settings);
        _ = ViewTasks.RunAsync(() => Shell.Game.ApplySettingsAsync(settings), _log, "Новая партия по настройкам");
        Shell.ShowGame();
    }

    /// <summary>Сохраняет выбранные настройки и показывает причину отказа, если запись не удалась.</summary>
    /// <param name="chosen">Выбранные настройки партии.</param>
    /// <returns><c>true</c>, если файл настроек записан.</returns>
    private bool SaveChosenSettings(AppSettings chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);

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
        HideExitConfirm();
        Shell.ShowMenu();
    }

    /// <summary>Игрок выбрал скин на главном экране.</summary>
    /// <param name="sender">Главный экран.</param>
    /// <param name="choice">Светлый кедр или тёмный обсидиан.</param>
    /// <remarks>
    /// Тему применяет и запоминает оболочка модели (<see cref="ShellViewModel.SelectTheme"/>):
    /// она же поднимает <see cref="ShellViewModel.ThemeChanged"/>, а <see cref="OnThemeChanged"/>
    /// перекрашивает приложение и пишет файл оформления. Второго пути смены темы нет.
    /// </remarks>
    private void OnHomeThemeRequested(object? sender, ThemeChoice choice)
    {
        _ = sender;

        Shell.SelectTheme(choice);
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
        CloseNetworkLobby();
        HideAbout();
        HideGlossary();
        HideExitConfirm();
        HideNetworkLeaveConfirm();
        GameArea?.HideAbortConfirm();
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

    /// <summary>Открывает словарь терминов из раздела «Обучение» или общего меню.</summary>
    /// <param name="sender">Вид обучения, разбора или общего меню.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnGlossaryRequested(object? sender, EventArgs e) => ShowGlossary();

    /// <summary>Закрывает словарь и возвращает урок.</summary>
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

        // Отметка на переключателе скина главного экрана, настройки партии и меню следует за
        // темой, выбранной где угодно: в меню, настройках партии или на самих этих экранах.
        HomeArea?.SetTheme(choice);
        AiSetupArea?.SetTheme(choice);
        MenuArea?.SetTheme(choice);
        _networkArea?.SetTheme(choice);
        UpdateStudyThemeState();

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

    /// <summary>Отмечает фактический скин, если тема следует за системой.</summary>
    /// <param name="sender">Вид оболочки.</param>
    /// <param name="e">Признак смены темы.</param>
    /// <remarks>
    /// При явном выборе Light/Dark отметку уже поставил <see cref="OnThemeChanged"/>;
    /// системная тема меняется по расписанию ОС, и об этом сообщает только это событие.
    /// </remarks>
    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        if (Shell.IsSystemTheme)
        {
            HomeArea?.SetTheme(Shell.Theme);
            AiSetupArea?.SetTheme(Shell.Theme);
            MenuArea?.SetTheme(Shell.Theme);
            _networkArea?.SetTheme(Shell.Theme);
            UpdateStudyThemeState();
        }
    }

    /// <summary>Отмечает активный скин на переключателях в шапках обучения и словаря.</summary>
    private void UpdateStudyThemeState()
    {
        var actual = Application.Current?.ActualThemeVariant;
        var dark = Shell.Theme == ThemeChoice.Dark
            || (Shell.Theme == ThemeChoice.System && actual == ThemeVariant.Dark);

        _studyThemeCedarButton?.Classes.Set("active", !dark);
        _studyThemeObsidianButton?.Classes.Set("active", dark);
        _glossaryThemeCedarButton?.Classes.Set("active", !dark);
        _glossaryThemeObsidianButton?.Classes.Set("active", dark);

        if (_studyThemeCedarButton is not null)
        {
            AutomationProperties.SetItemStatus(_studyThemeCedarButton, dark ? "не выбрано" : "выбрано");
        }

        if (_studyThemeObsidianButton is not null)
        {
            AutomationProperties.SetItemStatus(_studyThemeObsidianButton, dark ? "выбрано" : "не выбрано");
        }

        if (_glossaryThemeCedarButton is not null)
        {
            AutomationProperties.SetItemStatus(_glossaryThemeCedarButton, dark ? "не выбрано" : "выбрано");
        }

        if (_glossaryThemeObsidianButton is not null)
        {
            AutomationProperties.SetItemStatus(_glossaryThemeObsidianButton, dark ? "выбрано" : "не выбрано");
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

    /// <summary>Показывает настольную или мобильную оболочку по ширине вида.</summary>
    /// <param name="width">Ширина вида.</param>
    /// <param name="height">Высота вида.</param>
    /// <remarks>
    /// Содержимое у раскладок общее: меняется только обрамление — строка режимов сверху
    /// или нижняя навигация. Поэтому переключение раскладки не пересоздаёт виды разделов
    /// и не сбрасывает партию. Раскладку главного экрана выбирает та же ширина:
    /// у экрана нет своего измерения, чтобы пороги не разошлись. Обрамление показывает
    /// <see cref="UpdateChrome"/>: на главном экране полоса режимов скрыта.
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

        // Подтверждения выхода по макету confirm: на телефоне шторка снизу и кнопки поровну,
        // на столе — карточка 400 по центру с кнопками справа.
        ApplyConfirmShape(_exitDialog, _exitButtons, _exitTitle, compact);
        ApplyConfirmShape(_networkLeaveDialog, _networkLeaveButtons, _networkLeaveTitle, compact);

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

        UpdateChrome();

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

    /// <summary>Показывает выбранный раздел и приводит кнопки в согласованное состояние.</summary>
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

        UpdateChrome();
        SyncModeButtons();
    }

    /// <summary>Показывает обрамление раскладки с учётом текущего экрана.</summary>
    /// <remarks>
    /// На главном экране полоса режимов не нужна: выбор режима уже сделан крупными карточками,
    /// и вторая строка того же выбора над ними только спорила бы с ними (замечание пользователя
    /// по скриншоту 2026-11-09). На остальных экранах раскладка прежняя: строка режимов сверху
    /// на широком окне, нижняя навигация на телефоне.
    /// </remarks>
    private void UpdateChrome()
    {
        if (_desktopBar is not null)
        {
            // На обучении верхнюю строку заменяет общая шапка StudyHeader с возвратом на
            // главную и сегментами подразделов: вторая строка того же выбора не нужна.
            // В сетевом лобби свою шапку «← Партия с другом» рисует NetworkLobbyView, поэтому
            // строка режимов там тоже лишняя.
            _desktopBar.IsVisible = _layout == LayoutMode.Desktop
                && !Shell.IsHomeMode
                && !Shell.IsLessonSection
                && _networkOverlay?.IsVisible != true;
        }

        if (_mobileNav is not null)
        {
            // Модальная карточка «О программе» перекрывает экран целиком, поэтому на телефоне
            // нижняя навигация под ней не рисуется и не ловит нажатия; после закрытия возвращается.
            _mobileNav.IsVisible = _layout == LayoutMode.Mobile && !IsAboutShown;
        }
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

        if (TopLevel.GetTopLevel(this) is { } top)
        {
            top.BackRequested -= OnBackRequested;
            top.BackRequested += OnBackRequested;
        }
    }

    /// <summary>Снимает подписку на системную кнопку «Назад».</summary>
    /// <param name="e">Признак отключения от дерева видов.</param>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            top.BackRequested -= OnBackRequested;
        }

        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Закрывает верхний открытый слой: «Назад» идёт снаружи внутрь.</summary>
    /// <param name="sender">Верхний уровень.</param>
    /// <param name="e">Событие запроса.</param>
    private void OnBackRequested(object? sender, RoutedEventArgs e) => e.Handled = HandleBack();

    /// <summary>Закрывает верхний открытый слой и говорит, был ли он.</summary>
    /// <returns><c>true</c> — «Назад» обработан видом; <c>false</c> — закрывать нечего.</returns>
    /// <remarks>
    /// <para>
    /// Порядок обратный открытию: сетевое лобби, подтверждения (выход из игры, выход из сети,
    /// отмена партии, конец партии), словарь, «О программе», шторка меню партии,
    /// «Настройка партии», выпадающий список и только потом раздел «Меню» уступает текущему
    /// экрану. Дальше «Назад» идёт вверх по иерархии экранов, а не закрывает приложение:
    /// из раздела — на главный экран, с экрана сетевой партии — вопрос «Выйти из сетевой игры?»,
    /// на главном — подтверждение выхода из игры. Сеть, идущая в фоне с другого раздела,
    /// иерархию не перебивает. Раньше из раздела кнопка завершала активность Android: игрок
    /// терял партию, а следующий запуск мог упасть на пересоздании активности.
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

        if (IsAboutShown)
        {
            HideAbout();

            return true;
        }

        if (GameArea?.IsFinishConfirmShown == true)
        {
            GameArea.HideFinishConfirm();

            return true;
        }

        if (GameArea?.IsAbortConfirmShown == true)
        {
            GameArea.HideAbortConfirm();

            return true;
        }

        if (GameArea?.IsMenuShown == true)
        {
            GameArea.CloseMenu();

            return true;
        }

        if (GameArea?.IsSettingsShown == true)
        {
            GameArea.CloseSettingsScreen();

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

    /// <summary>Режим «Партия с другом» в верхней строке: открывает лобби.</summary>
    /// <param name="sender">Кнопка режима.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnNetworkModeClick(object? sender, RoutedEventArgs e)
    {
        if (_networkOverlay?.IsVisible == true)
        {
            // Кнопка ToggleButton уже сняла галочку кликом; возвращаем подсветку.
            SyncModeButtons();
            return;
        }

        ShowNetworkLobby();
    }

    /// <summary>Открывает сетевое лобби: используется карточкой главного экрана и меню окна.</summary>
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

        _ = DetachNetworkArea();

        if (_networkHostPanel is not null)
        {
            // Зависимости явные: модель партии и генератор оболочки, без скрытого общего генератора.
            _networkArea = new NetworkLobbyView(new NetworkLobbyViewModel(Shell.Game, Shell.Random));
            _networkArea.SetTheme(Shell.Theme);
            _networkArea.ApplyLayout(Bounds.Width);
            _networkArea.Closed += OnNetworkClosed;
            _networkArea.BackRequested += OnNetworkBackRequested;
            _networkArea.ThemeRequested += OnNetworkThemeRequested;
            _networkHostPanel.Children.Add(_networkArea);
        }

        _networkReturnMenu = Shell.IsMenuSection;
        _networkReturnHome = Shell.IsHomeSection;
        _networkReturnStudy = Shell.IsLessonMode ? Shell.SelectedStudy : null;
        _networkOverlay.IsVisible = true;
        UpdateChrome();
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

    /// <summary>Игрок выбрал скин в шапке лобби.</summary>
    /// <param name="sender">Вид лобби.</param>
    /// <param name="choice">Светлый кедр или тёмный обсидиан.</param>
    /// <remarks>
    /// Тему применяет и запоминает модель оболочки (<see cref="ShellViewModel.SelectTheme"/>):
    /// она поднимает <see cref="ShellViewModel.ThemeChanged"/>, а <see cref="OnThemeChanged"/>
    /// перекрашивает приложение, экраны и пишет файл оформления. Второго пути смены темы нет.
    /// </remarks>
    private void OnNetworkThemeRequested(object? sender, ThemeChoice choice)
    {
        _ = sender;

        Shell.SelectTheme(choice);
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
        area.ThemeRequested -= OnNetworkThemeRequested;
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

        UpdateChrome();
        SyncModeButtons();
    }

    /// <summary>Согласует подсветку режимов: открытое лобби — отдельный режим, а не партия.</summary>
    private void OnGamePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsNetworkGame))
        {
            if (!Shell.Game.IsNetworkGame)
            {
                // Из сети вышли другим путём (меню/Desktop/итог): подтверждение выхода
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
        // Пока идёт сетевая партия, режим «Партия с другом» остаётся выбранным, даже когда
        // лобби уже закрылось: иначе строка режимов врёт, что идёт партия с ИИ.
        var networkOpen = _networkOverlay?.IsVisible == true || Shell.Game.IsNetworkGame;
        Shell.SetNetworkSection(networkOpen);

        if (_gameButton is not null)
        {
            _gameButton.IsChecked = !networkOpen && Shell.IsGameMode;
        }

        if (_lessonButton is not null)
        {
            _lessonButton.IsChecked = !networkOpen && Shell.IsLessonMode;
        }

        if (_networkModeButton is not null)
        {
            _networkModeButton.IsChecked = networkOpen;
        }

        var lobbyOpen = _networkOverlay?.IsVisible == true;
        if (this.FindControl<TextBlock>("ModeHintText") is { } hint)
        {
            hint.IsVisible = !lobbyOpen;
        }

        if (this.FindControl<TextBlock>("NetworkModeHintText") is { } networkHint)
        {
            networkHint.IsVisible = lobbyOpen;
        }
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

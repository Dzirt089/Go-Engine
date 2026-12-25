using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Views;

/// <summary>Доска партии и панель управления — общая часть окна и мобильного вида.</summary>
/// <remarks>
/// Вид связывает доску с моделью представления: щелчок по доске превращается в ход игрока,
/// после которого отвечает AI. Здесь же всё, что нужно и без окна: пас, отмена, возврат, новая
/// партия, часы, сохранение и загрузка партии, настройки. На настольной раскладке файлы и
/// настройки даёт меню окна («Партия»), а на панели они не дублируются: игрок идёт в одно место.
/// Раскладок две, выбор — чистая функция <see cref="BoardLayoutRules.DecideLayout"/> по ширине вида.
/// Шире 760 точек — прежний настольный вид: доска слева, панель управления справа. Уже — мобильный:
/// доска занимает экран, действия стоят компактной панелью поверх доски, состояние и подробности
/// собраны в шторке снизу, а настройки открываются отдельным экраном, а не окном-диалогом.
/// На настольной системе настройки по-прежнему показывает окно (<see cref="SettingsWindow"/>,
/// подписка на <see cref="SettingsRequested"/>).
/// </remarks>
public sealed partial class BoardView : UserControl
{
    /// <summary>Высота верхней полосы на настольном экране.</summary>
    private const double DesktopTopBarHeight = 72;

    /// <summary>Высота верхней полосы на телефоне.</summary>
    private const double MobileTopBarHeight = 58;

    /// <summary>Ширина настольной панели управления: та же, что в разметке.</summary>
    /// <summary>Ширина панели по умолчанию: до первого измерения раскладку задаёт разметка.</summary>
    private const double DesktopPanelWidth = 320;

    /// <summary>С какого смещения шторка меню выезжает снизу.</summary>
    private const double SheetSlide = 28;

    /// <summary>На сколько точек надо потянуть шторку вниз, чтобы она закрылась.</summary>
    /// <remarks>
    /// Порог в четверть высоты шторки: случайное касание ручки не закрывает меню, а осознанный
    /// свайп — закрывает, не доезжая до края экрана.
    /// </remarks>
    private const double SheetCloseDistance = 72;

    /// <summary>Шаг выезда шторки: 28 точек за семь шагов — около 130 мс.</summary>
    private static readonly TimeSpan SheetSlideStep = TimeSpan.FromMilliseconds(18);

    /// <summary>На сколько точек шторка сдвигается за один шаг выезда.</summary>
    private const double SheetSlideStepPixels = 4;

    /// <summary>Сколько живёт сообщение о сохранении, загрузке или отказе.</summary>
    /// <remarks>
    /// Строка подсказки исчезает сама: раньше она висела до конца сеанса и на телефоне
    /// занимала место в шторке даже после того, как партия давно загрузилась (жалоба 2026-09-30).
    /// </remarks>
    private static readonly TimeSpan HintLifetime = TimeSpan.FromSeconds(8);

    /// <summary>Как часто обновляется строка времени партии.</summary>
    /// <remarks>Раз в секунду — по секундной стрелке: чаще незачем, время и так показано до секунд.</remarks>
    private static readonly TimeSpan ClockTickInterval = TimeSpan.FromSeconds(1);

    /// <summary>Отступ мобильной доски от краёв отведённого места.</summary>
    private const double MobileBoardMargin = 8;

    /// <summary>Отступ панели действий от доски: тот же, что в разметке.</summary>
    private const double MobileActionMargin = 8;

    /// <summary>Высота, ниже которой мобильная раскладка становится компактной.</summary>
    /// <remarks>
    /// Телефон в ландшафте: высоты мало, и строку состояния вместе со строками краткого состояния
    /// приходится убирать — иначе доска превратилась бы в полоску. Подробности остаются
    /// в развёрнутой шторке.
    /// </remarks>
    private const double CompactHeight = 460;

    /// <summary>Подпись кнопки до первого хода: партия ещё не начата.</summary>

    /// <summary>Подпись кнопки после первого хода: партия идёт, кнопка начинает новую.</summary>
    private const string NewGameLabel = "Новая партия";

    /// <summary>Подпись кнопки часов, когда партия идёт.</summary>
    private const string PauseLabel = "Пауза";

    /// <summary>Подпись кнопки часов, когда партия стоит на паузе.</summary>
    private const string ResumeLabel = "Дальше";

    /// <summary>Состояние партии на паузе словами: остановившиеся цифры об этом не скажут.</summary>
    private const string PausedHeadline = "Пауза";

    /// <summary>Пояснение к паузе: почему щелчок по доске не играет ход.</summary>
    private const string PausedDetail = "Ходы не принимаются";

    /// <summary>Подсказка диктору о клавиатуре доски: ставится один раз при создании вида.</summary>
    internal const string BoardHelpText = "Стрелки двигают курсор, Enter или пробел ставят камень.";

    /// <summary>Слова о паузе рядом со временем: время стоит, и это должно быть видно.</summary>
    /// <remarks>
    /// Состояние «партия не начата» в строке времени больше не пишется: подпись переносилась
    /// на две строки в панели 320 точек, а состояние видно по строке статуса и кнопке старта.
    /// </remarks>
    private const string PausedMark = "пауза";

    /// <summary>Ответ на ход, сделанный на паузе: ход не играется, и игрок должен понять почему.</summary>
    /// <remarks>
    /// Кнопка выхода из паузы называется «Дальше» (<see cref="ResumeLabel"/>): подсказка обязана
    /// называть её так же, иначе игрок ищет кнопку «Продолжить», которой в интерфейсе нет
    /// (дефект 5 QA 2026-10-17).
    /// </remarks>
    internal const string PausedHint = "Партия на паузе: нажмите «Дальше».";

    /// <summary>Логгер вида: сюда попадают сохранение и загрузка партии с их отказами.</summary>
    private readonly ILogger _log = AppLog.For<BoardView>();

    private readonly BoardControl? _boardControl;
    private readonly Grid? _layout;
    private readonly Grid? _mobileLayout;
    private readonly Border? _desktopBoardHost;
    private readonly Border? _mobileBoardHost;
    private readonly Border? _overlay;
    private readonly Border? _settingsDialog;
    private readonly Border? _detailsOverlay;
    private readonly Border? _detailsDialog;
    private readonly Border? _abortOverlay;
    private readonly Border? _finishOverlay;

    /// <summary>Фокус подтверждения отмены партии: захват, удержание и возврат.</summary>
    private readonly ModalFocus _abortFocus = new();

    /// <summary>Фокус подтверждения конца партии: захват, удержание и возврат.</summary>
    private readonly ModalFocus _finishFocus = new();

    /// <summary>Фокус окна «Подробности партии»: захват, удержание и возврат.</summary>
    private readonly ModalFocus _detailsFocus = new();

    /// <summary>Фокус окна «Настройки»: захват, удержание и возврат.</summary>
    private readonly ModalFocus _settingsFocus = new();
    private readonly SettingsView? _settingsView;
    private readonly TextBlock? _hint;
    private readonly TextBlock? _mobileHint;

    /// <summary>Плашка сообщения на телефоне: оверлей, не участвующий в раскладке.</summary>
    /// <remarks>
    /// Раньше сообщение было строкой в нижней карточке: её появление меняло высоту карточки,
    /// и доска сдвигалась на 29 px (дефект 4 QA 2026-10-17). Плашка живёт в месте доски,
    /// поэтому строке состояния нечего двигать.
    /// </remarks>
    private readonly Border? _mobileHintPill;
    private readonly TextBlock? _mobileTurnText;
    private readonly TextBlock? _mobileMoveText;
    private readonly Ellipse? _mobileTurnBlack;
    private readonly Ellipse? _mobileTurnWhite;
    private readonly Border? _mobileStatus;
    private readonly Border? _mobileStatusCard;
    private readonly TextBlock? _turnPillText;
    private readonly Ellipse? _turnPillBlack;
    private readonly Ellipse? _turnPillWhite;
    private readonly TextBlock? _turnEyebrowText;
    private readonly TextBlock? _turnNumberText;
    private readonly TextBlock? _turnLineText;
    private readonly Border? _clockChip;
    private readonly TextBlock? _clockChipText;
    private readonly TextBlock? _blackScoreText;
    private readonly TextBlock? _whiteScoreText;
    private readonly Border? _blackScoreRow;
    private readonly Border? _whiteScoreRow;
    private readonly TextBlock? _gameMetaText;
    private readonly TextBlock? _mobileStatusLine;
    private readonly TextBlock? _mobileStatusSecondLine;
    private readonly Border? _topBar;
    private readonly Border? _topMetaChip;
    private readonly TextBlock? _topMetaText;
    private readonly Button? _detailsButton;
    private readonly Button? _settingsButton;
    private readonly Button? _mobileDetailsButton;
    private readonly Button? _mobileSettingsButton;
    private readonly Border? _mobileActionBar;
    private readonly Border? _menuOverlay;
    private readonly Border? _menuCard;
    private readonly Border? _menuSheetHandle;
    private readonly TextBlock? _menuNewGameText;

    /// <summary>Сдвиг шторки меню при перетаскивании: за него шторка уезжает вниз и закрывается.</summary>
    private TranslateTransform? _menuTransform;

    /// <summary>Точка нажатия на ручке шторки: от неё считается сдвиг.</summary>
    private double _menuDragStartY;

    /// <summary>Шторка меню тянется прямо сейчас.</summary>
    private bool _menuDragging;
    private readonly Panel? _mobileBoardRow;
    private readonly Border? _sheet;
    private readonly TextBlock? _sheetSummary;
    private readonly TextBlock? _sheetSummaryDetails;
    private readonly TextBlock? _sheetChevron;
    private readonly ScrollViewer? _sheetDetails;
    private readonly StackPanel? _sheetSummaryPanel;
    private readonly TextBlock? _desktopPrisoners;
    private readonly TextBlock? _desktopScore;
    private readonly TextBlock? _desktopStatus;
    private readonly TextBlock? _desktopStatusReason;
    private readonly TextBlock? _mobileScoreJapanese;
    private readonly TextBlock? _mobileScoreChinese;
    private readonly TextBlock? _mobileScoreDead;
    private readonly TextBlock? _desktopScoreJapanese;
    private readonly TextBlock? _desktopScoreChinese;
    private readonly TextBlock? _desktopScoreDead;
    private readonly Border? _mobileResultCard;
    private readonly Border? _desktopResultCard;
    private readonly TextBlock? _desktopBreakdown;
    private readonly TextBlock? _mobileBreakdown;
    private readonly TextBlock? _desktopStats;
    private readonly TextBlock? _mobileStats;
    private readonly TextBlock? _mobilePrisoners;
    private readonly Grid? _mobileActionRow;
    private readonly Grid? _mobilePostGameRow;
    private readonly Button? _mobilePostGameNewGame;
    private readonly Button? _mobilePostGameLeave;
    private readonly ToggleButton? _mobileDetailsTerritory;
    private readonly ToggleButton? _desktopDetailsTerritory;
    private readonly TextBlock? _desktopLevelHint;
    private readonly StackPanel? _desktopDetails;
    private readonly ToggleButton? _desktopDetailsButton;
    private readonly Button? _desktopNewGame;
    private readonly TextBlock? _networkOpponentText;
    private readonly TextBlock? _desktopClock;
    private readonly TextBlock? _mobileClock;
    private readonly Button? _desktopPause;

    /// <summary>Баннер итога партии: один на обе раскладки.</summary>
    /// <remarks>
    /// Баннер стоит оверлеем поверх вида и по центру экрана, поэтому переезжать между раскладками
    /// ему не нужно — в отличие от доски. Раскладка меняет только размер кнопок
    /// (<see cref="GameResultBanner.IsTouch"/>): на телефоне в карточку попадают пальцем.
    /// </remarks>
    private readonly GameResultBanner? _resultBanner;

    /// <summary>Плашка короткого сетевого сообщения на настольной панели.</summary>
    private readonly Border? _networkNoticePill;

    /// <summary>Текст короткого сетевого сообщения на настольной панели.</summary>
    private readonly TextBlock? _networkNoticeText;

    /// <summary>Плашка сетевого сообщения в строке доски на телефоне.</summary>
    private readonly Border? _mobileNetworkNoticePill;

    /// <summary>Текст плашки на телефоне.</summary>
    private readonly TextBlock? _mobileNetworkNoticeText;

    /// <summary>Слой нигири-розыгрыша цвета в начале сетевой партии.</summary>
    private readonly Border? _colorDrawOverlay;

    private readonly TextBlock? _colorDrawTitle;

    private readonly TextBlock? _colorDrawState;

    private readonly TextBlock? _colorDrawSeconds;

    private readonly Grid? _colorDrawGuessRow;

    private readonly Grid? _colorDrawChoiceRow;

    /// <summary>Слой сетевого состояния: обрыв с отсчётом и терминальный итог.</summary>
    private readonly Border? _networkStateOverlay;

    private readonly TextBlock? _networkStateTitle;

    private readonly TextBlock? _networkStateText;

    /// <summary>Кнопка «Остаться»: отложить баннер обрыва и продолжать ждать.</summary>
    private readonly Button? _networkStateWait;

    /// <summary>Кнопка «Выйти/В меню»: закрыть сеть и уйти.</summary>
    private readonly Button? _networkStateLeave;

    /// <summary>Таймер, по которому исчезает подсказка.</summary>
    private DispatcherTimer? _hintTimer;

    /// <summary>Таймер выезда шторки меню: работает, пока шторка выезжает.</summary>
    private DispatcherTimer? _sheetTimer;

    /// <summary>Таймер строки времени партии: заводится только у идущей партии.</summary>
    /// <remarks>Создаётся лениво: у стоящих часов таймер не нужен, а закрытый вид его отпускает
    /// (<see cref="OnDetachedFromVisualTree"/>), иначе таймер держал бы вид и тикал впустую.</remarks>
    private DispatcherTimer? _clockTimer;

    /// <summary>Снимок настроек на входе в экран: по нему «Отмена» возвращает применённое сразу.</summary>
    /// <remarks>
    /// Значения для показа берутся у модели представления (<c>ViewModel.Settings</c>) — она один
    /// источник правды, и своих копий настроек вид больше не держит (жалоба 2026-10-03
    /// «не синхронизирован уровень AI»). Снимок нужен только затем, чтобы отменить то, что
    /// действует немедленно: правило подсчёта и звук.
    /// </remarks>
    private AppSettings _settingsOnOpen = AppSettings.Default;

    /// <summary>Снимок темы на входе в настройки: по нему «Отмена» возвращает оформление.</summary>
    /// <remarks>
    /// Тема применяется и записывается сразу, как только игрок щёлкнул сегмент. Без снимка
    /// «Отмена»/крестик/уход из раздела оставляли бы новую тему и записанный файл, хотя обещают
    /// «ничего не меняя». Снимок снимается при показе оверлея и сбрасывается при закрытии.
    /// </remarks>
    private ThemeChoice? _settingsThemeOnOpen;

    /// <summary>Модель оболочки: источник текущей темы для настроек в оверлее.</summary>
    /// <remarks>
    /// Необязательна: вид партии создаётся и без оболочки (тесты и отдельные проверки). Без неё
    /// сегмент темы остаётся системным, а откатывать нечего — окно из меню ведёт себя через
    /// <see cref="MainWindow"/>.
    /// </remarks>
    private readonly ShellViewModel? _shell;

    /// <summary>Текущая раскладка: <c>null</c> — ещё не выбрана.</summary>
    private LayoutMode? _layoutMode;

    /// <summary>Шторка развёрнута: подробности показаны.</summary>
    private bool _detailsExpanded;

    /// <summary>Экран настроек открыт перед новой партией: «Готово» начнёт её.</summary>
    /// <remarks>
    /// Разница между «Новой партией» в меню (закрытие начинает партию) и разделом «Настройки»
    /// (обычный просмотр и правка, партия не пересоздаётся) держится в одном месте — здесь.
    /// Иначе кнопка «Готово» вела бы себя по-разному в двух кусках кода.
    /// </remarks>
    private bool _startGameAfterSettings;

    /// <summary>Вид настроек внутри модальной карточки: нужен оболочке для проводки темы.</summary>
    /// <remarks>
    /// Внутренний, а не публичный: вид партии не обязан отдавать своё содержимое наружу.
    /// Нужен <see cref="ShellView"/>, чтобы подписать смену темы в настройках на модель оболочки
    /// тем же помощником <see cref="SettingsView.ApplyThemeOnChange"/>, что и настольное окно.
    /// </remarks>
    internal SettingsView? Settings => _settingsView;

    /// <summary>Создаёт вид с готовыми настройками и моделью партии.</summary>
    /// <param name="settings">Настройки партии.</param>
    /// <param name="viewModel">Готовая модель партии.</param>
    /// <remarks>
    /// Оболочки нет: вид создаётся без проводки темы из оверлея настроек. Оболочка режимов
    /// пользуется трёхпараметрическим конструктором.
    /// </remarks>
    public BoardView(AppSettings settings, MainViewModel viewModel)
        : this(settings, viewModel, null)
    {
    }

    /// <summary>Создаёт вид с готовыми настройками, моделью партии и оболочкой для темы в оверлее настроек.</summary>
    /// <param name="settings">Настройки партии.</param>
    /// <param name="viewModel">Готовая модель партии.</param>
    /// <param name="shell">
    /// Модель оболочки для темы в оверлее настроек; <c>null</c> — вид создан без оболочки.
    /// </param>
    /// <remarks>
    /// Модель приходит снаружи: её владеет оболочка режимов, поэтому переключение между партией
    /// и задачами не сбрасывает партию (<c>DECISIONS.md</c>, D-061). Конструктора без зависимостей
    /// нет: вид не обращается к композиционному корню сам (<c>backend.md</c>, п. 6).
    /// </remarks>
    public BoardView(AppSettings settings, MainViewModel viewModel, ShellViewModel? shell)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(viewModel);

        // Настройка звука применяется сразу: до первого хода она уже должна действовать.
        StoneSoundPlayer.SoundEnabled = settings.SoundEnabled;

        AvaloniaXamlLoader.Load(this);

        ViewModel = viewModel;
        _shell = shell;
        DataContext = ViewModel;

        _boardControl = this.FindControl<BoardControl>("Board");
        _layout = this.FindControl<Grid>("Layout");
        _mobileLayout = this.FindControl<Grid>("MobileLayout");
        _desktopBoardHost = this.FindControl<Border>("DesktopBoardHost");
        _mobileBoardHost = this.FindControl<Border>("MobileBoardHost");
        _overlay = this.FindControl<Border>("SettingsOverlay");
        _settingsDialog = this.FindControl<Border>("SettingsDialog");
        _detailsOverlay = this.FindControl<Border>("DetailsOverlay");
        _detailsDialog = this.FindControl<Border>("DetailsDialog");
        _abortOverlay = this.FindControl<Border>("AbortOverlay");
        _finishOverlay = this.FindControl<Border>("FinishOverlay");
        _settingsView = this.FindControl<SettingsView>("SettingsArea");
        _hint = this.FindControl<TextBlock>("Hint");
        _mobileHint = this.FindControl<TextBlock>("MobileHint");
        _mobileHintPill = this.FindControl<Border>("MobileHintPill");
        _mobileTurnText = this.FindControl<TextBlock>("MobileTurnText");
        _mobileMoveText = this.FindControl<TextBlock>("MobileMoveText");
        _mobileTurnBlack = this.FindControl<Ellipse>("MobileTurnBlack");
        _mobileTurnWhite = this.FindControl<Ellipse>("MobileTurnWhite");
        _mobileStatus = this.FindControl<Border>("MobileStatus");
        _mobileStatusCard = this.FindControl<Border>("MobileStatusCard");
        _turnPillText = this.FindControl<TextBlock>("TurnPillText");
        _turnPillBlack = this.FindControl<Ellipse>("TurnPillBlack");
        _turnPillWhite = this.FindControl<Ellipse>("TurnPillWhite");
        _turnEyebrowText = this.FindControl<TextBlock>("TurnEyebrowText");
        _turnNumberText = this.FindControl<TextBlock>("TurnNumberText");
        _turnLineText = this.FindControl<TextBlock>("TurnLineText");
        _clockChip = this.FindControl<Border>("ClockChip");
        _clockChipText = this.FindControl<TextBlock>("ClockChipText");
        _blackScoreText = this.FindControl<TextBlock>("BlackScoreText");
        _whiteScoreText = this.FindControl<TextBlock>("WhiteScoreText");
        _blackScoreRow = this.FindControl<Border>("BlackScoreRow");
        _whiteScoreRow = this.FindControl<Border>("WhiteScoreRow");
        _gameMetaText = this.FindControl<TextBlock>("GameMetaText");
        _mobileStatusLine = this.FindControl<TextBlock>("MobileStatusLine");
        _mobileStatusSecondLine = this.FindControl<TextBlock>("MobileStatusSecondLine");
        _topBar = this.FindControl<Border>("GameTopBar");
        _topMetaChip = this.FindControl<Border>("TopMetaChip");
        _topMetaText = this.FindControl<TextBlock>("TopMetaText");
        _detailsButton = this.FindControl<Button>("DetailsButton");
        _settingsButton = this.FindControl<Button>("SettingsButton");
        _mobileDetailsButton = this.FindControl<Button>("MobileDetailsButton");
        _mobileSettingsButton = this.FindControl<Button>("MobileSettingsButton");
        _mobileActionBar = this.FindControl<Border>("MobileActionBar");
        _menuOverlay = this.FindControl<Border>("MenuOverlay");
        _menuCard = this.FindControl<Border>("MenuCard");
        _menuSheetHandle = this.FindControl<Border>("MenuSheetHandle");
        _menuNewGameText = this.FindControl<TextBlock>("MenuNewGameText");
        _mobileBoardRow = this.FindControl<Panel>("MobileBoardRow");
        _sheet = this.FindControl<Border>("Sheet");
        _sheetSummary = this.FindControl<TextBlock>("SheetSummary");
        _sheetSummaryDetails = this.FindControl<TextBlock>("SheetSummaryDetails");
        _sheetChevron = this.FindControl<TextBlock>("SheetChevron");
        _sheetDetails = this.FindControl<ScrollViewer>("SheetDetails");
        _sheetSummaryPanel = this.FindControl<StackPanel>("SheetSummaryPanel");
        _desktopPrisoners = this.FindControl<TextBlock>("DesktopPrisonersText");
        _desktopScore = this.FindControl<TextBlock>("DesktopScoreText");
        _desktopStatus = this.FindControl<TextBlock>("DesktopStatusText");
        _desktopStatusReason = this.FindControl<TextBlock>("DesktopStatusReasonText");
        _desktopScoreJapanese = this.FindControl<TextBlock>("DesktopScoreJapaneseText");
        _desktopScoreChinese = this.FindControl<TextBlock>("DesktopScoreChineseText");
        _desktopScoreDead = this.FindControl<TextBlock>("DesktopScoreDeadText");
        _mobileScoreJapanese = this.FindControl<TextBlock>("MobileScoreJapaneseText");
        _mobileScoreChinese = this.FindControl<TextBlock>("MobileScoreChineseText");
        _mobileScoreDead = this.FindControl<TextBlock>("MobileScoreDeadText");
        _mobileResultCard = this.FindControl<Border>("MobileResultCard");
        _desktopResultCard = this.FindControl<Border>("DesktopResultCard");
        _desktopBreakdown = this.FindControl<TextBlock>("DesktopBreakdownText");
        _mobileBreakdown = this.FindControl<TextBlock>("MobileBreakdownText");
        _desktopStats = this.FindControl<TextBlock>("DesktopStatsText");
        _mobileStats = this.FindControl<TextBlock>("MobileStatsText");
        _mobilePrisoners = this.FindControl<TextBlock>("MobilePrisonersText");
        _mobileActionRow = this.FindControl<Grid>("MobileActionRow");
        _mobilePostGameRow = this.FindControl<Grid>("MobilePostGameRow");
        _mobilePostGameNewGame = this.FindControl<Button>("MobilePostGameNewGameButton");
        _mobilePostGameLeave = this.FindControl<Button>("MobilePostGameLeaveButton");
        _mobileDetailsTerritory = this.FindControl<ToggleButton>("MobileDetailsTerritoryButton");
        _desktopDetailsTerritory = this.FindControl<ToggleButton>("DesktopDetailsTerritoryButton");
        _desktopLevelHint = this.FindControl<TextBlock>("DesktopLevelHintText");
        _desktopDetails = this.FindControl<StackPanel>("DesktopDetailsPanel");
        _desktopDetailsButton = this.FindControl<ToggleButton>("DesktopDetailsButton");
        _desktopNewGame = this.FindControl<Button>("NewGameButton");
        _networkOpponentText = this.FindControl<TextBlock>("NetworkOpponentText");
        _desktopClock = this.FindControl<TextBlock>("DesktopClockText");
        _mobileClock = this.FindControl<TextBlock>("MobileClockText");
        _desktopPause = this.FindControl<Button>("DesktopPauseButton");
        _resultBanner = this.FindControl<GameResultBanner>("ResultBanner");
        _networkNoticePill = this.FindControl<Border>("NetworkNoticePill");
        _networkNoticeText = this.FindControl<TextBlock>("NetworkNoticeText");
        _mobileNetworkNoticePill = this.FindControl<Border>("MobileNetworkNoticePill");
        _mobileNetworkNoticeText = this.FindControl<TextBlock>("MobileNetworkNoticeText");
        _colorDrawOverlay = this.FindControl<Border>("ColorDrawOverlay");
        _colorDrawTitle = this.FindControl<TextBlock>("ColorDrawTitle");
        _colorDrawState = this.FindControl<TextBlock>("ColorDrawState");
        _colorDrawSeconds = this.FindControl<TextBlock>("ColorDrawSeconds");
        _colorDrawGuessRow = this.FindControl<Grid>("ColorDrawGuessRow");
        _colorDrawChoiceRow = this.FindControl<Grid>("ColorDrawChoiceRow");
        _networkStateOverlay = this.FindControl<Border>("NetworkStateOverlay");
        _networkStateTitle = this.FindControl<TextBlock>("NetworkStateTitle");
        _networkStateText = this.FindControl<TextBlock>("NetworkStateText");
        _networkStateWait = this.FindControl<Button>("NetworkStateWaitButton");
        _networkStateLeave = this.FindControl<Button>("NetworkStateLeaveButton");

        // Баннер создаёт разметка без модели: подключаем его к партии здесь, иначе итог партии
        // не доходит до экрана, а кнопки карточки мертвы (D-065 §6).
        _resultBanner?.Attach(ViewModel);

        if (_boardControl is not null)
        {
            _boardControl.MoveRequested += OnMoveRequested;
            _boardControl.SizeChanged += OnBoardSizeChanged;
            _boardControl.PropertyChanged += OnBoardPropertyChanged;
            AutomationProperties.SetHelpText(_boardControl, BoardHelpText);
        }

        if (_settingsView is not null)
        {
            _settingsView.Accepted += OnSettingsAccepted;
            _settingsView.Cancelled += OnSettingsCancelled;

            // Правило подсчёта — не свойство партии: оно вступает в силу сразу, поэтому вид
            // партии применяет его к текущей игре, не дожидаясь новой (жалоба 2026-10-03).
            // Подписка одна на оба хозяина настроек — у самого вида (H1).
            SettingsView.ApplyScoringRuleOnChange(_settingsView, ViewModel);
        }

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;


        WireButton("PassButton", OnPassClick);
        WireButton("UndoButton", OnUndoClick);
        WireButton("RedoButton", OnRedoClick);
        WireButton("NewGameButton", OnNewGameClick);

        // Часы партии: «Пауза» / «Дальше» — одна кнопка на два состояния в каждой раскладке,
        // а «Отменить партию» прекращает партию целиком.
        WireButton("DesktopPauseButton", OnPauseResumeClick);
        WireButton("DesktopAbortButton", OnAbortGameClick);

        // Подтверждение отмены партии — тот же вопрос, что у «Выхода» в оболочке:
        // без него одно нажатие обнуляло партию (дефект 1 QA 2026-10-17).
        WireButton("AbortCancelButton", OnAbortCancelClick);
        WireButton("AbortConfirmButton", OnAbortConfirmClick);

        // Конец партии по согласию: вопрос и подтверждение — тем же путём, что у отмены.
        // Без этой строки игрок не мог закрыть партию вовсе (блокер B1 отчёта QA 2026-10-17).
        WireButton("MenuFinishButton", OnMenuFinishClick);
        WireButton("FinishCancelButton", OnFinishCancelClick);
        WireButton("FinishConfirmButton", OnFinishConfirmClick);

        // Кнопки мобильной раскладки делают то же самое: обработчики общие.
        WireButton("MobilePassButton", OnPassClick);
        WireButton("MobileUndoButton", OnUndoClick);
        WireButton("MobileRedoButton", OnRedoClick);
        WireButton("MobileSaveButton", OnSaveClick);
        WireButton("MobileLoadButton", OnLoadClick);
        WireButton("SheetToggleButton", OnSheetToggleClick);
        WireButton("MobilePostGameNewGameButton", OnNewGameClick);
        WireButton("MobilePostGameLeaveButton", OnMenuLeaveNetworkClick);
        WireButton("NetworkStateWaitButton", OnNetworkStateWaitClick);
        WireButton("NetworkStateLeaveButton", OnNetworkStateLeaveClick);
        WireButton("ColorDrawOddButton", OnColorDrawOddClick);
        WireButton("ColorDrawEvenButton", OnColorDrawEvenClick);
        WireButton("ColorDrawBlackButton", OnColorDrawBlackClick);
        WireButton("ColorDrawWhiteButton", OnColorDrawWhiteClick);

        // Шапка партии: меню партии (☰), «Подробности» и «Настройки». Кнопки открывают
        // модальные окна поверх партии и не сбрасывают её.
        WireButton("BackToHomeButton", OnBackToHomeClick);
        WireButton("TurnPillButton", OnMenuToggleClick);
        WireButton("DetailsButton", OnMobileDetailsClick);
        WireButton("SettingsButton", OnSettingsModalClick);
        WireButton("MobileMenuButton", OnMobileMenuClick);
        WireButton("MobileDetailsButton", OnMobileDetailsClick);
        WireButton("MobileSettingsButton", OnSettingsModalClick);
        WireButton("DesktopSettingsButton", OnSettingsModalClick);
        WireButton("DetailsCloseButton", OnDetailsCloseClick);
        WireButton("DetailsCloseIconButton", OnDetailsCloseClick);
        WireButton("SettingsCloseButton", OnSettingsCloseClick);

        // Меню партии: те же действия, что у пунктов меню окна на настольной раскладке, —
        // своих обработчиков у пунктов меню нет, они лишь закрывают шторку перед действием.
        WireButton("MenuNewGameButton", OnMenuNewGameClick);
        WireButton("MenuPauseButton", OnMenuPauseResumeClick);
        WireButton("MenuAbortButton", OnMenuAbortClick);
        WireButton("MenuLeaveNetworkButton", OnMenuLeaveNetworkClick);
        WireButton("MenuResignNetworkButton", OnMenuResignNetworkClick);
        WireButton("MenuSaveButton", OnMenuSaveClick);
        WireButton("MenuLoadButton", OnMenuLoadClick);
        WireButton("MenuSettingsButton", OnMenuSettingsClick);
        WireButton("MenuCloseButton", OnMenuCloseClick);
        WireButton("MenuBackdrop", OnMenuCloseClick);

        // Шторка меню выезжает снизу: сдвиг задаётся её собственным преобразованием, а ручка
        // тянет шторку вниз (см. OnMenuHandlePressed и далее).
        if (_menuCard is { } menuCard)
        {
            _menuTransform = new TranslateTransform();
            menuCard.RenderTransform = _menuTransform;

            if (_menuSheetHandle is { } handle)
            {
                handle.PointerPressed += OnMenuHandlePressed;
                handle.PointerMoved += OnMenuHandleMoved;
                handle.PointerReleased += OnMenuHandleReleased;
            }
        }

        if (_desktopDetailsButton is not null)
        {
            _desktopDetailsButton.Click += OnDetailsToggleClick;
        }

        SizeChanged += OnViewSizeChanged;

        // Размеры мобильных частей меняются от содержимого и от раскрытия шторки: по ним
        // пересчитывается сторона доски.
        if (_mobileLayout is not null)
        {
            _mobileLayout.SizeChanged += OnMobilePartSizeChanged;
        }

        if (_mobileStatus is not null)
        {
            _mobileStatus.SizeChanged += OnMobilePartSizeChanged;
        }

        // Высота панели действий меняется от подписей кнопок и от меню «Ещё» — вместе с ней
        // меняется и высота строки доски. Подписка на обе части: по одной считается сторона,
        // по другой видно, что место доски стало другим. Без второй подписки доска оставалась
        // прежнего размера и заезжала под панель (жалоба пользователя 2026-10-02).
        if (_mobileActionBar is not null)
        {
            _mobileActionBar.SizeChanged += OnMobilePartSizeChanged;
        }

        if (_mobileBoardRow is not null)
        {
            _mobileBoardRow.SizeChanged += OnMobilePartSizeChanged;
        }

        if (_sheet is not null)
        {
            _sheet.SizeChanged += OnMobilePartSizeChanged;
        }

        RefreshSummary();
        ApplyLayout(Bounds.Width, Bounds.Height);
    }

    /// <summary>Запрошены настройки: окно, если оно есть, показывает диалог.</summary>
    /// <remarks>Без подписчика (мобильный вид) настройки показываются поверх доски.</remarks>
    public event EventHandler? SettingsRequested;

    /// <summary>Игрок нажал «←» в верхней полосе и хочет вернуться на главный экран.</summary>
    public event EventHandler? HomeRequested;

    /// <summary>Игрок вышел из сетевой партии и хочет вернуться на главный экран.</summary>
    /// <remarks>
    /// Терминальный обрыв и «В меню» на карточке ведут сюда: сама модель партии не знает
    /// про разделы оболочки, поэтому навигацию решает оболочка, подписанная на событие.
    /// </remarks>
    public event EventHandler? NetworkReturnHomeRequested;

    /// <summary>Модель представления партии.</summary>
    public MainViewModel ViewModel { get; }

    /// <summary>Сохранение настроек партии: по умолчанию в файл, в тестах подменяется.</summary>
    internal Func<AppSettings, Result> SaveSettings { get; set; } = static settings => SettingsStore.Save(settings);

    /// <summary>Шторка меню партии показана.</summary>
    /// <remarks>
    /// Нужно оболочке: системная кнопка «Назад» на телефоне закрывает сначала шторку, а не раздел
    /// и не приложение (DECISIONS.md, D-075).
    /// </remarks>
    public bool IsMenuShown => _menuOverlay?.IsVisible == true;

    /// <summary>Экран «Настройка партии» показан.</summary>
    public bool IsSettingsShown => _overlay?.IsVisible == true;

    /// <summary>Окно «Подробности партии» показано.</summary>
    public bool IsDetailsShown => _detailsOverlay?.IsVisible == true;

    /// <summary>Показано подтверждение отмены партии.</summary>
    /// <remarks>
    /// Нужно оболочке: системная кнопка «Назад» на телефоне закрывает сначала вопрос, а партию
    /// не отменяет (дефект 1 QA 2026-10-17 — до правки отмена шла без вопроса).
    /// </remarks>
    public bool IsAbortConfirmShown => _abortOverlay?.IsVisible == true;

    /// <summary>Спрашивает подтверждение отмены партии.</summary>
    /// <remarks>
    /// Сам партию не трогает: «Отменить партию» в подтверждении — единственный путь к отмене,
    /// «Отмена» закрывает вопрос и оставляет партию как была. Открыто и тестам, и оболочке:
    /// тесту не нужно нажимать кнопку, чтобы проверить порядок «Назад».
    /// </remarks>
    public void ShowAbortConfirm()
    {
        if (_abortOverlay is null)
        {
            return;
        }

        _abortFocus.Show(_abortOverlay, this.FindControl<Button>("AbortCancelButton"));
        SetConfirmBackgroundEnabled(false);
    }

    /// <summary>Закрывает подтверждение отмены: партия продолжается.</summary>
    public void HideAbortConfirm()
    {
        if (_abortOverlay is null)
        {
            return;
        }

        SetConfirmBackgroundEnabled(true);
        _abortFocus.Hide(_abortOverlay);
    }

    /// <summary>Показано подтверждение конца партии.</summary>
    /// <remarks>
    /// Нужно оболочке: системная кнопка «Назад» на телефоне закрывает сначала вопрос, а партию
    /// не заканчивает — так же, как у подтверждения отмены.
    /// </remarks>
    public bool IsFinishConfirmShown => _finishOverlay?.IsVisible == true;

    /// <summary>Спрашивает подтверждение конца партии.</summary>
    /// <remarks>
    /// Сам партию не завершает: «Закончить партию» в вопросе — единственный путь к итогу,
    /// «Отмена» возвращает к партии. Открыто и меню партии, и пункту настольного меню,
    /// и тестам: вопрос проверяется без живого окна.
    /// </remarks>
    public void ShowFinishConfirm()
    {
        if (_finishOverlay is null)
        {
            return;
        }

        _finishFocus.Show(_finishOverlay, this.FindControl<Button>("FinishCancelButton"));
        SetConfirmBackgroundEnabled(false);
    }

    /// <summary>Закрывает подтверждение конца: партия продолжается.</summary>
    public void HideFinishConfirm()
    {
        if (_finishOverlay is null)
        {
            return;
        }

        SetConfirmBackgroundEnabled(true);
        _finishFocus.Hide(_finishOverlay);
    }

    /// <summary>Показывает окно «Подробности партии» поверх партии.</summary>
    /// <remarks>
    /// Партию окно не трогает: поля подробностей заполняет модель представления, а закрытие
    /// лишь прячет слой. На телефоне та же карточка становится шторкой снизу.
    /// </remarks>
    public void ShowDetails()
    {
        if (_detailsOverlay is null)
        {
            return;
        }

        if (_desktopDetails is not null)
        {
            _desktopDetails.IsVisible = true;
        }

        if (_desktopDetailsButton is not null)
        {
            _desktopDetailsButton.IsChecked = true;
        }

        _detailsFocus.Show(_detailsOverlay, this.FindControl<Button>("DetailsCloseButton"));
        SetConfirmBackgroundEnabled(false);
    }

    /// <summary>Закрывает окно «Подробности партии»: партия продолжается.</summary>
    public void HideDetails()
    {
        if (_detailsOverlay is null)
        {
            return;
        }

        if (_desktopDetails is not null)
        {
            _desktopDetails.IsVisible = false;
        }

        if (_desktopDetailsButton is not null)
        {
            _desktopDetailsButton.IsChecked = false;
        }

        SetConfirmBackgroundEnabled(true);
        _detailsFocus.Hide(_detailsOverlay);
    }

    /// <summary>Включает и выключает фон под модальным подтверждением.</summary>
    /// <param name="enabled"><c>false</c> — фон не принимает фокус и нажатия.</param>
    /// <remarks>
    /// Отключается содержимое партии только на время вопроса: оверлей — его сосед в корне
    /// вида, поэтому сам он остаётся активным, а Tab и указатель не уходят на доску и кнопки.
    /// </remarks>
    private void SetConfirmBackgroundEnabled(bool enabled)
    {
        if (_layout is not null)
        {
            _layout.IsEnabled = enabled;
        }

        if (_mobileLayout is not null)
        {
            _mobileLayout.IsEnabled = enabled;
        }
    }

    /// <summary>Показывает меню партии: шторку снизу экрана.</summary>
    /// <remarks>
    /// Меню открывает кнопка ☰ в шапке партии: на телефоне это единственный вход к «Начать
    /// партию», отмене партии, файлам и «Настройке партии» — в ряду действий под доской они
    /// не помещались (замечания пользователя 2026-10-03 и 2026-10-06). Действия меню те же,
    /// что у пунктов меню окна на настольной раскладке, — второго пути к ним нет.
    /// </remarks>
    public void ShowMenu()
    {
        if (_menuOverlay is null)
        {
            return;
        }

        _menuOverlay.IsVisible = true;

        // Шторка выезжает снизу: сначала смещение вниз, потом шаги к нулю.
        if (_menuTransform is not null)
        {
            _menuTransform.Y = SheetSlide;
            StartSheetSlide();
        }
    }

    /// <summary>Закрывает меню партии без действий.</summary>
    public void CloseMenu()
    {
        StopSheetSlide();

        if (_menuOverlay is not null)
        {
            _menuOverlay.IsVisible = false;
        }

        // Смещение снимается вместе с показом: следующее открытие начинает с начала.
        if (_menuTransform is not null)
        {
            _menuTransform.Y = 0;
        }
    }

    /// <summary>Открывает меню, если оно закрыто, и закрывает, если открыто.</summary>
    /// <remarks>Кнопка ☰ в шапке партии — переключатель: повторное нажатие убирает шторку.</remarks>
    public void ToggleMenu()
    {
        if (_menuOverlay?.IsVisible == true)
        {
            CloseMenu();

            return;
        }

        ShowMenu();
    }

    /// <summary>Начало перетаскивания шторки меню вниз.</summary>
    /// <param name="sender">Ручка шторки.</param>
    /// <param name="e">Событие указателя.</param>
    /// <remarks>
    /// Свайп вниз — привычный способ закрыть шторку на телефоне. Тянем только за ручку: нажатия
    /// по строкам меню остаются нажатиями, и жест не спорит с ними за одно и то же место.
    /// </remarks>
    private void OnMenuHandlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (_menuTransform is null || _menuOverlay is null)
        {
            return;
        }

        // Выезд прекращается: во время перетаскивания шторка идёт за пальцем, а не за таймером.
        StopSheetSlide();

        _menuDragStartY = e.GetPosition(_menuOverlay).Y;
        _menuDragging = true;

        e.Pointer.Capture(sender as IInputElement);
    }

    /// <summary>Шторка идёт за пальцем.</summary>
    /// <param name="sender">Ручка шторки.</param>
    /// <param name="e">Событие указателя.</param>
    private void OnMenuHandleMoved(object? sender, PointerEventArgs e)
    {
        if (!_menuDragging || _menuTransform is null || _menuOverlay is null)
        {
            return;
        }

        // Вверх шторка не уходит: там её место, и «отрицательный» ход выглядел бы как зазор.
        _menuTransform.Y = Math.Max(0, e.GetPosition(_menuOverlay).Y - _menuDragStartY);
    }

    /// <summary>Отпускание ручки: шторка либо закрывается, либо возвращается на место.</summary>
    /// <param name="sender">Ручка шторки.</param>
    /// <param name="e">Событие указателя.</param>
    private void OnMenuHandleReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_menuDragging)
        {
            return;
        }

        _menuDragging = false;
        e.Pointer.Capture(null);

        if (_menuTransform is null)
        {
            return;
        }

        var close = _menuTransform.Y >= SheetCloseDistance;

        _menuTransform.Y = 0;

        if (close)
        {
            CloseMenu();
        }
    }

    /// <summary>Запускает выезд шторки снизу: сдвиг уменьшается шагами до нуля.</summary>
    /// <remarks>
    /// Выезд считается своим таймером, а не переходами Avalonia: переходы требуют часов анимации,
    /// которых в проверках без окна нет вовсе — обращение к ним валит построение вида (проверено
    /// прогоном <c>App.Tests</c>: «Unable to locate IGlobalClock»). Шаг и частота подобраны так,
    /// чтобы выезд занимал около 130 мс — как у шторки Material.
    /// </remarks>
    private void StartSheetSlide()
    {
        _sheetTimer ??= new DispatcherTimer { Interval = SheetSlideStep };

        if (!_sheetTimer.IsEnabled)
        {
            _sheetTimer.Tick += OnSheetSlideTick;
            _sheetTimer.Start();
        }
    }

    /// <summary>Один шаг выезда шторки: сдвиг уменьшается, у нуля таймер останавливается.</summary>
    /// <param name="sender">Таймер.</param>
    /// <param name="e">Событие тика.</param>
    private void OnSheetSlideTick(object? sender, EventArgs e)
    {
        if (_menuTransform is null || _menuOverlay?.IsVisible != true)
        {
            StopSheetSlide();

            return;
        }

        _menuTransform.Y = Math.Max(0, _menuTransform.Y - SheetSlideStepPixels);

        if (_menuTransform.Y <= 0)
        {
            StopSheetSlide();
        }
    }

    /// <summary>Останавливает выезд шторки.</summary>
    private void StopSheetSlide()
    {
        if (_sheetTimer is { IsEnabled: true } timer)
        {
            timer.Stop();
            timer.Tick -= OnSheetSlideTick;
        }
    }

    /// <summary>Кнопка ☰ в шапке партии: открывает и закрывает меню партии.</summary>
    /// <param name="sender">Кнопка меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMobileMenuClick(object? sender, RoutedEventArgs e) => ToggleMenu();

    /// <summary>Пилюля хода открывает и закрывает меню партии.</summary>
    /// <param name="sender">Кнопка-пилюля.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMenuToggleClick(object? sender, RoutedEventArgs e) => ToggleMenu();

    /// <summary>Кнопка «←» просит оболочку вернуть игрока на главный экран.</summary>
    /// <param name="sender">Кнопка возврата.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnBackToHomeClick(object? sender, RoutedEventArgs e) =>
        HomeRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Показывает настройки: в окне, если окно есть, иначе отдельным экраном.</summary>
    public void ShowSettings()
    {
        // Снимок на входе: «Отмена» вернёт по нему то, что действует немедленно, — правило
        // подсчёта и звук. Снимается до всех ветвей, чтобы он был свежим и для телефона,
        // и для настольного окна.
        _settingsOnOpen = ViewModel.Settings;

        // На телефоне настройки — отдельный экран, даже если окно умеет показать диалог:
        // диалог шириной 440 на экране 360 не помещается, а на Android окна нет вовсе.
        if (_layoutMode != LayoutMode.Mobile && SettingsRequested is not null)
        {
            SettingsRequested.Invoke(this, EventArgs.Empty);
            return;
        }

        ShowSettingsOverlay();
    }

    /// <summary>Показывает настройки модальной карточкой поверх партии.</summary>
    /// <remarks>
    /// Так открывают настройки кнопки «Настройки» в шапке партии: на настольной раскладке
    /// окно SettingsWindow остаётся путём меню окна, а здесь тот же SettingsView показан
    /// поверх доски и не сбрасывает партию.
    /// </remarks>
    public void ShowSettingsModal()
    {
        _settingsOnOpen = ViewModel.Settings;
        ShowSettingsOverlay();
    }

    /// <summary>Инициализирует вид настроек снимком и показывает слой поверх партии.</summary>
    private void ShowSettingsOverlay()
    {
        // Снимок темы — до инициализации вида: «Отмена», крестик и уход из раздела вернут
        // оформление к тому, что было при открытии, как и в настольном окне из меню.
        _settingsThemeOnOpen = _shell?.Theme;

        // Значения для показа берутся у модели: она один источник правды, поэтому диалог
        // не может показать «25 кю», когда партия играет «10 кю» (жалоба 2026-10-03).
        // Тема — свойство оболочки, поэтому сегменту передаётся её текущее значение.
        _settingsView?.Initialize(_settingsOnOpen, ViewModel.HasModelFor, _settingsThemeOnOpen);

        if (_overlay is null)
        {
            return;
        }

        _settingsFocus.Show(_overlay, _settingsView?.FindControl<Button>("SaveButton"));
        SetConfirmBackgroundEnabled(false);
    }

    /// <summary>Показывает настройки перед новой партией: «Готово» начнёт её.</summary>
    /// <remarks>
    /// Так действует «Новая партия» в меню: игрок сначала выбирает, чем играть, и только потом
    /// партия начинается (жалоба пользователя 2026-10-03). В настольной раскладке настройки
    /// показывает окно, и о закрытии решает оно — там признак не нужен. Вкладок у вида настроек
    /// больше нет: все секции видны сразу, выбирать подраздел не нужно.
    /// </remarks>
    public void ShowSettingsForNewGame()
    {
        _startGameAfterSettings = true;
        ShowSettings();

        if (_overlay?.IsVisible != true)
        {
            _startGameAfterSettings = false;
        }
    }

    /// <summary>Закрывает экран настроек без изменений: переход в другой раздел — это отмена.</summary>
    /// <remarks>
    /// Нужно оболочке: переход в другой раздел нижней навигации закрывает настройки, а игрок
    /// их не сохранял. Значит, и применять нечего — работает та же отмена со снимком на входе.
    /// </remarks>
    public void CloseSettingsScreen() => CancelSettings();

    /// <summary>Спрашивает файл и записывает в него партию.</summary>
    /// <returns>Задача сохранения.</returns>
    /// <remarks>
    /// Пишем в поток, а не в путь: на телефоне у выбранного файла локального пути может не быть.
    /// </remarks>
    public async Task SaveGameAsync()
    {
        var file = await PickSaveFileAsync();

        if (file is null)
        {
            return;
        }

        try
        {
            await using var stream = await file.OpenWriteAsync();

            Result saved;
            int moveCount;

            if (ViewModel.HasLoadedSgfTree)
            {
                // Загруженная из SGF партия сохраняется деревом: линейная SgfGame потеряла бы
                // фору, очередь и служебные свойства (регрессия ревью T-086).
                var tree = ViewModel.ToSgfTree();

                if (!tree.IsSuccess)
                {
                    AppLogMessages.SgfFailed(_log, "Сохранение партии", tree.Error ?? "причина неизвестна");
                    ShowHint(tree.Error ?? "Не удалось собрать дерево партии.");
                    return;
                }

                saved = SgfStore.SaveTree(tree.Value!, stream);
                moveCount = MainLineMoveCount(tree.Value!);
            }
            else
            {
                var game = ViewModel.ToSgfGame();
                saved = SgfStore.Save(game, stream);
                moveCount = game.Moves.Count;
            }

            if (saved.IsSuccess)
            {
                AppLogMessages.SgfSaved(_log, file.Name, moveCount);
            }
            else
            {
                AppLogMessages.SgfFailed(_log, "Сохранение партии", saved.Error ?? "причина неизвестна");
            }

            ShowHint(saved.IsSuccess
                ? $"Партия сохранена: {file.Name}"
                : saved.Error ?? "Не удалось сохранить партию.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            AppLogMessages.SgfFailed(_log, "Сохранение партии", exception.Message);
            ShowHint($"Не удалось сохранить партию: {exception.Message}");
        }
    }

    /// <summary>Спрашивает файл и загружает из него партию.</summary>
    /// <returns>Задача загрузки.</returns>
    public async Task LoadGameAsync()
    {
        var file = await PickOpenFileAsync();

        if (file is null)
        {
            return;
        }

        try
        {
            await using var stream = await file.OpenReadAsync();
            await LoadGameFromStreamAsync(stream, file.Name).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            AppLogMessages.SgfFailed(_log, "Загрузка партии", exception.Message);
            ShowHint($"Не удалось прочитать партию: {exception.Message}");
        }
    }

    /// <summary>Читает партию из потока и применяет её к виду.</summary>
    /// <param name="stream">Поток выбранного файла.</param>
    /// <param name="fileName">Имя файла для сообщения и лога.</param>
    /// <returns>Задача загрузки.</returns>
    /// <remarks>
    /// Открыто проверкам: подставной поток позволяет убедиться, что разбор идёт вне UI-потока,
    /// а обновление интерфейса происходит уже в нём (G2#7).
    /// </remarks>
    internal async Task LoadGameFromStreamAsync(Stream stream, string fileName)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        // G2#7: разбор файла SGF не должен занимать UI-поток — большой файл вешал окно.
        // Чтение и разбор уходят в фон, а продолжение возвращается в UI-поток (ConfigureAwait(true)):
        // применение позиции и подсказка трогают элементы вида только там.
        var loaded = await Task.Run(() => SgfStore.LoadTree(stream)).ConfigureAwait(true);

        if (!loaded.IsSuccess)
        {
            AppLogMessages.SgfFailed(_log, "Загрузка партии", loaded.Error ?? "причина неизвестна");
            ShowHint(loaded.Error ?? "Не удалось прочитать партию.");
            return;
        }

        // Ошибку применения (расстановка, очередь хода, правила) показываем игроку:
        // раньше Result терялся, и партия молча не загружалась.
        var applied = await ViewModel.LoadGameAsync(loaded.Value!).ConfigureAwait(true);

        if (!applied.IsSuccess)
        {
            AppLogMessages.SgfFailed(_log, "Загрузка партии", applied.Error ?? "причина неизвестна");
            ShowHint(applied.Error ?? "Не удалось применить партию из файла.");
            return;
        }

        AppLogMessages.SgfLoaded(_log, fileName, MainLineMoveCount(loaded.Value!));
        ShowHint($"Партия загружена: {fileName}");
    }

    /// <summary>Считает ходы главной линии дерева для журнала загрузки.</summary>
    /// <param name="tree">Прочитанное дерево.</param>
    /// <returns>Число свойств <c>B</c>/<c>W</c> в узлах главной линии.</returns>
    private static int MainLineMoveCount(SgfTree tree)
    {
        var count = 0;

        foreach (var node in tree.MainLine)
        {
            count += node.GetValues(SgfPropertyNames.BlackMove).Count;
            count += node.GetValues(SgfPropertyNames.WhiteMove).Count;
        }

        return count;
    }

    /// <summary>Выбирает файл для сохранения партии.</summary>
    /// <returns>Файл или <c>null</c>, если игрок отказался.</returns>
    private async Task<IStorageFile?> PickSaveFileAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } provider)
        {
            ShowHint("Система не даёт сохранить файл: нет доступа к выбору файлов.");
            return null;
        }

        return await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Сохранить партию",
            SuggestedFileName = "game",
            DefaultExtension = SgfStore.Extension,
            FileTypeChoices = [SgfFileType]
        });
    }

    /// <summary>Выбирает файл с партией для загрузки.</summary>
    /// <returns>Файл или <c>null</c>, если игрок отказался.</returns>
    private async Task<IStorageFile?> PickOpenFileAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } provider)
        {
            ShowHint("Система не даёт открыть файл: нет доступа к выбору файлов.");
            return null;
        }

        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Загрузить партию",
            AllowMultiple = false,
            FileTypeFilter = [SgfFileType]
        });

        return files.Count > 0 ? files[0] : null;
    }

    /// <summary>Тип файла SGF для диалогов выбора файла.</summary>
    private static FilePickerFileType SgfFileType => new("Партия Go (SGF)")
    {
        Patterns = [$"*.{SgfStore.Extension}"]
    };

    /// <summary>Показывает сообщение под панелью и плашкой над панелью действий телефона.</summary>
    /// <param name="message">Текст сообщения.</param>
    /// <remarks>
    /// На телефоне сообщение — оверлей, а не строка нижней карточки: строка меняла высоту
    /// карточки и двигала доску (дефект 4 QA 2026-10-17). Открыт тестам: окно в прогоне
    /// не открывается, а плашку иначе не показать.
    /// </remarks>
    internal void ShowHint(string message)
    {
        if (_hint is not null)
        {
            _hint.Text = message;
            _hint.IsVisible = true;
        }

        if (_mobileHint is not null)
        {
            _mobileHint.Text = message;
            _mobileHint.IsVisible = true;
        }

        // Плашка — то, что видит игрок: текст в ней может быть и пустым, а рамка без сообщения
        // не нужна. Поэтому видимость решает вид, а не разметка.
        if (_mobileHintPill is not null)
        {
            _mobileHintPill.IsVisible = true;
        }

        ScheduleHintHide();
    }

    /// <summary>Убирает подсказку через несколько секунд: сообщение не должно висеть вечно.</summary>
    /// <remarks>
    /// Таймер один и перезапускается: два быстрых сообщения подряд не должны оставить первое
    /// на экране. Диспетчер берётся у самого вида — отдельного потока здесь не нужно.
    /// </remarks>
    private void ScheduleHintHide()
    {
        _hintTimer ??= new DispatcherTimer { Interval = HintLifetime };

        if (!_hintTimer.IsEnabled)
        {
            _hintTimer.Tick += OnHintTimeout;
        }

        _hintTimer.Stop();
        _hintTimer.Start();
    }

    /// <summary>Прячет подсказку по таймеру.</summary>
    /// <param name="sender">Таймер.</param>
    /// <param name="e">Событие таймера.</param>
    private void OnHintTimeout(object? sender, EventArgs e)
    {
        _hintTimer?.Stop();

        if (_hint is not null)
        {
            _hint.IsVisible = false;
        }

        if (_mobileHint is not null)
        {
            _mobileHint.IsVisible = false;
        }

        if (_mobileHintPill is not null)
        {
            _mobileHintPill.IsVisible = false;
        }
    }

    /// <summary>Обновляет строку времени партии и подпись кнопки часов.</summary>
    /// <remarks>
    /// Обновляются только время и подпись кнопки: панель целиком по таймеру не пересобирается,
    /// иначе каждую секунду переписывались бы и состояние, и счёт.
    /// </remarks>
    private void RefreshClock()
    {
        // Время — это время: подпись «Время партии: 00:00» переносилась на две строки в панели
        // 320 точек, поэтому состояние партии называется отдельно (его показывает строка статуса),
        // а рядом со временем остаётся только пометка паузы.
        var desktop = ViewModel.IsGamePaused
            ? $"{ViewModel.ClockShortDisplay} · {PausedMark}"
            : ViewModel.ClockShortDisplay;

        SetText(_desktopClock, desktop);
        SetText(_clockChipText, desktop);
        SetText(_mobileStatusLine, ViewModel.MobileStatusLine);
        SetText(
            _mobileClock,
            ViewModel.IsGamePaused ? $"{ViewModel.ClockShortDisplay} · {PausedMark}" : ViewModel.ClockShortDisplay);

        // Кнопка часов одна на два состояния: подпись меняется вместе с состоянием партии,
        // а доступность задаёт привязка — кнопки, которая ничего не делает, в панели нет.
        var label = ViewModel.CanResumeClock ? ResumeLabel : PauseLabel;

        SetText(_desktopPause, label);

        // На телефоне пауза теперь в меню партии, а не в перегруженной шапке.
        if (this.FindControl<Button>("MenuPauseButton") is { } menuPause)
        {
            menuPause.IsVisible = !ViewModel.IsNetworkGame && ViewModel.CanTogglePause;
            SetText(this.FindControl<TextBlock>("MenuPauseText"), label);
        }

        SyncClockTimer();
    }

    /// <summary>Заводит и останавливает таймер строки времени.</summary>
    /// <remarks>Таймер идёт только у идущей партии: у стоящих часов обновлять нечего.</remarks>
    private void SyncClockTimer()
    {
        if (!ViewModel.IsGameRunning && !ViewModel.IsNetworkGame)
        {
            _clockTimer?.Stop();

            return;
        }

        _clockTimer ??= CreateClockTimer();

        if (!_clockTimer.IsEnabled)
        {
            _clockTimer.Start();
        }
    }

    /// <summary>Создаёт таймер строки времени.</summary>
    /// <returns>Таймер с подписанным тиком.</returns>
    private DispatcherTimer CreateClockTimer()
    {
        var timer = new DispatcherTimer { Interval = ClockTickInterval };

        timer.Tick += OnClockTick;

        return timer;
    }

    /// <summary>Обновляет строку времени партии по таймеру.</summary>
    /// <param name="sender">Таймер.</param>
    /// <param name="e">Событие таймера.</param>
    private void OnClockTick(object? sender, EventArgs e) => ViewModel.TickClock();

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // Вид вернулся в дерево: строку времени и таймер нужно согласовать с партией заново.
        RefreshClock();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        // Таймер живёт на диспетчере и держит вид: у закрытого вида он обязан быть остановлен,
        // иначе тикал бы впустую до конца работы приложения.
        if (_clockTimer is not null)
        {
            _clockTimer.Stop();
            _clockTimer.Tick -= OnClockTick;
            _clockTimer = null;
        }

        // Выезд шторки — тот же случай: незачем доводить его у вида, которого нет на экране.
        StopSheetSlide();
    }

    /// <summary>Перестраивает раскладку при изменении размера вида.</summary>
    /// <param name="sender">Вид.</param>
    /// <param name="e">Новый размер.</param>
    private void OnViewSizeChanged(object? sender, SizeChangedEventArgs e) =>
        ApplyLayout(e.NewSize.Width, e.NewSize.Height);

    /// <summary>Пересчитывает сторону мобильной доски при изменении её частей.</summary>
    /// <param name="sender">Часть мобильной раскладки.</param>
    /// <param name="e">Новый размер.</param>
    private void OnMobilePartSizeChanged(object? sender, SizeChangedEventArgs e) => UpdateMobileBoardSize();

    /// <summary>Определяет сторону доски по её настоящему месту на экране.</summary>
    /// <param name="sender">Доска.</param>
    /// <param name="e">Новый размер.</param>
    /// <remarks>
    /// Координаты рисуются не всегда: на телефоне доска 19×19 занимает те же точки, что и 9×9,
    /// и подписи в поле вокруг сетки стали бы серой кашей. Решение принимает чистая функция
    /// <see cref="BoardLayoutRules.CoordinatesFit"/> по настоящему размеру доски.
    /// </remarks>
    private void OnBoardSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (_boardControl is null)
        {
            return;
        }

        var side = Math.Min(e.NewSize.Width, e.NewSize.Height);

        _boardControl.ShowCoordinates = BoardLayoutRules.CoordinatesFit(side, ViewModel.Board.Size.Value);
    }

    /// <summary>Раскладывает доску и панель по размеру вида.</summary>
    /// <param name="width">Ширина вида.</param>
    /// <param name="height">Высота вида.</param>
    private void ApplyLayout(double width, double height)
    {
        if (_boardControl is null || _layout is null || _mobileLayout is null)
        {
            return;
        }

        var mode = BoardLayoutRules.DecideLayoutFor(width, height, OperatingSystem.IsAndroid());

        if (_layoutMode != mode)
        {
            _layoutMode = mode;
            ApplyMode(mode);
        }

        UpdateMobileBoardSize();

        // Настольная раскладка: панель занимает долю окна в границах читаемости, а доска стоит
        // квадратом по центру своего места (жалоба пользователя 2026-10-11: «доску центровать,
        // панель сделать пошире»).
        if (mode == LayoutMode.Desktop && _layout is not null && _boardControl is not null)
        {
            var panelWidth = BoardLayoutRules.DesktopPanelWidth(width);
            var contentHeight = Math.Max(0, height - DesktopTopBarHeight);
            var side = BoardLayoutRules.DesktopBoardSide(width - panelWidth, contentHeight);

            _layout.ColumnDefinitions = new ColumnDefinitions($"*,{panelWidth:0.##}");
            _boardControl.Width = side;
            _boardControl.Height = side;
            _boardControl.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            _boardControl.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        }
    }

    /// <summary>Показывает выбранную раскладку и переносит в неё доску.</summary>
    /// <param name="mode">Раскладка.</param>
    private void ApplyMode(LayoutMode mode)
    {
        var mobile = mode == LayoutMode.Mobile;

        _layout!.IsVisible = !mobile;
        _mobileLayout!.IsVisible = mobile;

        // Верхняя полоса одна на обе раскладки: на телефоне она компактная (58 px),
        // без чипа параметров и с мобильными кнопками «Подробности»/«Настройки».
        if (_topBar is not null)
        {
            _topBar.Classes.Set("compact", mobile);
        }

        SetVisible(_topMetaChip, !mobile);
        SetVisible(_detailsButton, !mobile);
        SetVisible(_settingsButton, !mobile);
        SetVisible(_mobileDetailsButton, mobile);
        SetVisible(_mobileSettingsButton, mobile);

        if (_mobileBoardHost is not null && _desktopBoardHost is not null && _boardControl is not null)
        {
            // Доска одна на обе раскладки: она переносится, а не создаётся заново, иначе
            // анимация и подписка на щелчки жили бы в двух местах.
            MoveBoard(mobile ? _mobileBoardHost : _desktopBoardHost);
        }

        if (_resultBanner is not null)
        {
            // Баннер один на обе раскладки: меняется только размер цели нажатия — на телефоне
            // по кнопкам карточки попадают пальцем.
            _resultBanner.IsTouch = mobile;
        }

        // Модальные карточки на телефоне становятся шторками снизу, на десктопе — карточками
        // по центру. Класс и выравнивание переключаются вместе с раскладкой.
        ApplyModalShape(_detailsDialog, mobile);
        ApplyModalShape(_settingsDialog, mobile);
    }

    /// <summary>Переключает форму модальной карточки: шторка снизу на телефоне, карточка по центру.</summary>
    /// <param name="dialog">Карточка модального слоя.</param>
    /// <param name="mobile">Мобильная раскладка.</param>
    private static void ApplyModalShape(Border? dialog, bool mobile)
    {
        if (dialog is null)
        {
            return;
        }

        dialog.Classes.Set("bottom-sheet", mobile);
        dialog.HorizontalAlignment = mobile
            ? Avalonia.Layout.HorizontalAlignment.Stretch
            : Avalonia.Layout.HorizontalAlignment.Center;
        dialog.VerticalAlignment = mobile
            ? Avalonia.Layout.VerticalAlignment.Bottom
            : Avalonia.Layout.VerticalAlignment.Center;
        dialog.Margin = mobile ? new Thickness(0) : new Thickness(12);
    }

    /// <summary>Переносит доску в другую раскладку.</summary>
    /// <param name="host">Место, куда встаёт доска.</param>
    private void MoveBoard(Border host)
    {
        if (_boardControl is null || ReferenceEquals(host.Child, _boardControl))
        {
            return;
        }

        if (_boardControl.Parent is Border previous)
        {
            previous.Child = null;
        }

        host.Child = _boardControl;
    }

    /// <summary>Считает сторону доски для мобильной раскладки.</summary>
    /// <remarks>
    /// Доска занимает всё, что осталось от строки состояния, шторки и отступов: сторона равна
    /// меньшей из доступных величин, поэтому на телефоне она упирается в ширину экрана.
    /// </remarks>
    private void UpdateMobileBoardSize()
    {
        if (_layoutMode != LayoutMode.Mobile || _mobileLayout is null || _mobileBoardHost is null)
        {
            return;
        }

        // Тесная высота: убираем строку состояния и строки краткого состояния шторки.
        // Видимость зависит только от высоты раскладки, а не от стороны доски, поэтому
        // повторного пересчёта по кругу не возникает.
        var compact = _mobileLayout.Bounds.Height > 0 && _mobileLayout.Bounds.Height < CompactHeight;

        if (_mobileStatusCard is not null)
        {
            _mobileStatusCard.IsVisible = !compact;
        }

        if (_mobileStatus is not null)
        {
            _mobileStatus.IsVisible = !compact;
        }

        if (_sheetSummaryPanel is not null)
        {
            _sheetSummaryPanel.IsVisible = !compact;
        }

        // Место доски считает раскладка: доска и панель действий стоят в разных строках сетки
        // (BoardView.axaml), поэтому строка доски уже не включает в себя кнопки, а её настоящая
        // высота известна после раскладки. Ширина берётся у раскладки, высота — у строки доски.
        // Из высоты вычитается зазор: доска не должна наезжать на панель действий.
        var width = _mobileLayout.Bounds.Width - (2 * MobileBoardMargin);
        var height = (_mobileBoardRow?.Bounds.Height ?? 0) - (2 * MobileBoardMargin);

        // Доска одна на обе раскладки: после настольного окна у неё осталась настольная сторона,
        // и на телефоне она вылезала за экран (жалоба 2026-10-11 «доска поехала»). Сброс идёт
        // до расчёта стороны: на первом проходе размеры строки ещё нулевые, и ранний выход
        // оставил бы настольную ширину навсегда.
        if (_boardControl is not null)
        {
            _boardControl.Width = double.NaN;
            _boardControl.Height = double.NaN;
            _boardControl.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            _boardControl.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
        }

        var side = BoardLayoutRules.MobileBoardSide(width, height);

        if (side <= 0)
        {
            return;
        }

        _mobileBoardHost.Width = side;
        _mobileBoardHost.Height = side;

        // Панель действий идёт по ширине доски, но не уже читаемой: на узком экране (360×640)
        // доска ограничена высотой, и выровненная по ней панель обрезала бы подписи кнопок.
        // Ширину считает чистая функция, её проверяют тесты.
        if (_mobileActionBar is not null)
        {
            var barWidth = BoardLayoutRules.MobileActionBarWidth(
                side,
                _mobileLayout.Bounds.Width - (2 * MobileActionMargin));

            if (barWidth > 0)
            {
                _mobileActionBar.MaxWidth = barWidth;
            }
        }
    }

    /// <summary>Раскрывает и сворачивает шторку сведений.</summary>
    /// <param name="sender">Ручка шторки.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSheetToggleClick(object? sender, RoutedEventArgs e)
    {
        _detailsExpanded = !_detailsExpanded;

        if (_sheetDetails is not null)
        {
            _sheetDetails.IsVisible = _detailsExpanded;
        }

        if (_sheetChevron is not null)
        {
            // Стрелка показывает, что будет по нажатию: вверх — раскрыть, вниз — свернуть.
            _sheetChevron.Text = _detailsExpanded ? "▼" : "▲";
        }

        UpdateMobileBoardSize();
    }

    /// <summary>Прячет элементы, которые принадлежат только партии с ИИ.</summary>
    /// <remarks>
    /// В сетевой партии уровень, нейросеть, настройки доски, отмена/возврат, файлы и «Начать
    /// партию» не действуют. Оставлять их выключенными — плохой интерфейс для ребёнка:
    /// непонятно, почему кнопка серая, а рядом написано «20 кю · нейросеть». Поэтому в сети
    /// эти элементы просто не показываются, а на их месте стоит имя соперника.
    /// </remarks>
    private void ApplyNetworkLayout()
    {
        var network = ViewModel.IsNetworkGame;

        foreach (var name in new[]
        {
            "DesktopPauseButton", "DesktopAbortButton",
            "MobileSaveButton", "MobileLoadButton", "MobileStatsText",
            "MobileFilesPanel",
            "MenuPauseButton", "MenuFinishButton", "MenuAbortButton",
            "MenuSaveButton", "MenuLoadButton", "MenuSettingsButton",
            "DesktopStatsText", "DesktopLevelHintText"
        })
        {
            if (this.FindControl<Control>(name) is { } control)
            {
                control.IsVisible = !network;
            }
        }

        if (this.FindControl<Grid>("DesktopActionRow") is { } desktopRow)
        {
            desktopRow.ColumnDefinitions = network ? new ColumnDefinitions("*,*") : new ColumnDefinitions("1.15*,*,*");
        }

        if (this.FindControl<Control>("PassButton") is { } pass)
        {
            Grid.SetColumn(pass, 0);
        }

        if (this.FindControl<Control>("TerritoryButton") is { } territory)
        {
            Grid.SetColumn(territory, network ? 1 : 2);
        }

        if (this.FindControl<Grid>("MobileActionRow") is { } mobileRow)
        {
            mobileRow.ColumnDefinitions = network ? new ColumnDefinitions("*,*") : new ColumnDefinitions("1.15*,*,*");
        }

        if (this.FindControl<Control>("MobilePassButton") is { } mobilePass)
        {
            Grid.SetColumn(mobilePass, 0);
        }

        if (this.FindControl<Control>("MobileTerritoryButton") is { } mobileTerritory)
        {
            Grid.SetColumn(mobileTerritory, network ? 1 : 2);
        }

        foreach (var name in new[] { "UndoButton", "RedoButton", "MobileUndoButton", "MobileRedoButton" })
        {
            if (this.FindControl<Control>(name) is { } control)
            {
                control.IsVisible = !network;
            }
        }

        // «Подробности» — не AI-элемент: там разбор счёта, пленные и способ завершения.
        // Поэтому панель есть и в сети; скрываются только строки про уровень ИИ (списком выше).
        // Видимость самой панели держит окно подробностей, а не пересборка панели.
        if (_desktopDetails is not null && _detailsOverlay?.IsVisible != true)
        {
            _desktopDetails.IsVisible = false;
        }

        var opponentName = NetworkAvatars.NameOf(ViewModel.NetworkOpponentAvatarId);
        var opponent = $"Соперник: {NetworkAvatars.GlyphOf(ViewModel.NetworkOpponentAvatarId)} {opponentName} ({ViewModel.NetworkOpponentColorText}) · ты: {ViewModel.NetworkPlayerColorText}";
        if (_networkOpponentText is not null)
        {
            _networkOpponentText.IsVisible = network;
            if (network)
            {
                _networkOpponentText.Text = opponent;
            }
        }

        if (this.FindControl<TextBlock>("MobileOpponentSummary") is { } mobileSummary)
        {
            mobileSummary.IsVisible = network;
            if (network)
            {
                mobileSummary.Text = $"Ты: {ViewModel.NetworkPlayerColorText} · Соперник: {NetworkAvatars.GlyphOf(ViewModel.NetworkOpponentAvatarId)} {NetworkAvatars.NameOf(ViewModel.NetworkOpponentAvatarId)} ({ViewModel.NetworkOpponentColorText})";
            }
        }

        // Уровень/нейросеть — AI-элемент; в сети он скрыт, в ИИ видимость повторяет HasLevelHint.
        if (this.FindControl<TextBlock>("MobileLevelHintText") is { } levelHint)
        {
            levelHint.IsVisible = !network && ViewModel.HasLevelHint;
        }
    }

    /// <summary>Обновляет короткое состояние вида: строку состояния, шторку и строки партии.</summary>
    /// <remarks>
    /// Свёрнутая шторка телефона короткая: пока партия идёт — предварительный счёт, после итога —
    /// одна фраза итога и строка счёта. Пленные, разбор счёта, технические строки территории
    /// и камней и толкование терминов живут в развёрнутой шторке: на главном экране они
    /// превращались в стену текста после каждой партии (жалоба пользователя 2026-11-09).
    /// Пленные называются явно и отдельной строкой: под японской системой это очки, и путать
    /// их со «снято» нельзя. Мёртвые камни заключительной позиции называются отдельно:
    /// они тоже идут в пленные (правила вида спорта «го», пп. 1.10 и 1.12), но счётчик партии
    /// их не знает — их снимает подсчёт, а не ход.
    /// </remarks>
    private void RefreshSummary()
    {
        ApplyNetworkLayout();
        UpdateNetworkUi();
        UpdateColorDrawUi();

        // Строку о пленных собирает модель представления: она знает и счётчики партии,
        // и пометки мёртвых камней, которые тоже идут в пленные (правила, пп. 1.10 и 1.12).
        var prisoners = ViewModel.PrisonersLine;

        // Правило «что показывать» живёт в чистых функциях GameStatusLines, чтобы его проверяли
        // тесты: пока итога нет, приговор не называется. Шага согласования подсчёта больше нет —
        // мёртвые группы помечает перебор, а игрок правит пометки нажатием по доске (D-070).
        var verdict = ViewModel.HasOutcome;
        var unfinished = ViewModel.NeedsScoreConfirmation;
        var paused = ViewModel.IsGamePaused;
        var network = ViewModel.IsNetworkGame;

        // На паузе слова «кто ходит» ничего не объясняют: ход не принимается, и игрок обязан
        // видеть, что партия остановлена, а не думать, что интерфейс завис. После конца партии
        // шапка называет не способ завершения, а сам факт и победителя: иначе после закрытия
        // диалога итог было негде посмотреть (дефект 2 QA 2026-10-17).
        var gameType = network ? "Партия с другом" : "Партия с ИИ";
        var plainStatus = network
            ? (string.IsNullOrEmpty(ViewModel.NetworkTurnText)
                ? ViewModel.NetworkStatusText
                : $"{ViewModel.NetworkStatusText} · {ViewModel.NetworkTurnText}")
            : paused
                ? PausedHeadline
                : verdict
                    ? GameStatusLines.FinishedLine(verdict, ViewModel.Outcome)
                    : GameStatusLines.Headline(verdict, ViewModel.Status, ViewModel.ToMove);

        // После итога настольная строка состояния называет конец и победителя, а тип партии
        // не повторяет: соперник назван отдельной строкой. Пока партия идёт — наоборот.
        var status = verdict
            ? GameStatusLines.FinishedLine(verdict, ViewModel.Outcome)
            : $"{gameType} · {plainStatus}";

        // Шапка телефона после итога короткая — «Партия окончена»: итог одной фразой стоит
        // в свёрнутой шторке, и повторять его в обрезаемой строке незачем (жалоба 2026-11-09).
        var mobileStatus = GameStatusLines.MobileHeadline(verdict, unfinished, network, plainStatus);

        // Короткий итог для свёрнутой шторки: «Победили белые · сдача». Способ завершения
        // называет та же строка — отдельной строки «Завершена сдачей» на экране больше нет.
        var finalLine = GameStatusLines.FinalLine(verdict, unfinished, ViewModel.Outcome, ViewModel.Status);
        var second = network
            ? ViewModel.NetworkTurnText
            : paused
                ? PausedDetail
                : GameStatusLines.Detail(verdict, ViewModel.Outcome, ViewModel.MoveNumber);
        // Счёт предварительный, пока партия идёт: позиция недоиграна, и окончательным счётом
        // её называть нельзя (жалоба 2026-10-02). Недоигранный счёт закрытой партии — тоже
        // не окончательный: победитель не назван, и игроку предложено доиграть
        // (N2 отчёта QA 2026-10-17).
        var provisional = ViewModel.IsGameInProgress || unfinished;
        var score = GameStatusLines.ScoreLine(provisional, ViewModel.Score);
        var breakdown = ViewModel.ScoreBreakdown;
        var stats = GameStatusLines.StatsLine(
            ViewModel.LevelDescription,
            ViewModel.PlayerColor.ToLowerInvariant(),
            ViewModel.MoveNumber,
            ViewModel.Komi);
        var stone = GameStatusLines.ShowTurnStone(verdict);

        var finished = ViewModel.HasOutcome;

        // Верхняя полоса и карточки панели: тексты собирает модель, вид только подставляет.
        SetText(_turnPillText, ViewModel.TurnPillText);
        SetText(_turnEyebrowText, ViewModel.TurnEyebrowText);
        SetText(_turnNumberText, ViewModel.TurnNumberText);
        SetText(_turnLineText, ViewModel.TurnLineText);
        SetText(_topMetaText, ViewModel.TopMetaText);
        SetText(_blackScoreText, ViewModel.BlackScoreText);
        SetText(_whiteScoreText, ViewModel.WhiteScoreText);
        SetText(_gameMetaText, ViewModel.GameMetaText);
        SetText(_mobileStatusLine, ViewModel.MobileStatusLine);
        SetText(_mobileStatusSecondLine, ViewModel.MobileStatusSecondLine);
        SetVisible(_clockChip, !network && !finished);

        if (_turnPillBlack is not null)
        {
            _turnPillBlack.IsVisible = !finished && ViewModel.IsBlackTurn;
        }

        if (_turnPillWhite is not null)
        {
            _turnPillWhite.IsVisible = !finished && !ViewModel.IsBlackTurn;
        }

        if (_blackScoreRow is not null)
        {
            _blackScoreRow.Classes.Set("active", ViewModel.IsBlackTurnActive);
        }

        if (_whiteScoreRow is not null)
        {
            _whiteScoreRow.Classes.Set("active", ViewModel.IsWhiteTurnActive);
        }

        if (_mobileTurnText is not null)
        {
            // После конца партии шапка коротко сообщает, что партия окончена: победитель
            // назван одной фразой в свёрнутой шторке, а часы уходят. Длинная строка
            // обрезалась бы многоточием, и прежняя жалоба «итог наезжает на часы» вернулась бы
            // (дефект 2 QA 2026-10-17).
            _mobileTurnText.Text = mobileStatus;
            _mobileTurnText.IsVisible = true;
        }

        if (_mobileClock is not null)
        {
            // В сетевой партии часы ИИ не идут: единственный таймер — ход соперника.
            _mobileClock.IsVisible = !finished && !network;
        }

        if (_mobileMoveText is not null)
        {
            // Время партии идёт рядом с ходом: строка состояния — то место, куда игрок смотрит
            // за партией, и времени там самое место (на узком экране строка обрезается редко:
            // она последняя и без переноса).
            // В сети таймер хода уже стоит в шапке: второй строкой он только дублировался бы.
            _mobileMoveText.Text = ViewModel.IsNetworkGame
                ? "Сетевая партия"
                : ViewModel.IsGameStarted ? $"{second} · {ViewModel.ClockShortDisplay}" : second;
        }

        if (_mobileTurnBlack is not null)
        {
            _mobileTurnBlack.IsVisible = stone && !finished && IsBlackTurn();
        }

        if (_mobileTurnWhite is not null)
        {
            _mobileTurnWhite.IsVisible = stone && !finished && !IsBlackTurn();
        }

        // Экранный диктор камней не видит: имя и состояние доски — единственное, что он о ней
        // скажет. Меняются они там же, где строка состояния: оба отвечают на вопрос «что сейчас
        // на доске». Курсор клавиатуры приходит в состояние через OnBoardPropertyChanged.
        RefreshBoardAutomation();

        SetText(_desktopStatus, status);

        // «Партия окончена · Победили белые» отвечает на вопрос «что случилось», а способ
        // завершения — на «почему». Вторая строка живёт в «Подробностях»: на главном экране
        // она повторяла «Партия окончена» третьим куском (жалоба пользователя 2026-11-09).
        SetText(_desktopStatusReason, ViewModel.Status);
        SetVisible(_desktopStatusReason, verdict);

        SetText(_desktopScore, score);
        // Карточка итога в подробностях: объявление исхода словами и цветом. Игрок просил
        // вернуть его (жалоба 2026-10-11) — раньше итог жил только в закрываемом баннере.
        foreach (var (card, headlineName, detailName) in new[]
        {
            (_mobileResultCard, "MobileResultHeadline", "MobileResultDetail"),
            (_desktopResultCard, "DesktopResultHeadline", "DesktopResultDetail")
        })
        {
            if (card is null)
            {
                continue;
            }

            card.IsVisible = ViewModel.HasOutcome;

            foreach (var (tone, name) in new[]
            {
                (GameTone.Win, "result-win"),
                (GameTone.Loss, "result-loss"),
                (GameTone.Draw, "result-draw")
            })
            {
                card.Classes.Set(name, ViewModel.HasOutcome && tone == ViewModel.ResultTone);
            }

            SetText(card.FindControl<TextBlock>(headlineName), ViewModel.ResultHeadline);
            SetText(card.FindControl<TextBlock>(detailName), ViewModel.ResultDetail);
        }

        SetText(_desktopScoreJapanese, ViewModel.ScoreJapanese);
        SetText(_desktopScoreChinese, ViewModel.ScoreChinese);
        SetText(_desktopScoreDead, ViewModel.ScoreDeadGroups);
        SetText(_mobileScoreJapanese, ViewModel.ScoreJapanese);
        SetText(_mobileScoreChinese, ViewModel.ScoreChinese);
        SetText(_mobileScoreDead, ViewModel.ScoreDeadGroups);
        SetText(_desktopBreakdown, breakdown);
        SetText(_mobileBreakdown, breakdown);
        SetText(_desktopPrisoners, prisoners);
        SetText(_mobilePrisoners, prisoners);
        SetText(_desktopStats, stats);
        SetText(_mobileStats, stats);

        // Свёрнутая шторка телефона: после итога — одна короткая фраза и строка счёта,
        // пока партия идёт — строка предварительного счёта. Пленные, разбор и толкование
        // терминов стоят только в «Подробностях» (жалоба пользователя 2026-11-09).
        SetText(_sheetSummary, verdict ? finalLine : score);
        SetText(_sheetSummaryDetails, verdict ? score : string.Empty);
        SetVisible(_sheetSummaryDetails, verdict);

        // Технические строки — только в «Подробностях»: на главном экране они превращались
        // в стену текста после партии. Признак тот же — «есть что сказать».
        SetVisible(_desktopBreakdown, breakdown.Length > 0);
        SetVisible(_mobileBreakdown, breakdown.Length > 0);
        SetVisible(_desktopPrisoners, prisoners.Length > 0);
        SetVisible(_mobilePrisoners, prisoners.Length > 0);

        // После итога на главном экране не остаётся мёртвых кнопок хода: пас и разметка
        // уходят, вместо них — одно действие (новая партия или выход из сети). В сети
        // «Отменить»/«Вернуть» скрыты всегда: ходы подтверждает хозяин комнаты.
        if (_desktopPause is not null)
        {
            _desktopPause.IsVisible = !network && !finished;
        }

        if (this.FindControl<Button>("DesktopAbortButton") is { } desktopAbort)
        {
            desktopAbort.IsVisible = !network && !finished;
        }

        foreach (var (name, networkOnlyTurn) in new[]
        {
            ("PassButton", false),
            ("UndoButton", true),
            ("RedoButton", true),
            ("TerritoryButton", false),
            ("MobilePassButton", false),
            ("MobileUndoButton", true),
            ("MobileRedoButton", true),
            ("MobileTerritoryButton", false)
        })
        {
            if (this.FindControl<Control>(name) is { } control)
            {
                control.IsVisible = !finished && !(networkOnlyTurn && network);
            }
        }

        if (_mobileActionRow is not null)
        {
            _mobileActionRow.IsVisible = !finished;
        }

        if (_mobilePostGameRow is not null)
        {
            _mobilePostGameRow.IsVisible = finished;
        }

        if (_mobilePostGameNewGame is not null)
        {
            _mobilePostGameNewGame.IsVisible = finished && !network;
        }

        if (_mobilePostGameLeave is not null)
        {
            _mobilePostGameLeave.IsVisible = finished && network;
        }

        // Разметка территории после итога доступна из «Подробностей»: с главного экрана
        // переключатель ушёл вместе с рядом действий.
        if (_mobileDetailsTerritory is not null)
        {
            _mobileDetailsTerritory.IsVisible = finished;
        }

        if (_desktopDetailsTerritory is not null)
        {
            _desktopDetailsTerritory.IsVisible = finished;
        }

        // До первого хода кнопка называется «Начать партию»: партия ждёт игрока, а не идёт.
        // Видимая «Новая партия» нужна после итога — как путь, когда карточка итога закрыта.
        SetText(_desktopNewGame, NewGameLabel);
        SetText(_menuNewGameText, NewGameLabel);
        if (_desktopNewGame is not null)
        {
            _desktopNewGame.IsVisible = finished && !network;
        }

        if (this.FindControl<Button>("MenuNewGameButton") is { } menuNewGame)
        {
            menuNewGame.IsVisible = !network && ViewModel.IsGameStarted;
        }

        SetText(_desktopLevelHint, ViewModel.LevelHint);

        // Часы обновляются здесь же: смена состояния партии меняет и строку времени, и подпись
        // кнопки. Тиканье (раз в секунду) идёт отдельным путём и панель целиком не пересобирает.
        RefreshClock();

        RefreshDeadMarks();
        RefreshOutcomeHighlight();

        // Баннер итога пересобирается вместе с панелью: строки карточки те же, что у строки
        // состояния, и отдельного пути обновления у них нет.
        _resultBanner?.Refresh();
    }

    /// <summary>Подсвечивает доску цветом итога: выигрыш, проигрыш или ничья.</summary>
    /// <remarks>
    /// Рамку по краю доски рисует рендерер, а решение «выиграл или проиграл» принимает модель
    /// представления: отрисовка не знает ни про счёт, ни про цвет игрока.
    /// </remarks>
    private void RefreshOutcomeHighlight()
    {
        if (_boardControl is null)
        {
            return;
        }

        _boardControl.Outcome = ViewModel.ResultTone switch
        {
            GameTone.Win => BoardOutcome.Win,
            GameTone.Loss => BoardOutcome.Loss,
            GameTone.Draw => BoardOutcome.Draw,
            _ => BoardOutcome.None
        };
    }

    /// <summary>Ставит текст, если элемент нашёлся в разметке.</summary>
    /// <param name="target">Элемент или <c>null</c>, если его нет в этой раскладке.</param>
    /// <param name="text">Новый текст.</param>
    private static void SetText(TextBlock? target, string? text)
    {
        if (target is not null)
        {
            target.Text = text ?? string.Empty;
        }
    }

    /// <summary>Ставит подпись кнопки, если она нашлась в разметке.</summary>
    /// <param name="target">Кнопка или <c>null</c>, если её нет в этой раскладке.</param>
    /// <param name="text">Новая подпись.</param>
    private static void SetText(Button? target, string text)
    {
        if (target is not null)
        {
            target.Content = text;
        }
    }

    /// <summary>Показывает или прячет элемент панели.</summary>
    /// <param name="target">Элемент или <c>null</c>, если его нет в этой раскладке.</param>
    /// <param name="visible">Показывать ли элемент.</param>
    /// <remarks>
    /// Отдельный помощник, а не привязка: строки заполняет код вида, и признак видимости
    /// у них тот же, что у текста, — «есть что сказать».
    /// </remarks>
    private static void SetVisible(Control? target, bool visible)
    {
        if (target is not null)
        {
            target.IsVisible = visible;
        }
    }

    /// <summary>Показывает на доске пометки мёртвых камней.</summary>
    /// <remarks>
    /// Список берётся у модели представления, но перерисовка заказывается по счётчику изменений
    /// (<c>DeadRevision</c>): тот же экземпляр списка мог измениться внутри, и подписка на свойство
    /// этого не заметила бы.
    /// </remarks>
    private void RefreshDeadMarks()
    {
        if (_boardControl is null)
        {
            return;
        }

        // Крестики — часть разметки подсчёта, а не постоянная картинка: без включённой разметки
        // доска обязана оставаться чистой, иначе игрок видит пометки, которых не просил
        // (замечание пользователя 2026-10-03: «показывать мёртвые группы только по кнопке
        // территория»). Знаки территории ведёт сама модель: Territory = null без разметки.
        _boardControl.DeadPoints = ViewModel.HasTerritory && ViewModel.DeadPoints.Count > 0
            ? ViewModel.DeadPoints
            : null;
        _boardControl.InvalidateVisual();
    }

    /// <summary>Ходят ли чёрные.</summary>
    /// <returns><c>true</c>, если очередь чёрных.</returns>
    /// <remarks>
    /// Признак типизированный и живёт в модели представления: сравнивать локализованную подпись
    /// очереди в виде нельзя — при смене языка или формулировки вид ошибался бы молча.
    /// </remarks>
    private bool IsBlackTurn() => ViewModel.IsBlackTurn;

    /// <summary>Применяет выбор кнопки «Сохранить» и убирает экран настроек.</summary>
    /// <param name="sender">Вид настроек.</param>
    /// <param name="e">Событие согласия.</param>
    /// <remarks>
    /// Два разных входа — две разные судьбы партии. Из меню «Новая партия» сохранение начинает
    /// партию с выбранными настройками (первый ход соперника считается в фоне). Обычный вход
    /// (раздел «Настройки») партию не пересоздаёт, если не изменились её свойства: уровень AI
    /// начинает играть со следующего хода соперника, а новый размер доски, цвет или коми
    /// начинают новую партию — иначе панель и экран настроек снова разошлись бы (жалоба 2026-10-03).
    /// </remarks>
    private void OnSettingsAccepted(object? sender, EventArgs e)
    {
        if (_settingsView is null)
        {
            return;
        }

        var chosen = _settingsView.Selected;

        // Звук — выбор игрока: он живёт в настройках, а решает о звуке обвязка звука.
        StoneSoundPlayer.SoundEnabled = chosen.SoundEnabled;

        if (_startGameAfterSettings)
        {
            // «Новая партия» из меню: партия начинается сразу, первый ход соперника — в фоне,
            // иначе окно замирало бы на время поиска, а анимация хода не была бы видна.
            _ = ViewTasks.RunAsync(() => ViewModel.ApplySettingsAsync(chosen), _log, "Новая партия по настройкам");
        }
        else
        {
            // Обычный вход: модель сама решает, продолжать партию или начать новую.
            _ = ViewTasks.RunAsync(() => ViewModel.ApplyChosenSettingsAsync(chosen), _log, "Применение настроек");
        }

        // Неудачная запись настроек не мешает играть: значения уже применены к партии,
        // но причину отказа игрок обязан увидеть, иначе после перезапуска выбор пропадёт
        // без объяснения (G1#2).
        SaveChosenSettings(chosen);

        HideSettings();
    }

    /// <summary>Сохраняет выбранные настройки и показывает игроку причину отказа записи.</summary>
    /// <param name="chosen">Выбранные настройки партии.</param>
    /// <returns><c>true</c>, если файл настроек записан.</returns>
    internal bool SaveChosenSettings(AppSettings chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);

        var saved = SaveSettings(chosen);

        if (saved.IsSuccess)
        {
            return true;
        }

        var reason = saved.Error ?? "Не удалось сохранить настройки.";
        ViewLogMessages.SettingsSaveFailed(_log, reason);
        ShowHint(reason);

        return false;
    }

    /// <summary>Закрывает настройки кнопкой «Отмена»: выбор не применяется.</summary>
    /// <param name="sender">Вид настроек.</param>
    /// <param name="e">Событие отказа.</param>
    /// <remarks>
    /// Правило подсчёта и звук действуют сразу, пока экран открыт, поэтому «Отмена» возвращает
    /// их по снимку, снятому при открытии: ни партия, ни файл настроек не меняются
    /// (жалоба пользователя 2026-10-03 «не хватает кнопки отмена»).
    /// </remarks>
    private void OnSettingsCancelled(object? sender, EventArgs e) => CancelSettings();

    /// <summary>Возвращает партию, звук и тему к снимку на входе и закрывает настройки.</summary>
    private void CancelSettings()
    {
        ViewModel.ScoringRule = _settingsOnOpen.ToScoringRule();
        StoneSoundPlayer.SoundEnabled = _settingsOnOpen.SoundEnabled;

        // Тема применяется сразу и пишется в файл оболочкой: откатываем тем же путём, которым
        // её меняли, — через SelectTheme, иначе после «Отмены» остался бы новый скин и файл.
        if (_shell is not null && _settingsThemeOnOpen is not null)
        {
            _shell.SelectTheme(_settingsThemeOnOpen);
        }

        HideSettings();
    }

    /// <summary>Прячет панель настроек.</summary>
    /// <remarks>
    /// О закрытии сообщается оболочке: на телефоне настройки — раздел нижней навигации,
    /// и подсветка должна вернуться к партии. Решение «начать партию после настроек» снимается
    /// вместе с экраном: переход в другой раздел не должен оставлять его в силе.
    /// </remarks>
    private void HideSettings()
    {
        _startGameAfterSettings = false;
        _settingsThemeOnOpen = null;

        if (_overlay is not null)
        {
            SetConfirmBackgroundEnabled(true);
            _settingsFocus.Hide(_overlay);
        }
    }

    /// <summary>Обновляет вид, когда модель сообщает об изменении.</summary>
    /// <param name="sender">Модель представления.</param>
    /// <param name="e">Имя изменившегося свойства.</param>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Тиканье часов: обновляется только строка времени. Панель целиком по таймеру
        // не пересобирается — иначе каждую секунду переписывались бы все строки состояния.
        if (e.PropertyName is nameof(MainViewModel.ClockDisplay) or nameof(MainViewModel.ClockShortDisplay))
        {
            RefreshClock();
            return;
        }

        if (e.PropertyName == nameof(MainViewModel.MoveRevision))
        {
            _boardControl?.Animate(ViewModel.LastMove, ViewModel.LastCaptured, ViewModel.LastCapturedColor);

            // Звук — там же, где анимация: он её сопровождает, а не живёт отдельно.
            // Серийный номер меняется только настоящим ходом, а не отменой или загрузкой SGF.
            _ = StoneSoundPlayer.Shared.OnMove(ViewModel.MoveNumber, ViewModel.LastCaptured);
            RefreshSummary();
            return;
        }

        // Отказ соперника сделать ход (отказ нейросети и т. п.): игрок видит причину
        // подсказкой, а не зависшую партию на ходе соперника (G1#1/G3#3).
        if (e.PropertyName == nameof(MainViewModel.AiErrorMessage))
        {
            if (ViewModel.AiErrorMessage is { Length: > 0 } aiError)
            {
                ShowHint(aiError);
            }

            return;
        }

        // Пометки мёртвых камней: список может остаться тем же объектом, поэтому доска
        // перерисовывается и по счётчику изменений, и по самому списку. Вместе с пометками
        // меняется и счёт: мёртвые камни идут в пленные.
        if (e.PropertyName is nameof(MainViewModel.DeadPoints)
            or nameof(MainViewModel.DeadRevision))
        {
            RefreshDeadMarks();
            RefreshSummary();
            return;
        }

        // Сетевые сообщения, баннер обрыва и терминальный итог: обновляются сразу, не дожидаясь
        // полной пересборки панели (сообщение живёт пару секунд).
        if (IsPanelProperty(e.PropertyName, NetworkUiProperties))
        {
            RefreshSummary();
            return;
        }

        // Состояние, счёт, очередь хода и подписи кнопок: всё это показывает одной панелью
        // RefreshSummary, поэтому список один — раньше он был разбит на два и один и тот же
        // вызов стоял в двух ветках.
        if (IsPanelProperty(e.PropertyName, PanelProperties))
        {
            RefreshSummary();
        }
    }

    /// <summary>Обновляет состояние доски, когда меняется её курсор клавиатуры.</summary>
    /// <param name="sender">Элемент доски.</param>
    /// <param name="e">Изменившееся свойство элемента.</param>
    /// <remarks>
    /// Курсор двигается стрелками в самом элементе, без участия модели; диктору координату
    /// и состояние точки называет вид через <c>AutomationProperties.ItemStatus</c>.
    /// </remarks>
    private void OnBoardPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == BoardControl.CursorPointProperty)
        {
            RefreshBoardAutomation();
        }
    }

    /// <summary>Обновляет имя и состояние доски для экранного диктора.</summary>
    /// <remarks>
    /// Камни диктор не читает, поэтому имя называет размер и очередь хода, а состояние —
    /// координату курсора клавиатуры и то, что стоит в этой точке: пусто, чёрный или белый камень.
    /// Тексты на русском и обновляются при каждом сдвиге курсора, ходе и смене состояния партии.
    /// </remarks>
    private void RefreshBoardAutomation()
    {
        if (_boardControl is null)
        {
            return;
        }

        var board = ViewModel.Board;

        AutomationProperties.SetName(
            _boardControl,
            GameStatusLines.BoardName(board.Size.Value, ViewModel.HasOutcome, ViewModel.IsGamePaused, ViewModel.ToMove));

        // Курсор сбрасывается и при смене размера доски; проверка границ здесь — защита
        // от рассинхрона на секунду, пока привязка не донесла новую позицию до элемента.
        if (_boardControl.CursorPoint is { } point && point.X < board.Size.Value && point.Y < board.Size.Value)
        {
            var label = BoardCoordinates.Label(point, board.Size);
            var stone = board.At(point);
            var state = stone == StoneColor.Black
                ? "чёрный камень"
                : stone == StoneColor.White
                    ? "белый камень"
                    : "пустая точка";

            AutomationProperties.SetItemStatus(_boardControl, $"Курсор: {label}, {state}");
        }
        else
        {
            AutomationProperties.SetItemStatus(_boardControl, "Курсор не выбран");
        }
    }

    /// <summary>Свойства, после которых панель пересобирается целиком.</summary>
    /// <remarks>
    /// Список задан статически и сверяется с моделью тестом: свойство, забытое здесь, — это
    /// застывшая надпись на экране (регрессия «панель показывает старый текст»).
    /// </remarks>
    internal static readonly string[] PanelProperties =
    [
        nameof(MainViewModel.ToMove), nameof(MainViewModel.Status), nameof(MainViewModel.Score),
        nameof(MainViewModel.Outcome), nameof(MainViewModel.MoveNumber), nameof(MainViewModel.CapturedBlack),
        nameof(MainViewModel.CapturedWhite), nameof(MainViewModel.Komi), nameof(MainViewModel.Board),
        nameof(MainViewModel.IsGameStarted), nameof(MainViewModel.IsGameRunning), nameof(MainViewModel.IsGamePaused),
            nameof(MainViewModel.IsFirstMove), nameof(MainViewModel.IsNetworkGame), nameof(MainViewModel.IsNetworkHost),
            nameof(MainViewModel.IsNetworkMyTurn), nameof(MainViewModel.IsNetworkConnected), nameof(MainViewModel.CanLeaveNetwork),
            nameof(MainViewModel.NetworkStatusText), nameof(MainViewModel.NetworkTurnText),
            nameof(MainViewModel.NetworkOpponentAvatarId), nameof(MainViewModel.CanStartNewGame),
            nameof(MainViewModel.CanChangeGameSettings), nameof(MainViewModel.LevelDescription),
            nameof(MainViewModel.HasLevelHint), nameof(MainViewModel.TurnPillText), nameof(MainViewModel.TurnNumberText),
            nameof(MainViewModel.TurnHeadline), nameof(MainViewModel.TurnEyebrowText), nameof(MainViewModel.TurnLineText),
            nameof(MainViewModel.BlackScoreText), nameof(MainViewModel.WhiteScoreText),
            nameof(MainViewModel.IsBlackTurnActive), nameof(MainViewModel.IsWhiteTurnActive),
            nameof(MainViewModel.GameMetaText), nameof(MainViewModel.TopMetaText),
            nameof(MainViewModel.MobileStatusLine), nameof(MainViewModel.MobileStatusSecondLine)
    ];

    /// <summary>Свойства сетевых сообщений и баннеров: показываются сразу, без пересборки панели.</summary>
    internal static readonly string[] NetworkUiProperties =
    [
        nameof(MainViewModel.IsNetworkNoticeVisible), nameof(MainViewModel.NetworkNoticeText),
        nameof(MainViewModel.IsNetworkTimerWarningVisible), nameof(MainViewModel.NetworkTimerWarningText),
        nameof(MainViewModel.IsNetworkTimerUrgent), nameof(MainViewModel.IsNetworkDisconnected),
        nameof(MainViewModel.NetworkReconnectSecondsLeft), nameof(MainViewModel.IsNetworkTerminal),
        nameof(MainViewModel.NetworkBannerTitle), nameof(MainViewModel.NetworkBannerText),
        nameof(MainViewModel.NetworkBannerLeaveText), nameof(MainViewModel.IsNetworkBannerVisible),
        nameof(MainViewModel.IsNetworkBannerCanWait),
        nameof(MainViewModel.IsColorDrawActive), nameof(MainViewModel.ColorDrawStateText),
        nameof(MainViewModel.ColorDrawSecondsLeft), nameof(MainViewModel.ColorDrawShowGuess),
        nameof(MainViewModel.ColorDrawShowChoice), nameof(MainViewModel.ColorDrawTitle)
    ];

    /// <summary>Входит ли изменившееся свойство в список.</summary>
    /// <param name="propertyName">Имя свойства из уведомления; <c>null</c> — уведомление обо всех.</param>
    /// <param name="names">Список имён.</param>
    /// <returns><c>true</c>, если свойство в списке или имя не названо.</returns>
    /// <remarks>
    /// Имя <c>null</c> считается совпадением: так модель сообщает «изменилось всё», и панель
    /// обязана пересобраться.
    /// </remarks>
    private static bool IsPanelProperty(string? propertyName, string[] names) =>
        propertyName is null || Array.IndexOf(names, propertyName) >= 0;

    /// <summary>Подписывает кнопку на обработчик.</summary>
    /// <param name="name">Имя кнопки.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void WireButton(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click += handler;
        }
    }

    /// <summary>Открывает или закрывает окно подробностей по переключателю «Подробности».</summary>
    /// <param name="sender">Переключатель «Подробности».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnDetailsToggleClick(object? sender, RoutedEventArgs e)
    {
        if (_desktopDetailsButton?.IsChecked == true)
        {
            ShowDetails();
        }
        else
        {
            HideDetails();
        }
    }

    /// <summary>Кнопка «Подробности» в шапке телефона открывает окно подробностей.</summary>
    /// <param name="sender">Кнопка шапки.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMobileDetailsClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        ShowDetails();
    }

    /// <summary>Закрывает окно подробностей: крестик и кнопка «Закрыть».</summary>
    /// <param name="sender">Кнопка закрытия.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnDetailsCloseClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        HideDetails();
    }

    /// <summary>Кнопка «Настройки» в шапке партии открывает модальное окно настроек.</summary>
    /// <param name="sender">Кнопка шапки.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSettingsModalClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        ShowSettingsModal();
    }

    /// <summary>Крестик в заголовке настроек закрывает окно без сохранения.</summary>
    /// <param name="sender">Кнопка закрытия.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSettingsCloseClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        CancelSettings();
    }

    /// <summary>Обрабатывает щелчок по доске.</summary>
    /// <param name="sender">Доска.</param>
    /// <param name="e">Точка хода.</param>
    /// <remarks>
    /// <para>
    /// Партия окончена — щелчок не играет ход и ничего не помечает: мёртвые группы определяет
    /// программа, а не игрок (жалоба пользователя 2026-10-10: «нажмёшь на свои — свои помечаются,
    /// чужие — чужие… это подтасовка фактов»). Игроку показывается строка, почему щелчок молчит:
    /// молчание доски выглядит как поломка.
    /// </para>
    /// <para>
    /// Кнопка мыши значения не имеет: правой кнопкой раньше правили пометки мёртвых, и это был
    /// тот же спорный счёт — теперь у пометок один источник, перебор.
    /// </para>
    /// </remarks>
    private void OnMoveRequested(object? sender, MoveRequestedEventArgs e)
    {
        if (ViewModel.HasOutcome)
        {
            // Партия окончена: щелчок по доске молчит, но объяснять это игроку не нужно — текст
            // «мёртвые группы определила программа» вводил в заблуждение (жалоба 2026-10-11).
            // Итог и подсчёт видны в шторке «Подробности».
            return;
        }

        if (ViewModel.IsGamePaused)
        {
            // Ход на паузе не играется: игрок должен увидеть, почему доска не отвечает,
            // а не решить, что приложение сломалось.
            ShowHint(PausedHint);
            return;
        }

        _ = ViewTasks.RunAsync(() => HandleMoveRequestedAsync(e), _log, "Ход по доске");
    }

    /// <summary>Обрабатывает щелчок по доске: первый щелчок может начать партию.</summary>
    /// <param name="e">Запрошенная точка.</param>
    private async Task HandleMoveRequestedAsync(MoveRequestedEventArgs e)
    {
        if (!ViewModel.IsGameStarted)
        {
            // Кнопки «Начать партию» больше нет: первое касание доски начинает и партию
            // (для белых это даёт ИИ сделать первый ход), и отсчёт времени.
            await ViewModel.StartGameAsync().ConfigureAwait(true);
            if (!ViewModel.CanPlayMove)
            {
                return;
            }
        }

        _ = await ViewModel.PlayMoveAsync(e.Point).ConfigureAwait(true);
    }

    /// <summary>Передаёт ход и говорит, что пас произошёл.</summary>
    /// <param name="sender">Кнопка «Пас».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Раньше пас проходил молча: на экране не менялось ничего, кроме ответа соперника,
    /// и игрок не понимал, случилось ли что-то (находка QA L5). Строка сообщения называет
    /// и сам факт паса, и то, как теперь закончить партию — правила двух пасов новичку
    /// неизвестны, а ИИ пасовать не обязан.
    /// </remarks>
    private void OnPassClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        _ = ViewTasks.RunAsync(PassAsync, _log, "Пас");
    }

    /// <summary>Играет пас игрока и показывает сообщение о нём.</summary>
    /// <returns>Задача передачи хода.</returns>
    private async Task PassAsync()
    {
        if (await ViewModel.PassAsync().ConfigureAwait(true))
        {
            ShowHint(ViewModel.IsNetworkGame ? NetworkPassHint : PassHint);
        }
    }

    /// <summary>Сообщение о пасе: что произошло и где закончить партию.</summary>
    internal const string PassHint =
        "Вы пропустили ход. Партия закончится, если оба пропустят; сейчас её можно закончить в меню — «Закончить партию».";

    /// <summary>Сообщение о пасе в сетевой партии: строки «Закончить партию» в сетевом меню нет.</summary>
    internal const string NetworkPassHint =
        "Вы пропустили ход. В сетевой партии сдаться или выйти можно из меню.";

    /// <summary>Отменяет последний ход игрока вместе с ответом AI.</summary>
    /// <param name="sender">Кнопка «Отменить».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Отмена возвращает очередь игроку, снимая и его ход, и ответ соперника. Молча это делать
    /// нельзя: игрок видел, как исчезли два камня, и не понимал почему (находка QA L6).
    /// </remarks>
    private void OnUndoClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        if (ViewModel.Undo())
        {
            ShowHint(UndoHint);
        }
    }

    /// <summary>Сообщение об отмене: отменены оба хода, и их можно вернуть.</summary>
    internal const string UndoHint = "Отменены ваш ход и ответ соперника. «Вернуть» вернёт оба.";

    /// <summary>Возвращает отменённый ход.</summary>
    /// <param name="sender">Кнопка «Вернуть».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnRedoClick(object? sender, RoutedEventArgs e) => ViewModel.Redo();

    /// <summary>Начинает партию заново: новая позиция и часы с нуля.</summary>
    /// <param name="sender">Кнопка «Начать партию» / «Новая партия».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>Путь фоновый: первый ход соперника считается, пока окно остаётся живым.</remarks>
    private void OnNewGameClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(ViewModel.StartGameAsync, _log, "Новая партия");

    /// <summary>Останавливает партию или снимает паузу — одна кнопка на два состояния.</summary>
    /// <param name="sender">Кнопка «Пауза» / «Дальше».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Подпись кнопки ставит вид по состоянию партии, а действие выбирается здесь: пауза
    /// мгновенная, а продолжение может потребовать хода соперника — его считает фоновая версия.
    /// </remarks>
    private void OnMenuPauseResumeClick(object? sender, RoutedEventArgs e)
    {
        OnPauseResumeClick(sender, e);
        CloseMenu();
    }

    private void OnPauseResumeClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.CanResumeClock)
        {
            _ = ViewTasks.RunAsync(ViewModel.ResumeGameAsync, _log, "Продолжение партии");

            return;
        }

        ViewModel.PauseGame();
    }

    /// <summary>Спрашивает подтверждение отмены партии.</summary>
    /// <param name="sender">Кнопка «Отменить партию».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Партию здесь никто не трогает: кнопка только открывает вопрос, «Отмена» в котором
    /// возвращает к партии, а «Отменить партию» — единственный путь к отмене. Раньше нажатие
    /// обнуляло доску сразу (дефект 1 QA 2026-10-17).
    /// </remarks>
    private void OnAbortGameClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        ShowAbortConfirm();
    }

    /// <summary>Отменяет партию после подтверждения.</summary>
    /// <param name="sender">Кнопка «Отменить партию» в подтверждении.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnAbortConfirmClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        HideAbortConfirm();
        _ = ViewTasks.RunAsync(ViewModel.AbortGameAsync, _log, "Отмена партии");
    }

    /// <summary>Отказывается от отмены: партия остаётся как была.</summary>
    /// <param name="sender">Кнопка «Отмена» в подтверждении.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnAbortCancelClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        HideAbortConfirm();
    }

    /// <summary>Меню: спрашивает подтверждение конца партии.</summary>
    /// <param name="sender">Строка «Закончить партию» в меню.</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Шторка закрывается до вопроса: иначе меню висело бы поверх подтверждения, и «Отмена»
    /// в нём возвращала бы не к партии, а к той же шторке.
    /// </remarks>
    private void OnMenuFinishClick(object? sender, RoutedEventArgs e)
    {
        CloseMenu();
        _ = sender;
        _ = e;

        ShowFinishConfirm();
    }

    /// <summary>Завершает партию после подтверждения и показывает итог.</summary>
    /// <param name="sender">Кнопка «Закончить партию» в подтверждении.</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Счёт и победителя называет модель: вид только закрывает вопрос и сообщает, что партия
    /// окончена. Итог появляется сам — баннер итога и карточка в панели читают состояние партии.
    /// </remarks>
    private void OnFinishConfirmClick(object? sender, RoutedEventArgs e)
    {
        HideFinishConfirm();
        _ = sender;
        _ = e;

        if (ViewModel.FinishGame())
        {
            // Явно недоигранную позицию партия закрывает, но счёт не принимает: победитель
            // не назван, и игроку предлагается доиграть (N2 отчёта QA 2026-10-17).
            ShowHint(ViewModel.NeedsScoreConfirmation
                ? "Партия недоиграна: счёт не принят. Доиграйте партию или начните новую."
                : "Партия окончена: счёт подсчитан. Начать новую — «Новая партия».");
        }
    }

    /// <summary>Отказывается заканчивать партию: она продолжается.</summary>
    /// <param name="sender">Кнопка «Отмена» в подтверждении.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnFinishCancelClick(object? sender, RoutedEventArgs e)
    {
        HideFinishConfirm();
        _ = sender;
        _ = e;
    }

    /// <summary>Показывает настройки: окно на настольной раскладке или экран на телефоне.</summary>
    /// <param name="sender">Пункт меню или кнопка, открывшая настройки.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSettingsClick(object? sender, RoutedEventArgs e) => ShowSettings();

    /// <summary>Меню: сразу начинает новую партию по текущим настройкам.</summary>
    /// <param name="sender">Кнопка «Начать партию» в меню.</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// «Новая партия» начинает игру, а не открывает настройки: игрок нажал именно «начать»,
    /// и лишний экран только сбивал (N6 отчёта QA 2026-10-17). Прежний порядок — «Готово»
    /// в настройках — остаётся у строки «Настройка партии»; там настройки и ждут.
    /// </remarks>
    private void OnMenuNewGameClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        CloseMenu();
        _ = ViewTasks.RunAsync(ViewModel.StartNewGameAsync, _log, "Новая партия из меню");
        ShowHint("Начата новая партия.");
    }

    /// <summary>Меню: спрашивает подтверждение отмены тем же путём, что кнопка панели.</summary>
    /// <param name="sender">Кнопка «Отменить партию» в меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMenuAbortClick(object? sender, RoutedEventArgs e)
    {
        CloseMenu();
        OnAbortGameClick(sender, e);
    }

    /// <summary>Показывает нигири-розыгрыш: вопрос гостю, результат и выбор цвета победителем.</summary>
    private void UpdateColorDrawUi()
    {
        if (_colorDrawOverlay is null)
        {
            return;
        }

        var active = ViewModel.IsColorDrawActive;
        _colorDrawOverlay.IsVisible = active;

        if (!active)
        {
            return;
        }

        if (_colorDrawTitle is not null)
        {
            _colorDrawTitle.Text = ViewModel.ColorDrawTitle;
        }

        if (_colorDrawState is not null)
        {
            _colorDrawState.Text = ViewModel.ColorDrawStateText;
        }

        if (_colorDrawSeconds is not null)
        {
            var seconds = ViewModel.ColorDrawSecondsLeft;
            _colorDrawSeconds.IsVisible = seconds > 0;
            _colorDrawSeconds.Text = seconds > 0 ? $"{seconds} с" : string.Empty;
        }

        if (_colorDrawGuessRow is not null)
        {
            _colorDrawGuessRow.IsVisible = ViewModel.ColorDrawShowGuess;
        }

        if (_colorDrawChoiceRow is not null)
        {
            _colorDrawChoiceRow.IsVisible = ViewModel.ColorDrawShowChoice;
        }
    }

    /// <summary>Гость выбрал «Нечет».</summary>
    private void OnColorDrawOddClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _ = ViewTasks.RunAsync(() => ViewModel.GuessColorDrawAsync(odd: true), _log, "Розыгрыш цвета");
    }

    /// <summary>Гость выбрал «Чёт».</summary>
    private void OnColorDrawEvenClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _ = ViewTasks.RunAsync(() => ViewModel.GuessColorDrawAsync(odd: false), _log, "Розыгрыш цвета");
    }

    /// <summary>Победитель выбрал чёрные.</summary>
    private void OnColorDrawBlackClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _ = ViewTasks.RunAsync(
            () => ViewModel.ChooseColorDrawColorAsync(GoEngine.Core.StoneColor.Black),
            _log,
            "Выбор цвета");
    }

    /// <summary>Победитель выбрал белые.</summary>
    private void OnColorDrawWhiteClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _ = ViewTasks.RunAsync(
            () => ViewModel.ChooseColorDrawColorAsync(GoEngine.Core.StoneColor.White),
            _log,
            "Выбор цвета");
    }

    /// <summary>Показывает сетевые сообщения, баннер обрыва и терминальный итог.</summary>
    /// <remarks>
    /// Всё живёт оверлеями поверх вида: шапка и панель на 360 dp не меняют высоту и не наезжают
    /// друг на друга, а доска в терминальном состоянии закрыта затемнением и не выглядит живой.
    /// </remarks>
    private void UpdateNetworkUi()
    {
        var network = ViewModel.IsNetworkGame;
        var warning = network && ViewModel.IsNetworkTimerWarningVisible;
        var notice = network && ViewModel.IsNetworkNoticeVisible;

        if (_desktopClock is not null)
        {
            // В сети время партии не считается: на экране один таймер — ход соперника (R-010).
            _desktopClock.IsVisible = !network;
        }

        SetVisible(_clockChip, !network && !ViewModel.HasOutcome);

        var noticeText = warning ? ViewModel.NetworkTimerWarningText : ViewModel.NetworkNoticeText;
        var urgent = network && ViewModel.IsNetworkTimerUrgent;

        foreach (var pill in new[] { _networkNoticePill, _mobileNetworkNoticePill })
        {
            if (pill is null)
            {
                continue;
            }

            pill.IsVisible = warning || notice;
            pill.Classes.Set("network-urgent", urgent);
        }

        if (_networkNoticeText is not null)
        {
            _networkNoticeText.Text = noticeText;
        }

        if (_mobileNetworkNoticeText is not null)
        {
            _mobileNetworkNoticeText.Text = noticeText;
        }

        if (_networkStateOverlay is not null)
        {
            _networkStateOverlay.IsVisible = network && ViewModel.IsNetworkBannerVisible;

            if (_networkStateOverlay.IsVisible)
            {
                if (_networkStateTitle is not null)
                {
                    _networkStateTitle.Text = ViewModel.NetworkBannerTitle;
                }

                if (_networkStateText is not null)
                {
                    _networkStateText.Text = ViewModel.NetworkBannerText;
                }

                if (_networkStateLeave is not null)
                {
                    _networkStateLeave.Content = ViewModel.NetworkBannerLeaveText;
                }

                if (_networkStateWait is not null)
                {
                    _networkStateWait.IsVisible = ViewModel.IsNetworkBannerCanWait;
                }
            }
        }
    }

    /// <summary>«Остаться»: отложить баннер обрыва и продолжать ждать соперника.</summary>
    private void OnNetworkStateWaitClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        ViewModel.DismissNetworkBanner();
    }

    /// <summary>«Выйти/В меню»: закрыть сетевую партию и, если итог терминальный, уйти на главную.</summary>
    private void OnNetworkStateLeaveClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        var returnHome = ViewModel.IsNetworkTerminal;
        _ = ViewTasks.RunAsync(() => LeaveNetworkAsync(returnHome), _log, "Выход из сети");
    }

    /// <summary>Выходит из сети; после терминального итога возвращает на главный экран.</summary>
    private async Task LeaveNetworkAsync(bool returnHome)
    {
        try
        {
            await ViewModel.LeaveNetworkGameAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            // Выход из сети не должен оставлять игрока на терминальном экране: ошибку в лог,
            // а на главную уходим всё равно (m1 ревью P4 — тот же класс, что висящий старт).
            AppLogMessages.NetworkError(
                AppLog.For<BoardView>(),
                GoEngine.Multiplayer.LanErrorCodes.Stalled,
                $"Не удалось выйти из сетевой игры: {exception.Message}");
        }
        finally
        {
            if (returnHome)
            {
                NetworkReturnHomeRequested?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>Меню: выходит из сетевой партии, закрывая соединение.</summary>
    /// <param name="sender">Кнопка «Выйти из сетевой игры» в меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMenuLeaveNetworkClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        CloseMenu();
        _ = ViewTasks.RunAsync(ViewModel.LeaveNetworkGameAsync, _log, "Выход из сети");
    }

    /// <summary>Меню: сдаться в сетевой партии.</summary>
    /// <param name="sender">Кнопка «Сдаться» в меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMenuResignNetworkClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        CloseMenu();
        _ = ViewTasks.RunAsync(ViewModel.ResignNetworkAsync, _log, "Сдача в сетевой партии");
    }

    /// <summary>Меню: сохраняет партию тем же путём, что меню окна на настольной раскладке.</summary>
    /// <param name="sender">Кнопка «Сохранить партию» в меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMenuSaveClick(object? sender, RoutedEventArgs e)
    {
        CloseMenu();
        OnSaveClick(sender, e);
    }

    /// <summary>Меню: загружает партию тем же путём, что меню окна на настольной раскладке.</summary>
    /// <param name="sender">Кнопка «Загрузить партию» в меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMenuLoadClick(object? sender, RoutedEventArgs e)
    {
        CloseMenu();
        OnLoadClick(sender, e);
    }

    /// <summary>Меню: открывает настройки тем же путём, что меню окна на настольной раскладке.</summary>
    /// <param name="sender">Строка «Настройка партии» в меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMenuSettingsClick(object? sender, RoutedEventArgs e)
    {
        CloseMenu();
        OnSettingsClick(sender, e);
    }

    /// <summary>Меню: закрывает карточку без действий.</summary>
    /// <param name="sender">Кнопка «Закрыть» в меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMenuCloseClick(object? sender, RoutedEventArgs e) => CloseMenu();

    /// <summary>Сохраняет партию.</summary>
    /// <param name="sender">Кнопка «Сохранить».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSaveClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(SaveGameAsync, _log, "Сохранение партии");

    /// <summary>Загружает партию.</summary>
    /// <param name="sender">Кнопка «Загрузить».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnLoadClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(LoadGameAsync, _log, "Загрузка партии");

}

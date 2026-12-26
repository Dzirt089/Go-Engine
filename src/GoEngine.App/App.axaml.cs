using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using GoEngine.AI;
using GoEngine.App.Composition;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.Services.Updates;
using GoEngine.App.Views;

namespace GoEngine.App;

/// <summary>Приложение «Го: настольная игра»: окно партии и его жизненный цикл.</summary>
/// <remarks>
/// Слой <c>App</c> — единственный, которому разрешены Avalonia и SkiaSharp
/// (<c>PROJECT.md</c>, <c>AGENTS.md</c>, п. 1). Бизнес-логики здесь нет: правила живут в <c>Core</c>,
/// выбор хода — в <c>AI</c>.
/// На настольных системах приложение открывает окно с меню, на Android — единственный вид
/// с нижней навигацией: жизненный цикл там <see cref="ISingleViewApplicationLifetime"/>.
/// Стартовое состояние у обоих одно: главный экран — выбор режима крупными карточками
/// (замечание пользователя 2026-11-09: приложение открывалось прямо в партию, и ребёнок
/// не понимал, что уже играет с ИИ).
/// </remarks>
public sealed partial class App : Application
{

    /// <summary>Оценка позиции нейросетью для уровней Дан.</summary>
    /// <remarks>
    /// Головы задают её до запуска: библиотека интерфейса не знает про ONNX
    /// (<c>DECISIONS.md</c>, D-034), а модель загружает та голова, у которой есть файл.
    /// <c>null</c> — уровни Дан недоступны, играют уровни кю.
    /// </remarks>
    public static IPositionEvaluator? Evaluator { get; set; }

    /// <summary>Каталог с файлами моделей: его задаёт голова, зная, где лежат файлы.</summary>
    /// <remarks>Без каталога уровни Дан недоступны — как и без оценщика (D-039).</remarks>
    public static string? ModelsDirectory { get; set; }

    /// <summary>Стороны доски, для которых нашлась модель.</summary>
    /// <remarks>
    /// Заполняет голова: она знает каталог и таблицу профилей (D-039). Пустое множество
    /// означает, что уровни Дан недоступны ни на одной доске, и играют уровни кю.
    /// </remarks>
    public static IReadOnlySet<int> ModelSizes { get; set; } = new HashSet<int>();

    /// <summary>Строка о состоянии моделей для экрана настроек.</summary>
    /// <remarks>
    /// Заполняет голова: только она знает, откуда берутся модели и что помешало их загрузить.
    /// Пусто — голова о моделях не сообщала, и экран настроек честно скажет, что состояние
    /// неизвестно. Без этой строки отказ виден лишь по отсутствию уровней с сетью, а причину
    /// на телефоне узнать нечем.
    /// </remarks>
    public static string? ModelsStatus { get; set; }

    /// <summary>Готовит приложение к работе: загрузка моделей и прочее. Задаёт голова.</summary>
    /// <remarks>
    /// <para>
    /// Вызывается <b>после</b> появления экрана загрузки и в фоне: загрузка нейросети занимает
    /// секунды, и раньше окно появлялось только после неё — игрок видел чёрный или белый экран
    /// и решал, что приложение зависло (жалоба пользователя 2026-10-10).
    /// </para>
    /// <para>
    /// <c>null</c> — готовить нечего (например, проверочный режим без окна): экран загрузки
    /// закрывается сразу. Отказ подготовки не мешает запуску: играются уровни кю (D-038),
    /// а причина попадает в состояние моделей и в лог.
    /// </para>
    /// </remarks>
    public static Action? Prepare { get; set; }

    /// <summary>Установщик обновлений платформы.</summary>
    /// <remarks>
    /// Задаёт голова: библиотека интерфейса не знает, чем ставить обновление — тихой установкой
    /// Windows, системным установщиком Android или ничем на Linux и macOS. <c>null</c> — проверка
    /// обновлений в приложении недоступна, и экран настроек честно об этом скажет.
    /// </remarks>
    public static IUpdateInstaller? UpdateInstaller { get; set; }

    /// <summary>Каталог, куда складываются скачанные обновления.</summary>
    /// <remarks>Задаёт голова: на Android это каталог приложения, на настольных системах — временный.</remarks>
    public static string? UpdateDownloadDirectory { get; set; }

    /// <summary>Открывает папку с логами: задаёт голова, знающая возможности системы.</summary>
    /// <remarks>
    /// На настольных системах это проводник или файловый менеджер, на Android открывать нечего —
    /// там голова обработчик не задаёт, и экран настроек показывает только путь к файлам.
    /// </remarks>
    public static Action<string>? OpenLogsDirectory { get; set; }

    /// <summary>Выход из приложения: задаёт голова, знающая, чем закрывается программа.</summary>
    /// <remarks>
    /// На настольной системе это остановка цикла сообщений (<c>desktop.Shutdown</c>), на Android —
    /// завершение задачи приложения. Головы задают обработчик при запуске; <c>null</c> — закрывать
    /// нечем, и выход из общего меню ничего не делает (так ведут себя проверки без окна).
    /// </remarks>
    public static Action? ExitRequested { get; set; }

    /// <summary>Не гасить экран, пока идёт партия (Android).</summary>
    /// <remarks>Событие, а не прямая ссылка на окно: App не знает про Android-активити.</remarks>
    public static event EventHandler<bool>? KeepScreenOnChanged;

    private static bool _keepScreenOn;

    /// <summary>Запрошен режим «экран не гаснет»: включается на время партии.</summary>
    public static bool KeepScreenOn
    {
        get => _keepScreenOn;
        set
        {
            if (_keepScreenOn == value)
            {
                return;
            }

            _keepScreenOn = value;
            KeepScreenOnChanged?.Invoke(null, value);
        }
    }

    /// <summary>Проигрыватель звука ходов.</summary>
    /// <remarks>
    /// Задаёт голова: библиотека интерфейса не знает, чем играть WAV — <c>winmm</c> на Windows,
    /// внешним проигрывателем на Linux, <c>SoundPool</c> на Android. По умолчанию звука нет
    /// (<see cref="SilentSoundPlayer"/>): так приложение работает и на системе без звуковой
    /// подсистемы, и в тестах, а вид не обращается к проигрывателю напрямую.
    /// </remarks>
    public static ISoundPlayer Sound { get; set; } = new SilentSoundPlayer();

    /// <summary>Применяет оформление: светлое, тёмное или системное.</summary>
    /// <param name="theme">Выбор игрока.</param>
    /// <remarks>
    /// Тема — свойство приложения, а не партии: переключается на ходу, без перезапуска, и
    /// действует на все платформы одинаково (на Android системная тема приходит от системы).
    /// Выбор хранит <see cref="ThemeStore"/>, а сюда его приносят голова при запуске и оболочка
    /// при переключении.
    /// </remarks>
    public static void ApplyTheme(ThemeChoice theme)
    {
        ArgumentNullException.ThrowIfNull(theme);

        if (Current is { } application)
        {
            application.RequestedThemeVariant = ThemeVariantOf(theme);
        }
    }

    /// <summary>Переводит выбор игрока в вариант темы Avalonia.</summary>
    /// <param name="theme">Выбор игрока.</param>
    /// <returns>Вариант темы: светлый, тёмный или системный.</returns>
    /// <remarks>Чистая функция: проверяется тестом без окна, как и остальные правила вида.</remarks>
    public static ThemeVariant ThemeVariantOf(ThemeChoice theme) => theme == ThemeChoice.Light
        ? ThemeVariant.Light
        : theme == ThemeChoice.Dark ? ThemeVariant.Dark : ThemeVariant.Default;

    /// <summary>Закрывает программу: выход из общего меню.</summary>
    /// <remarks>
    /// Спрашивать подтверждение — дело вида (<see cref="GoEngine.App.Views.ShellView"/>): здесь
    /// только само закрытие. Обработчика нет — выходим из игры молча: проверочные режимы и тесты
    /// работают без окна, и падать на нажатии «Выход» они не должны.
    /// </remarks>
    public static void RequestExit() => ExitRequested?.Invoke();

    /// <summary>Создаёт службу обновления, если голова её настроила.</summary>
    /// <returns>Служба обновления или <c>null</c>, если установщик или каталог не заданы.</returns>
    public static UpdateService? CreateUpdateService() =>
        UpdateInstaller is { } installer && !string.IsNullOrWhiteSpace(UpdateDownloadDirectory)
            ? UpdateService.CreateDefault(installer, UpdateDownloadDirectory)
            : null;

    /// <summary>Источник отчёта для исключений UI-диспетчера.</summary>
    private const string DispatcherCrashSource = "Dispatcher.UIThread";

    /// <summary>Размер окна загрузки: небольшая карточка по центру экрана.</summary>
    private const double LoadingWidth = 420;

    /// <summary>Высота окна загрузки.</summary>
    private const double LoadingHeight = 300;

    /// <summary>Записывает исключение диспетчера в отчёт и помечает его обработанным.</summary>
    /// <param name="exception">Исключение из обработчика свойства или разметки.</param>
    /// <param name="report">Запись отчёта: исключение и источник сбоя.</param>
    /// <param name="markHandled">Отметка «обработано» у аргументов события диспетчера.</param>
    /// <remarks>
    /// Без отметки «обработано» исключение в обработчике свойства или разметки завершает процесс.
    /// Отчёт при этом сохраняется (backend.md §3), а сбой самого отчёта (например, кончилось место
    /// на диске) не должен ронять интерфейс поверх исходной ошибки: UI обязан остаться живым.
    /// С обработчиками <c>AppDomain.UnhandledException</c> и
    /// <c>TaskScheduler.UnobservedTaskException</c> это не конфликтует: они ловят ошибки
    /// вне UI-диспетчера и работают независимо.
    /// </remarks>
    internal static void HandleDispatcherUnhandledException(
        Exception? exception,
        Action<Exception?, string> report,
        Action markHandled)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(markHandled);

        try
        {
            report(exception, DispatcherCrashSource);
        }
        catch (Exception reportFailure) when (reportFailure is not OutOfMemoryException)
        {
            // Отчёт уже пытался записать сбой; отказ самого отчёта не должен превращать
            // ошибку обработчика UI в падение процесса. Пишем причину в тот же журнал.
            AppLogMessages.CrashAdditional(
                AppLog.For("CrashReporter"),
                DispatcherCrashSource + ".Report",
                reportFailure);
        }
        finally
        {
            markHandled();
        }
    }

    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    /// <remarks>
    /// Подписка на исключения диспетчера ставится здесь, а не в точке входа: обращение к
    /// <c>Dispatcher.UIThread</c> до запуска платформы привязывает диспетчер к заглушке,
    /// и цикл сообщений падает с <c>PlatformNotSupportedException</c> (проверено живым запуском).
    /// </remarks>
    public override void OnFrameworkInitializationCompleted()
    {
        Dispatcher.UIThread.UnhandledException += (_, e) =>
            HandleDispatcherUnhandledException(
                e.Exception,
                static (exception, source) => { CrashReporter.Report(exception, source); },
                () => e.Handled = true);

        // Провайдер строится до окон: и окно, и оболочка, и модель обновления приходят из
        // одного места. Головы успели зарегистрировать платформенные зависимости в Program.Main
        // или в активности; фабрики читают App.* в момент разрешения, уже после подготовки.
        AppComposition.Build();

        // Оформление применяется до создания окна: иначе окно успело бы мигнуть светлым
        // на тёмной системе — а на телефоне это заметно сильнее, чем на настольном экране.
        // Читается оно через контейнер: тот же вызов хранилища собирает уведомление о порче файла
        // и не читает theme.json дважды за запуск.
        ApplyTheme(AppComposition.Resolve<ThemeChoice>());

        switch (ApplicationLifetime)
        {
            case IClassicDesktopStyleApplicationLifetime desktop:
                // Первым окном показывается экран загрузки, а окно партии открывается, когда
                // подготовка закончена: так игрок видит, что приложение работает.
                var loadingView = new LoadingView();
                var loading = new Window
                {
                    Title = AppIdentity.Name,
                    Content = loadingView,
                    Width = LoadingWidth,
                    Height = LoadingHeight,
                    CanResize = false,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen
                };

                desktop.MainWindow = loading;
                _ = OpenDesktopWindowAsync(desktop, loading, loadingView);

                // На настольной системе программа закрывается остановкой цикла сообщений. Голова
                // может задать свой обработчик раньше — тогда остаётся он.
                if (ExitRequested is null)
                {
                    ExitRequested = () => desktop.Shutdown();
                }

                // Синглтоны освобождаются, когда цикл сообщений действительно завершился:
                // раньше этого окна ещё могут читать модели, а файлы лога и сети должны закрыться.
                desktop.Exit += (_, _) => AppComposition.Dispose();
                break;

            case ISingleViewApplicationLifetime mobile:
                // На телефоне — та же оболочка, что и в окне: главный экран выбора режима,
                // партия, обучение и нижняя навигация. Партия при запуске не начинается:
                // её выбирает игрок, а не запуск (замечание пользователя 2026-11-09).
                // Первым видом идёт экран загрузки: на телефоне белый экран заметнее всего.
                var mobileLoading = new LoadingView();

                mobile.MainView = mobileLoading;
                _ = OpenShellViewAsync(mobile, mobileLoading);
                break;
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Готовит приложение в фоне и открывает окно партии вместо экрана загрузки.</summary>
    /// <param name="desktop">Жизненный цикл настольного приложения.</param>
    /// <param name="loading">Окно с экраном загрузки: оно уже показано.</param>
    /// <param name="view">Экран загрузки внутри окна: на нём показывается ход подготовки.</param>
    /// <returns>Задача, завершающаяся после открытия окна партии.</returns>
    /// <remarks>
    /// Окно заменяется целиком, а не наполняется содержимым: оболочка строится только после
    /// подготовки, потому что список уровней зависит от загруженной модели (D-039).
    /// </remarks>
    private static async Task OpenDesktopWindowAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        Window loading,
        LoadingView view)
    {
        await OpenDesktopWindowCoreAsync(
            view,
            window =>
            {
                desktop.MainWindow = window;
                window.Show();
                loading.Close();
            }).ConfigureAwait(true);
    }

    /// <summary>Готовит приложение и показывает главное окно через переданное действие.</summary>
    /// <param name="view">Экран загрузки: на нём показывается ход подготовки и отказ старта.</param>
    /// <param name="present">Показ окна: назначение главным и закрытие экрана загрузки.</param>
    /// <param name="resolve">Создание окна; <c>null</c> — через композиционный корень.</param>
    /// <returns>Задача, завершающаяся после показа окна или сообщения об отказе.</returns>
    /// <remarks>
    /// Отдельным швом сделано ради проверки отказа после подготовки: подставное создание окна
    /// бросает исключение, а экран загрузки обязан сказать игроку, что случилось (G1#8/G3#1).
    /// </remarks>
    internal static async Task OpenDesktopWindowCoreAsync(
        LoadingView view,
        Action<MainWindow> present,
        Func<MainWindow>? resolve = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(present);

        await PrepareAsync(view).ConfigureAwait(true);

        try
        {
            var window = (resolve ?? (() => AppComposition.Resolve<MainWindow>()))();
            present(window);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Исключение после подготовки раньше выходило из fire-and-forget задачи, и экран
            // загрузки оставался навсегда (G1#8/G3#1). Причина попадает в отчёт о сбое,
            // а экран говорит игроку, что случилось.
            CrashReporter.Report(exception, "App.OpenDesktopWindow");
            view.Show(StartupFailureMessage);
        }
    }

    /// <summary>Сообщение экрана загрузки, когда окно или оболочку открыть не удалось.</summary>
    internal const string StartupFailureMessage = "Не удалось открыть игру. Подробности — в логе.";

    /// <summary>Готовит приложение в фоне и показывает оболочку вместо экрана загрузки.</summary>
    /// <param name="mobile">Жизненный цикл телефона.</param>
    /// <param name="loading">Экран загрузки: он уже показан.</param>
    /// <returns>Задача, завершающаяся после показа оболочки.</returns>
    private static async Task OpenShellViewAsync(ISingleViewApplicationLifetime mobile, LoadingView loading)
    {
        // Продолжение не должно зависеть от SynchronizationContext: в Android-рантайме 8.0.34
        // возобновление после await в захваченном UI-контексте перестало происходить, и экран
        // загрузки оставался навсегда (регресс 0.2.124). Поэтому продолжение идёт на пуле,
        // а оболочку создаём явной публикацией в UI-поток.
        await PrepareAsync(loading).ConfigureAwait(false);

        Dispatcher.UIThread.Post(() => OpenShellView(mobile, loading));
    }

    /// <summary>Создаёт и показывает оболочку в UI-потоке.</summary>
    /// <param name="mobile">Жизненный цикл единственного вида.</param>
    /// <param name="loading">Экран загрузки: его заменяет оболочка.</param>
    private static void OpenShellView(ISingleViewApplicationLifetime mobile, LoadingView loading)
    {
        try
        {
            loading.Show("Открываю игру…");

            // Исключение при создании оболочки раньше терялось: задача запускается через `_ =`,
            // и игрок навсегда оставался на экране загрузки. Теперь причина попадает в лог,
            // а экран говорит, что случилось.
            var shell = AppComposition.Resolve<ShellView>();

            mobile.MainView = shell;
        }
        catch (Exception exception)
        {
            CrashReporter.Report(exception, "App.OpenShellView");
            loading.Show(StartupFailureMessage);
        }
    }

    /// <summary>Выполняет подготовку головы в фоне, показывая её ход на экране загрузки.</summary>
    /// <param name="loading">Экран загрузки: он показывает строку состояния.</param>
    /// <returns>Задача, завершающаяся после подготовки.</returns>
    /// <exception cref="ArgumentNullException">Экран загрузки не задан.</exception>
    /// <remarks>
    /// Отказ подготовки не роняет запуск: интерфейс обязан открыться и без сети — уровнями кю
    /// (D-038). Причину пишет голова, здесь она только попадает в отчёт о падении, чтобы
    /// не потеряться: без этого экран загрузки мог остаться навсегда, а причина — нигде.
    /// </remarks>
    public static async Task PrepareAsync(LoadingView loading)
    {
        ArgumentNullException.ThrowIfNull(loading);

        if (Prepare is not { } prepare)
        {
            return;
        }

        loading.Show("Загрузка моделей…");

        try
        {
            // ConfigureAwait(false): продолжение не зависит от UI-контекста; UI обновляет
            // вызывающий явной публикацией (см. OpenShellViewAsync/OpenDesktopWindowAsync).
            await Task.Run(prepare).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            CrashReporter.Report(exception, "App.Prepare");
        }
    }
}

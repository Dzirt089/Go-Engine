using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Net.Wifi;
using Android.OS;
using Avalonia;
using Avalonia.Android;
using Microsoft.Extensions.DependencyInjection;

namespace GoEngine.App.Android;

/// <summary>Точка входа приложения на Android: доска и панель статуса без меню.</summary>
/// <remarks>
/// Вид берётся общий с настольной версией (<c>GoEngine.App.Views.BoardView</c>), поэтому
/// правила и модель представления на телефоне те же. Модели нейросети копируются из пакета
/// в каталог приложения до создания вида: список уровней строится в конструкторе вида,
/// и уровни с сетью должны быть уже доступны.
/// </remarks>
[Activity(
    Label = global::GoEngine.App.Services.AppIdentity.Name,
    Icon = "@mipmap/ic_launcher",
    Theme = "@style/MyTheme.NoActionBar",
    MainLauncher = true,
    // Доска квадратная: в ландшафте приложение не выигрывает места, а мобильная раскладка
    // в низком окне ломается (пропадает шапка партии и обрезаются кнопки). Поэтому телефон
    // закреплён в портрете (находки QA 2026-10-17, B2 и B11).
    // global:: обязателен: внутри пространства имён GoEngine.App.Android имя Android указывает
  // на сам проект, а не на платформенную библиотеку (на этом падала сборка APK).
    ScreenOrientation = global::Android.Content.PM.ScreenOrientation.Portrait,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public sealed class MainActivity : AvaloniaMainActivity<global::GoEngine.App.App>
{
    /// <summary>Активность уже успешно создавалась в этом процессе.</summary>
    /// <remarks>
    /// На холодном старте главного вида ещё нет, и трогать Avalonia до <c>base.OnCreate</c>
    /// незачем. Флаг выставляется в конце первого успешного создания: следующее создание
    /// активности в том же процессе — это уже пересоздание, где главный вид надо отвязать.
    /// </remarks>
    private static bool _activityCreated;

    /// <summary>Платформенные регистрации добавлены в композиционный корень в этом процессе.</summary>
    /// <remarks>
    /// Регистрации живут дольше активности, а <c>AppComposition.Configure</c> после сборки
    /// провайдера бросает исключение: активность пересоздаётся в том же процессе (смена
    /// конфигурации, возврат из фона), поэтому добавлять их повторно не нужно и нельзя.
    /// </remarks>
    private static bool _compositionConfigured;

    /// <summary>Блокировка multicast/broadcast на Wi-Fi: без неё часть устройств (планшеты Huawei)
    /// в энергосбережении отбрасывает входящие объявления комнат, хотя сама отправляет их.</summary>
    private WifiManager.MulticastLock? _multicastLock;

    /// <summary>Проигрыватель звука этой активности: освобождается при её уничтожении.</summary>
    private AndroidSoundPlayer? _sound;

    /// <summary>Обработчик подготовки, установленный этой активностью в <c>App.Prepare</c>.</summary>
    private Action? _prepareHandler;

    /// <summary>Обработчик выхода, установленный этой активностью в <c>App.ExitRequested</c>.</summary>
    private Action? _exitRequestedHandler;

    /// <inheritdoc />
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Логи и обработчики падений — раньше остальных: падение на старте тоже обязано
        // оставить файл, который игрок сможет прислать. Повторный вызов Initialize ничего
        // не делает: Android пересоздаёт активность несколько раз за жизнь процесса.
        global::GoEngine.App.Services.Logging.AppLog.Initialize(LogsDirectory());
        global::GoEngine.App.Services.Logging.CrashReporter.Install();

        // Некоторые Wi-Fi-чипы (наблюдалось на планшете Huawei) в энергосбережении фильтруют
        // входящий broadcast/UDP: устройство объявляет свою комнату, но чужих не видит.
        // MulticastLock — стандартное разрешение Android для приёма широковещательных пакетов.
        AcquireMulticastLock();

        // Android вправе создать новую активность раньше, чем уничтожит прежнюю: главный вид
        // ещё лежит в ContentPresenter старой, и повторное добавление в дерево падает
        // с «already has a visual parent». Отвязываем вид до base.OnCreate — там Avalonia
        // создаёт новый AvaloniaView и кладёт в него lifetime.MainView.
        // На холодном старте не трогаем Avalonia до base.OnCreate: обращение к Application.Current
        // до инициализации платформы — лишний риск, а отвязывать ещё нечего. На повторном создании
        // активности в том же процессе (флаг выставлен в конце первого OnCreate) главный вид
        // действительно уже привязан к старому ContentPresenter — его надо отвязать.
        if (_activityCreated)
        {
            var released = global::GoEngine.App.Views.MainViewHost.Release();

            global::GoEngine.App.Services.Logging.AppLogMessages.ActivityRecreated(
                global::GoEngine.App.Services.Logging.AppLog.For<MainActivity>(),
                savedInstanceState is not null,
                released);
        }

        // Копирование моделей из пакета и загрузка нейросети переехали в фоновую подготовку:
        // раньше они шли до создания интерфейса, и первые секунды после запуска телефон показывал
        // пустой экран — игрок думал, что приложение зависло (жалоба пользователя 2026-10-10).
        // Экран загрузки показывает оболочка (App): она открывает его первым и убирает,
        // когда подготовка закончена. Делегаты хранятся в полях активности: при уничтожении
        // она снимает только свои — если новая активность уже создана, её обработчики целы.
        InstallPlatformHandlers();
        InstallSoundPlayer();
        ConfigureUpdates();

        // Платформенные зависимости регистрируются в композиционном корне до первого разрешения
        // оболочки: экран загрузки открывается сразу, подготовка сети идёт в фоне, а оболочку
        // собирают после неё. Порядок инициализации не меняется — значения App.* заданы выше,
        // фабрики читают их в момент разрешения. Повторно Configure звать нельзя: после сборки
        // провайдера он бросает, а провайдер живёт дольше активности.
        if (!_compositionConfigured)
        {
            ConfigureComposition();
            _compositionConfigured = true;
        }

        base.OnCreate(savedInstanceState);

        // Окно уже создано базовым OnCreate: скрываем системные панели до первого кадра.
        ApplyFullscreenMode();

        // Подписка — после успешного создания активности: если base.OnCreate упадёт,
        // обработчик не останется висеть в статическом событии и не будет держать активность.
        global::GoEngine.App.App.KeepScreenOnChanged += OnKeepScreenOnChanged;

        // Следующее создание активности в этом процессе уже должно отвязать главный вид.
        _activityCreated = true;
    }

    /// <summary>Устанавливает платформенные обработчики этой активности.</summary>
    /// <remarks>
    /// Делегаты сохраняются в полях, чтобы <see cref="OnDestroy"/> снял только свои:
    /// Android может создать новую активность раньше, чем уничтожит прежнюю.
    /// </remarks>
    private void InstallPlatformHandlers()
    {
        var activity = this;

        _prepareHandler = () => AndroidModelStartup.Prepare(activity);
        global::GoEngine.App.App.Prepare = _prepareHandler;

        _exitRequestedHandler = ExitGame;
        global::GoEngine.App.App.ExitRequested = _exitRequestedHandler;

        global::GoEngine.App.Services.Reporting.ProblemReportChannel.Register(SendReport, ShareLog);
    }

    /// <summary>Создаёт звук активности и освобождает прежний проигрыватель приложения.</summary>
    /// <remarks>
    /// Новый <see cref="AndroidSoundPlayer"/> заменяет общий <c>App.Sound</c>; прежний, если он
    /// освобождаемый, закрывается сразу, иначе <c>SoundPool</c> утекал бы при каждом пересоздании
    /// активности. Сбой освобождения не мешает работе — причина попадает в отчёт о сбое.
    /// </remarks>
    private void InstallSoundPlayer()
    {
        var previous = global::GoEngine.App.App.Sound as IDisposable;
        var sound = new AndroidSoundPlayer(this);

        _sound = sound;
        global::GoEngine.App.App.Sound = sound;

        if (previous is null || ReferenceEquals(previous, sound))
        {
            return;
        }

        try
        {
            previous.Dispose();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _ = global::GoEngine.App.Services.Logging.CrashReporter.Report(exception, "MainActivity.Sound");
        }
    }

    /// <summary>Освобождает звук этой активности, не затрагивая звук уже созданной новой.</summary>
    /// <remarks>
    /// При пересоздании активности Android вправе сначала создать новую, и её проигрыватель
    /// уже лежит в <c>App.Sound</c>. Поэтому старый звук освобождается всегда (повторный вызов
    /// безопасен), а заглушка в <c>App.Sound</c> ставится только если там всё ещё он.
    /// </remarks>
    private void ReleaseSoundPlayer()
    {
        if (_sound is not { } sound)
        {
            return;
        }

        _sound = null;

        try
        {
            sound.Dispose();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _ = global::GoEngine.App.Services.Logging.CrashReporter.Report(exception, "MainActivity.Sound");
        }

        if (ReferenceEquals(global::GoEngine.App.App.Sound, sound))
        {
            global::GoEngine.App.App.Sound = new global::GoEngine.App.Rendering.SilentSoundPlayer();
        }
    }

    /// <summary>Снимает обработчики этой активности из статических свойств приложения.</summary>
    /// <remarks>
    /// Снимается только то, что установила эта активность: иначе старая активность,
    /// уничтоженная после новой, стёрла бы подготовку и выход новой.
    /// </remarks>
    private void ReleasePlatformHandlers()
    {
        if (ReferenceEquals(global::GoEngine.App.App.Prepare, _prepareHandler))
        {
            global::GoEngine.App.App.Prepare = null;
        }

        _prepareHandler = null;

        if (ReferenceEquals(global::GoEngine.App.App.ExitRequested, _exitRequestedHandler))
        {
            global::GoEngine.App.App.ExitRequested = null;
        }

        _exitRequestedHandler = null;
    }

    /// <summary>Регистрирует платформенные зависимости Android в композиционном корне.</summary>
    /// <remarks>
    /// Звук и установщик обновлений задаёт активность; оценщик и размеры моделей — подготовка
    /// сети (<see cref="AndroidModelStartup.RegisterComposition"/>). Каталог скачанных пакетов
    /// задаёт <see cref="ConfigureUpdates"/>, а служба обновления читает его вместе с установщиком
    /// в момент разрешения (<c>App.CreateUpdateService</c>): отдельной регистрации не нужно.
    /// </remarks>
    private static void ConfigureComposition()
    {
        global::GoEngine.App.Composition.AppComposition.Configure(services =>
        {
            services.AddSingleton<global::GoEngine.App.Rendering.ISoundPlayer>(
                _ => global::GoEngine.App.App.Sound);
            services.AddSingleton<global::GoEngine.App.Services.Updates.IUpdateInstaller>(
                _ => global::GoEngine.App.App.UpdateInstaller!);
        });

        AndroidModelStartup.RegisterComposition();
    }

    /// <summary>Включает/выключает «экран не гаснет» из модели партии.</summary>
    private void OnKeepScreenOnChanged(object? sender, bool keepOn) => ApplyKeepScreenOn(keepOn);

    /// <summary>Применяет флаг окна: на Android он живёт только у активити.</summary>
    private void ApplyKeepScreenOn(bool keepOn)
    {
        if (Window is null)
        {
            return;
        }

        if (keepOn)
        {
            Window.AddFlags(global::Android.Views.WindowManagerFlags.KeepScreenOn);
        }
        else
        {
            Window.ClearFlags(global::Android.Views.WindowManagerFlags.KeepScreenOn);
        }
    }

    /// <inheritdoc />
    protected override void OnResume()
    {
        base.OnResume();
        ApplyKeepScreenOn(global::GoEngine.App.App.KeepScreenOn);
        ApplyFullscreenMode();
    }

    /// <summary>Прячет системные панели при возврате фокуса: диалог или клавиатура могли их вернуть.</summary>
    /// <param name="hasFocus">Активность снова получила фокус ввода.</param>
    /// <remarks>
    /// <see cref="OnResume"/> недостаточно: после закрытия системной клавиатуры или диалога
    /// активность остаётся возобновлённой, но панели могут выйти из immersive-режима.
    /// Повторное применение флагов возвращает полноэкранный вид без пересоздания активности.
    /// </remarks>
    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);

        if (hasFocus)
        {
            ApplyFullscreenMode();
        }
    }

    /// <summary>Скрывает строку состояния и панель навигации, оставляя свайп для временного показа.</summary>
    /// <remarks>
    /// <para>
    /// Полноэкранный режим живёт только в активности и не смешивается с edge-to-edge Avalonia:
    /// <c>DisplayEdgeToEdgePreference</c>/<c>IInsetsManager</c> не трогаем — их откат записан
    /// в D-124. <c>SetDecorFitsSystemWindows(true)</c> оставляет системные отступы: при скрытых
    /// панелях окно занимает весь экран, а контент не уходит под вырез камеры (Avalonia в
    /// <c>OnResume</c> включает <c>ShortEdges</c>). На Android 11+ это делает
    /// <c>WindowInsetsController</c>, на более старых — legacy-флаги <c>SystemUiVisibility</c>;
    /// <c>ImmersiveSticky</c> не даёт панелям залипать после случайного свайпа.
    /// </para>
    /// <para>
    /// Все типы платформы указаны через <c>global::Android</c>: внутри пространства имён
    /// <c>GoEngine.App.Android</c> короткое имя <c>Android</c> указывает на проект, и сборка APK
    /// уже падала на этом (D-109, D-111). Метод идемпотентен: его зовут из <c>OnCreate</c>,
    /// <c>OnResume</c> и <c>OnWindowFocusChanged(true)</c>.
    /// </para>
    /// </remarks>
    private void ApplyFullscreenMode()
    {
        if (Window is not { } window)
        {
            return;
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            // false — окно занимает всю физическую высоту экрана, включая область выреза:
            // при true система оставляет сверху 108 px (36 dp) под вырез и контент начинается
            // ниже, а на телефоне это выглядит белой полосой вместо полноэкранной игры.
            // Отступ под вырез учитывают верхние шапки; edge-to-edge Avalonia не включаем (D-124).
            window.SetDecorFitsSystemWindows(false);

            var controller = window.InsetsController;
            if (controller is null)
            {
                return;
            }

            controller.SystemBarsBehavior =
                (int)global::Android.Views.WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
            controller.Hide(
                global::Android.Views.WindowInsets.Type.StatusBars()
                | global::Android.Views.WindowInsets.Type.NavigationBars());
            return;
        }

        // API < 30: тот же immersive-режим legacy-флагами. В привязке .NET 8 свойство
        // SystemUiVisibility устарело (неверный тип перечисления), поэтому используем
        // SystemUiFlags — тот же вызов setSystemUiVisibility(int), без подавления CS0618.
        var decorView = window.DecorView;
        if (decorView is null)
        {
            return;
        }

        decorView.SystemUiFlags =
            global::Android.Views.SystemUiFlags.Fullscreen
            | global::Android.Views.SystemUiFlags.HideNavigation
            | global::Android.Views.SystemUiFlags.ImmersiveSticky
            | global::Android.Views.SystemUiFlags.LayoutStable
            | global::Android.Views.SystemUiFlags.LayoutHideNavigation
            | global::Android.Views.SystemUiFlags.LayoutFullscreen;
    }

    /// <summary>Держит Wi-Fi multicast/broadcast включённым на время жизни активности.</summary>
    private void AcquireMulticastLock()
    {
        try
        {
            var wifi = (WifiManager?)GetSystemService(WifiService);
            _multicastLock = wifi?.CreateMulticastLock("goengine-lan");
            _multicastLock?.SetReferenceCounted(false);
            _multicastLock?.Acquire();
        }
        catch (Exception exception)
        {
            // Без блокировки игра работает; отказ не должен мешать запуску.
            global::GoEngine.App.Services.Logging.CrashReporter.Report(exception, "MainActivity.MulticastLock");
        }
    }

    /// <inheritdoc />
    protected override void OnDestroy()
    {
        global::GoEngine.App.App.KeepScreenOnChanged -= OnKeepScreenOnChanged;
        ReleasePlatformHandlers();
        ReleaseSoundPlayer();

        try
        {
            _multicastLock?.Release();
        }
        catch (Exception)
        {
            // Блокировка уже могла быть освобождена системой.
        }

        _multicastLock?.Dispose();
        _multicastLock = null;

        base.OnDestroy();

        // Провайдер освобождается только на настоящем завершении активности. При пересоздании
        // (смена конфигурации) система вправе сначала создать новую активность, и её оболочка
        // уже пользуется общими синглтонами: освобождение здесь оставило бы её без модели партии,
        // таймеров и сети. Регистрации после Dispose остаются, поэтому следующий запуск соберёт
        // провайдер заново; освобождаем после base.OnDestroy, когда оболочка уже отвязана.
        if (!IsChangingConfigurations)
        {
            global::GoEngine.App.Composition.AppComposition.Dispose();
        }
    }

    /// <summary>Закрывает приложение: выход из общего меню.</summary>
    /// <remarks>
    /// <para>
    /// На Android «закрыть программу» — это завершить задачу приложения: система не даёт
    /// приложению выйти самому, но задачу можно убрать целиком. FinishAffinity закрывает
    /// все активити задачи, а процесс завершается следом: без этого приложение осталось бы висеть
    /// в недавних с фоновыми потоками поиска хода. Подтверждение выхода спрашивает вид
    /// (ShellView) — сюда приходит уже решённое «выходим».
    /// </para>
    /// <para>
    /// Журнал закрывается до завершения процесса: иначе последние записи остались бы в буфере,
    /// и по логу нельзя было бы понять, чем закончился сеанс.
    /// </para>
    /// </remarks>
    private void ExitGame()
    {
        global::GoEngine.App.Services.Logging.AppLog.Shutdown(0);

        // FinishAndRemoveTask снимает задачу из Recents: FinishAffinity завершал активности,
        // но пустая карточка приложения оставалась в списке недавних (находка приёмки v0.2.127).
        FinishAndRemoveTask();

        // Процесс убиваем не мгновенно: даём ActivityTaskManager обработать удаление задачи,
        // иначе он не успевает убрать snapshot и карточка остаётся в Recents.
        _ = Task.Delay(400).ContinueWith(
            static _ => Process.KillProcess(Process.MyPid()),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>Каталог логов: видимые файлы приложения на внешнем носителе.</summary>
    /// <returns>Путь к каталогу логов или <c>null</c>, если каталог недоступен.</returns>
    /// <remarks>
    /// <para>
    /// Логи пишутся в каталог приложения на внешнем носителе
    /// (<c>Android/data/&lt;пакет&gt;/files/logs</c>), а не в личные файлы: личные файлы
    /// на телефоне игроку не видны никаким файловым менеджером, и «пришлите лог» превращалось
    /// в «найдите несуществующий путь» (жалоба пользователя 2026-10-10: «отсутствует на андроид
    /// запись логов, записанный путь логов в игре не существует на телефоне»). Разрешений
    /// этот каталог не требует: он принадлежит приложению.
    /// </para>
    /// <para>
    /// Порядок: внешний каталог приложения, затем личные файлы, затем кэш. Совсем без каталога
    /// (<c>null</c>) логирование выключится, но игра запустится: отказ записи не должен ронять
    /// приложение.
    /// </para>
    /// </remarks>
    private string? LogsDirectory()
    {
        var root = GetExternalFilesDir(null)?.AbsolutePath
            ?? FilesDir?.AbsolutePath
            ?? CacheDir?.AbsolutePath;

        if (string.IsNullOrWhiteSpace(root))
        {
            return null;
        }

        var directory = Path.Combine(root, "logs");

        try
        {
            // Каталог создаётся сразу: «О программе» показывает путь, и он обязан существовать
            // ещё до первой записи (иначе игрок снова ищет то, чего нет).
            _ = Directory.CreateDirectory(directory);
        }
        catch (IOException)
        {
            // Каталог недоступен — логирование выключится само, путь останется честным.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return directory;
    }

    /// <summary>Отдаёт интерфейсу установщик обновлений и каталог для скачанных пакетов.</summary>
    /// <remarks>
    /// Пакет скачивается в личные файлы приложения на внешнем носителе: этот каталог виден
    /// <c>FileProvider</c>, а значит системный установщик сможет прочитать APK.
    /// </remarks>
    private void ConfigureUpdates()
    {
        var root = GetExternalFilesDir(null)?.AbsolutePath ?? FilesDir?.AbsolutePath ?? CacheDir?.AbsolutePath;

        if (string.IsNullOrWhiteSpace(root))
        {
            return;
        }

        global::GoEngine.App.App.UpdateInstaller = new Updates.AndroidUpdateInstaller();
        global::GoEngine.App.App.UpdateDownloadDirectory = Path.Combine(root, "updates");
    }

    /// <summary>Открывает системный выбор почтового приложения с архивом отчёта во вложении.</summary>
    /// <param name="package">Пакет отчёта с zip-архивом в каталоге логов.</param>
    /// <returns>Текст статуса для игрока или причина отказа словами.</returns>
    /// <remarks>
    /// Архив лежит в каталоге логов приложения на внешнем носителе, поэтому прямой
    /// <c>file://</c> запрещён с Android 7: ссылку отдаёт <c>FileProvider</c>, чей путь
    /// <c>logs/</c> объявлен в <c>Resources/xml/file_paths.xml</c>. Адрес и тема кладутся
    /// в <c>EXTRA_EMAIL</c>/<c>EXTRA_SUBJECT</c>, краткий отчёт — в <c>EXTRA_TEXT</c>.
    /// </remarks>
    private static global::GoEngine.Core.Result<string> SendReport(
        global::GoEngine.App.Services.Reporting.ProblemReport package)
    {
        try
        {
            var context = global::Android.App.Application.Context;
            var file = new Java.IO.File(package.ArchivePath);
            var authority = context.PackageName + ".fileprovider";
            var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(context, authority, file);
            var intent = new Intent(Intent.ActionSend);
            intent.SetType("application/zip");
            intent.PutExtra(Intent.ExtraEmail, new[] { package.Recipient });
            intent.PutExtra(Intent.ExtraSubject, package.Subject);
            intent.PutExtra(Intent.ExtraText, package.BriefBody);
            intent.PutExtra(Intent.ExtraStream, uri);
            // ClipData нужен получателям на Android 10+: без него часть почтовых клиентов
            // и системное меню не видят вложение и не получают grant на чтение URI (F9).
            intent.ClipData = ClipData.NewUri(context.ContentResolver, "report", uri);
            intent.AddFlags(ActivityFlags.GrantReadUriPermission);
            intent.AddFlags(ActivityFlags.NewTask);
            // NewTask нужен и самому chooser-intent: его запускает Application.Context, а не
            // активность, и без флага Android бросает AndroidRuntimeException, а выбор
            // приложения не открывается (Critical финального QA 2026-12-27).
            // Привязка Android помечает результат CreateChooser как nullable, но платформа
            // всегда возвращает chooser-intent; null-прощение нужно из-за CS8602.
            var chooser = Intent.CreateChooser(
                intent,
                global::GoEngine.App.Services.Reporting.ProblemReportTexts.ReportChooserTitle)!;
            chooser.AddFlags(ActivityFlags.NewTask);
            context.StartActivity(chooser);

            return global::GoEngine.Core.Result<string>.Ok(
                global::GoEngine.App.Services.Reporting.ProblemReportTexts.AndroidSendOpened(package));
        }
        catch (ActivityNotFoundException)
        {
            const string failure = "Нет приложения, чтобы отправить отчёт.";
            LogReportFailure("Отправка отчёта", failure);
            return global::GoEngine.Core.Result<string>.Fail(failure);
        }
        catch (Java.Lang.Exception exception)
        {
            // Игроку — понятная русская причина, технические подробности — в лог (backend.md §3).
            LogReportFailure("Отправка отчёта", exception.Message ?? exception.GetType().Name);
            return global::GoEngine.Core.Result<string>.Fail(
                global::GoEngine.App.Services.Reporting.ProblemReportTexts.SendFailed);
        }
    }

    /// <summary>Отдаёт лог системному меню «Поделиться» через <c>Intent.ActionSend</c>.</summary>
    /// <param name="logPath">Путь к файлу лога; пусто — найти текущий или последний.</param>
    /// <param name="package">Пакет отчёта, если уже собран; на Android не используется.</param>
    /// <returns>Текст статуса для игрока или причина отказа словами.</returns>
    /// <remarks>
    /// Файл лога лежит в каталоге приложения на внешнем носителе, поэтому прямой
    /// <c>file://</c> запрещён с Android 7: ссылку отдаёт <c>FileProvider</c>, чей путь
    /// <c>logs/</c> объявлен в <c>Resources/xml/file_paths.xml</c>.
    /// </remarks>
    private static global::GoEngine.Core.Result<string> ShareLog(
        string logPath,
        global::GoEngine.App.Services.Reporting.ProblemReport? package)
    {
        _ = package;
        var path = !string.IsNullOrWhiteSpace(logPath)
            ? logPath
            : global::GoEngine.App.Services.Reporting.ProblemReportBuilder.FindCurrentLogFile();

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            const string missing = "Файл лога не найден.";
            return global::GoEngine.Core.Result<string>.Fail(missing);
        }

        try
        {
            var context = global::Android.App.Application.Context;
            var file = new Java.IO.File(path);
            var authority = context.PackageName + ".fileprovider";
            var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(context, authority, file);
            var intent = new Intent(Intent.ActionSend);
            intent.SetType("text/plain");
            intent.PutExtra(Intent.ExtraStream, uri);
            // ClipData нужен получателям на Android 10+: без него часть почтовых клиентов
            // и системное меню не видят вложение и не получают grant на чтение URI (F9).
            intent.ClipData = ClipData.NewUri(context.ContentResolver, "log", uri);
            intent.PutExtra(Intent.ExtraSubject, global::GoEngine.App.Services.Reporting.ProblemReportTexts.LogSubject);
            intent.AddFlags(ActivityFlags.GrantReadUriPermission);
            intent.AddFlags(ActivityFlags.NewTask);
            // NewTask нужен и самому chooser-intent: его запускает Application.Context, а не
            // активность, и без флага Android бросает AndroidRuntimeException, а выбор
            // приложения не открывается (Critical финального QA 2026-12-27).
            // Привязка Android помечает результат CreateChooser как nullable, но платформа
            // всегда возвращает chooser-intent; null-прощение нужно из-за CS8602.
            var chooser = Intent.CreateChooser(
                intent,
                global::GoEngine.App.Services.Reporting.ProblemReportTexts.LogChooserTitle)!;
            chooser.AddFlags(ActivityFlags.NewTask);
            context.StartActivity(chooser);

            return global::GoEngine.Core.Result<string>.Ok(
                global::GoEngine.App.Services.Reporting.ProblemReportTexts.AndroidShareLogOpened());
        }
        catch (ActivityNotFoundException)
        {
            const string failure = "Нет приложения, чтобы поделиться логом.";
            LogReportFailure("Отправка лога", failure);
            return global::GoEngine.Core.Result<string>.Fail(failure);
        }
        catch (Java.Lang.Exception exception)
        {
            // Игроку — понятная русская причина, технические подробности — в лог (backend.md §3).
            LogReportFailure("Отправка лога", exception.Message ?? exception.GetType().Name);
            return global::GoEngine.Core.Result<string>.Fail(
                global::GoEngine.App.Services.Reporting.ProblemReportTexts.ShareLogFailed);
        }
    }

    /// <summary>Пишет отказ канала отчёта в лог приложения.</summary>
    /// <param name="operation">Что выполнялось.</param>
    /// <param name="reason">Причина отказа словами.</param>
    private static void LogReportFailure(string operation, string reason) =>
        global::GoEngine.App.Services.Logging.AppLogMessages.ReportChannelFailed(
            global::GoEngine.App.Services.Logging.AppLog.For("MainActivity"),
            operation,
            reason);
}

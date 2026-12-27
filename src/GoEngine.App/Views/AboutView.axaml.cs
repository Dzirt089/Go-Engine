using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.Services.Reporting;
using GoEngine.App.Services.Updates;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Views;

/// <summary>Экран «О программе»: версия, модели, логи, сбой прошлого запуска и обновление.</summary>
/// <remarks>
/// <para>
/// Вид один на оба хозяина: на телефоне его показывает оболочка модальным оверлеем раздела «Меню»
/// (<see cref="ShellView"/>), в настольном окне — диалог <see cref="AboutWindow"/>. Сведений о
/// программе партия не касается, поэтому в настройках этого подраздела больше нет
/// (замечание пользователя 2026-10-06).
/// </para>
/// <para>
/// Состояние обновления берётся у модели, переданной хозяином экрана
/// (<see cref="Attach"/>): оболочка передаёт общую модель обновления, чтобы проценты
/// здесь и в приглашении считались одинаково. Сервис-локатор в виде запрещён (backend.md, п. 10).
/// </para>
/// </remarks>
public sealed partial class AboutView : UserControl
{
    /// <summary>Кнопки, которые выключаются на время проверки, скачивания и установки.</summary>
    private static readonly string[] UpdateButtons = ["CheckUpdatesButton", "InstallUpdateButton"];

    /// <summary>Порог телефонной раскладки: тот же, что у главного экрана и меню.</summary>
    private const double CompactWidth = 600;

    /// <summary>Класс шторки снизу для карточки на телефоне.</summary>
    private const string BottomSheetClass = "bottom-sheet";

    /// <summary>Модель обновления: приходит от хозяина экрана; <c>null</c> — ещё не передана.</summary>
    private UpdateViewModel? _updates;

    /// <summary>Логгер экрана: сбой фонового действия обновления остаётся в логе.</summary>
    private readonly ILogger _log = AppLog.For<AboutView>();

    /// <summary>Запись текста в буфер обмена; <c>null</c> — через буфер верхнего уровня Avalonia.</summary>
    /// <remarks>Шов для тестов: без окна буфер обмена платформы недоступен.</remarks>
    internal Func<string, Task>? ClipboardWriter { get; set; }

    /// <summary>Построитель отчёта о проблеме; подменяется тестами с временным каталогом и часами.</summary>
    internal ProblemReportBuilder ReportBuilder { get; set; } = new();

    /// <summary>Создаёт экран «О программе» и показывает текущее состояние.</summary>
    public AboutView()
    {
        AvaloniaXamlLoader.Load(this);

        if (this.FindControl<Button>("CheckUpdatesButton") is { } checkButton)
        {
            checkButton.Click += OnCheckUpdatesClick;
        }

        if (this.FindControl<Button>("InstallUpdateButton") is { } installButton)
        {
            installButton.Click += OnInstallUpdateClick;
        }

        if (this.FindControl<Button>("CancelUpdateButton") is { } cancelUpdateButton)
        {
            cancelUpdateButton.Click += OnCancelUpdateClick;
        }

        if (this.FindControl<Button>("OpenLogsButton") is { } logsButton)
        {
            logsButton.Click += OnOpenLogsClick;
        }

        if (this.FindControl<Button>("SendReportButton") is { } sendReportButton)
        {
            sendReportButton.Click += OnSendReportClick;
        }

        if (this.FindControl<Button>("CopyReportButton") is { } copyReportButton)
        {
            copyReportButton.Click += OnCopyReportClick;
        }

        if (this.FindControl<Button>("ShareLogButton") is { } shareButton)
        {
            shareButton.Click += OnShareLogClick;
        }

        if (this.FindControl<Button>("CloseButton") is { } closeButton)
        {
            closeButton.Click += OnCloseClick;
        }

        if (this.FindControl<Button>("AboutCloseIconButton") is { } closeIconButton)
        {
            closeIconButton.Click += OnCloseClick;
        }

        Refresh();
    }

    /// <summary>Игрок попросил закрыть карточку «О программе».</summary>
    /// <remarks>
    /// Карточка одна на оба хозяина: оболочка прячет оверлей, настольное окно закрывается.
    /// Событие вместо прямого закрытия окна: вид не знает, в каком хозяине показан.
    /// </remarks>
    public event EventHandler? CloseRequested;

    /// <summary>Передаёт экрану модель обновления и показывает её состояние.</summary>
    /// <param name="updates">Модель обновления хозяина экрана.</param>
    /// <remarks>
    /// Вызывается оболочкой после загрузки разметки: сама разметка конструктор вида без
    /// параметров не знает, какую модель обновления показать. Повторная передача той же
    /// модели ничего не делает.
    /// </remarks>
    public void Attach(UpdateViewModel updates)
    {
        ArgumentNullException.ThrowIfNull(updates);

        if (ReferenceEquals(_updates, updates))
        {
            return;
        }

        if (_updates is not null)
        {
            _updates.PropertyChanged -= OnUpdatesChanged;
        }

        _updates = updates;

        if (this.IsAttachedToVisualTree())
        {
            _updates.PropertyChanged += OnUpdatesChanged;
        }

        RefreshUpdates();
    }

    /// <summary>Обновляет сведения о сборке, моделях и логах.</summary>
    /// <remarks>
    /// Нужно и конструктору, и тому, кто показывает уже созданный вид: оболочка создаёт экран один
    /// раз при запуске, а модели к этому моменту могут быть ещё не загружены. Поэтому сведения
    /// перечитываются при каждом показе — как это делал экран настроек.
    /// </remarks>
    public void Refresh()
    {
        ShowVersion();
        ShowModels();
        ShowLogs();
        RefreshUpdates();
    }

    /// <summary>Перестраивает карточку по ширине хозяина: на телефоне она становится шторкой снизу.</summary>
    /// <param name="width">Ширина вида.</param>
    /// <param name="height">Высота вида.</param>
    /// <remarks>
    /// Порог — 600 точек, как у главного экрана и меню: карточка одна на обе раскладки, меняются
    /// только выравнивание и класс <c>bottom-sheet</c>. На столе карточка стоит по центру,
    /// на телефоне прижата к низу и растянута на всю ширину, как модалка макета about.
    /// </remarks>
    public void ApplyLayout(double width, double height)
    {
        var compact = width > 0 && height > 0 && width < CompactWidth;

        if (this.FindControl<Border>("AboutCard") is { } card)
        {
            card.Classes.Set(BottomSheetClass, compact);
            card.HorizontalAlignment = compact
                ? Avalonia.Layout.HorizontalAlignment.Stretch
                : Avalonia.Layout.HorizontalAlignment.Center;
            card.VerticalAlignment = compact
                ? Avalonia.Layout.VerticalAlignment.Bottom
                : Avalonia.Layout.VerticalAlignment.Center;
        }

        if (this.FindControl<ScrollViewer>("AboutScroller") is { } scroller)
        {
            scroller.VerticalContentAlignment = compact
                ? Avalonia.Layout.VerticalAlignment.Bottom
                : Avalonia.Layout.VerticalAlignment.Center;
        }
    }

    /// <summary>Закрывает карточку: оболочка прячет оверлей, окно закрывается.</summary>
    /// <param name="sender">Кнопка «Закрыть» или иконочная кнопка в шапке.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Копирует сведения о проблеме в буфер обмена.</summary>
    /// <param name="sender">Кнопка копирования.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnCopyReportClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _ = ViewTasks.RunAsync(CopyReportAsync, _log, "Копирование сведений о проблеме");
    }

    /// <summary>Собирает полный отчёт в фоне и кладёт его в буфер обмена в UI-потоке.</summary>
    /// <returns>Задача действия.</returns>
    /// <remarks>
    /// Чтение логов и сжатие архива уходят в <see cref="Task.Run(Action)"/>: на Android сборка
    /// отчёта занимает заметное время, и синхронный вызов замораживал бы интерфейс
    /// (<c>backend.md</c>, п. 6). Публикация результата — через <c>Dispatcher.UIThread.Post</c>:
    /// продолжение после <c>await</c> в UI-контексте гарантией не считается (D-129).
    /// </remarks>
    internal async Task CopyReportAsync()
    {
        var built = await Task.Run(() => ReportBuilder.Build()).ConfigureAwait(false);
        Dispatcher.UIThread.Post(() => FinishCopyReport(built));
    }

    /// <summary>Доводит копирование до конца в UI-потоке: текст в буфер и статус.</summary>
    /// <param name="built">Результат фоновой сборки отчёта.</param>
    private void FinishCopyReport(Result<ProblemReport> built)
    {
        if (!built.IsSuccess || built.Value is not { } report)
        {
            SetStatus(built.Error ?? ProblemReportTexts.BuildFailed);
            return;
        }

        StartCopyToClipboard(
            report.Body,
            copied => SetStatus(copied ? ProblemReportTexts.CopyStatus : ProblemReportTexts.CopyFailedStatus));
    }

    /// <summary>Собирает отчёт и открывает почтовую программу для отправки на адрес поддержки.</summary>
    /// <param name="sender">Кнопка отправки.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSendReportClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _ = ViewTasks.RunAsync(SendReportAsync, _log, "Отправка отчёта о проблеме");
    }

    /// <summary>Отправляет отчёт через платформенный канал; при отказе оставляет сведения в буфере.</summary>
    /// <returns>Задача действия.</returns>
    /// <remarks>
    /// Сборка отчёта идёт в фоне одним вызовом <see cref="ProblemReportBuilder.Build()"/>; результат,
    /// буфер обмена и статус публикуются в UI-потоке через <c>Dispatcher.UIThread.Post</c>.
    /// </remarks>
    internal async Task SendReportAsync()
    {
        var built = await Task.Run(() => ReportBuilder.Build()).ConfigureAwait(false);
        Dispatcher.UIThread.Post(() => FinishSendReport(built));
    }

    /// <summary>Доводит отправку отчёта до конца в UI-потоке: буфер, канал и статус.</summary>
    /// <param name="built">Результат фоновой сборки отчёта.</param>
    private void FinishSendReport(Result<ProblemReport> built)
    {
        if (!built.IsSuccess || built.Value is not { } report)
        {
            SetStatus(built.Error ?? ProblemReportTexts.BuildFailed);
            return;
        }

        // Текст копируется заранее: на Desktop почтовый клиент может не открыть вложение сам,
        // и буфер обмена — запасной путь отправить сведения даже без почтовой программы.
        StartCopyToClipboard(report.Body, copied =>
        {
            var result = InvokeChannel(
                () => ProblemReportChannel.SendReport(report),
                "Отправка отчёта о проблеме",
                ProblemReportTexts.SendFailed);

            if (result.IsSuccess)
            {
                SetStatus(string.IsNullOrWhiteSpace(result.Value) ? ProblemReportTexts.SendOpened(report) : result.Value!);
                return;
            }

            if (!string.IsNullOrWhiteSpace(result.Error))
            {
                ViewLogMessages.BackgroundOperationFailed(_log, "Отправка отчёта о проблеме", result.Error!);
            }

            SetStatus(copied ? ProblemReportTexts.SendFallback(report) : ProblemReportTexts.SendFallbackNoClipboard(report));
        });
    }

    /// <summary>Отправляет лог через зарегистрированное платформенное действие.</summary>
    /// <param name="sender">Кнопка «Поделиться логом».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnShareLogClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _ = ViewTasks.RunAsync(ShareLogAsync, _log, "Отправка лога");
    }

    /// <summary>Делится логом; при отказе канала копирует хвост лога в буфер обмена.</summary>
    /// <returns>Задача действия.</returns>
    internal async Task ShareLogAsync()
    {
        var prepared = await Task.Run(PrepareShareLog).ConfigureAwait(false);
        Dispatcher.UIThread.Post(() => FinishShareLog(prepared.LogPath, prepared.Package));
    }

    /// <summary>Находит текущий лог и собирает пакет отчёта в фоне.</summary>
    /// <returns>Путь к логу и пакет отчёта, если он собрался.</returns>
    private (string? LogPath, ProblemReport? Package) PrepareShareLog()
    {
        var logPath = ReportBuilder.FindLogFile();

        if (logPath is null)
        {
            return (null, null);
        }

        var built = ReportBuilder.Build();
        return (logPath, built.IsSuccess ? built.Value : null);
    }

    /// <summary>Вызывает канал отправки лога в UI-потоке; при отказе уводит чтение хвоста в фон.</summary>
    /// <param name="logPath">Путь к файлу лога.</param>
    /// <param name="package">Пакет отчёта, если он собран.</param>
    private void FinishShareLog(string? logPath, ProblemReport? package)
    {
        if (logPath is null)
        {
            SetStatus(ProblemReportTexts.LogNotFound);
            return;
        }

        var result = InvokeChannel(
            () => ProblemReportChannel.ShareLog(logPath, package),
            "Отправка лога",
            ProblemReportTexts.ShareLogFailed);

        if (result.IsSuccess)
        {
            SetStatus(string.IsNullOrWhiteSpace(result.Value) ? ProblemReportTexts.ShareLogOpened(logPath) : result.Value!);
            return;
        }

        var error = result.Error ?? ProblemReportTexts.MailUnavailable;
        ViewLogMessages.BackgroundOperationFailed(_log, "Отправка лога", error);
        _ = ViewTasks.RunAsync(
            async () =>
            {
                // Запасной путь: хвост лога в буфер обмена, чтобы игрок мог вставить его в письмо
                // даже без почтовой программы, открывающей файл. Чтение лога — тоже в фоне.
                var tail = await Task.Run(() => ProblemReportBuilder.ReadTailLines(logPath)).ConfigureAwait(false);
                Dispatcher.UIThread.Post(() => ApplyShareLogFallback(logPath, error, tail));
            },
            _log,
            "Отправка лога");
    }

    /// <summary>Показывает отказ отправки лога и кладёт его хвост в буфер обмена в UI-потоке.</summary>
    /// <param name="logPath">Путь к файлу лога.</param>
    /// <param name="error">Причина отказа канала.</param>
    /// <param name="tail">Прочитанный хвост лога или причина отказа чтения.</param>
    private void ApplyShareLogFallback(string logPath, string error, Result<IReadOnlyList<string>> tail)
    {
        if (!tail.IsSuccess)
        {
            SetStatus(ProblemReportTexts.ShareLogFallback(logPath, error));
            return;
        }

        StartCopyToClipboard(
            string.Join(Environment.NewLine, tail.Value!),
            copied => SetStatus(copied
                ? ProblemReportTexts.ShareLogFallbackWithClipboard(logPath, error)
                : ProblemReportTexts.ShareLogFallback(logPath, error)));
    }

    /// <summary>Вызывает канал, ловя непредвиденное исключение в лог и статус.</summary>
    /// <param name="action">Действие канала.</param>
    /// <param name="operation">Что выполнялось: для записи в лог.</param>
    /// <param name="failure">Понятная игроку русская причина отказа.</param>
    /// <returns>Итог действия или отказ с русским текстом.</returns>
    /// <remarks>
    /// Текст исключения в статус не попадает: на Android он английский (backend.md §3).
    /// Технические подробности остаются в логе.
    /// </remarks>
    private Result<string> InvokeChannel(Func<Result<string>> action, string operation, string failure)
    {
        try
        {
            return action();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ViewLogMessages.BackgroundOperationFailed(_log, operation, exception.Message);
            return Result<string>.Fail(failure);
        }
    }

    /// <summary>Начинает копирование текста в буфер обмена и сообщает итог в UI-потоке.</summary>
    /// <param name="text">Текст для буфера.</param>
    /// <param name="onCompleted">Что сделать с итогом в UI-потоке.</param>
    /// <remarks>
    /// Вызывается в UI-потоке: только там доступны верхний уровень и буфер обмена. Продолжение
    /// после ожидания записи публикуется обратно в UI-поток явно (D-129), поэтому обработчик
    /// <paramref name="onCompleted"/> может трогать контролы.
    /// </remarks>
    private void StartCopyToClipboard(string text, Action<bool> onCompleted)
    {
        ArgumentNullException.ThrowIfNull(onCompleted);

        Task copy;

        try
        {
            copy = ClipboardWriter is { } writer
                ? writer(text)
                : TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard
                    ? clipboard.SetTextAsync(text)
                    : throw new InvalidOperationException("буфер обмена недоступен");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ViewLogMessages.BackgroundOperationFailed(_log, "Копирование в буфер обмена", exception.Message);
            onCompleted(false);
            return;
        }

        _ = CompleteClipboardAsync(copy, onCompleted);
    }

    /// <summary>Дожидается записи в буфер обмена и возвращает итог в UI-поток.</summary>
    /// <param name="copy">Задача записи в буфер.</param>
    /// <param name="onCompleted">Что сделать с итогом в UI-потоке.</param>
    /// <returns>Задача наблюдения.</returns>
    private async Task CompleteClipboardAsync(Task copy, Action<bool> onCompleted)
    {
        var copied = true;

        try
        {
            await copy.ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ViewLogMessages.BackgroundOperationFailed(_log, "Копирование в буфер обмена", exception.Message);
            copied = false;
        }

        Dispatcher.UIThread.Post(() => onCompleted(copied));
    }

    /// <summary>Показывает статус последнего действия под кнопками отчёта.</summary>
    /// <param name="text">Текст статуса; пустая строка скрывает элемент.</param>
    internal void SetStatus(string text)
    {
        if (this.FindControl<TextBlock>("ReportStatusText") is { } status)
        {
            status.Text = text;
            status.IsVisible = !string.IsNullOrEmpty(text);
        }
    }

    /// <summary>Показывает номер сборки и её полное имя в подсказке.</summary>
    /// <remarks>
    /// Показываем версию без хвоста коммита, а полную строку — в подсказке: она нужна
    /// для диагностики, но не для игрока. Локальная сборка помечается словом, иначе
    /// заводское «1.0.0» выглядит как номер выпуска.
    /// </remarks>
    private void ShowVersion()
    {
        if (this.FindControl<TextBlock>("AboutTitle") is { } titleText)
        {
            // Номер — из того же источника, что у проверки обновлений и меню: одна версия на всё
            // приложение. Строка не собирается заново из отдельных чисел, поэтому трёхзначный
            // патч выпуска (0.2.100) не может превратиться в 0.2.1 (находка QA 2026-10-17).
            titleText.Text = $"{AppIdentity.Name} {AppVersion.Display}";
            ToolTip.SetTip(titleText, $"Сборка: {AppVersion.InformationalVersion}");
        }
    }

    /// <summary>Строка версии прежнего формата экрана «О программе» (оставлена для совместимости).</summary>
    /// <param name="informational">Строка версии из сборки головы: «0.2.100+коммит».</param>
    /// <param name="official">Сборку собрал CI, то есть это выпуск, а не локальная сборка.</param>
    /// <returns>Например, «Версия: 0.2.100»; у локальной сборки — с пометкой.</returns>
    /// <remarks>
    /// Экран по макету about показывает версию в заголовке «Го: настольная игра …», поэтому строка осталась
    /// только для проверок совместимости и не выводится в разметке. Хвост коммита отбрасывается,
    /// как и в модели обновления, чтобы номер был чистым номером.
    /// </remarks>
    internal static string VersionLine(string? informational, bool official) =>
        $"Версия: {AppVersion.DisplayFor(informational, official)}";

    /// <summary>Показывает состояние моделей, о котором сообщила голова платформы.</summary>
    /// <remarks>
    /// Состояние заполняет голова: на Android — после копирования моделей из пакета,
    /// на настольных системах — при поиске каталога models. Пусто — голова не сообщала.
    /// </remarks>
    private void ShowModels()
    {
        if (this.FindControl<TextBlock>("ModelsText") is { } modelsText)
        {
            modelsText.Text = global::GoEngine.App.App.ModelsStatus ?? ModelStatusText.Unknown;
        }
    }

    /// <summary>Пояснение к пути логов: на телефоне папка лежит на внешнем носителе.</summary>
    /// <remarks>
    /// Без пояснения путь <c>Android/data/…</c> выглядит как служебный, и игрок не понимает,
    /// куда идти за файлом (жалоба 2026-10-10: «записанный путь логов не существует на телефоне»).
    /// </remarks>
    private static string LogHint => OperatingSystem.IsAndroid()
        ? " (папка приложения на телефоне: Android/data/com.goengine.app/files/logs)"
        : string.Empty;

    /// <summary>Показывает каталог логов, сообщение о сбое прошлого запуска и кнопку открытия папки.</summary>
    /// <remarks>
    /// Кнопка открытия видна только там, где голова задала обработчик: на Android открывать
    /// нечего, и там игрок видит путь к файлам, который можно переписать или переслать.
    /// Сообщение о сбое живёт до конца сеанса: файл-признак уже прочитан и удалён, поэтому
    /// вечно оно не показывается, а копия лога остаётся в каталоге.
    /// </remarks>
    private void ShowLogs()
    {
        if (this.FindControl<TextBlock>("LogsText") is { } logsText)
        {
            logsText.Text = AppLog.IsFileLogging
                ? $"Логи: {AppLog.Directory}{LogHint}"
                : "Логи: файл недоступен, игра работает без записи";
        }

        if (AppLog.PreviousCrash is { } crash)
        {
            if (this.FindControl<TextBlock>("CrashText") is { } crashText)
            {
                crashText.Text = crash.Summary;
            }

            if (this.FindControl<Border>("CrashChip") is { } crashChip)
            {
                crashChip.IsVisible = true;
            }
        }

        if (this.FindControl<Button>("OpenLogsButton") is { } openButton)
        {
            openButton.IsVisible = global::GoEngine.App.App.OpenLogsDirectory is not null;
        }
    }

    /// <summary>Открывает папку с логами средствами платформы.</summary>
    /// <param name="sender">Кнопка открытия.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnOpenLogsClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        if (global::GoEngine.App.App.OpenLogsDirectory is { } open && AppLog.Directory is { Length: > 0 } directory)
        {
            open(directory);
        }
    }

    /// <summary>Подписывается на модель обновления, пока вид показан.</summary>
    /// <param name="e">Признак подключения к дереву видов.</param>
    /// <remarks>
    /// Подписка ставится и снимается вместе с показом: диалог в настольном окне создаётся заново
    /// на каждое открытие, а модель обновления живёт всё приложение — без снятия подписки она
    /// держала бы закрытые виды.
    /// </remarks>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        if (_updates is not null)
        {
            // Снятие перед подпиской: повторное подключение того же вида не должно удваивать
            // обработчик — иначе на каждое изменение состояния полоса обновлялась бы дважды.
            _updates.PropertyChanged -= OnUpdatesChanged;
            _updates.PropertyChanged += OnUpdatesChanged;
        }

        Refresh();
    }

    /// <summary>Снимает подписку на модель обновления.</summary>
    /// <param name="e">Признак отключения от дерева видов.</param>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_updates is not null)
        {
            _updates.PropertyChanged -= OnUpdatesChanged;
        }

        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Показывает изменившееся состояние обновления.</summary>
    /// <param name="sender">Модель обновления.</param>
    /// <param name="e">Имя изменившегося свойства; не используется.</param>
    private void OnUpdatesChanged(object? sender, PropertyChangedEventArgs e) => RefreshUpdates();

    /// <summary>Запускает проверку обновления.</summary>
    /// <param name="sender">Кнопка «Проверить обновления».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Обработчик не <c>async void</c> (<c>AGENTS.md</c>, п. 11): задача запускается отдельно,
    /// а ход дела и исход показывает модель обновления — та же, что и у приглашения в оболочке.
    /// </remarks>
    private void OnCheckUpdatesClick(object? sender, RoutedEventArgs e)
    {
        if (_updates is not { } updates)
        {
            return;
        }

        _ = ViewTasks.RunAsync(
            async () =>
            {
                _ = await updates.CheckAsync().ConfigureAwait(true);
            },
            _log,
            "Проверка обновления");
    }

    /// <summary>Скачивает и устанавливает найденное обновление.</summary>
    /// <param name="sender">Кнопка «Обновить сейчас».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnInstallUpdateClick(object? sender, RoutedEventArgs e)
    {
        if (_updates is not { } updates)
        {
            return;
        }

        _ = ViewTasks.RunAsync(
            async () =>
            {
                _ = await updates.DownloadAndInstallAsync().ConfigureAwait(true);
            },
            _log,
            "Установка обновления");
    }

    /// <summary>Останавливает скачивание обновления.</summary>
    /// <param name="sender">Кнопка «Отмена».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnCancelUpdateClick(object? sender, RoutedEventArgs e) => _updates?.Cancel();

    /// <summary>Показывает состояние обновления: строку, полосу хода и кнопки.</summary>
    /// <remarks>
    /// Ничего не решает: состояние целиком берётся у модели обновления. Иначе проценты на этом
    /// экране и в приглашении считались бы двумя разными способами и расходились.
    /// </remarks>
    private void RefreshUpdates()
    {
        if (_updates is not { } updates)
        {
            // До передачи модели (разметка и дизайнер) показывать нечего: кнопки не действуют.
            if (this.FindControl<TextBlock>("UpdateStatusText") is { } emptyStatus)
            {
                emptyStatus.Text = string.Empty;
            }

            return;
        }

        if (this.FindControl<TextBlock>("UpdateStatusText") is { } status)
        {
            status.Text = updates.StatusText;
        }

        if (this.FindControl<ProgressBar>("UpdateProgressBar") is { } bar)
        {
            // Установку по шагам не измерить: полоса идёт сама, а не показывает выдуманные проценты.
            // Сама полоса видна всегда, как в макете about: без хода она пустая, а не исчезает.
            bar.IsIndeterminate = updates.IsProgressIndeterminate;
            bar.Value = updates.Percent;
            bar.IsVisible = true;
        }

        if (this.FindControl<Button>("InstallUpdateButton") is { } installButton)
        {
            installButton.IsVisible = updates.IsUpdateNowVisible;
        }

        if (this.FindControl<Button>("CancelUpdateButton") is { } cancelButton)
        {
            cancelButton.IsVisible = updates.IsCancelVisible;
        }

        var busy = updates.Stage == UpdateStage.Checking
            || updates.Stage == UpdateStage.Downloading
            || updates.Stage == UpdateStage.Installing;

        foreach (var name in UpdateButtons)
        {
            if (this.FindControl<Button>(name) is { } button)
            {
                button.IsEnabled = !busy;
            }
        }
    }
}

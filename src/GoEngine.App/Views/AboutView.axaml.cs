using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.Services.Updates;
using GoEngine.App.ViewModels;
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
        ShowLogSharing();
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

    /// <summary>Показывает кнопку шаринга лога там, где платформа зарегистрировала действие.</summary>
    /// <remarks>
    /// Локальная часть канала поддержки (G1#10): путь к логам уже показан выше, а инструкция
    /// уходит в сведения о проблеме. Пересылка файла на Android требует отдельной головы
    /// и остаётся за её пределами.
    /// </remarks>
    private void ShowLogSharing()
    {
        if (this.FindControl<Button>("ShareLogButton") is { } shareButton)
        {
            shareButton.IsVisible = LogSharing.IsAvailable;
        }
    }

    /// <summary>Инструкция игроку для сообщения о проблеме.</summary>
    private const string ProblemReportInstructions =
        "Опишите шаги, что вы делали, что ожидали и что получилось. Укажите версию из первой строки "
        + "и приложите лог из папки выше (или копию из сообщения о сбое).";

    /// <summary>Закрывает карточку: оболочка прячет оверлей, окно закрывается.</summary>
    /// <param name="sender">Кнопка «Закрыть» или иконочная кнопка в шапке.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Копирует сведения о проблеме в буфер обмена: версию, модели и путь логов.</summary>
    /// <param name="sender">Кнопка копирования.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnCopyReportClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _ = CopyReportAsync();
    }

    /// <summary>Копирует сведения о проблеме в буфер обмена.</summary>
    /// <returns>Задача копирования.</returns>
    internal async Task CopyReportAsync()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        try
        {
            await clipboard.SetTextAsync(ProblemReportText());
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ViewLogMessages.BackgroundOperationFailed(
                AppLog.For<AboutView>(),
                "Копирование сведений о проблеме",
                exception.Message);
        }
    }

    /// <summary>Отправляет лог через зарегистрированное платформенное действие.</summary>
    /// <param name="sender">Кнопка «Поделиться логом».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnShareLogClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _ = ShareLogAsync();
    }

    /// <summary>Вызывает шаринг лога и пишет отказ в лог.</summary>
    /// <returns>Задача действия.</returns>
    internal Task ShareLogAsync()
    {
        var result = LogSharing.Share();
        if (!result.IsSuccess)
        {
            ViewLogMessages.BackgroundOperationFailed(
                AppLog.For<AboutView>(),
                "Отправка лога",
                result.Error ?? "шаринг недоступен");
        }

        return Task.CompletedTask;
    }

    /// <summary>Собирает текст сведений о проблеме для буфера обмена.</summary>
    /// <returns>Версия, состояние моделей, путь логов и подсказка, что описать.</returns>
    internal string ProblemReportText()
    {
        var version = this.FindControl<TextBlock>("AboutTitle")?.Text ?? string.Empty;
        var models = this.FindControl<TextBlock>("ModelsText")?.Text ?? string.Empty;
        var logs = this.FindControl<TextBlock>("LogsText")?.Text ?? string.Empty;

        return string.Join(
            Environment.NewLine,
            version,
            models,
            logs,
            ProblemReportInstructions);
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

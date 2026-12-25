using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Views;

/// <summary>Главное окно партии: доска с панелью статуса и меню.</summary>
/// <remarks>
/// Доска и панель живут в <see cref="BoardView"/>: тот же вид использует мобильная версия
/// (`GoEngine.App.Android`). Здесь остаётся то, чего на Android нет, — меню, диалог настроек
/// и выбор файлов партии.
/// </remarks>
public sealed partial class MainWindow : Window
{
    /// <summary>Оболочка режимов, созданная с явной моделью.</summary>
    private readonly ShellView _shell;

    /// <summary>Логгер окна: сюда попадают отказы сохранения настроек.</summary>
    private readonly ILogger _log = AppLog.For<MainWindow>();

    /// <summary>Сохранение настроек партии: по умолчанию в файл, в тестах подменяется.</summary>
    internal Func<AppSettings, Result> SaveSettings { get; set; } = static settings => SettingsStore.Save(settings);

    /// <summary>Создаёт окно партии с готовой моделью оболочки.</summary>
    /// <param name="shell">Модель оболочки: режимы, партия, обучение и обновление.</param>
    /// <exception cref="ArgumentNullException">Модель оболочки не задана.</exception>
    /// <exception cref="DomainException">В разметке окна нет хоста оболочки.</exception>
    /// <remarks>
    /// Своей копии настроек у окна нет: их единственный источник — модель представления партии.
    /// Пока копия была, диалог настроек показывал «25 кю», когда панель играла «10 кю»
    /// (жалоба пользователя 2026-10-03 «не синхронизирован уровень AI»). Оболочка создаётся
    /// здесь с явной моделью: разметка окна больше не вызывает конструктор вида без параметров.
    /// </remarks>
    public MainWindow(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);

        AvaloniaXamlLoader.Load(this);

        _shell = new ShellView(shell);

        if (this.FindControl<ContentControl>("ModeShellHost") is not { } host)
        {
            throw new DomainException("В окне нет места для оболочки режимов: разметка окна повреждена.");
        }

        host.Content = _shell;

        DataContext = ViewModel;

        Wire("NewGameItem", OnNewGameClick);
        Wire("SettingsItem", OnSettingsClick);
        Wire("NetworkItem", OnNetworkClick);
        Wire("LeaveNetworkItem", OnLeaveNetworkClick);
        Wire("ResignNetworkItem", OnResignNetworkClick);
        Wire("FinishGameItem", OnFinishGameClick);
        Wire("SaveGameItem", OnSaveGameClick);
        Wire("LoadGameItem", OnLoadGameClick);
        Wire("ExitItem", OnExitClick);
        Wire("HomeItem", OnHomeClick);
        Wire("AboutItem", OnAboutClick);

        // Настольные настройки открывает пункт меню «Настройка партии…» — панель партии их
        // больше не дублирует (D-139). Подписка нужна видам, которые зовут ShowSettings сами
        // (мобильная раскладка показывает тот же SettingsView поверх доски): на настольной
        // раскладке событие открывает окно.
        // Сохранение и загрузку вид делает сам (через потоки), поэтому пункты меню
        // вызывают те же методы вида — второго пути для этих действий нет.
        Board.SettingsRequested += (_, _) =>
            _ = ViewTasks.RunAsync(OpenSettingsAsync, _log, "Открытие настроек");

        // Меню действует на партию: в режиме задач его пункты недоступны, чтобы «Новая партия»
        // и «Сохранить» не срабатывали неожиданно.
        Shell.Shell.PropertyChanged += OnShellPropertyChanged;
        ViewModel.PropertyChanged += OnGamePropertyChanged;
        UpdateMenu();
    }

    /// <summary>Модель представления партии.</summary>
    public MainViewModel ViewModel => Board.ViewModel;

    /// <summary>Оболочка режимов: в ней живут виды партии и задач.</summary>
    private ShellView Shell => _shell;

    /// <summary>Доска с панелью статуса — внутри оболочки режимов.</summary>
    private BoardView Board => Shell.GameArea
        ?? throw new DomainException("В оболочке нет вида партии: разметка окна повреждена.");

    /// <summary>Включает и выключает меню при смене режима.</summary>
    /// <param name="sender">Модель оболочки.</param>
    /// <param name="e">Имя изменившегося свойства.</param>
    private void OnShellPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ShellViewModel.IsGameMode))
        {
            UpdateMenu();
        }
    }

    /// <summary>Приводит доступность меню партии в соответствие с текущим режимом.</summary>
    /// <remarks>
    /// Выключается только меню партии: «Справка» с «О программе» доступна в любом режиме —
    /// сведения о программе к партии не относятся (замечание пользователя 2026-10-06).
    /// </remarks>
    private void OnGamePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsNetworkGame) or nameof(MainViewModel.IsNetworkMyTurn))
        {
            UpdateMenu();
        }
    }

    private void UpdateMenu()
    {
        if (this.FindControl<MenuItem>("GameMenuItem") is { } gameItem)
        {
            gameItem.IsEnabled = Shell.Shell.IsGameMode;
        }

        var network = ViewModel.IsNetworkGame;
        // Ищем как Control: тип пункта в разметке может быть MenuItem, Separator или иным.
        // FindControl<MenuItem> на Separator бросал InvalidOperationException и ронял конструктор
        // окна (v0.2.112 Desktop не запускалась).
        foreach (var name in new[] { "NewGameItem", "SettingsItem", "FinishGameItem", "SaveGameItem", "LoadGameItem", "NetworkItem" })
        {
            if (this.FindControl<Control>(name) is { } item)
            {
                item.IsVisible = !network;
            }
        }

        foreach (var name in new[] { "LeaveNetworkItem", "ResignNetworkItem", "NetworkSeparator" })
        {
            if (this.FindControl<Control>(name) is { } item)
            {
                item.IsVisible = network;
            }
        }

        if (this.FindControl<MenuItem>("ResignNetworkItem") is { } resign)
        {
            resign.IsEnabled = ViewModel.IsNetworkMyTurn;
        }
    }

    /// <summary>Подписывает пункт меню на обработчик.</summary>
    /// <param name="name">Имя пункта меню.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void Wire(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<MenuItem>(name) is { } item)
        {
            item.Click += handler;
        }
    }

    /// <summary>Начинает новую партию по текущим настройкам.</summary>
    /// <param name="sender">Пункт меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnNewGameClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(ViewModel.StartNewGameAsync, _log, "Новая партия");

    /// <summary>Открывает настройки и начинает партию с новыми значениями.</summary>
    /// <param name="sender">Пункт меню.</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Обработчик синхронный, а ожидание диалога вынесено в <see cref="OpenSettingsAsync"/>:
    /// <c>async void</c> в проекте запрещён (<c>AGENTS.md</c>, п. 11), а блокировать поток UI нельзя.
    /// </remarks>
    private void OnSettingsClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(OpenSettingsAsync, _log, "Открытие настроек");

    /// <summary>Возвращает на главный экран — выбор режима.</summary>
    /// <param name="sender">Пункт «Вид → Главная».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// В настольной строке режимов пункта «Главная» нет: пять кнопок в строке спорили бы
    /// за место на узком окне 760 точек. Меню окна решает то же, не трогая раскладку режимов.
    /// </remarks>
    private void OnHomeClick(object? sender, RoutedEventArgs e) => Shell.NavigateHome();

    /// <summary>Открывает сетевое лобби из меню настольного окна.</summary>
    /// <param name="sender">Пункт «Игра с другом…».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnNetworkClick(object? sender, RoutedEventArgs e) => Shell.ShowNetworkLobby();

    private void OnLeaveNetworkClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(ViewModel.LeaveNetworkGameAsync, _log, "Выход из сети");

    private void OnResignNetworkClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(ViewModel.ResignNetworkAsync, _log, "Сдача в сетевой партии");

    /// <summary>Спрашивает подтверждение конца партии — тем же вопросом, что и телефон.</summary>
    /// <param name="sender">Пункт меню «Закончить партию…».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Сам вопрос живёт в виде партии: он один на обе раскладки, и второй его копии в окне нет.
    /// Пункт меню доступен только у идущей начатой партии — это решает привязка к модели
    /// (<c>CanFinishGame</c>), а не окно.
    /// </remarks>
    private void OnFinishGameClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        Board.ShowFinishConfirm();
    }

    /// <summary>Показывает диалог настроек и сохраняет выбранные значения.</summary>
    /// <returns>Задача показа диалога.</returns>
    /// <remarks>
    /// Настройки не применяются к текущей партии: пересоздаёт её только сам игрок — пунктом
    /// «Новая партия». Правило подсчёта и звук действуют сразу и партию не трогают.
    /// </remarks>
    private async Task OpenSettingsAsync()
    {
        // Наличие модели считает модель представления: у неё те же оценщик и набор размеров,
        // что у приложения, но окно не читает статические поля само (D-059).
        // Настройки для показа берутся у модели представления: она один источник правды,
        // и диалог не может разойтись с панелью партии (жалоба 2026-10-03).
        var openedWith = ViewModel.Settings;
        var openedWithTheme = Shell.Shell.Theme;
        var dialog = new SettingsWindow(openedWith, ViewModel.HasModelFor, openedWithTheme);

        // Система подсчёта действует сразу, как и на телефоне: окно показывает свой экземпляр
        // вида настроек, поэтому подписку ставит хозяин окна — тем же общим способом, что и вид
        // партии. Партия не пересоздаётся: система лишь выбирает, по какой величине называть
        // победителя (H1).
        SettingsView.ApplyScoringRuleOnChange(dialog.Settings, ViewModel);

        // Тема тоже применяется сразу: оболочка меняет скин и запоминает выбор. По «Отмене»
        // и крестику вернём её к снимку на входе тем же путём.
        SettingsView.ApplyThemeOnChange(dialog.Settings, Shell.Shell);

        var accepted = await dialog.ShowDialog<bool>(this);

        if (!accepted)
        {
            // «Отмена» и крестик окна: правило подсчёта, звук и тема действуют сразу, пока окно
            // открыто, поэтому возвращаем их по снимку на входе — ни партия, ни файл не тронуты
            // (жалоба пользователя 2026-10-03 «не хватает кнопки отмена»).
            ViewModel.ScoringRule = openedWith.ToScoringRule();
            StoneSoundPlayer.SoundEnabled = openedWith.SoundEnabled;
            Shell.Shell.SelectTheme(openedWithTheme);

            return;
        }

        var chosen = dialog.Selected;

        // «Сохранить»: выбор попадает в файл и приводится в соответствие с партией — уровень
        // начинает играть со следующего хода соперника, а новый размер доски, цвет или коми
        // начинают новую партию. Иначе панель и настройки снова разошлись бы (жалоба 2026-10-03).
        SaveChosenSettings(chosen);
        await ViewTasks.RunAsync(() => ViewModel.ApplyChosenSettingsAsync(chosen), _log, "Применение настроек")
            .ConfigureAwait(true);
    }

    /// <summary>Сохраняет выбранные настройки и сообщает игроку об отказе записи.</summary>
    /// <param name="chosen">Выбранные настройки партии.</param>
    /// <returns><c>true</c>, если файл настроек записан.</returns>
    /// <remarks>
    /// Отказ записи не мешает применению выбора к партии, но игрок видит причину подсказкой
    /// партии, а не узнаёт о потере настроек только после перезапуска (G1#2).
    /// </remarks>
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
        Board.ShowHint(reason);

        return false;
    }

    /// <summary>Сохраняет партию в SGF.</summary>
    /// <param name="sender">Пункт меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSaveGameClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(Board.SaveGameAsync, _log, "Сохранение партии");

    /// <summary>Загружает партию из SGF.</summary>
    /// <param name="sender">Пункт меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnLoadGameClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(Board.LoadGameAsync, _log, "Загрузка партии");

    /// <summary>Закрывает окно.</summary>
    /// <param name="sender">Пункт меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnExitClick(object? sender, RoutedEventArgs e) => Close();

    /// <summary>Показывает окно «О программе».</summary>
    /// <param name="sender">Пункт меню.</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Обработчик синхронный, а ожидание диалога вынесено в <see cref="OpenAboutAsync"/>:
    /// <c>async void</c> в проекте запрещён (<c>AGENTS.md</c>, п. 11), а блокировать поток UI нельзя.
    /// </remarks>
    private void OnAboutClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(OpenAboutAsync, _log, "О программе");

    /// <summary>Открывает окно «О программе» как диалог главного окна.</summary>
    /// <returns>Задача показа диалога.</returns>
    private async Task OpenAboutAsync() => await new AboutWindow(Shell.Shell.Updates).ShowDialog(this);
}

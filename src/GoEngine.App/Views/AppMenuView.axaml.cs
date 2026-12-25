using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using GoEngine.App.Services;
using GoEngine.App.Services.Updates;
// ThemeChoice — из Services: оформление это свойство приложения, а не партии.
using GoEngine.App.ViewModels;

namespace GoEngine.App.Views;

/// <summary>Общее меню приложения по макету menu: шапка, оформление, «О программе», словарь и выход.</summary>
/// <remarks>
/// <para>
/// Вид создаётся оболочкой с готовой моделью; конструктора без зависимостей и чтения файлов
/// настроек в самом виде нет.
/// </para>
/// <para>
/// Это раздел «Меню» нижней навигации телефона. Всё, что здесь есть, принадлежит приложению,
/// а не партии: оформление, справка, словарь, сведения о сборке и выход. Меню партии и
/// «Настройка партии» живут в разделе «Партия» — они действуют на партию (замечание пользователя
/// 2026-10-06; <c>DECISIONS.md</c>, D-075).
/// </para>
/// <para>
/// Своих решений вид не принимает: возврат на главную, выбор темы, «О программе», словарь и
/// выход — события или вызовы модели оболочки. Экраны поверх оболочки показывает она
/// (<see cref="ShellView"/>), а вид только сообщает о нажатии.
/// </para>
/// </remarks>
public sealed partial class AppMenuView : UserControl
{
    /// <summary>Порог телефонной раскладки: тот же, что у главного экрана и настройки ИИ.</summary>
    private const double CompactWidth = 600;

    /// <summary>Полная подпись тёмного скина по спеке — для стола и доступного имени.</summary>
    private const string ObsidianFullLabel = "Обсидиан и нефрит";

    /// <summary>Короткая подпись тёмного скина для телефона — как в мобильном макете.</summary>
    private const string ObsidianCompactLabel = "Обсидиан";

    private readonly Border? _topBar;
    private readonly TextBlock? _shellTitle;
    private readonly Border? _card;
    private readonly TextBlock? _title;
    private readonly Border? _segments;
    private readonly TextBlock? _obsidianLabel;
    private readonly Button? _skinCedarButton;
    private readonly Button? _skinObsidianButton;

    /// <summary>Раскладка уже применена: до первого вызова размеров экрана ещё нет.</summary>
    private bool _layoutApplied;

    /// <summary>Карточка на всю ширину с телефонными отступами и компактным заголовком.</summary>
    private bool _compact;

    /// <summary>Создаёт вид общего меню с моделью оболочки.</summary>
    /// <param name="shell">Модель оболочки: в ней режим и его переключение.</param>
    public AppMenuView(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);

        Shell = shell;

        AvaloniaXamlLoader.Load(this);

        DataContext = shell;

        _topBar = this.FindControl<Border>("MenuTopBar");
        _shellTitle = this.FindControl<TextBlock>("MenuShellTitle");
        _card = this.FindControl<Border>("MenuCard");
        _title = this.FindControl<TextBlock>("TitleText");
        _segments = this.FindControl<Border>("ThemeSegments");
        _obsidianLabel = this.FindControl<TextBlock>("ThemeObsidianLabel");
        _skinCedarButton = this.FindControl<Button>("SkinCedarButton");
        _skinObsidianButton = this.FindControl<Button>("SkinObsidianButton");

        // Версия — та же, что на экране «О программе» и на главном: игрок видит одно и то же число.
        if (this.FindControl<TextBlock>("VersionText") is { } versionText)
        {
            versionText.Text = $"Go Engine {AppVersion.Display}";
        }

        WireButton("MenuBackButton", OnHomeClick);
        WireButton("SkinCedarButton", OnSkinCedarClick);
        WireButton("SkinObsidianButton", OnSkinObsidianClick);
        WireButton("ThemeAutoButton", OnSystemThemeClick);
        WireButton("ThemeCedarButton", OnLightThemeClick);
        WireButton("ThemeObsidianButton", OnDarkThemeClick);
        WireButton("AboutRow", OnAboutClick);
        WireButton("GlossaryRow", OnGlossaryClick);
        WireButton("ExitRow", OnExitClick);

        SetTheme(shell.Theme);

        // До первого измерения размер неизвестен: оставляем настольную раскладку из разметки.
        ApplyLayout(0);
    }

    /// <summary>Запрошен возврат на главный экран: кнопка «←» в шапке меню.</summary>
    public event EventHandler? HomeRequested;

    /// <summary>Запрошен экран «О программе».</summary>
    public event EventHandler? AboutRequested;

    /// <summary>Запрошен словарь терминов.</summary>
    public event EventHandler? GlossaryRequested;

    /// <summary>Запрошен выход из игры.</summary>
    public event EventHandler? ExitRequested;

    /// <summary>Модель оболочки: её раздел показывает вид.</summary>
    public ShellViewModel Shell { get; }

    /// <summary>Включена телефонная раскладка: карточка на всю ширину, заголовок компактный.</summary>
    public bool IsCompactLayout => _compact;

    /// <summary>Показывает причину отказа сохранения оформления или прячет её.</summary>
    /// <param name="message">Текст ошибки; <c>null</c> — отказа нет.</param>
    internal void ShowThemeError(string? message)
    {
        if (this.FindControl<TextBlock>("ThemeErrorText") is not { } error)
        {
            return;
        }

        error.Text = message ?? string.Empty;
        error.IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    /// <summary>Отмечает на переключателе скина фактический внешний вид.</summary>
    /// <param name="theme">Выбранное оформление: авто, светлое или тёмное.</param>
    /// <param name="actualTheme">
    /// Фактическая тема при системном режиме; <c>null</c> — взять текущую тему приложения
    /// (<see cref="Application.ActualThemeVariant"/>) или светлую, если приложения ещё нет.
    /// </param>
    public void SetTheme(ThemeChoice theme, ThemeVariant? actualTheme = null)
    {
        ArgumentNullException.ThrowIfNull(theme);

        var actual = actualTheme ?? Application.Current?.ActualThemeVariant;
        var dark = theme == ThemeChoice.Dark
            || (theme == ThemeChoice.System && actual == ThemeVariant.Dark);

        _skinCedarButton?.Classes.Set("active", !dark);
        _skinObsidianButton?.Classes.Set("active", dark);
    }

    /// <summary>Раскладывает шапку и карточку меню по ширине вида: стол или телефон.</summary>
    /// <param name="width">Ширина вида; 0 — размер ещё не известен.</param>
    /// <remarks>
    /// Решение принимает оболочка по настоящему размеру вида и передаёт сюда — как у главного
    /// экрана и настройки партии. На узкой ширине карточка растягивается, поля становятся
    /// телефонными (14/12/16 по макету), шапка, заголовок и сегменты получают класс compact,
    /// а подпись «Обсидиан и нефрит» сокращается до «Обсидиан»: полная в треть сегмента не
    /// помещается.
    /// </remarks>
    public void ApplyLayout(double width)
    {
        var compact = width > 0 && width < CompactWidth;
        var layoutChanged = !_layoutApplied || compact != _compact;

        _layoutApplied = true;
        _compact = compact;

        if (_card is not null)
        {
            _card.HorizontalAlignment = compact
                ? Avalonia.Layout.HorizontalAlignment.Stretch
                : Avalonia.Layout.HorizontalAlignment.Center;
            _card.Margin = compact ? new Thickness(14, 12, 14, 16) : new Thickness(34, 22, 34, 28);
            // Общий стиль app-card даёт первому StackPanel отступ 12,10: вместе с Padding
            // карточки получаются отступы макета 24,22 на столе и 16,16/14 на телефоне.
            _card.Padding = compact ? new Thickness(4, 6, 4, 4) : new Thickness(12, 12);
        }

        if (!layoutChanged)
        {
            return;
        }

        _topBar?.Classes.Set("compact", compact);
        _shellTitle?.Classes.Set("compact", compact);
        _title?.Classes.Set("compact", compact);
        _segments?.Classes.Set("compact", compact);

        if (_obsidianLabel is not null)
        {
            _obsidianLabel.Text = compact ? ObsidianCompactLabel : ObsidianFullLabel;
        }
    }

    /// <summary>Возвращает игрока на главный экран: оболочка закрывает открытые слои.</summary>
    /// <param name="sender">Кнопка «←» в шапке меню.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnHomeClick(object? sender, RoutedEventArgs e) => HomeRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Включает светлое оформление «Тёплый кедр» каплей в шапке.</summary>
    /// <param name="sender">Капля «Тёплый кедр».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSkinCedarClick(object? sender, RoutedEventArgs e) => Shell.SelectTheme(ThemeChoice.Light);

    /// <summary>Включает тёмное оформление «Обсидиан и нефрит» каплей в шапке.</summary>
    /// <param name="sender">Капля «Обсидиан и нефрит».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSkinObsidianClick(object? sender, RoutedEventArgs e) => Shell.SelectTheme(ThemeChoice.Dark);

    /// <summary>Включает оформление «Авто»: скин следует системной теме.</summary>
    /// <param name="sender">Сегмент «Авто».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSystemThemeClick(object? sender, RoutedEventArgs e) => Shell.SelectTheme(ThemeChoice.System);

    /// <summary>Включает светлое оформление «Тёплый кедр».</summary>
    /// <param name="sender">Сегмент «Тёплый кедр».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnLightThemeClick(object? sender, RoutedEventArgs e) => Shell.SelectTheme(ThemeChoice.Light);

    /// <summary>Включает тёмное оформление «Обсидиан и нефрит».</summary>
    /// <param name="sender">Сегмент «Обсидиан и нефрит».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnDarkThemeClick(object? sender, RoutedEventArgs e) => Shell.SelectTheme(ThemeChoice.Dark);

    /// <summary>Показывает «О программе»: экран открывает оболочка, он перекрывает её целиком.</summary>
    /// <param name="sender">Строка «О программе».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnAboutClick(object? sender, RoutedEventArgs e) => AboutRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Просит словарь терминов: экран открывает оболочка, он перекрывает её целиком.</summary>
    /// <param name="sender">Строка «Словарь терминов».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnGlossaryClick(object? sender, RoutedEventArgs e) => GlossaryRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Просит выход из игры: спрашивает подтверждение оболочка.</summary>
    /// <param name="sender">Строка «Выход».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnExitClick(object? sender, RoutedEventArgs e) => ExitRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Подписывает строку меню на обработчик нажатия.</summary>
    /// <param name="name">Имя строки в разметке.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void WireButton(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click += handler;
        }
    }
}

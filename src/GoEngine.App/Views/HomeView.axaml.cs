using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using GoEngine.App.Services;
using GoEngine.App.Services.Updates;

namespace GoEngine.App.Views;

/// <summary>Главный экран приложения: верхняя полоса, заголовок и четыре карточки выбора.</summary>
/// <remarks>
/// <para>
/// Первый экран вместо доски: приложение запускалось прямо в партию, и ребёнку было непонятно,
/// что игра с ИИ уже идёт (замечание пользователя 2026-11-09). Теперь на экране верхняя полоса
/// с брендом, переключателем скина и версией, надзаголовок с заголовком и четыре равноправные
/// карточки: «Партия с ИИ» (акцентная), «Партия с другом», «Обучение» и «Меню».
/// На рабочем столе они стоят сеткой 2×2, на телефоне — одним столбцом.
/// </para>
/// <para>
/// Своих решений вид не принимает: карточки и переключатель скина поднимают события, а показывает
/// нужный раздел и применяет тему оболочка (<see cref="ShellView"/>). Так переходы проверяются
/// тестом без окна, и у экрана нет второго места, где меняется режим приложения.
/// </para>
/// </remarks>
public sealed partial class HomeView : UserControl
{
    /// <summary>Ширина, ниже которой карточки встают в один столбец: телефон и узкое окно.</summary>
    /// <remarks>
    /// 600 точек — между телефоном (360) и настольным окном (760 и больше): четырём карточкам
    /// в сетке 2×2 нужно по 280–300 точек на подпись, значок и шеврон, а на телефоне они
    /// не помещаются.
    /// </remarks>
    private const double CompactWidth = 600;

    /// <summary>Отступ страницы от краёв: тот же, что у остальных экранов приложения.</summary>
    private const double PageMargin = 20;

    /// <summary>Ширина колонки карточек на большом экране: дальше карточки только растягивались бы.</summary>
    private const double MaximumPageWidth = 640;

    /// <summary>Зазор между карточками: в сетке 2×2 делится пополам между соседями.</summary>
    private const double CardGap = 12;

    private readonly StackPanel? _page;
    private readonly UniformGrid? _cardsGrid;
    private readonly Button? _aiCard;
    private readonly Button? _networkCard;
    private readonly Button? _lessonCard;
    private readonly Button? _menuCard;
    private readonly TextBlock? _title;
    private readonly Border? _topBar;
    private readonly Border? _versionChip;
    private readonly TextBlock? _versionText;
    private readonly Button? _skinCedarButton;
    private readonly Button? _skinObsidianButton;

    /// <summary>Раскладка уже применена: до первого вызова размеров экрана ещё нет.</summary>
    private bool _layoutApplied;

    /// <summary>Карточки стоят в один столбец: раскладка телефона.</summary>
    private bool _compact;

    /// <summary>Создаёт главный экран с карточками выбора.</summary>
    public HomeView()
    {
        AvaloniaXamlLoader.Load(this);

        _title = this.FindControl<TextBlock>("TitleText");
        _page = this.FindControl<StackPanel>("HomeContent");
        _cardsGrid = this.FindControl<UniformGrid>("CardsGrid");
        _aiCard = this.FindControl<Button>("AiCard");
        _networkCard = this.FindControl<Button>("NetworkCard");
        _lessonCard = this.FindControl<Button>("LessonCard");
        _menuCard = this.FindControl<Button>("MenuCard");
        _topBar = this.FindControl<Border>("HomeTopBar");
        _versionChip = this.FindControl<Border>("HomeVersionChip");
        _versionText = this.FindControl<TextBlock>("HomeVersionText");
        _skinCedarButton = this.FindControl<Button>("SkinCedarButton");
        _skinObsidianButton = this.FindControl<Button>("SkinObsidianButton");

        // Версия — та же, что на экране «О программе» и в меню: игрок видит одно и то же число.
        if (_versionText is not null)
        {
            _versionText.Text = $"Go Engine {AppVersion.Display}";
        }

        WireButton("AiCard", OnAiClick);
        WireButton("NetworkCard", OnNetworkClick);
        WireButton("LessonCard", OnLessonClick);
        WireButton("MenuCard", OnMenuClick);
        WireButton("SkinCedarButton", OnCedarThemeClick);
        WireButton("SkinObsidianButton", OnObsidianThemeClick);

        // До первого измерения размер неизвестен: оставляем настольную раскладку из разметки.
        ApplyLayout(0);
    }

    /// <summary>Выбрана партия с ИИ.</summary>
    public event EventHandler? GameRequested;

    /// <summary>Выбрана партия с другом: открывается сетевое лобби.</summary>
    public event EventHandler? NetworkRequested;

    /// <summary>Выбрано обучение: уроки, разбор партий и задачи.</summary>
    public event EventHandler? LessonsRequested;

    /// <summary>Открыто общее меню приложения.</summary>
    public event EventHandler? MenuRequested;

    /// <summary>Игрок выбрал скин на главном экране: светлый кедр или тёмный обсидиан.</summary>
    /// <remarks>
    /// Событие, а не прямая смена темы: скин применяет и запоминает оболочка
    /// (<see cref="ShellView"/>), а вид только сообщает выбор. Тогда экран остаётся проверяемым
    /// без окна и не знает о хранилище оформления.
    /// </remarks>
    public event EventHandler<ThemeChoice>? ThemeRequested;

    /// <summary>Карточки стоят в один столбец: раскладка телефона.</summary>
    /// <remarks>
    /// Признак нужен проверкам: раскладка выбирается по ширине экрана, а не по платформе,
    /// поэтому её видно и без окна.
    /// </remarks>
    public bool IsCompactLayout => _compact;

    /// <summary>Отмечает выбранный скин на переключателе в верхней полосе.</summary>
    /// <param name="theme">Текущее оформление игрока: светлое, тёмное или системное.</param>
    /// <param name="actualTheme">
    /// Фактическая тема при системном режиме; <c>null</c> — взять текущую тему приложения
    /// (<see cref="Application.ActualThemeVariant"/>) или светлую, если приложения ещё нет.
    /// </param>
    /// <remarks>
    /// Выбор хранит оболочка: она вызывает этот метод при запуске и после смены темы в любом
    /// месте приложения, чтобы кольцо на переключателе не расходилось с настоящим скином.
    /// При системной теме отмечается эффективный скин: светлая система — кедр, тёмная —
    /// обсидиан. Поэтому переключатель никогда не остаётся без активной капли.
    /// </remarks>
    public void SetTheme(ThemeChoice theme, ThemeVariant? actualTheme = null)
    {
        ArgumentNullException.ThrowIfNull(theme);

        var actual = actualTheme ?? Application.Current?.ActualThemeVariant;
        var dark = theme == ThemeChoice.Dark
            || (theme == ThemeChoice.System && actual == ThemeVariant.Dark);

        _skinCedarButton?.Classes.Set("active", !dark);
        _skinObsidianButton?.Classes.Set("active", dark);
    }

    /// <summary>Применяет раскладку по ширине экрана.</summary>
    /// <param name="width">Ширина вида; 0 — размер ещё не известен.</param>
    /// <remarks>
    /// Решение принимает оболочка по настоящему размеру вида и передаёт его сюда: у экрана
    /// нет своего измерения, чтобы порог раскладки не разошёлся с порогом оболочки.
    /// На узкой ширине все четыре карточки идут в столбец, на широкой — сеткой 2×2
    /// в порядке: ИИ, друг, обучение, меню.
    /// </remarks>
    public void ApplyLayout(double width)
    {
        var compact = width > 0 && width < CompactWidth;
        var layoutChanged = !_layoutApplied || compact != _compact;

        _layoutApplied = true;
        _compact = compact;

        // Ширина колонки задаётся явно: StackPanel по центру иначе сжался бы до ширины
        // подписей, и на настольном экране карточки стояли бы узкой колонкой вместо страницы.
        if (_page is not null)
        {
            _page.Width = width > 0
                ? Math.Clamp(width - (2 * PageMargin), 0, MaximumPageWidth)
                : double.NaN;
        }

        if (!layoutChanged)
        {
            return;
        }

        // Заголовок и верхняя полоса получают мобильные размеры классом compact: значения
        // живут в общих стилях (UiStyles.Mobile.axaml), а не в локальных числах вида.
        _title?.Classes.Set("compact", compact);
        _topBar?.Classes.Set("compact", compact);

        if (_versionChip is not null)
        {
            _versionChip.IsVisible = !compact;
        }

        if (_versionText is not null)
        {
            _versionText.IsVisible = !compact;
        }

        foreach (var card in new[] { _aiCard, _networkCard, _lessonCard, _menuCard })
        {
            card?.Classes.Set("compact", compact);
        }

        if (_cardsGrid is not null)
        {
            // Две колонки на широком экране (2×2), один столбец из четырёх строк на телефоне.
            _cardsGrid.Columns = compact ? 1 : 2;
            _cardsGrid.Rows = compact ? 4 : 2;
        }

        PlaceCards(compact);
    }

    /// <summary>Расставляет карточки по выбранной раскладке.</summary>
    /// <param name="compact">Один столбец вместо сетки 2×2.</param>
    /// <remarks>
    /// Расстояние между карточками — отступами, а не RowSpacing/ColumnSpacing: этих свойств
    /// у UniformGrid в Avalonia 11.2 нет (проверено сборкой). В сетке зазор делится пополам
    /// между соседними карточками, в столбце — нижним отступом у всех, кроме последней.
    /// </remarks>
    private void PlaceCards(bool compact)
    {
        if (compact)
        {
            SetCardMargin(_aiCard, 0, 0, 0, CardGap);
            SetCardMargin(_networkCard, 0, 0, 0, CardGap);
            SetCardMargin(_lessonCard, 0, 0, 0, CardGap);
            SetCardMargin(_menuCard, 0, 0, 0, 0);
            return;
        }

        var half = CardGap / 2;

        SetCardMargin(_aiCard, 0, 0, half, half);
        SetCardMargin(_networkCard, half, 0, 0, half);
        SetCardMargin(_lessonCard, 0, half, half, 0);
        SetCardMargin(_menuCard, half, half, 0, 0);
    }

    /// <summary>Задаёт внешние отступы карточки.</summary>
    /// <param name="card">Карточка; <c>null</c> — разметка без неё.</param>
    /// <param name="left">Отступ слева.</param>
    /// <param name="top">Отступ сверху.</param>
    /// <param name="right">Отступ справа.</param>
    /// <param name="bottom">Отступ снизу.</param>
    private static void SetCardMargin(Button? card, double left, double top, double right, double bottom)
    {
        if (card is not null)
        {
            card.Margin = new Thickness(left, top, right, bottom);
        }
    }

    /// <summary>Подписывает карточку на обработчик нажатия.</summary>
    /// <param name="name">Имя карточки в разметке.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void WireButton(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click += handler;
        }
    }

    /// <summary>Игрок выбрал партию с ИИ.</summary>
    /// <param name="sender">Карточка «Партия с ИИ».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnAiClick(object? sender, RoutedEventArgs e) => GameRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Игрок выбрал партию с другом.</summary>
    /// <param name="sender">Карточка «Партия с другом».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnNetworkClick(object? sender, RoutedEventArgs e) => NetworkRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Игрок выбрал обучение.</summary>
    /// <param name="sender">Карточка «Обучение».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnLessonClick(object? sender, RoutedEventArgs e) => LessonsRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Игрок открыл общее меню.</summary>
    /// <param name="sender">Карточка «Меню».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMenuClick(object? sender, RoutedEventArgs e) => MenuRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Игрок выбрал светлый скин «Тёплый кедр».</summary>
    /// <param name="sender">Кнопка-капля кедра.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnCedarThemeClick(object? sender, RoutedEventArgs e) =>
        ThemeRequested?.Invoke(this, ThemeChoice.Light);

    /// <summary>Игрок выбрал тёмный скин «Обсидиан и нефрит».</summary>
    /// <param name="sender">Кнопка-капля обсидиана.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnObsidianThemeClick(object? sender, RoutedEventArgs e) =>
        ThemeRequested?.Invoke(this, ThemeChoice.Dark);
}

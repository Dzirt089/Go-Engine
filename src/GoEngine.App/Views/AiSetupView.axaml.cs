using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using GoEngine.App.Controls;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Views;

/// <summary>Экран настройки партии с ИИ: шапка с возвратом, предпросмотр доски, параметры партии и «Начать партию».</summary>
/// <remarks>
/// Вид не хранит выбор и не применяет настройки сам: клики переводятся в свойства
/// <see cref="AiSetupViewModel"/>, а события модели <see cref="AiSetupViewModel.StartRequested"/>
/// и <see cref="AiSetupViewModel.BackRequested"/> поднимаются дальше оболочке. Так экран
/// проверяется без окна, а навигация и запуск партии остаются в одном месте. Заголовок и
/// кнопка «Назад» на экране одни — в шапке; выбранные значения показывают сами сегменты и
/// степпер, без дублирующих подписей. Раскладка переключается по ширине вида, как на главном
/// экране: на телефоне предпросмотр скрыт, карточка занимает одну колонку, а компактные
/// классы уменьшают заголовок шапки и сегменты.
/// </remarks>
public sealed partial class AiSetupView : UserControl
{
    /// <summary>Ширина, ниже которой экран переходит в телефонную раскладку.</summary>
    /// <remarks>
    /// Тот же порог, что у главного экрана: между телефоном (360) и настольным окном (920)
    /// двум колонкам с доской и карточкой уже тесно, а одной колонке — просторно.
    /// </remarks>
    private const double CompactWidth = 600;

    /// <summary>Максимальная сторона предпросмотра доски на столе (рамка 500–520 макета).</summary>
    private const double DesktopMaximumPreview = 500;

    /// <summary>Максимальная ширина карточки настроек на столе (520 макета).</summary>
    private const double DesktopMaximumCard = 520;

    /// <summary>Минимальная ширина карточки настроек в настольной раскладке.</summary>
    private const double MinimumDesktopCard = 320;

    /// <summary>Минимальная сторона предпросмотра на узком настольном окне.</summary>
    private const double MinimumPreviewSide = 160;

    /// <summary>Доля ширины окна, которую занимает карточка настроек на столе.</summary>
    private const double DesktopCardShare = 0.48;

    /// <summary>Зазор между предпросмотром и карточкой на столе.</summary>
    private const double DesktopGap = 36;

    /// <summary>Боковой отступ страницы на широком столе.</summary>
    private const double PagePaddingWide = 34;

    /// <summary>Боковой отступ страницы на узком столе: 920 минус две колонки помещаются.</summary>
    private const double PagePaddingNarrow = 20;

    /// <summary>Ширина, ниже которой боковой отступ страницы уменьшается.</summary>
    private const double NarrowPageThreshold = 900;

    /// <summary>Боковой отступ телефонной страницы по макету.</summary>
    private const double CompactPagePadding = 14;

    private readonly Border? _header;
    private readonly Grid? _body;
    private readonly Border? _card;
    private readonly StackPanel? _previewHost;
    private readonly BoardControl? _previewBoard;
    private readonly Border[] _segments;

    /// <summary>Раскладка уже применена: до первого вызова размеров экрана ещё нет.</summary>
    private bool _layoutApplied;

    /// <summary>Включена телефонная раскладка: одна колонка без предпросмотра.</summary>
    private bool _compact;

    /// <summary>Сейчас действует тёмный скин: по нему красится предпросмотр без явного материала.</summary>
    private bool _darkTheme;

    /// <summary>Подписки на модель экрана активны.</summary>
    /// <remarks>Конструктор подписывает сразу: проверки вида работают без окна и подключения к дереву.</remarks>
    private bool _lifecycleSubscribed;

    /// <summary>Создаёт экран настройки партии с готовой моделью.</summary>
    /// <param name="viewModel">Модель экрана с текущими настройками партии.</param>
    /// <exception cref="ArgumentNullException">Модель не задана.</exception>
    public AiSetupView(AiSetupViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        ViewModel = viewModel;

        AvaloniaXamlLoader.Load(this);

        DataContext = viewModel;

        _header = this.FindControl<Border>("AiSetupHeader");
        _body = this.FindControl<Grid>("SetupBody");
        _card = this.FindControl<Border>("SetupCard");
        _previewHost = this.FindControl<StackPanel>("PreviewHost");
        _previewBoard = this.FindControl<BoardControl>("PreviewBoard");

        List<Border> segments = [];

        foreach (var name in new[] { "SizeSegments", "ColorSegments", "ScoringSegments" })
        {
            if (this.FindControl<Border>(name) is { } segment)
            {
                segments.Add(segment);
            }
        }

        _segments = [.. segments];

        WireButton("AiSetupBackButton", (_, _) => viewModel.Back());
        WireButton("Size9Button", (_, _) => viewModel.BoardSize = BoardSize.Size9);
        WireButton("Size13Button", (_, _) => viewModel.BoardSize = BoardSize.Size13);
        WireButton("Size19Button", (_, _) => viewModel.BoardSize = BoardSize.Size19);
        WireButton("BlackColorButton", (_, _) => viewModel.PlayerColorChoice = PlayerColorOption.Black);
        WireButton("WhiteColorButton", (_, _) => viewModel.PlayerColorChoice = PlayerColorOption.White);
        WireButton("RandomColorButton", (_, _) => viewModel.PlayerColorChoice = PlayerColorOption.Random);
        WireButton("KomiDecreaseButton", (_, _) => viewModel.DecreaseKomi());
        WireButton("KomiIncreaseButton", (_, _) => viewModel.IncreaseKomi());
        WireButton("JapaneseButton", (_, _) => viewModel.ScoringRule = ScoringRule.Japanese);
        WireButton("ChineseButton", (_, _) => viewModel.ScoringRule = ScoringRule.Chinese);
        WireButton("StartButton", (_, _) => viewModel.Start());

        SubscribeLifecycle();

        ApplyPreviewMaterial();

        // До первого измерения размер неизвестен: оставляем настольную раскладку из разметки.
        ApplyLayout(0);
    }

    /// <summary>Подписывает экран на события модели один раз.</summary>
    private void SubscribeLifecycle()
    {
        if (_lifecycleSubscribed)
        {
            return;
        }

        _lifecycleSubscribed = true;
        ViewModel.BackRequested += OnBackRequested;
        ViewModel.StartRequested += OnStartRequested;
    }

    /// <summary>Снимает подписки экрана на события модели.</summary>
    private void UnsubscribeLifecycle()
    {
        if (!_lifecycleSubscribed)
        {
            return;
        }

        _lifecycleSubscribed = false;
        ViewModel.BackRequested -= OnBackRequested;
        ViewModel.StartRequested -= OnStartRequested;
    }

    /// <summary>Модель экрана настройки партии с ИИ.</summary>
    public AiSetupViewModel ViewModel { get; }

    /// <summary>Игрок вернулся на главный экран.</summary>
    public event EventHandler? BackRequested;

    /// <summary>Игрок нажал «Начать партию»: передаются выбранные настройки.</summary>
    public event EventHandler<AppSettings>? StartRequested;

    /// <summary>Экран в телефонной раскладке: одна колонка без предпросмотра.</summary>
    public bool IsCompactLayout => _compact;

    /// <summary>Подписки жизненного цикла экрана сейчас активны (для проверок повторного подключения).</summary>
    internal bool IsLifecycleSubscribed => _lifecycleSubscribed;

    /// <summary>Заполняет экран текущими настройками партии перед показом.</summary>
    /// <param name="settings">Текущие настройки партии.</param>
    public void Reset(AppSettings settings)
    {
        ViewModel.Reset(settings);
        ApplyPreviewMaterial();
    }

    /// <summary>Перекрашивает предпросмотр доски материалом выбранного скина.</summary>
    /// <param name="theme">Текущее оформление игрока: светлое, тёмное или системное.</param>
    /// <param name="actualTheme">
    /// Фактическая тема при системном режиме; <c>null</c> — взять текущую тему приложения
    /// (<see cref="Application.ActualThemeVariant"/>) или светлую, если приложения ещё нет.
    /// </param>
    public void SetTheme(ThemeChoice theme, ThemeVariant? actualTheme = null)
    {
        ArgumentNullException.ThrowIfNull(theme);

        var actual = actualTheme ?? Application.Current?.ActualThemeVariant;
        _darkTheme = theme == ThemeChoice.Dark
            || (theme == ThemeChoice.System && actual == ThemeVariant.Dark);

        ApplyPreviewMaterial();
    }

    /// <summary>Применяет раскладку по ширине экрана.</summary>
    /// <param name="width">Ширина вида; 0 — размер ещё не известен.</param>
    /// <remarks>
    /// Решение принимает оболочка по настоящему размеру вида и передаёт его сюда — как
    /// у главного экрана. На узкой ширине предпросмотр скрывается, карточка становится
    /// в одну колонку, а заголовок и сегменты получают класс compact.
    /// </remarks>
    public void ApplyLayout(double width)
    {
        var compact = width > 0 && width < CompactWidth;
        var layoutChanged = !_layoutApplied || compact != _compact;

        _layoutApplied = true;
        _compact = compact;

        if (_body is not null)
        {
            _body.ColumnDefinitions = compact
                ? new ColumnDefinitions("*")
                : new ColumnDefinitions("Auto,Auto");
            _body.HorizontalAlignment = compact
                ? HorizontalAlignment.Stretch
                : HorizontalAlignment.Center;
            _body.VerticalAlignment = compact
                ? VerticalAlignment.Top
                : VerticalAlignment.Center;
            _body.Margin = compact
                ? new Thickness(CompactPagePadding, 10, CompactPagePadding, 14)
                : new Thickness(DesktopPagePadding(width), 18, DesktopPagePadding(width), 26);
        }

        if (_card is not null)
        {
            _card.Width = compact
                ? double.NaN
                : width > 0
                    ? Math.Clamp(width * DesktopCardShare, MinimumDesktopCard, DesktopMaximumCard)
                    : DesktopMaximumCard;
            _card.HorizontalAlignment = HorizontalAlignment.Stretch;
            // Общий стиль app-card даёт первому StackPanel отступ 12,10: вместе с Padding
            // карточки получаются отступы макета 22,24 на столе и 16,14 на телефоне.
            _card.Padding = compact ? new Thickness(4, 4) : new Thickness(10, 14);
            Grid.SetColumn(_card, compact ? 0 : 1);
        }

        if (_previewHost is not null)
        {
            _previewHost.IsVisible = !compact;
            _previewHost.Margin = compact ? new Thickness(0) : new Thickness(0, 0, DesktopGap, 0);
        }

        if (_previewBoard is not null && !compact)
        {
            var side = PreviewSide(width);

            _previewBoard.Width = side;
            _previewBoard.Height = side;
        }

        if (!layoutChanged)
        {
            return;
        }

        _header?.Classes.Set("compact", compact);

        foreach (var segment in _segments)
        {
            segment.Classes.Set("compact", compact);
        }
    }

    /// <summary>Считает сторону предпросмотра по ширине окна.</summary>
    /// <param name="width">Ширина вида; 0 — размер ещё не известен.</param>
    /// <returns>Сторона доски предпросмотра в точках.</returns>
    private double PreviewSide(double width)
    {
        if (width <= 0)
        {
            return DesktopMaximumPreview;
        }

        var padding = DesktopPagePadding(width);
        var cardWidth = _card?.Width ?? DesktopMaximumCard;
        var available = width - (2 * padding) - DesktopGap - cardWidth;

        return Math.Clamp(available, MinimumPreviewSide, DesktopMaximumPreview);
    }

    /// <summary>Боковой отступ настольной страницы по ширине окна.</summary>
    /// <param name="width">Ширина вида.</param>
    /// <returns>20 на узком столе, 34 на широком.</returns>
    private static double DesktopPagePadding(double width) =>
        width > 0 && width < NarrowPageThreshold ? PagePaddingNarrow : PagePaddingWide;

    /// <summary>Красит предпросмотр материалом скина или явным материалом настроек.</summary>
    private void ApplyPreviewMaterial()
    {
        if (_previewBoard is null)
        {
            return;
        }

        var material = ViewModel.PreviewMaterial;

        if (material == BoardMaterial.Auto)
        {
            _previewBoard.Material = _darkTheme ? BoardMaterial.Obsidian : BoardMaterial.Cedar;
            return;
        }

        _previewBoard.Material = material;
    }

    /// <summary>Подписывает кнопку разметки на обработчик нажатия.</summary>
    /// <param name="name">Имя кнопки в разметке.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void WireButton(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click += handler;
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SubscribeLifecycle();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UnsubscribeLifecycle();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Передаёт оболочке запрос возврата на главный экран.</summary>
    /// <param name="sender">Модель экрана.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnBackRequested(object? sender, EventArgs e)
    {
        _ = sender;

        BackRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Передаёт оболочке выбранные настройки для новой партии.</summary>
    /// <param name="sender">Модель экрана.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnStartRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        StartRequested?.Invoke(this, ViewModel.BuildSettings());
    }
}

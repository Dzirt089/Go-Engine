using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;

namespace GoEngine.App.Views;

/// <summary>Экран «Статистика»: показатели, графики, последние партии и обучение.</summary>
/// <remarks>
/// <para>
/// Вид создаётся оболочкой с готовой моделью (<see cref="StatsViewModel"/>) и получает от неё
/// только данные: агрегаты, форматирование и пустые состояния считает модель. Экран открывается
/// из общего меню поверх оболочки; закрытие («Назад» в шапке и Esc) делает оболочка, как у словаря.
/// </para>
/// <para>
/// Раскладка — одна колонка карточек: на столе колонка не шире 820 и стоит по центру, на телефоне
/// занимает всю ширину с полями 14. Горизонтального скролла нет: таблица последних партий и
/// графики обязаны помещаться на 380×780.
/// </para>
/// </remarks>
public sealed partial class StatsView : UserControl
{
    /// <summary>Ширина колонки статистики на столе.</summary>
    private const double MaximumInnerWidth = 820;

    /// <summary>Поле тела на столе по макету.</summary>
    private const double PageMargin = 34;

    /// <summary>Поле тела на телефоне по макету.</summary>
    private const double CompactPageMargin = 14;

    /// <summary>Зазор между карточками в двухколоночной раскладке и у плиток.</summary>
    private const double CardGap = 14;

    /// <summary>Зазор между плитками показателей.</summary>
    private const double TileGap = 8;

    /// <summary>Имена карточек графика и списков в разметке.</summary>
    private static readonly string[] CardNames =
    [
        "DailyCard", "WinrateCard", "OutcomeCard", "SizeCard", "DifficultyCard",
        "ModeCard", "ColorCard", "RecentCard", "StudyCard"
    ];

    private readonly Border? _body;
    private readonly StackPanel? _content;
    private readonly WrapPanel? _cardsPanel;
    private readonly WrapPanel? _kpiPanel;
    private readonly IReadOnlyList<Border> _cards;
    private bool _compact;

    /// <summary>Создаёт статистику с хранилищем по умолчанию и пустым прогрессом.</summary>
    public StatsView()
        : this(new StatsViewModel(new GameHistoryStore(), StudyProgress.Empty))
    {
    }

    /// <summary>Создаёт статистику с готовой моделью.</summary>
    /// <param name="viewModel">Модель представления статистики.</param>
    public StatsView(StatsViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        ViewModel = viewModel;

        AvaloniaXamlLoader.Load(this);

        DataContext = viewModel;

        _body = this.FindControl<Border>("StatsBody");
        _content = this.FindControl<StackPanel>("StatsContent");
        _cardsPanel = this.FindControl<WrapPanel>("CardsPanel");
        _kpiPanel = this.FindControl<WrapPanel>("KpiPanel");
        _cards = CardNames
            .Select(name => this.FindControl<Border>(name))
            .Where(static card => card is not null)
            .Select(static card => card!)
            .ToList()
            .AsReadOnly();

        WireButton("PeriodAllButton", OnAllTimeClick);
        WireButton("Period30Button", On30DaysClick);
        WireButton("Period7Button", On7DaysClick);

        ApplyLayout(0);
    }

    /// <summary>Модель представления статистики.</summary>
    public StatsViewModel ViewModel { get; }

    /// <summary>Включена телефонная раскладка: поля меньше, колонка на всю ширину.</summary>
    public bool IsCompactLayout => _compact;

    /// <summary>Раскладывает статистику по ширине вида: стол или телефон.</summary>
    /// <param name="width">Ширина вида; 0 — размер ещё не известен.</param>
    /// <remarks>
    /// <para>
    /// Порог телефонной раскладки — тот же <see cref="BoardLayoutRules.NarrowWidth"/>, что у
    /// оболочки и словаря: иначе на ширине 600–759 поля 34 не помещались бы в окно. На столе
    /// колонка ограничена шириной вида за вычетом полей и не шире 820.
    /// </para>
    /// <para>
    /// На столе карточки графиков и списков стоят в две колонки, а плитки показателей — в четыре;
    /// на телефоне одна колонка карточек и две плитки в ряд. Ширины задаются здесь, а не в
    /// разметке: WrapPanel сам переносит карточки, и раскладка остаётся одной на оба размера.
    /// </para>
    /// </remarks>
    public void ApplyLayout(double width)
    {
        var widthKnown = width > 0;
        var compact = widthKnown && width < BoardLayoutRules.NarrowWidth;
        var innerWidth = compact
            ? widthKnown ? Math.Max(width - (2 * CompactPageMargin), 0) : 380 - (2 * CompactPageMargin)
            : widthKnown
                ? Math.Min(MaximumInnerWidth, Math.Max(width - (2 * PageMargin), 0))
                : MaximumInnerWidth;

        _compact = compact;

        _body?.Classes.Set("compact", compact);

        if (_content is null)
        {
            return;
        }

        if (compact)
        {
            _content.Width = double.NaN;
            _content.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        else
        {
            _content.HorizontalAlignment = HorizontalAlignment.Center;
            _content.Width = innerWidth;
        }

        // Плитки: четыре в ряд на столе и две на телефоне; зазор справа входит в ширину
        // внешнего размера, поэтому из доли вычитается зазор и пиксель запаса на округление.
        if (_kpiPanel is not null)
        {
            var columns = compact ? 2 : 4;
            var tileWidth = Math.Max(120, (innerWidth / columns) - TileGap - 1);

            foreach (var tile in _kpiPanel.Children.OfType<Border>())
            {
                tile.Width = tileWidth;
                tile.Margin = new Thickness(0, 0, TileGap, TileGap);
            }
        }

        // Карточки: две колонки на столе и одна на телефоне. Зазор CardGap между колонками
        // является правым полем карточки, поэтому две карточки с полями ровно помещаются в колонку.
        var cardWidth = compact
            ? innerWidth
            : Math.Max(240, (innerWidth / 2) - CardGap - 1);

        foreach (var card in _cards)
        {
            card.Width = cardWidth;
            card.Margin = compact
                ? new Thickness(0, 0, 0, CardGap)
                : new Thickness(0, 0, CardGap, CardGap);
        }

        if (_cardsPanel is not null)
        {
            _cardsPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
    }

    /// <summary>Выбирает период «Всё время».</summary>
    /// <param name="sender">Кнопка периода.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnAllTimeClick(object? sender, RoutedEventArgs e) => ViewModel.SelectAllTime();

    /// <summary>Выбирает период «30 дней».</summary>
    /// <param name="sender">Кнопка периода.</param>
    /// <param name="e">Событие нажатия.</param>
    private void On30DaysClick(object? sender, RoutedEventArgs e) => ViewModel.Select30Days();

    /// <summary>Выбирает период «7 дней».</summary>
    /// <param name="sender">Кнопка периода.</param>
    /// <param name="e">Событие нажатия.</param>
    private void On7DaysClick(object? sender, RoutedEventArgs e) => ViewModel.Select7Days();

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
}

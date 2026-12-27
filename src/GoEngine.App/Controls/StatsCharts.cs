using Avalonia;
using Avalonia.Media;
using GoEngine.App.Rendering;
using GoEngine.App.ViewModels;

namespace GoEngine.App.Controls;

/// <summary>Skia-график «Партии по дням»: столбцы побед, поражений и ничьих.</summary>
/// <remarks>
/// Только рисует переданные данные: агрегаты считает <see cref="StatsViewModel"/>, а цвета
/// и холст даёт <see cref="StatsChartBase"/>. Изменение данных перерисовывает график.
/// </remarks>
public sealed class DailyBarsChart : StatsChartBase
{
    /// <summary>Свойство данных графика.</summary>
    public static readonly StyledProperty<DailyChartData?> DataProperty =
        AvaloniaProperty.Register<DailyBarsChart, DailyChartData?>(nameof(Data));

    static DailyBarsChart() => AffectsRender<DailyBarsChart>(DataProperty);

    /// <summary>Данные столбцов по дням.</summary>
    public DailyChartData? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context) =>
        DrawChart(context, Data ?? DailyChartData.Empty, (canvas, bounds, palette, data) =>
            StatsChartRenderer.DrawDaily(canvas, bounds, data, palette));
}

/// <summary>Skia-график «Винрейт по партиям»: линия накопленного винрейта.</summary>
public sealed class WinrateLineChart : StatsChartBase
{
    /// <summary>Свойство данных графика.</summary>
    public static readonly StyledProperty<WinrateChartData?> DataProperty =
        AvaloniaProperty.Register<WinrateLineChart, WinrateChartData?>(nameof(Data));

    static WinrateLineChart() => AffectsRender<WinrateLineChart>(DataProperty);

    /// <summary>Данные линии винрейта.</summary>
    public WinrateChartData? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context) =>
        DrawChart(context, Data ?? WinrateChartData.Empty, (canvas, bounds, palette, data) =>
            StatsChartRenderer.DrawWinrate(canvas, bounds, data, palette));
}

/// <summary>Skia-кольцо исходов: победы, поражения и ничьи с числом партий в центре.</summary>
public sealed class OutcomeDonutChart : StatsChartBase
{
    /// <summary>Свойство данных кольца.</summary>
    public static readonly StyledProperty<OutcomeChartData?> DataProperty =
        AvaloniaProperty.Register<OutcomeDonutChart, OutcomeChartData?>(nameof(Data));

    static OutcomeDonutChart() => AffectsRender<OutcomeDonutChart>(DataProperty);

    /// <summary>Данные кольца исходов.</summary>
    public OutcomeChartData? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context) =>
        DrawChart(context, Data ?? OutcomeChartData.Empty, (canvas, bounds, palette, data) =>
            StatsChartRenderer.DrawOutcome(canvas, bounds, data, palette));
}

/// <summary>Skia-горизонтальные бары разбивки: строки «подпись — доля — партии и винрейт».</summary>
/// <remarks>
/// Высота контрола следует числу строк: у разбивки по сложности ИИ строк может быть больше,
/// чем у размера доски, и обрезать последние нельзя.
/// </remarks>
public sealed class BreakdownBarsChart : StatsChartBase
{
    /// <summary>Высота пустого графика с подписью «Нет данных».</summary>
    private const double EmptyHeight = 76;

    /// <summary>Высота одной строки разбивки.</summary>
    private const double RowHeight = 30;

    /// <summary>Свойство данных разбивки.</summary>
    public static readonly StyledProperty<BreakdownChartData?> DataProperty =
        AvaloniaProperty.Register<BreakdownBarsChart, BreakdownChartData?>(nameof(Data));

    static BreakdownBarsChart()
    {
        AffectsRender<BreakdownBarsChart>(DataProperty);
        AffectsMeasure<BreakdownBarsChart>(DataProperty);
    }

    /// <summary>Данные горизонтальных баров.</summary>
    public BreakdownChartData? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var rows = Data is { IsEmpty: false } data ? data.Rows.Count : 0;
        var height = rows == 0 ? EmptyHeight : Math.Max(EmptyHeight, (rows * RowHeight) + 8);
        var width = double.IsInfinity(availableSize.Width) ? 320 : availableSize.Width;

        return new Size(width, height);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context) =>
        DrawChart(context, Data ?? BreakdownChartData.Empty, (canvas, bounds, palette, data) =>
            StatsChartRenderer.DrawBreakdown(canvas, bounds, data, palette));
}

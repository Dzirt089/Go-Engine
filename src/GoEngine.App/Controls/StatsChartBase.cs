using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Styling;
using GoEngine.App.Rendering;
using SkiaSharp;

namespace GoEngine.App.Controls;

/// <summary>Общая основа Skia-графиков статистики: тема, обрезка и холст.</summary>
/// <remarks>
/// <para>
/// Цвета графика берутся из ресурсов текущей темы (<c>UiTheme.axaml</c>) через
/// <c>TryFindResource</c> с фактической темой окна: в «Тёплом кедре» и «Обсидиане» одни и те же
/// роли (победа, поражение, ничья, акцент) имеют разные значения, подобранные под подложку.
/// Без хардкода палитры в коде: смена темы сразу меняет цвета графика, а подписка на
/// <c>ActualThemeVariantChanged</c> перерисовывает его без перезапуска — так же устроена доска
/// (<see cref="BoardControl"/>).
/// </para>
/// <para>
/// Рисование идёт прямо на холсте Skia через <see cref="ICustomDrawOperation"/>, как у доски:
/// столбцы, линия и кольцо на телефоне с экраном 120 Гц не должны собираться из десятков
/// элементов управления. Если хост-платформа не даёт Skia, кадр просто пропускается.
/// </para>
/// </remarks>
public abstract class StatsChartBase : Control
{
    /// <summary>Верхний уровень, чья тема сейчас отслеживается.</summary>
    private TopLevel? _themeHost;

    /// <summary>Рисует график на холсте Skia в пределах границ контрола.</summary>
    /// <typeparam name="T">Тип снимка данных графика.</typeparam>
    /// <param name="context">Контекст рисования Avalonia.</param>
    /// <param name="data">Снимок данных, прочитанный на потоке интерфейса.</param>
    /// <param name="draw">Рисование на холсте Skia с палитрой темы и снимком данных.</param>
    /// <remarks>
    /// Данные и палитра снимаются здесь, на потоке интерфейса, и передаются в операцию
    /// рисования готовыми: сама операция выполняется уже на потоке композитора, где читать
    /// свойства Avalonia-контролов нельзя (иначе render loop падает с «Call from invalid thread»,
    /// и окно остаётся с прежним кадром). Доска передаёт в операцию такой же снимок.
    /// </remarks>
    protected void DrawChart<T>(
        DrawingContext context,
        T data,
        Action<SKCanvas, SKRect, StatsChartPalette, T> draw)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(draw);

        if (Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        var palette = ResolvePalette();
        var bounds = new Rect(Bounds.Size);

        // Обрезка по своим границам обязательна: рисование идёт прямо на холсте Skia,
        // а он не обрезан по границам элемента (тот же урок, что у доски).
        using (context.PushClip(bounds))
        {
            context.Custom(new StatsChartDrawOperation<T>(bounds, palette, data, draw));
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnAttachedToVisualTree(e);

        DetachThemeHost();
        _themeHost = TopLevel.GetTopLevel(this);

        if (_themeHost is not null)
        {
            _themeHost.ActualThemeVariantChanged += OnActualThemeVariantChanged;
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        DetachThemeHost();
    }

    /// <summary>Перерисовывает график при смене фактической темы окна.</summary>
    /// <param name="sender">Верхний уровень.</param>
    /// <param name="e">Признак смены темы.</param>
    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        InvalidateVisual();
    }

    /// <summary>Отписывает график от смены темы верхнего уровня.</summary>
    private void DetachThemeHost()
    {
        if (_themeHost is not null)
        {
            _themeHost.ActualThemeVariantChanged -= OnActualThemeVariantChanged;
            _themeHost = null;
        }
    }

    /// <summary>Собирает палитру графика из ресурсов темы окна.</summary>
    /// <returns>Цвета текущей темы.</returns>
    private StatsChartPalette ResolvePalette()
    {
        var variant = TopLevel.GetTopLevel(this)?.ActualThemeVariant ?? ThemeVariant.Default;

        return new StatsChartPalette
        {
            Accent = ReadColor("AppAccentColor", variant),
            Win = ReadColor("AppWinTextColor", variant),
            Loss = ReadColor("AppLoseTextColor", variant),
            Draw = ReadColor("AppDrawTextColor", variant),
            Grid = ReadColor("AppLineColor", variant),
            Text = ReadColor("AppTextColor", variant),
            Muted = ReadColor("AppTextMutedColor", variant)
        };
    }

    /// <summary>Читает цвет темы по ключу; без ресурса — прозрачный (рисунок не ломается).</summary>
    /// <param name="key">Ключ ресурса темы.</param>
    /// <param name="variant">Фактическая тема окна.</param>
    /// <returns>Цвет Skia.</returns>
    private SKColor ReadColor(string key, ThemeVariant variant)
    {
        if (this.TryFindResource(key, variant, out var value))
        {
            if (value is Color color)
            {
                return new SKColor(color.R, color.G, color.B, color.A);
            }

            if (value is ISolidColorBrush brush)
            {
                return new SKColor(brush.Color.R, brush.Color.G, brush.Color.B, brush.Color.A);
            }
        }

        // Ресурса нет (проверка без приложения или повреждённая тема): прозрачный цвет,
        // чтобы контрол не падал и не закрашивал чужие элементы.
        return SKColors.Transparent;
    }
}

/// <summary>Операция рисования графика статистики прямо на холсте Skia.</summary>
/// <typeparam name="T">Тип снимка данных графика.</typeparam>
internal sealed class StatsChartDrawOperation<T> : ICustomDrawOperation
{
    private readonly StatsChartPalette _palette;
    private readonly T _data;
    private readonly Action<SKCanvas, SKRect, StatsChartPalette, T> _draw;

    /// <summary>Создаёт операцию рисования.</summary>
    /// <param name="bounds">Границы контрола.</param>
    /// <param name="palette">Цвета темы.</param>
    /// <param name="data">Снимок данных графика с потока интерфейса.</param>
    /// <param name="draw">Рисование на холсте Skia.</param>
    internal StatsChartDrawOperation(
        Rect bounds,
        StatsChartPalette palette,
        T data,
        Action<SKCanvas, SKRect, StatsChartPalette, T> draw)
    {
        Bounds = bounds;
        _palette = palette;
        _data = data;
        _draw = draw;
    }

    /// <inheritdoc />
    public Rect Bounds { get; }

    /// <inheritdoc />
    public bool HitTest(Point p) => false;

    /// <inheritdoc />
    public bool Equals(ICustomDrawOperation? other) => false;

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <inheritdoc />
    public void Render(ImmediateDrawingContext context)
    {
        if (context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) is not ISkiaSharpApiLeaseFeature lease)
        {
            return;
        }

        using var api = lease.Lease();
        _draw(api.SkCanvas, new SKRect(0, 0, (float)Bounds.Width, (float)Bounds.Height), _palette, _data);
    }
}

namespace GoEngine.App.Rendering;

using System.Globalization;
using GoEngine.App.ViewModels;
using SkiaSharp;

/// <summary>Рисование графиков статистики на холсте Skia.</summary>
/// <remarks>
/// Рендерер ничего не знает про тему и виды: цвета приходят готовой палитрой
/// (<see cref="StatsChartPalette"/>), данные — моделями <c>StatsChartData</c>. Это позволяет
/// проверять пиксели на настоящем холсте в обеих темах без окна и без Avalonia.
/// Пустые данные не дают пустого кадра: рисуются сетка и подпись «Нет данных», чтобы игрок
/// видел, что график на месте и почему он пуст.
/// </remarks>
public static class StatsChartRenderer
{
    /// <summary>Толщина линии графика винрейта.</summary>
    internal const float LineWidth = 2.5f;

    /// <summary>Радиус точки на линии винрейта.</summary>
    internal const float PointRadius = 2.5f;

    /// <summary>Подпись пустого графика.</summary>
    private const string EmptyCaption = "Нет данных";

    /// <summary>Поле вокруг текста подписи последней точки внутри её прямоугольника.</summary>
    private const float LabelPadding = 1f;

    /// <summary>Верхний отступ полосы подписи от края графика.</summary>
    private const float LabelTopInset = 2f;

    /// <summary>Максимальный радиус точки винрейта: одиночная последняя точка крупнее обычной.</summary>
    private const float MaxPointRadius = PointRadius + 1f;

    /// <summary>
    /// Зазор между полосой подписи и областью построения: больше максимального радиуса точки,
    /// поэтому подпись над графиком не пересекает ни линию, ни точку при любых данных.
    /// </summary>
    private const float LabelBandGap = MaxPointRadius + 2f;

    /// <summary>Рисует столбцы партий по дням (победы, поражения, ничьи стопкой).</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="bounds">Область графика в локальных координатах контрола.</param>
    /// <param name="data">Столбцы по дням.</param>
    /// <param name="palette">Цвета темы.</param>
    public static void DrawDaily(SKCanvas canvas, SKRect bounds, DailyChartData data, StatsChartPalette palette)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(palette);

        if (bounds.Width < 40 || bounds.Height < 40)
        {
            return;
        }

        var labelSize = LabelSize(bounds);
        var left = labelSize * 2.4f + 4;
        var right = 6f;
        var top = 8f;
        var bottom = labelSize + 10f;
        var plot = new SKRect(left, top, bounds.Right - right, bounds.Bottom - bottom);

        if (plot.Width <= 0 || plot.Height <= 0)
        {
            return;
        }

        DrawGrid(canvas, plot, palette, horizontalLines: 4);

        if (data.IsEmpty || data.Bars.Count == 0)
        {
            DrawCentered(canvas, EmptyCaption, plot.MidX, plot.MidY, labelSize, palette.Muted);
            return;
        }

        var max = Math.Max(1, data.MaxTotal);
        DrawText(canvas, max.ToString(CultureInfo.InvariantCulture), plot.Left - 4, plot.Top + labelSize * 0.35f, SKTextAlign.Right, labelSize, palette.Muted);
        DrawText(canvas, "0", plot.Left - 4, plot.Bottom, SKTextAlign.Right, labelSize, palette.Muted);

        var slot = plot.Width / data.Bars.Count;
        var barWidth = Math.Max(2f, Math.Min(slot * 0.66f, 26f));
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };

        for (var index = 0; index < data.Bars.Count; index++)
        {
            var bar = data.Bars[index];
            var centerX = plot.Left + (slot * (index + 0.5f));
            var x = centerX - (barWidth / 2);

            if (bar.Total > 0)
            {
                var unit = plot.Height / max;
                var topY = plot.Bottom - (bar.Total * unit);
                var radius = Math.Min(3f, Math.Min(barWidth / 2, (plot.Bottom - topY) / 2));

                // Скруглённые столбцы как в Excel: скругляется внешний контур столбца,
                // а сегменты побед/поражений/ничьих режутся по этому контуру без швов.
                using var clip = new SKPath();
                clip.AddRoundRect(new SKRect(x, topY, x + barWidth, plot.Bottom), radius, radius);
                canvas.Save();
                canvas.ClipPath(clip, antialias: true);

                var bottomY = plot.Bottom;
                bottomY = DrawSegment(canvas, paint, x, barWidth, bottomY, bar.Wins * unit, palette.Win);
                bottomY = DrawSegment(canvas, paint, x, barWidth, bottomY, bar.Losses * unit, palette.Loss);
                _ = DrawSegment(canvas, paint, x, barWidth, bottomY, bar.Draws * unit, palette.Draw);
                canvas.Restore();
            }
        }

        // Подписи дат: на семи днях — под каждым столбцом, на тридцати — через пять,
        // иначе подписи слились бы в одну строку. Последняя дата — ориентир «сегодня»:
        // она прижимается к правому краю с выравниванием по правому краю, потому что
        // центрированная подпись у края выходит за график и обрезается (находка финального
        // QA 2026-12-27). Ширина текста измеряется, чтобы зажать и остальные подписи в границы.
        var step = data.Bars.Count <= 7 ? 1 : 5;
        var lastIndex = data.Bars.Count - 1;
        float? lastLabelLeft = null;

        if (step > 1)
        {
            var lastLabel = data.Bars[lastIndex].Date.ToString("dd.MM", CultureInfo.InvariantCulture);
            var lastWidth = MeasureTextWidth(lastLabel, labelSize);
            var lastRight = bounds.Right - 2f;
            lastLabelLeft = lastRight - lastWidth;
            DrawText(canvas, lastLabel, lastRight, bounds.Bottom - 2, SKTextAlign.Right, labelSize, palette.Muted);
        }

        for (var index = 0; index < data.Bars.Count; index += step)
        {
            // Последний столбец тридцатидневного графика уже подписан у правого края.
            if (step > 1 && index == lastIndex)
            {
                continue;
            }

            var centerX = plot.Left + (slot * (index + 0.5f));
            var label = data.Bars[index].Date.ToString("dd.MM", CultureInfo.InvariantCulture);
            var halfWidth = MeasureTextWidth(label, labelSize) / 2f;
            var x = Math.Clamp(centerX, bounds.Left + halfWidth + 2f, bounds.Right - halfWidth - 2f);

            // Соседняя подпись не должна наезжать на последнюю дату: на узком графике
            // центры подписей через пять столбцов оказываются слишком близко.
            if (lastLabelLeft is { } lastLeft && x + halfWidth + 4f > lastLeft)
            {
                continue;
            }

            DrawText(canvas, label, x, bounds.Bottom - 2, SKTextAlign.Center, labelSize, palette.Muted);
        }
    }

    /// <summary>Рисует линию накопленного винрейта по последним личным партиям.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="bounds">Область графика.</param>
    /// <param name="data">Точки 0…100.</param>
    /// <param name="palette">Цвета темы.</param>
    public static void DrawWinrate(SKCanvas canvas, SKRect bounds, WinrateChartData data, StatsChartPalette palette)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(palette);

        var layout = ComputeWinrateLayout(bounds, data);

        if (layout is null)
        {
            return;
        }

        var plot = layout.Plot;
        var labelSize = layout.LabelSize;

        DrawGrid(canvas, plot, palette, horizontalLines: 4);

        foreach (var (percent, label) in new[] { (100, "100%"), (50, "50%"), (0, "0%") })
        {
            var y = plot.Bottom - (percent / 100f * plot.Height);
            DrawText(canvas, label, plot.Left - 4, y + (labelSize * 0.35f), SKTextAlign.Right, labelSize, palette.Muted);
        }

        if (data.IsEmpty)
        {
            DrawCentered(canvas, "Нет личных партий", plot.MidX, plot.MidY, labelSize, palette.Muted);
            return;
        }

        var points = layout.Points;

        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = palette.Accent.WithAlpha(42) };
        using var line = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = LineWidth,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            Color = palette.Accent
        };

        using var area = new SKPath();

        if (points.Length > 1)
        {
            area.MoveTo(points[0].X, layout.Plot.Bottom);
            area.LineTo(points[0].X, points[0].Y);

            using var stroke = new SKPath();
            stroke.MoveTo(points[0]);

            for (var index = 1; index < points.Length; index++)
            {
                area.LineTo(points[index].X, points[index].Y);
                stroke.LineTo(points[index]);
            }

            area.LineTo(points[^1].X, layout.Plot.Bottom);
            area.Close();

            canvas.DrawPath(area, fill);
            canvas.DrawPath(stroke, line);
        }

        using var dot = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = palette.Accent };

        if (layout.DrawAllDots)
        {
            foreach (var point in points)
            {
                canvas.DrawCircle(point, PointRadius, dot);
            }
        }
        else
        {
            canvas.DrawCircle(points[^1], PointRadius + 1, dot);
        }

        if (layout.LabelRect is { } labelRect)
        {
            DrawWinrateLabel(canvas, labelRect, layout.LabelText, layout.LabelSize, palette.Text);
        }
    }

    /// <summary>Рассчитывает геометрию графика винрейта и подпись последней точки для проверок.</summary>
    /// <param name="bounds">Область графика.</param>
    /// <param name="data">Точки 0…100.</param>
    /// <returns>Области, точки и подпись графика; <c>null</c>, если область слишком мала; при пустых данных — раскладка без точек и подписи.</returns>
    /// <remarks>
    /// Над областью построения зарезервирована полоса под подпись последней точки с зазором
    /// больше максимального радиуса точки. Линия и точки лежат только внутри области построения,
    /// поэтому подпись не пересекает их по построению при любых данных, ширинах и метриках шрифта.
    /// Вынесено из рисования, чтобы тест мог проверить геометрию и пиксели.
    /// </remarks>
    internal static WinrateChartLayout? ComputeWinrateLayout(SKRect bounds, WinrateChartData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (bounds.Width < 40 || bounds.Height < 40)
        {
            return null;
        }

        var labelSize = LabelSize(bounds);
        var labelHeight = MeasureWinrateLabel(string.Empty, labelSize).Height;
        var plot = WinratePlot(bounds, labelSize, labelHeight);

        if (plot.Width <= 0 || plot.Height <= 0)
        {
            return null;
        }

        if (data.IsEmpty)
        {
            return new WinrateChartLayout(plot, [], null, string.Empty, labelSize, false);
        }

        var points = WinratePoints(plot, data);
        var drawAllDots = points.Length <= 15;
        var last = data.Values[^1];
        var labelText = string.Create(CultureInfo.InvariantCulture, $"{Math.Round(last, MidpointRounding.AwayFromZero):0}%");
        var labelSizeValue = MeasureWinrateLabel(labelText, labelSize);
        var labelRect = PlaceWinrateLabel(plot, points[^1], labelSizeValue);

        return new WinrateChartLayout(plot, points, labelRect, labelText, labelSize, drawAllDots);
    }

    /// <summary>Рисует кольцо исходов и число партий в центре.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="bounds">Область графика; кольцо вписывается по меньшей стороне.</param>
    /// <param name="data">Победы, поражения и ничьи.</param>
    /// <param name="palette">Цвета темы.</param>
    public static void DrawOutcome(SKCanvas canvas, SKRect bounds, OutcomeChartData data, StatsChartPalette palette)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(palette);

        if (bounds.Width < 40 || bounds.Height < 40)
        {
            return;
        }

        var size = Math.Min(bounds.Width, bounds.Height);
        var margin = size * 0.1f;
        var outer = new SKRect(
            bounds.MidX - (size / 2) + margin,
            bounds.MidY - (size / 2) + margin,
            bounds.MidX + (size / 2) - margin,
            bounds.MidY + (size / 2) - margin);
        var stroke = Math.Max(8f, size * 0.14f);
        var radius = (outer.Width - stroke) / 2;
        var arcRect = new SKRect(
            outer.MidX - radius,
            outer.MidY - radius,
            outer.MidX + radius,
            outer.MidY + radius);

        using var track = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = stroke,
            Color = palette.Grid
        };

        canvas.DrawCircle(outer.MidX, outer.MidY, radius, track);

        if (!data.IsEmpty)
        {
            using var slice = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = stroke,
                StrokeCap = SKStrokeCap.Butt
            };

            var start = -90f;
            var total = (float)data.Total;

            foreach (var (count, color) in new[] { (data.Wins, palette.Win), (data.Losses, palette.Loss), (data.Draws, palette.Draw) })
            {
                if (count <= 0)
                {
                    continue;
                }

                var sweep = count / total * 360f;
                slice.Color = color;
                canvas.DrawArc(arcRect, start, sweep, false, slice);
                start += sweep;
            }
        }

        var numberSize = Math.Max(14f, size * 0.22f);
        var captionSize = Math.Max(9f, size * 0.085f);
        var number = data.Total.ToString(CultureInfo.InvariantCulture);

        DrawText(canvas, number, outer.MidX, outer.MidY + (numberSize * 0.18f), SKTextAlign.Center, numberSize, data.IsEmpty ? palette.Muted : palette.Text);
        DrawText(canvas, GamesWord(data.Total), outer.MidX, outer.MidY + (numberSize * 0.55f) + captionSize, SKTextAlign.Center, captionSize, palette.Muted);
    }

    /// <summary>Рисует горизонтальные бары разбивки: подпись, доля и число партий с винрейтом.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="bounds">Область графика.</param>
    /// <param name="data">Строки разбивки.</param>
    /// <param name="palette">Цвета темы.</param>
    public static void DrawBreakdown(SKCanvas canvas, SKRect bounds, BreakdownChartData data, StatsChartPalette palette)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(palette);

        if (bounds.Width < 60 || bounds.Height < 30)
        {
            return;
        }

        var labelSize = LabelSize(bounds);
        const float side = 4f;
        const float rowHeight = 30f;

        if (data.IsEmpty || data.Rows.Count == 0)
        {
            DrawCentered(canvas, EmptyCaption, bounds.MidX, bounds.MidY, labelSize, palette.Muted);
            return;
        }

        var labelWidth = Math.Min(bounds.Width * 0.34f, 112f);
        var valueWidth = Math.Max(labelSize * 5.5f, 58f);
        var barLeft = side + labelWidth + 8f;
        var barRight = bounds.Right - side - valueWidth - 6f;
        var barWidth = Math.Max(10f, barRight - barLeft);
        using var track = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = palette.Grid };
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = palette.Accent };

        for (var index = 0; index < data.Rows.Count; index++)
        {
            var row = data.Rows[index];
            var centerY = side + (rowHeight * (index + 0.5f));
            var barHeight = Math.Min(10f, rowHeight * 0.4f);
            var barTop = centerY - (barHeight / 2);

            DrawText(canvas, row.Label, side, centerY + (labelSize * 0.35f), SKTextAlign.Left, labelSize, palette.Text);

            var trackRect = new SKRect(barLeft, barTop, barLeft + barWidth, barTop + barHeight);
            canvas.DrawRoundRect(trackRect, barHeight / 2, barHeight / 2, track);

            if (row.HasWinrate)
            {
                var fraction = Math.Clamp((float)(row.WinratePercent ?? 0) / 100f, 0f, 1f);
                var fillWidth = Math.Max(barHeight, barWidth * fraction);

                if (fraction > 0)
                {
                    var fillRect = new SKRect(barLeft, barTop, barLeft + Math.Min(fillWidth, barWidth), barTop + barHeight);
                    canvas.DrawRoundRect(fillRect, barHeight / 2, barHeight / 2, fill);
                }
            }

            var value = string.Create(
                CultureInfo.InvariantCulture,
                $"{row.GamesText} · {row.WinrateText}");
            DrawText(canvas, value, bounds.Right - side, centerY + (labelSize * 0.35f), SKTextAlign.Right, labelSize, palette.Muted);
        }
    }

    /// <summary>Точки линии винрейта в координатах области построения.</summary>
    /// <param name="plot">Область построения.</param>
    /// <param name="data">Значения 0…100.</param>
    /// <returns>Точки ломаной.</returns>
    private static SKPoint[] WinratePoints(SKRect plot, WinrateChartData data)
    {
        var points = new SKPoint[data.Values.Count];

        for (var index = 0; index < data.Values.Count; index++)
        {
            var x = data.Values.Count == 1
                ? plot.MidX
                : plot.Left + (plot.Width * index / (data.Values.Count - 1));
            var value = Math.Clamp(data.Values[index], 0, 100);
            var y = plot.Bottom - ((float)value / 100f * plot.Height);

            points[index] = new SKPoint(x, y);
        }

        return points;
    }

    /// <summary>Измеряет размер подписи последней точки.</summary>
    /// <param name="text">Текст подписи.</param>
    /// <param name="size">Кегль.</param>
    /// <returns>Ширина и высота прямоугольника подписи с полем.</returns>
    private static SKSize MeasureWinrateLabel(string text, float size)
    {
        using var font = new SKFont(SKTypeface.Default, size);
        var metrics = font.Metrics;

        return new SKSize(
            font.MeasureText(text) + (2 * LabelPadding),
            (metrics.Descent - metrics.Ascent) + (2 * LabelPadding));
    }

    /// <summary>Область построения линии винрейта: сверху оставляет полосу под подпись.</summary>
    /// <param name="bounds">Область графика.</param>
    /// <param name="labelSize">Кегль подписей.</param>
    /// <param name="labelHeight">Высота прямоугольника подписи последней точки.</param>
    /// <returns>Область построения линии.</returns>
    private static SKRect WinratePlot(SKRect bounds, float labelSize, float labelHeight) => new(
        bounds.Left + (labelSize * 3.2f) + 4f,
        bounds.Top + LabelTopInset + labelHeight + LabelBandGap,
        bounds.Right - 10f,
        bounds.Bottom - 8f);

    /// <summary>Ставит подпись в зарезервированной полосе над областью построения.</summary>
    /// <param name="plot">Область построения линии.</param>
    /// <param name="last">Последняя точка линии.</param>
    /// <param name="size">Размер прямоугольника подписи.</param>
    /// <returns>Прямоугольник подписи или <c>null</c>, если область построения уже подписи.</returns>
    /// <remarks>
    /// Подпись центрируется над последней точкой и зажимается по горизонтали в область построения.
    /// Верх полосы отступает от края графика на <see cref="LabelTopInset"/>, а от области
    /// построения её отделяет <see cref="LabelBandGap"/> больше максимального радиуса точки:
    /// линия и точки лежат только внутри области построения, поэтому пересечение невозможно
    /// по построению при любых данных, ширинах и метриках шрифта. Если область построения уже
    /// подписи, подпись не рисуется — за границы графика она не выходит.
    /// </remarks>
    private static SKRect? PlaceWinrateLabel(SKRect plot, SKPoint last, SKSize size)
    {
        if (plot.Width < size.Width)
        {
            return null;
        }

        var minX = plot.Left;
        var maxX = plot.Right - size.Width;
        var x = Math.Clamp(last.X - (size.Width / 2f), minX, maxX);
        var top = plot.Top - LabelBandGap - size.Height;

        return new SKRect(x, top, x + size.Width, top + size.Height);
    }

    /// <summary>Рисует подпись последней точки в рассчитанном прямоугольнике.</summary>
    /// <param name="canvas">Холст.</param>
    /// <param name="rect">Прямоугольник подписи.</param>
    /// <param name="text">Текст подписи.</param>
    /// <param name="size">Кегль.</param>
    /// <param name="color">Цвет.</param>
    private static void DrawWinrateLabel(SKCanvas canvas, SKRect rect, string text, float size, SKColor color)
    {
        using var font = new SKFont(SKTypeface.Default, size);
        using var paint = new SKPaint { IsAntialias = true, Color = color };
        var baseline = rect.Top + LabelPadding - font.Metrics.Ascent;

        canvas.DrawText(text, rect.Left + LabelPadding, baseline, SKTextAlign.Left, font, paint);
    }

    /// <summary>Кегль подписей графика: зависит от высоты, но не меньше 9 и не больше 12.</summary>
    /// <param name="bounds">Область графика.</param>
    /// <returns>Размер шрифта в DIP.</returns>
    private static float LabelSize(SKRect bounds) => Math.Clamp(bounds.Height / 14f, 9f, 12f);

    /// <summary>Рисует горизонтальные линии сетки.</summary>
    /// <param name="canvas">Холст.</param>
    /// <param name="plot">Область построения.</param>
    /// <param name="palette">Цвета темы.</param>
    /// <param name="horizontalLines">Число промежутков между линиями.</param>
    private static void DrawGrid(SKCanvas canvas, SKRect plot, StatsChartPalette palette, int horizontalLines)
    {
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1f,
            Color = palette.Grid
        };

        for (var index = 0; index <= horizontalLines; index++)
        {
            var y = plot.Bottom - (plot.Height * index / horizontalLines);
            canvas.DrawLine(plot.Left, y, plot.Right, y, paint);
        }

        canvas.DrawLine(plot.Left, plot.Top, plot.Left, plot.Bottom, paint);
    }

    /// <summary>Рисует сегмент столбца снизу вверх и возвращает новую нижнюю границу.</summary>
    /// <param name="canvas">Холст.</param>
    /// <param name="paint">Кисть заливки.</param>
    /// <param name="x">Левая граница столбца.</param>
    /// <param name="width">Ширина столбца.</param>
    /// <param name="bottom">Нижняя граница текущего сегмента.</param>
    /// <param name="height">Высота сегмента.</param>
    /// <param name="color">Цвет сегмента.</param>
    /// <returns>Новая нижняя граница.</returns>
    private static float DrawSegment(SKCanvas canvas, SKPaint paint, float x, float width, float bottom, float height, SKColor color)
    {
        if (height <= 0)
        {
            return bottom;
        }

        paint.Color = color;
        var rect = new SKRect(x, bottom - height, x + width, bottom);
        canvas.DrawRect(rect, paint);

        return bottom - height;
    }

    /// <summary>Рисует текст по центру точки.</summary>
    /// <param name="canvas">Холст.</param>
    /// <param name="text">Текст.</param>
    /// <param name="centerX">Центр по горизонтали.</param>
    /// <param name="centerY">Центр по вертикали.</param>
    /// <param name="size">Кегль.</param>
    /// <param name="color">Цвет.</param>
    private static void DrawCentered(SKCanvas canvas, string text, float centerX, float centerY, float size, SKColor color) =>
        DrawText(canvas, text, centerX, centerY + (size * 0.35f), SKTextAlign.Center, size, color);

    /// <summary>Рисует строку текста шрифтом по умолчанию.</summary>
    /// <param name="canvas">Холст.</param>
    /// <param name="text">Текст.</param>
    /// <param name="x">Координата по горизонтали.</param>
    /// <param name="y">Базовая линия по вертикали.</param>
    /// <param name="align">Выравнивание.</param>
    /// <param name="size">Кегль.</param>
    /// <param name="color">Цвет.</param>
    private static void DrawText(
        SKCanvas canvas,
        string text,
        float x,
        float y,
        SKTextAlign align,
        float size,
        SKColor color)
    {
        using var font = new SKFont(SKTypeface.Default, size);
        using var paint = new SKPaint { IsAntialias = true, Color = color };

        canvas.DrawText(text, x, y, align, font, paint);
    }

    /// <summary>Измеряет ширину строки шрифтом по умолчанию.</summary>
    /// <param name="text">Текст.</param>
    /// <param name="size">Кегль.</param>
    /// <returns>Ширина текста в DIP.</returns>
    private static float MeasureTextWidth(string text, float size)
    {
        using var font = new SKFont(SKTypeface.Default, size);
        return font.MeasureText(text);
    }

    /// <summary>Рассчитанная геометрия графика винрейта и подписи последней точки.</summary>
    /// <param name="Plot">Область построения.</param>
    /// <param name="Points">Точки ломаной.</param>
    /// <param name="LabelRect">Прямоугольник подписи последней точки или <c>null</c>, если она не помещается.</param>
    /// <param name="LabelText">Текст подписи.</param>
    /// <param name="LabelSize">Кегль подписи.</param>
    /// <param name="DrawAllDots">Рисуются ли все точки (иначе только последняя).</param>
    internal sealed record WinrateChartLayout(
        SKRect Plot,
        SKPoint[] Points,
        SKRect? LabelRect,
        string LabelText,
        float LabelSize,
        bool DrawAllDots);

    /// <summary>Слово «игра» в нужной форме для числа в центре кольца.</summary>
    /// <param name="count">Число партий.</param>
    /// <returns>«игра», «игры» или «игр».</returns>
    private static string GamesWord(int count)
    {
        var remainder100 = count % 100;
        var remainder10 = count % 10;

        if (remainder100 is >= 11 and <= 14)
        {
            return "игр";
        }

        return remainder10 switch
        {
            1 => "игра",
            >= 2 and <= 4 => "игры",
            _ => "игр"
        };
    }
}

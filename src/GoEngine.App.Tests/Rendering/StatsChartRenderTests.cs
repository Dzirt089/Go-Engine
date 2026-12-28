using GoEngine.App.Rendering;
using GoEngine.App.ViewModels;
using SkiaSharp;

namespace GoEngine.App.Tests;

/// <summary>Пиксельная проверка Skia-графиков статистики: пустые и заполненные данные, обе темы.</summary>
/// <remarks>
/// Цвета палитр взяты из <c>UiTheme.axaml</c> («Тёплый кедр» и «Обсидиан и нефрит»): роли
/// победы, поражения, ничьей, акцента, линии, текста и приглушённого текста. Проверка идёт по
/// настоящему холсту Skia без окна и Avalonia; контролы получают те же цвета из ресурсов темы.
/// </remarks>
public sealed class StatsChartRenderTests
{
    private const int Width = 360;
    private const int Height = 190;

    private static readonly StatsChartPalette Cedar = new()
    {
        Accent = S("#9A521A"),
        Win = S("#2B6437"),
        Loss = S("#8C2C24"),
        Draw = S("#4A4438"),
        Grid = S("#D9CBB6"),
        Text = S("#2A2117"),
        Muted = S("#6B5B45")
    };

    private static readonly StatsChartPalette Obsidian = new()
    {
        Accent = S("#C8A45C"),
        Win = S("#8BD9A6"),
        Loss = S("#FFA79C"),
        Draw = S("#C9D3DE"),
        Grid = S("#2A3540"),
        Text = S("#EEE7D8"),
        Muted = S("#A6B2B2")
    };

    public static TheoryData<StatsChartPalette> Palettes => new() { Cedar, Obsidian };

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Пустые_Данные_Рисуют_Сетку_И_Подпись_Без_Исключений(StatsChartPalette palette)
    {
        AssertChart("daily", DailyChartData.Empty, palette, filled: false);
        AssertChart("winrate", WinrateChartData.Empty, palette, filled: false);
        AssertChart("outcome", OutcomeChartData.Empty, palette, filled: false);
        AssertChart("breakdown", BreakdownChartData.Empty, palette, filled: false);
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Заполненные_Данные_Дают_Цветные_Пиксели_В_Обеих_Темах(StatsChartPalette palette)
    {
        var daily = new DailyChartData(
        [
            new DailyGameBar(new DateTime(2026, 12, 25), 2, 0, 0),
            new DailyGameBar(new DateTime(2026, 12, 26), 1, 1, 0),
            new DailyGameBar(new DateTime(2026, 12, 27), 0, 1, 1)
        ], 3);
        AssertChart("daily", daily, palette, filled: true);

        var winrate = new WinrateChartData([100, 50, 66.7]);
        AssertChart("winrate", winrate, palette, filled: true);

        var outcome = new OutcomeChartData(5, 2, 1);
        AssertChart("outcome", outcome, palette, filled: true);

        var breakdown = new BreakdownChartData(
        [
            new BreakdownRow("9×9", 4, 75),
            new BreakdownRow("13×13", 1, 100)
        ]);
        AssertChart("breakdown", breakdown, palette, filled: true);
    }

    [Fact]
    public void Последняя_Подпись_Даты_Не_Обрезается_На_Узком_Графике()
    {
        // Регрессия финального QA 2026-12-27: на узком экране (360 dp) крайняя правая
        // подпись «Партии по дням» обрезалась правым краем графика: центрированный текст
        // у края выходил за bounds. Последняя дата рисуется с выравниванием по правому краю
        // с отступом 2 DIP, остальные зажимаются в границы по измеренной ширине.
        var start = new DateTime(2026, 11, 28);
        var bars = Enumerable.Range(0, 30)
            .Select(index => new DailyGameBar(start.AddDays(index), index % 3, index % 2, 0))
            .ToArray();
        var data = new DailyChartData(bars, bars.Max(bar => bar.Total));

        using var bitmap = RenderBitmap("daily", data, Cedar, width: 280, height: 190);
        var labelPixels = 0;
        var rightmost = -1;
        var leftmost = bitmap.Width;

        // Нижняя полоса подписей дат: ниже области построения (plot.Bottom = Height - 22).
        for (var y = bitmap.Height - 18; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).Alpha == 0)
                {
                    continue;
                }

                labelPixels++;
                rightmost = Math.Max(rightmost, x);
                leftmost = Math.Min(leftmost, x);
            }
        }

        Assert.True(labelPixels > 0, "подписи дат не найдены в нижней полосе графика");
        Assert.True(leftmost >= 1, $"подпись даты обрезана левым краем: {leftmost}");
        Assert.True(
            rightmost <= bitmap.Width - 2,
            $"подпись даты обрезана правым краем: {rightmost} из {bitmap.Width - 1}");
        Assert.True(
            rightmost >= bitmap.Width - 12,
            $"последняя подпись даты не у правого края: {rightmost} из {bitmap.Width - 1}");
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Подпись_Последней_Точки_Винрейта_Не_Пересекает_Линию_И_Точку(StatsChartPalette palette)
    {
        // Регрессия: подпись последней точки рисовалась вплотную к точке и поверх линии.
        // Теперь под неё зарезервирована полоса над областью построения: линия и точки лежат
        // только внутри plot, поэтому пересечение исключено по построению при любых данных
        // и метриках шрифта. Проверка не зависит от размеров конкретного шрифта: используются
        // рассчитанные прямоугольники и пиксели холста.
        var sizes = new[] { (280, 170), (320, 170), (360, 190), (600, 170) };
        var cases = BuildWinrateCases();

        foreach (var (width, height) in sizes)
        {
            var bounds = new SKRect(0, 0, width, height);

            foreach (var (name, values) in cases)
            {
                var data = new WinrateChartData(values);
                var layout = StatsChartRenderer.ComputeWinrateLayout(bounds, data);
                var context = $"{name} ({width}×{height})";

                Assert.NotNull(layout);
                var plot = layout!.Plot;

                Assert.NotNull(layout.LabelRect);
                var label = layout.LabelRect!.Value;

                Assert.True(label.Width > 0 && label.Height > 0, $"{context}: подпись не измерена");
                Assert.True(
                    label.Left >= plot.Left - 0.5 && label.Right <= plot.Right + 0.5,
                    $"{context}: подпись {label} вышла за область построения {plot} по горизонтали");
                Assert.True(
                    label.Left >= -0.5 && label.Right <= width + 0.5 && label.Top >= -0.5 && label.Bottom <= height + 0.5,
                    $"{context}: подпись {label} вышла за границы графика {width}×{height}");
                Assert.True(
                    label.Bottom <= plot.Top - StatsChartRenderer.PointRadius - 1f,
                    $"{context}: подпись {label} не отделена запасом от области построения {plot}");

                foreach (var point in layout.Points)
                {
                    Assert.True(
                        point.Y >= plot.Top - 0.01f && point.Y <= plot.Bottom + 0.01f,
                        $"{context}: точка {point} вышла за область построения {plot}");
                    Assert.True(
                        point.Y > label.Bottom,
                        $"{context}: точка {point} оказалась не ниже подписи {label}");
                }

                var lastRadius = layout.DrawAllDots ? StatsChartRenderer.PointRadius : StatsChartRenderer.PointRadius + 1f;
                var last = layout.Points[^1];
                Assert.True(
                    DistanceToRect(last, label) > lastRadius,
                    $"{context}: подпись задевает последнюю точку {last} (радиус {lastRadius})");

                for (var index = 1; index < layout.Points.Length; index++)
                {
                    Assert.False(
                        SegmentIntersectsRect(layout.Points[index - 1], layout.Points[index], label),
                        $"{context}: подпись пересекает отрезок {index - 1}–{index}");
                }

                using var bitmap = RenderBitmap("winrate", data, palette, width, height);

                // Растровая проверка: подпись нарисована (в её прямоугольнике есть пиксели),
                // а пикселей линии/точки цвета Accent в нём нет; в области построения линия/точка есть.
                var labelTextPixels = 0;
                var accentInLabel = 0;
                var left = Math.Max(0, (int)MathF.Floor(label.Left));
                var right = Math.Min(width - 1, (int)MathF.Ceiling(label.Right));
                var top = Math.Max(0, (int)MathF.Floor(label.Top));
                var bottom = Math.Min(height - 1, (int)MathF.Ceiling(label.Bottom));

                for (var y = top; y <= bottom; y++)
                {
                    for (var x = left; x <= right; x++)
                    {
                        var pixel = bitmap.GetPixel(x, y);

                        if (pixel.Alpha > 0)
                        {
                            labelTextPixels++;
                        }

                        if (IsAccent(pixel, palette.Accent))
                        {
                            accentInLabel++;
                        }
                    }
                }

                Assert.True(labelTextPixels > 0, $"{context}: подпись не нарисована в {label}");
                Assert.Equal(0, accentInLabel);

                var accentInPlot = 0;
                var plotLeft = Math.Max(0, (int)MathF.Floor(plot.Left));
                var plotRight = Math.Min(width - 1, (int)MathF.Ceiling(plot.Right));
                var plotTop = Math.Max(0, (int)MathF.Floor(plot.Top));
                var plotBottom = Math.Min(height - 1, (int)MathF.Ceiling(plot.Bottom));

                for (var y = plotTop; y <= plotBottom && accentInPlot == 0; y++)
                {
                    for (var x = plotLeft; x <= plotRight; x++)
                    {
                        if (IsAccent(bitmap.GetPixel(x, y), palette.Accent))
                        {
                            accentInPlot++;
                            break;
                        }
                    }
                }

                Assert.True(accentInPlot > 0, $"{context}: линия или точка не нарисованы в {plot}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Подпись_Винрейта_Не_Выходит_За_Границы_На_Узком_Графике(StatsChartPalette palette)
    {
        // Очень узкий график: область построения уже подписи — подпись скрывается, а не
        // прижимается к краю и не вылезает за границы контрола. Если же она помещается,
        // то обязана остаться внутри области построения и выше неё.
        foreach (var width in new[] { 40, 50 })
        {
            var layout = StatsChartRenderer.ComputeWinrateLayout(new SKRect(0, 0, width, 170), new WinrateChartData([100]));
            Assert.Null(layout);
        }

        foreach (var width in new[] { 60, 70, 80 })
        {
            var bounds = new SKRect(0, 0, width, 170);
            var data = new WinrateChartData([100]);
            var layout = StatsChartRenderer.ComputeWinrateLayout(bounds, data);

            Assert.NotNull(layout);
            Assert.Null(layout!.LabelRect);

            // Подпись скрыта целиком: выше зазора до области построения (там могла бы
            // находиться подпись; радиус последней точки сюда не дотягивается) в пределах
            // ширины области построения не должно остаться ни одного нарисованного пикселя.
            using var bitmap = RenderBitmap("winrate", data, palette, width, 170);
            var left = Math.Max(0, (int)MathF.Floor(layout.Plot.Left));
            var right = Math.Min(width - 1, (int)MathF.Ceiling(layout.Plot.Right));
            var top = Math.Max(0, (int)MathF.Floor(layout.Plot.Top - 6f));
            var paintedInBand = 0;

            for (var y = 0; y < top; y++)
            {
                for (var x = left; x <= right; x++)
                {
                    if (bitmap.GetPixel(x, y).Alpha > 0)
                    {
                        paintedInBand++;
                    }
                }
            }

            Assert.Equal(0, paintedInBand);
        }
    }

    [Fact]
    public void Светлая_И_Тёмная_Темы_Дают_Разные_Кадры()
    {
        var daily = new DailyChartData([new DailyGameBar(new DateTime(2026, 12, 27), 2, 1, 0)], 1);
        var light = Render("daily", daily, Cedar);
        var dark = Render("daily", daily, Obsidian);

        Assert.False(light.SequenceEqual(dark));
    }

    [Fact]
    public void Заполненный_График_Отличается_От_Пустого()
    {
        var empty = Render("daily", DailyChartData.Empty, Cedar);
        var filled = Render("daily", new DailyChartData([new DailyGameBar(new DateTime(2026, 12, 27), 2, 1, 0)], 1), Cedar);

        Assert.False(empty.SequenceEqual(filled));
    }

    private static void AssertChart(string kind, object data, StatsChartPalette palette, bool filled)
    {
        using var bitmap = RenderBitmap(kind, data, palette);
        var transparent = 0;
        var colored = 0;

        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);

                if (pixel.Alpha == 0)
                {
                    transparent++;
                }
                else if (pixel.Red > 20 || pixel.Green > 20 || pixel.Blue > 20)
                {
                    colored++;
                }
            }
        }

        Assert.True(transparent < bitmap.Width * bitmap.Height, "кадр пуст: ни одного нарисованного пикселя");
        Assert.True(colored > 0, "нет цветных пикселей графика");

        if (filled)
        {
            Assert.True(colored > 30, $"заполненный график нарисовал слишком мало пикселей: {colored}");
        }
    }

    private static SKBitmap RenderBitmap(string kind, object data, StatsChartPalette palette, int width = Width, int height = Height)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        var bounds = new SKRect(0, 0, width, height);

        switch (kind)
        {
            case "daily":
                StatsChartRenderer.DrawDaily(canvas, bounds, (DailyChartData)data, palette);
                break;
            case "winrate":
                StatsChartRenderer.DrawWinrate(canvas, bounds, (WinrateChartData)data, palette);
                break;
            case "outcome":
                StatsChartRenderer.DrawOutcome(canvas, bounds, (OutcomeChartData)data, palette);
                break;
            default:
                StatsChartRenderer.DrawBreakdown(canvas, bounds, (BreakdownChartData)data, palette);
                break;
        }

        return bitmap;
    }

    private static byte[] Render(string kind, object data, StatsChartPalette palette)
    {
        using var bitmap = RenderBitmap(kind, data, palette);
        return bitmap.Bytes;
    }

    private static SKColor S(string hex) => SKColor.Parse(hex);

    private static bool IsAccent(SKColor pixel, SKColor accent) =>
        pixel.Alpha > 0
        && pixel.Red == accent.Red
        && pixel.Green == accent.Green
        && pixel.Blue == accent.Blue;

    private static (string Name, double[] Values)[] BuildWinrateCases()
    {
        static double[] Zigzag(int count, double last)
        {
            var values = Enumerable.Range(0, count)
                .Select(index => index % 2 == 0 ? 0.0 : 100.0)
                .ToArray();

            if (values[^1] != last)
            {
                for (var index = 0; index < values.Length; index++)
                {
                    values[index] = 100.0 - values[index];
                }
            }

            return values;
        }

        static double[] RealWinrate()
        {
            int[] outcomes = [1, 0, 1, 1, 0, 1, 0, 1, 1, 1, 0, 0, 1, 1, 0, 1, 1, 1, 0, 1, 0, 1, 1, 0, 1, 1, 0, 1, 1, 1];
            var values = new double[outcomes.Length];
            var wins = 0;

            for (var index = 0; index < outcomes.Length; index++)
            {
                wins += outcomes[index];
                values[index] = Math.Round(wins * 100.0 / (index + 1), 1, MidpointRounding.AwayFromZero);
            }

            return values;
        }

        return
        [
            ("одна точка 100%", [100]),
            ("одна точка 0%", [0]),
            ("одна точка 50%", [50]),
            ("две точки 100→0", [100, 0]),
            ("две точки 0→100", [0, 100]),
            ("две точки 50→100", [50, 100]),
            ("две точки 100→50", [100, 50]),
            ("три точки", [100, 50, 66.7]),
            ("зигзаг 19 конец 0%", Zigzag(19, 0)),
            ("зигзаг 19 конец 100%", Zigzag(19, 100)),
            ("зигзаг 21 конец 0%", Zigzag(21, 0)),
            ("зигзаг 21 конец 100%", Zigzag(21, 100)),
            ("зигзаг 25 конец 0%", Zigzag(25, 0)),
            ("зигзаг 25 конец 100%", Zigzag(25, 100)),
            ("зигзаг 30 конец 0%", Zigzag(30, 0)),
            ("зигзаг 30 конец 100%", Zigzag(30, 100)),
            ("реальный винрейт 30 партий", RealWinrate())
        ];
    }

    private static float DistanceToRect(SKPoint point, SKRect rect)
    {
        var closestX = Math.Clamp(point.X, rect.Left, rect.Right);
        var closestY = Math.Clamp(point.Y, rect.Top, rect.Bottom);
        var dx = point.X - closestX;
        var dy = point.Y - closestY;

        return MathF.Sqrt((dx * dx) + (dy * dy));
    }

    private static bool SegmentIntersectsRect(SKPoint start, SKPoint end, SKRect rect)
    {
        if (rect.Contains(start) || rect.Contains(end))
        {
            return true;
        }

        const int samples = 200;

        for (var step = 0; step <= samples; step++)
        {
            var t = step / (float)samples;

            if (rect.Contains(new SKPoint(start.X + ((end.X - start.X) * t), start.Y + ((end.Y - start.Y) * t))))
            {
                return true;
            }
        }

        return false;
    }
}

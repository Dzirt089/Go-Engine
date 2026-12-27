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
        // Теперь она ставится с запасом над точкой или сдвигается в свободную сторону и
        // зажимается в область построения — на обеих темах, узких и широких графиках,
        // при одной-двух точках и частом зигзаге.
        var sizes = new[] { (280, 170), (320, 170), (360, 190), (600, 170) };
        var cases = new (string Name, double[] Values)[]
        {
            ("одна точка 100%", [100]),
            ("одна точка 0%", [0]),
            ("одна точка 50%", [50]),
            ("две точки 100→0", [100, 0]),
            ("две точки 0→100", [0, 100]),
            ("две точки 50→100", [50, 100]),
            ("две точки 100→50", [100, 50]),
            ("три точки", [100, 50, 66.7]),
            ("много точек зигзагом", [0, 100, 0, 100, 0, 100, 0, 100, 0, 100, 0, 100, 0, 100, 0, 100, 0, 100, 0])
        };

        foreach (var (width, height) in sizes)
        {
            var bounds = new SKRect(0, 0, width, height);

            foreach (var (name, values) in cases)
            {
                var data = new WinrateChartData(values);
                var layout = StatsChartRenderer.ComputeWinrateLayout(bounds, data);
                var context = $"{name} ({width}×{height})";

                Assert.NotNull(layout);
                var label = layout!.LabelRect;

                Assert.True(label.Width > 0 && label.Height > 0, $"{context}: подпись не измерена");
                Assert.True(
                    label.Left >= layout.Plot.Left - 0.5
                    && label.Right <= layout.Plot.Right + 0.5
                    && label.Top >= layout.Plot.Top - 0.5
                    && label.Bottom <= layout.Plot.Bottom + 0.5,
                    $"{context}: подпись {label} вышла за область построения {layout.Plot}");
                Assert.True(
                    label.Left >= -0.5 && label.Right <= width + 0.5 && label.Top >= -0.5 && label.Bottom <= height + 0.5,
                    $"{context}: подпись {label} вышла за границы графика {width}×{height}");

                var last = layout.Points[^1];
                Assert.True(
                    DistanceToRect(last, label) > StatsChartRenderer.PointRadius,
                    $"{context}: подпись задевает последнюю точку {last}");

                for (var index = 1; index < layout.Points.Length; index++)
                {
                    Assert.False(
                        SegmentIntersectsRect(layout.Points[index - 1], layout.Points[index], label),
                        $"{context}: подпись пересекает отрезок {index - 1}–{index}");
                }

                using var bitmap = RenderBitmap("winrate", data, palette, width, height);
                Assert.Equal(width, bitmap.Width);
                Assert.Equal(height, bitmap.Height);
            }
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

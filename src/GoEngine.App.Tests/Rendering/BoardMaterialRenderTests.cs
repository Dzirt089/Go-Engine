using GoEngine.App.Rendering;
using GoEngine.Core;
using SkiaSharp;

namespace GoEngine.App.Tests;

/// <summary>Псевдо-3D-оформление доски и два материала: кедр и обсидиан.</summary>
/// <remarks>
/// Проверки идут по настоящему холсту Skia: материалы обязаны давать разные кадры,
/// <see cref="BoardMaterial.Auto"/> следует теме, камни и тени читаются по палитре,
/// а маркеры остаются видимыми на обоих материалах. Геометрия точек при этом не меняется:
/// хит-тесты и центры камней те же (регрессия — <see cref="BoardGeometryTapTests"/>).
/// </remarks>
public sealed class BoardMaterialRenderTests
{
    /// <summary>Сторона холста проверок в пикселях.</summary>
    private const int CanvasSize = 300;

    /// <summary>Минимум изменившихся пикселей, по которому метка считается видимой.</summary>
    private const int MinimumMarkerChanges = 50;

    /// <summary>Точка в центре доски 9×9, на которой проверяются камни и метки.</summary>
    private const int CenterIndex = 4;

    /// <summary>Оба явных материала для параметризованных проверок.</summary>
    public static TheoryData<BoardMaterial> Materials => new()
    {
        BoardMaterial.Cedar,
        BoardMaterial.Obsidian
    };

    [Fact]
    public void Вызов_Без_Новых_Аргументов_Рисует_Кедр()
    {
        var board = PositionWithStones();

        Assert.Equal(RenderPng(board, BoardMaterial.Cedar), RenderPng(board));
    }

    [Fact]
    public void Кедр_И_Обсидиан_Дают_Разные_Кадры()
    {
        var board = PositionWithStones();

        Assert.NotEqual(RenderPng(board, BoardMaterial.Cedar), RenderPng(board, BoardMaterial.Obsidian));
    }

    [Fact]
    public void Авто_В_Светлой_Теме_Совпадает_С_Кедром()
    {
        var board = PositionWithStones();

        Assert.Equal(
            RenderPng(board, BoardMaterial.Cedar, darkTheme: false),
            RenderPng(board, BoardMaterial.Auto, darkTheme: false));
    }

    [Fact]
    public void Авто_В_Тёмной_Теме_Совпадает_С_Обсидианом()
    {
        var board = PositionWithStones();

        Assert.Equal(
            RenderPng(board, BoardMaterial.Obsidian, darkTheme: true),
            RenderPng(board, BoardMaterial.Auto, darkTheme: true));
    }

    [Theory]
    [MemberData(nameof(Materials))]
    public void Чёрный_Камень_Темнее_Поля(BoardMaterial material)
    {
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(Center, StoneColor.Black));
        var stone = Pixel(board, Center, material);
        var palette = BoardPalettes.Resolve(material, darkTheme: false);

        Assert.True(
            RelativeLuminance(stone) < RelativeLuminance(palette.Board),
            $"чёрный камень должен быть темнее поля: {stone} против {palette.Board}");
    }

    [Theory]
    [MemberData(nameof(Materials))]
    public void Блик_Чёрного_Камня_Светлее_Центра(BoardMaterial material)
    {
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(Center, StoneColor.Black));
        var centre = Pixel(board, Center, material);
        var highlight = PixelAt(board, Center, -0.30f, -0.34f, material);

        Assert.True(
            RelativeLuminance(highlight) > RelativeLuminance(centre) + 0.02,
            $"блик в верхней левой четверти должен быть светлее центра камня: {highlight} против {centre}");
    }

    [Theory]
    [MemberData(nameof(Materials))]
    public void Белый_Камень_Светлее_Поля(BoardMaterial material)
    {
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(Center, StoneColor.White));
        var stone = Pixel(board, Center, material);
        var palette = BoardPalettes.Resolve(material, darkTheme: false);

        Assert.True(
            RelativeLuminance(stone) > RelativeLuminance(palette.Board),
            $"белый камень должен быть светлее поля: {stone} против {palette.Board}");
    }

    [Theory]
    [MemberData(nameof(Materials))]
    public void Тень_Камня_Ложится_Ниже_И_Правее(BoardMaterial material)
    {
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(Center, StoneColor.Black));
        var empty = new Board(BoardSize.Size9);

        var shadow = PixelAt(board, Center, 0.80f, 0.80f, material);
        var field = PixelAt(empty, Center, 0.80f, 0.80f, material);

        Assert.True(
            RelativeLuminance(shadow) < RelativeLuminance(field),
            $"под камнем ниже-справа должна быть тень: {shadow} против {field}");
    }

    [Fact]
    public void На_Обсидиане_Нефрит_Светлее_Фона_А_Чёрный_Камень_Темнее()
    {
        // Точка вне звёзд (хоси): в центре 9×9 на пустом поле лежит звёздная точка,
        // и сравнение шло бы с ней, а не с обычным полем.
        var sample = new Point(3, 3);
        var empty = new Board(BoardSize.Size9);
        var black = new Board(BoardSize.Size9).ApplyMove(Move.Play(sample, StoneColor.Black));
        var white = new Board(BoardSize.Size9).ApplyMove(Move.Play(sample, StoneColor.White));

        var field = Pixel(empty, sample, BoardMaterial.Obsidian);
        var blackStone = Pixel(black, sample, BoardMaterial.Obsidian);
        var jade = Pixel(white, sample, BoardMaterial.Obsidian);

        Assert.True(
            RelativeLuminance(jade) > RelativeLuminance(field),
            $"нефрит должен быть светлее поля: {jade} против {field}");
        Assert.True(
            RelativeLuminance(blackStone) < RelativeLuminance(field),
            $"чёрный камень должен быть темнее поля: {blackStone} против {field}");
    }

    [Theory]
    [MemberData(nameof(Materials))]
    public void Последний_Ход_Виден_На_Камне(BoardMaterial material)
    {
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(Center, StoneColor.Black));

        using var without = Render(board, material);
        using var with = Render(board, material, lastMove: Center);

        Assert.True(
            ChangedNear(without, with, Center) > MinimumMarkerChanges,
            "кольцо последнего хода должно быть видно на камне");
    }

    [Fact]
    public void У_Рамки_Скруглённые_Углы()
    {
        using var bitmap = new SKBitmap(new SKImageInfo(CanvasSize, CanvasSize));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            BoardRenderer.Draw(canvas, new Board(BoardSize.Size9), CanvasSize, CanvasSize, material: BoardMaterial.Cedar);
        }

        // Внешний угол рамки скруглён: там просвечивает фон холста, а не плоская заливка.
        Assert.Equal(SKColors.White, bitmap.GetPixel(0, 0));
    }

    [Fact]
    public void Тень_Корпуса_Видна_Снизу_Справа()
    {
        using var bitmap = new SKBitmap(new SKImageInfo(CanvasSize, CanvasSize));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            BoardRenderer.Draw(canvas, new Board(BoardSize.Size9), CanvasSize, CanvasSize, material: BoardMaterial.Cedar);
        }

        // Тень корпуса лежит на фоне холста: она тёмная и нейтральная, в отличие от тёплой рамки.
        var shadow = bitmap.GetPixel(CanvasSize - 1, CanvasSize / 2);

        Assert.True(shadow.Red < 245, $"тень корпуса должна затемнять фон: {shadow}");
        Assert.True(
            Math.Abs(shadow.Red - shadow.Blue) < 25,
            $"внешняя тень не должна наследовать тёплый цвет рамки: {shadow}");
    }

    [Fact]
    public void Фаска_Рамки_Светлее_Сверху_Слева()
    {
        using var bitmap = Render(new Board(BoardSize.Size9), BoardMaterial.Cedar);
        var x = CanvasSize / 4;

        var edge = bitmap.GetPixel(x, 1);
        var body = bitmap.GetPixel(x, 4);

        Assert.True(
            RelativeLuminance(edge) > RelativeLuminance(body),
            $"светлая грань сверху рамки должна быть светлее её тела: {edge} против {body}");
    }

    [Fact]
    public void Повторные_Вызовы_Draw_Не_Ломают_Кадр_И_Не_Растят_Кэш()
    {
        var board = PositionWithStones();
        var first = RenderPng(board, BoardMaterial.Obsidian);

        for (var index = 0; index < 200; index++)
        {
            using var bitmap = Render(board, BoardMaterial.Obsidian);
        }

        Assert.Equal(first, RenderPng(board, BoardMaterial.Obsidian));
        Assert.True(
            BoardRenderer.CachedResourceSetCount <= 4,
            $"кэш шейдеров и кистей не должен расти без ограничения: {BoardRenderer.CachedResourceSetCount}");
    }

    [Theory]
    [MemberData(nameof(Materials))]
    public void Знак_Территории_Виден_На_Пустой_Точке(BoardMaterial material)
    {
        var board = new Board(BoardSize.Size9);
        var territory = new StoneColor[BoardSize.Size9.Area];
        territory[(Center.Y * BoardSize.Size9.Value) + Center.X] = StoneColor.White;

        using var without = Render(board, material);
        using var with = Render(board, material, territory: territory);

        Assert.True(
            ChangedNear(without, with, Center) > MinimumMarkerChanges,
            "знак территории должен быть виден на поле");
    }

    [Theory]
    [MemberData(nameof(Materials))]
    public void Метка_Мёртвого_Камня_Видна(BoardMaterial material)
    {
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(Center, StoneColor.Black));

        using var without = Render(board, material);
        using var with = Render(board, material, deadPoints: [Center]);

        Assert.True(
            ChangedNear(without, with, Center) > MinimumMarkerChanges,
            "метка мёртвого камня должна быть видна");
    }

    [Theory]
    [MemberData(nameof(Materials))]
    public void Подсказка_Видна_На_Пустой_Точке(BoardMaterial material)
    {
        var board = new Board(BoardSize.Size9);

        using var without = Render(board, material);
        using var with = Render(board, material, hint: Center);

        Assert.True(
            ChangedNear(without, with, Center) > MinimumMarkerChanges,
            "кольцо подсказки должно быть видно на поле");
    }

    [Fact]
    public void На_Обсидиане_Без_Подсветки_Формы_Ложных_Зелёных_Пикселей_Нет()
    {
        var pixels = RenderPixels(PositionWithStones(), BoardMaterial.Obsidian);

        var green = pixels.Count(pixel => pixel.Green > pixel.Red + 30 && pixel.Green > pixel.Blue + 30);

        Assert.Equal(0, green);
    }

    [Theory]
    [MemberData(nameof(Materials))]
    public void Камень_Отрисован_В_Центре_Геометрии_На_Обоих_Материалах(BoardMaterial material)
    {
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(Center, StoneColor.Black));
        var geometry = BoardGeometry.Fit(board.Size, CanvasSize, CanvasSize);
        var center = geometry.Pixel(Center);
        var radius = geometry.StoneRadius;
        var palette = BoardPalettes.Resolve(material, darkTheme: false);

        using var bitmap = Render(board, material);

        // Четыре точки внутри тела камня на осях вокруг центра геометрии: если тень/блик
        // или материал сдвигают камень, одна из них окажется уже на поле.
        var samples = new[]
        {
            new SKPoint(center.X - (radius * 0.75f), center.Y),
            new SKPoint(center.X + (radius * 0.75f), center.Y),
            new SKPoint(center.X, center.Y - (radius * 0.75f)),
            new SKPoint(center.X, center.Y + (radius * 0.75f))
        };

        foreach (var sample in samples)
        {
            var pixel = bitmap.GetPixel((int)MathF.Round(sample.X), (int)MathF.Round(sample.Y));

            Assert.True(
                RelativeLuminance(pixel) < RelativeLuminance(palette.Board),
                $"камень должен стоять в центре геометрии: {pixel} против поля {palette.Board}");
        }

        Assert.Equal(Center, geometry.PointAt(center.X, center.Y));
        Assert.Equal(Center, geometry.NearestPoint(center.X, center.Y));
        Assert.Equal(new Point(8, 8), geometry.NearestPoint(CanvasSize, CanvasSize));
    }

    /// <summary>Точка в центре доски 9×9.</summary>
    private static Point Center => new(CenterIndex, CenterIndex);

    /// <summary>Позиция с чёрным и белым камнями для сравнения кадров.</summary>
    /// <returns>Доска с двумя камнями.</returns>
    private static Board PositionWithStones() =>
        new Board(BoardSize.Size9)
            .ApplyMove(Move.Play(Center, StoneColor.Black))
            .ApplyMove(Move.Play(new Point(6, 4), StoneColor.White));

    /// <summary>Рисует доску и возвращает PNG в base64.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="material">Материал; <c>null</c> — вызов без новых аргументов.</param>
    /// <param name="darkTheme">Тёмная ли тема интерфейса.</param>
    /// <param name="lastMove">Последний ход или <c>null</c>.</param>
    /// <param name="territory">Разметка территории или <c>null</c>.</param>
    /// <param name="deadPoints">Мёртвые камни или <c>null</c>.</param>
    /// <param name="hint">Точка подсказки или <c>null</c>.</param>
    /// <returns>PNG в base64.</returns>
    private static string RenderPng(
        Board board,
        BoardMaterial? material = null,
        bool darkTheme = false,
        Point? lastMove = null,
        IReadOnlyList<StoneColor>? territory = null,
        IReadOnlyList<Point>? deadPoints = null,
        Point? hint = null)
    {
        using var surface = SKSurface.Create(new SKImageInfo(CanvasSize, CanvasSize));

        if (material is null)
        {
            BoardRenderer.Draw(
                surface.Canvas,
                board,
                CanvasSize,
                CanvasSize,
                lastMove: lastMove,
                territory: territory,
                deadPoints: deadPoints,
                hint: hint);
        }
        else
        {
            BoardRenderer.Draw(
                surface.Canvas,
                board,
                CanvasSize,
                CanvasSize,
                lastMove: lastMove,
                territory: territory,
                deadPoints: deadPoints,
                hint: hint,
                material: material,
                darkTheme: darkTheme);
        }

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return Convert.ToBase64String(data.ToArray());
    }

    /// <summary>Рисует доску в битмап для попиксельных проверок.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="material">Материал доски.</param>
    /// <param name="lastMove">Последний ход или <c>null</c>.</param>
    /// <param name="territory">Разметка территории или <c>null</c>.</param>
    /// <param name="deadPoints">Мёртвые камни или <c>null</c>.</param>
    /// <param name="hint">Точка подсказки или <c>null</c>.</param>
    /// <returns>Снимок холста; владелец обязан освободить его.</returns>
    private static SKBitmap Render(
        Board board,
        BoardMaterial material,
        Point? lastMove = null,
        IReadOnlyList<StoneColor>? territory = null,
        IReadOnlyList<Point>? deadPoints = null,
        Point? hint = null)
    {
        var bitmap = new SKBitmap(new SKImageInfo(CanvasSize, CanvasSize));
        using var canvas = new SKCanvas(bitmap);

        BoardRenderer.Draw(
            canvas,
            board,
            CanvasSize,
            CanvasSize,
            lastMove: lastMove,
            territory: territory,
            deadPoints: deadPoints,
            hint: hint,
            material: material);

        return bitmap;
    }

    /// <summary>Рисует доску и возвращает все пиксели.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="material">Материал доски.</param>
    /// <returns>Пиксели в порядке строк.</returns>
    private static SKColor[] RenderPixels(Board board, BoardMaterial material)
    {
        using var bitmap = Render(board, material);

        return [.. Enumerable.Range(0, CanvasSize).SelectMany(y => Enumerable.Range(0, CanvasSize).Select(x => bitmap.GetPixel(x, y)))];
    }

    /// <summary>Цвет пикселя в центре точки доски.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="point">Точка доски.</param>
    /// <param name="material">Материал доски.</param>
    /// <returns>Цвет пикселя.</returns>
    private static SKColor Pixel(Board board, Point point, BoardMaterial material)
    {
        using var bitmap = Render(board, material);
        var center = BoardGeometry.Fit(board.Size, CanvasSize, CanvasSize).Pixel(point);

        return bitmap.GetPixel((int)MathF.Round(center.X), (int)MathF.Round(center.Y));
    }

    /// <summary>Цвет пикселя, смещённого от центра точки в долях радиуса камня.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="point">Точка доски.</param>
    /// <param name="dx">Смещение по горизонтали в долях радиуса камня.</param>
    /// <param name="dy">Смещение по вертикали в долях радиуса камня.</param>
    /// <param name="material">Материал доски.</param>
    /// <returns>Цвет пикселя.</returns>
    private static SKColor PixelAt(Board board, Point point, float dx, float dy, BoardMaterial material)
    {
        using var bitmap = Render(board, material);
        var geometry = BoardGeometry.Fit(board.Size, CanvasSize, CanvasSize);
        var center = geometry.Pixel(point);
        var x = (int)MathF.Round(center.X + (dx * geometry.StoneRadius));
        var y = (int)MathF.Round(center.Y + (dy * geometry.StoneRadius));

        return bitmap.GetPixel(x, y);
    }

    /// <summary>Считает изменившиеся пиксели в окрестности точки.</summary>
    /// <param name="first">Кадр без метки.</param>
    /// <param name="second">Кадр с меткой.</param>
    /// <param name="point">Точка, вокруг которой ищутся изменения.</param>
    /// <returns>Число отличающихся пикселей в квадрате со стороной в две клетки вокруг точки.</returns>
    private static int ChangedNear(SKBitmap first, SKBitmap second, Point point)
    {
        var geometry = BoardGeometry.Fit(BoardSize.Size9, CanvasSize, CanvasSize);
        var center = geometry.Pixel(point);
        var reach = geometry.Cell;

        var left = Math.Max(0, (int)MathF.Floor(center.X - reach));
        var right = Math.Min(CanvasSize - 1, (int)MathF.Ceiling(center.X + reach));
        var top = Math.Max(0, (int)MathF.Floor(center.Y - reach));
        var bottom = Math.Min(CanvasSize - 1, (int)MathF.Ceiling(center.Y + reach));
        var changed = 0;

        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                if (first.GetPixel(x, y) != second.GetPixel(x, y))
                {
                    changed++;
                }
            }
        }

        return changed;
    }

    /// <summary>Относительная яркость цвета по WCAG 2: от 0 (чёрный) до 1 (белый).</summary>
    /// <param name="color">Цвет Skia.</param>
    /// <returns>Относительная яркость.</returns>
    private static double RelativeLuminance(SKColor color)
    {
        static double ToLinear(byte channel)
        {
            var value = channel / 255.0;

            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * ToLinear(color.Red))
            + (0.7152 * ToLinear(color.Green))
            + (0.0722 * ToLinear(color.Blue));
    }
}

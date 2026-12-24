using GoEngine.App.Rendering;
using GoEngine.Core;
using SkiaSharp;

namespace GoEngine.App.Tests;

/// <summary>Камень в руке при перетаскивании рисуется полупрозрачным и отличается по цвету.</summary>
/// <remarks>
/// Пока палец или ЛКМ удерживается, игрок должен видеть, куда встанет камень. Предпросмотр
/// не является камнем позиции: он рисуется поверх доски с прозрачностью и не зависит от правил.
/// </remarks>
public sealed class BoardPreviewRenderTests
{
    /// <summary>Сторона холста проверок в пикселях.</summary>
    private const int CanvasSize = 300;

    [Fact]
    public void Камень_В_Руке_Меняет_Картинку_Пустой_Точки()
    {
        var board = new Board(BoardSize.Size9);
        var point = new Point(4, 4);

        var without = Pixel(board, null, null);
        var withBlack = Pixel(board, point, StoneColor.Black);

        Assert.NotEqual(without, withBlack);
    }

    [Fact]
    public void Камень_В_Руке_Полупрозрачный_И_Темнее_Фона()
    {
        var board = new Board(BoardSize.Size9);
        var point = new Point(4, 4);

        var background = Pixel(board, null, null);
        var black = Pixel(board, point, StoneColor.Black);

        // В центре пересечения фон — тёмная линия сетки. Полупрозрачный чёрный камень
        // темнее неё, но светлее непрозрачного тела камня (BlackCore): иначе предпросмотр
        // не отличить от уже поставленного камня.
        var stoneCore = BoardPalettes.Cedar.BlackCore.Red;
        Assert.True(
            black.Red > stoneCore && black.Red < background.Red,
            $"чёрный камень в руке должен быть полупрозрачным и темнее фона: {black} против {background}");
    }

    [Fact]
    public void Белый_Камень_В_Руке_Отличается_От_Чёрного()
    {
        var board = new Board(BoardSize.Size9);
        var point = new Point(4, 4);

        var black = Pixel(board, point, StoneColor.Black);
        var white = Pixel(board, point, StoneColor.White);

        Assert.NotEqual(black, white);
        Assert.True(white.Red > black.Red, $"белый камень в руке должен быть светлее чёрного: {white} против {black}");
    }

    [Fact]
    public void Без_Цвета_Камень_В_Руке_Не_Рисуется()
    {
        var board = new Board(BoardSize.Size9);
        var point = new Point(4, 4);

        Assert.Equal(Pixel(board, null, null), Pixel(board, point, null));
    }

    [Fact]
    public void На_Обсидиане_Чёрный_Камень_В_Руке_Отличим_От_Поля()
    {
        // Important финального ревью: на тёмном поле одна полупрозрачная заливка BlackCore
        // сливается с полем (≈ #141C23 против #182026). Светлая обводка предпросмотра
        // обязана добавлять заметно более светлые пиксели, чем то же место без камня.
        var board = new Board(BoardSize.Size9);
        var point = new Point(3, 3);
        var geometry = BoardGeometry.Fit(board.Size, CanvasSize, CanvasSize);
        var center = geometry.Pixel(point);
        var radius = geometry.StoneRadius;

        using var empty = Render(board, null, null, BoardMaterial.Obsidian);
        using var preview = Render(board, point, StoneColor.Black, BoardMaterial.Obsidian);

        var brighter = 0;
        var left = Math.Max(0, (int)MathF.Floor(center.X - radius));
        var right = Math.Min(CanvasSize - 1, (int)MathF.Ceiling(center.X + radius));
        var top = Math.Max(0, (int)MathF.Floor(center.Y - radius));
        var bottom = Math.Min(CanvasSize - 1, (int)MathF.Ceiling(center.Y + radius));

        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                var before = empty.GetPixel(x, y);
                var after = preview.GetPixel(x, y);

                if ((after.Red + after.Green + after.Blue) > (before.Red + before.Green + before.Blue) + 30)
                {
                    brighter++;
                }
            }
        }

        Assert.True(
            brighter >= 20,
            $"на обсидиане контур камня в руке должен быть светлее фона: светлых пикселей {brighter}");
    }

    [Fact]
    public void Пустой_Цвет_Не_Рисует_Камень_В_Руке()
    {
        // StoneColor.Empty — цвет пустой точки доски, а не признак отсутствия камня:
        // если он всё же пришёл в предпросмотр, доска обязана промолчать (A6).
        var board = new Board(BoardSize.Size9);
        var point = new Point(4, 4);

        Assert.Equal(Pixel(board, null, null), Pixel(board, point, StoneColor.Empty));
    }

    /// <summary>Рисует доску и возвращает цвет пикселя в центре точки.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="preview">Точка камня в руке или <c>null</c>.</param>
    /// <param name="color">Цвет камня в руке или <c>null</c>.</param>
    /// <returns>Цвет пикселя в центре точки (4,4).</returns>
    private static SKColor Pixel(Board board, Point? preview, StoneColor? color)
    {
        using var bitmap = Render(board, preview, color, BoardMaterial.Cedar);
        var center = BoardGeometry.Fit(board.Size, CanvasSize, CanvasSize).Pixel(new Point(4, 4));

        return bitmap.GetPixel((int)center.X, (int)center.Y);
    }

    /// <summary>Рисует доску на холсте Skia.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="preview">Точка камня в руке или <c>null</c>.</param>
    /// <param name="color">Цвет камня в руке или <c>null</c>.</param>
    /// <param name="material">Материал доски.</param>
    /// <returns>Снимок холста; владелец обязан освободить его.</returns>
    private static SKBitmap Render(Board board, Point? preview, StoneColor? color, BoardMaterial material)
    {
        var bitmap = new SKBitmap(new SKImageInfo(CanvasSize, CanvasSize));
        using var canvas = new SKCanvas(bitmap);

        BoardRenderer.Draw(
            canvas,
            board,
            CanvasSize,
            CanvasSize,
            preview: preview,
            previewColor: color,
            material: material);

        return bitmap;
    }
}

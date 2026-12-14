using GoEngine.App.Rendering;
using GoEngine.Core;
using SkiaSharp;

namespace GoEngine.App.Tests;

/// <summary>Маркер курсора клавиатуры: отдельный от наведения и видимый на камне.</summary>
/// <remarks>
/// D1, T-086: курсор клавиатуры рисуется угловыми скобками с контрастной обводкой.
/// Проверяется, что его появление меняет картинку и что он не совпадает с подсветкой наведения:
/// иначе игрок с клавиатуры не отличал бы свой курсор от мыши.
/// </remarks>
public sealed class BoardCursorRenderTests
{
    /// <summary>Сторона холста проверок в пикселях.</summary>
    private const int CanvasSize = 300;

    [Fact]
    public void Курсор_Клавиатуры_Отличается_От_Подсветки_Наведения()
    {
        var board = new Board(BoardSize.Size9);
        var point = new Point(4, 4);

        var hovered = Render(board, hover: point);
        var withCursor = Render(board, cursor: point);

        Assert.NotEqual(hovered, withCursor);
    }

    [Fact]
    public void Курсор_Клавиатуры_Виден_На_Камне()
    {
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(new Point(4, 4), StoneColor.Black));
        var point = new Point(4, 4);

        var without = Render(board);
        var withCursor = Render(board, cursor: point);

        Assert.NotEqual(without, withCursor);
    }

    [Fact]
    public void Курсор_Клавиатуры_Виден_И_Отличен_От_Наведения_На_Белом_Камне()
    {
        // На белом камне светлая линия без тёмной обводки тонула бы; проверяется, что маркер
        // всё равно меняет картинку и не путается с подсветкой наведения (замечание ревью D1).
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(new Point(4, 4), StoneColor.White));
        var point = new Point(4, 4);

        var without = Render(board);
        var withCursor = Render(board, cursor: point);
        var hovered = Render(board, hover: point);

        Assert.NotEqual(without, withCursor);
        Assert.NotEqual(hovered, withCursor);
    }

    /// <summary>Рисует доску на холсте Skia и возвращает снимок в виде строки.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="hover">Точка наведения или <c>null</c>.</param>
    /// <param name="cursor">Точка курсора клавиатуры или <c>null</c>.</param>
    /// <returns>Двоичное содержимое PNG: сравнением видно, изменилась ли картинка.</returns>
    private static string Render(Board board, Point? hover = null, Point? cursor = null)
    {
        using var surface = SKSurface.Create(new SKImageInfo(CanvasSize, CanvasSize));

        BoardRenderer.Draw(surface.Canvas, board, CanvasSize, CanvasSize, hover: hover, cursor: cursor);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return Convert.ToBase64String(data.ToArray());
    }
}

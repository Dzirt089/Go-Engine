using GoEngine.App.Rendering;
using GoEngine.Core;
using SkiaSharp;
using GoPoint = GoEngine.Core.Point;

namespace GoEngine.App.Tests;

/// <summary>Полный кадр доски на холсте Skia: итог партии, метки и анимация камней.</summary>
/// <remarks>
/// Точечные тесты рендера проверяют отдельные слои (координаты, метки, территория, подсветка).
/// Здесь сторожится сборка полного кадра горячих путей экрана партии: рамка исхода партии
/// и кадр анимации обязаны попадать в картинку, а полный кадр — собираться без падения.
/// </remarks>
public sealed class BoardFrameRenderTests
{
    /// <summary>Сторона холста проверок в пикселях.</summary>
    private const int CanvasSize = 360;

    [Fact]
    public void Рамка_Итога_Партии_Меняет_Кадр()
    {
        var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(new GoPoint(4, 4), StoneColor.Black));

        var none = RenderFrame(board, outcome: BoardOutcome.None);
        var win = RenderFrame(board, outcome: BoardOutcome.Win);
        var loss = RenderFrame(board, outcome: BoardOutcome.Loss);
        var draw = RenderFrame(board, outcome: BoardOutcome.Draw);

        Assert.NotEqual(none, win);
        Assert.NotEqual(none, loss);
        Assert.NotEqual(none, draw);
        Assert.NotEqual(win, loss);
    }

    [Fact]
    public void Кадр_Анимации_Отличается_От_Статичного()
    {
        var board = new Board(BoardSize.Size9)
            .ApplyMove(Move.Play(new GoPoint(0, 0), StoneColor.Black))
            .ApplyMove(Move.Play(new GoPoint(1, 0), StoneColor.Black));
        var animation = new StoneAnimation(
            new GoPoint(2, 0),
            [new GoPoint(0, 0)],
            StoneColor.White,
            StoneAnimation.DurationSeconds / 2);

        var staticFrame = RenderFrame(board, animation: null);
        var animatedFrame = RenderFrame(board, animation: animation);

        Assert.NotEqual(staticFrame, animatedFrame);
    }

    [Fact]
    public void Полный_Кадр_Завершения_Собирается_В_Png()
    {
        var board = new Board(BoardSize.Size9)
            .ApplyMove(Move.Play(new GoPoint(2, 0), StoneColor.Black))
            .ApplyMove(Move.Play(new GoPoint(0, 0), StoneColor.White));

        var png = RenderPng(
            board,
            lastMove: new GoPoint(0, 0),
            territory: [StoneColor.Empty],
            deadPoints: [new GoPoint(0, 0)],
            outcome: BoardOutcome.Win);
        byte[] signature = [0x89, (byte)'P', (byte)'N', (byte)'G'];
        var bytes = Convert.FromBase64String(png);

        Assert.Equal(signature, bytes[..signature.Length]);
        Assert.True(bytes.Length > signature.Length, "PNG-кадр пустой");
    }

    /// <summary>Рисует полный кадр доски и возвращает PNG в base64.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="lastMove">Последний ход или <c>null</c>.</param>
    /// <param name="territory">Разметка территории или <c>null</c>.</param>
    /// <param name="deadPoints">Помеченные мёртвые камни или <c>null</c>.</param>
    /// <param name="outcome">Итог партии для рамки.</param>
    /// <param name="animation">Кадр анимации камней или <c>null</c>.</param>
    /// <returns>Двоичное содержимое PNG в base64.</returns>
    private static string RenderPng(
        Board board,
        GoPoint? lastMove = null,
        IReadOnlyList<StoneColor>? territory = null,
        IReadOnlyList<GoPoint>? deadPoints = null,
        BoardOutcome outcome = BoardOutcome.None,
        StoneAnimation? animation = null)
    {
        using var surface = SKSurface.Create(new SKImageInfo(CanvasSize, CanvasSize));

        BoardRenderer.Draw(
            surface.Canvas,
            board,
            CanvasSize,
            CanvasSize,
            lastMove: lastMove,
            territory: territory,
            deadPoints: deadPoints,
            outcome: outcome,
            animation: animation);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return Convert.ToBase64String(data.ToArray());
    }

    /// <summary>Сокращение: кадр без дополнительных слоёв.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="outcome">Итог партии для рамки.</param>
    /// <param name="animation">Кадр анимации камней или <c>null</c>.</param>
    /// <returns>Двоичное содержимое PNG в base64.</returns>
    private static string RenderFrame(
        Board board,
        BoardOutcome outcome = BoardOutcome.None,
        StoneAnimation? animation = null) =>
        RenderPng(board, outcome: outcome, animation: animation);
}

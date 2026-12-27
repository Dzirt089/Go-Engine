using GoEngine.App.Rendering;
using GoEngine.Core;
using SkiaSharp;

namespace GoEngine.App.Tests;

/// <summary>Центровка подсветки последнего хода и подсказки относительно камня и пересечения.</summary>
/// <remarks>
/// Регрессия жалобы «подсветка камней косит, как будто центр смещён»: на неквадратной области
/// геометрия доски брала общий Origin = min(originX, originY), и сетка с камнями и подсветкой
/// уезжала влево/вверх относительно рамки. Проверка идёт по пикселям настоящего холста Skia
/// на квадратной и неквадратной областях в обоих материалах, включая центр, край и угол.
/// Подписи координат выключены: они рисуются поверх подсветки и в этой проверке не участвуют.
/// </remarks>
public sealed class BoardHighlightRenderTests
{
    /// <summary>Сторона квадратного холста проверок в пикселях.</summary>
    private const int SquareSize = 300;

    /// <summary>Ширина широкого холста проверок в пикселях.</summary>
    private const int WideWidth = 420;

    /// <summary>Высота широкого холста проверок в пикселях.</summary>
    private const int WideHeight = 300;

    /// <summary>Допуск расхождения центра подсветки с центром камня или пересечения в пикселях.</summary>
    private const float TolerancePx = 1f;

    /// <summary>Материалы и формы области, на которых проверяется центровка.</summary>
    public static TheoryData<BoardMaterial, int, int> Surfaces => new()
    {
        { BoardMaterial.Cedar, SquareSize, SquareSize },
        { BoardMaterial.Obsidian, SquareSize, SquareSize },
        { BoardMaterial.Cedar, WideWidth, WideHeight },
        { BoardMaterial.Obsidian, WideWidth, WideHeight }
    };

    /// <summary>Клетки проверки: центр, угол, противоположный угол и край.</summary>
    private static readonly Point[] Points =
    [
        new(4, 4),
        new(0, 0),
        new(8, 8),
        new(2, 6)
    ];

    [Theory]
    [MemberData(nameof(Surfaces))]
    public void Кольцо_ПоследнегоХода_Стоит_По_Центру_Камня(BoardMaterial material, int width, int height)
    {
        foreach (var point in Points)
        {
            var board = new Board(BoardSize.Size9).ApplyMove(Move.Play(point, StoneColor.Black));
            using var without = Render(board, material, width, height);
            using var with = Render(board, material, width, height, lastMove: point);

            AssertMarkerCentered(
                without,
                with,
                point,
                width,
                height,
                $"{material}, {width}×{height}, последний ход {point}");
        }
    }

    [Theory]
    [MemberData(nameof(Surfaces))]
    public void Подсказка_Стоит_По_Центру_Пересечения(BoardMaterial material, int width, int height)
    {
        foreach (var point in Points)
        {
            var board = new Board(BoardSize.Size9);
            using var without = Render(board, material, width, height);
            using var with = Render(board, material, width, height, hint: point);

            AssertMarkerCentered(
                without,
                with,
                point,
                width,
                height,
                $"{material}, {width}×{height}, подсказка {point}");
        }
    }

    /// <summary>Сверяет центроид изменившихся пикселей с центром точки по независимой формуле сетки.</summary>
    /// <param name="without">Кадр без маркера.</param>
    /// <param name="with">Кадр с маркером.</param>
    /// <param name="point">Точка доски, где стоит маркер.</param>
    /// <param name="width">Ширина области рисования.</param>
    /// <param name="height">Высота области рисования.</param>
    /// <param name="context">Подпись для сообщения об ошибке.</param>
    /// <remarks>
    /// Ожидаемый центр считается здесь заново по правилу «сетка по центру области по обеим осям»,
    /// а не через <see cref="BoardGeometry.Fit"/>: иначе тест сравнивал бы старую геометрию саму
    /// с собой и не ловил бы регрессию общего Origin = min(originX, originY) на неквадратной области.
    /// </remarks>
    private static void AssertMarkerCentered(
        SKBitmap without,
        SKBitmap with,
        Point point,
        int width,
        int height,
        string context)
    {
        var side = Math.Min(width, height);
        var margin = side * BoardGeometry.MarginRatio;
        var cell = (side - (2 * margin)) / (BoardSize.Size9.Value - 1);
        var gridSide = cell * (BoardSize.Size9.Value - 1);
        var expected = new SKPoint(
            ((width - gridSide) / 2) + (cell * point.X),
            ((height - gridSide) / 2) + (cell * point.Y));
        double sumX = 0;
        double sumY = 0;
        var count = 0;

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (!Differs(without.GetPixel(x, y), with.GetPixel(x, y)))
                {
                    continue;
                }

                // Пиксель (x, y) занимает квадрат [x, x+1) × [y, y+1): его центр — (x+0.5, y+0.5).
                sumX += x + 0.5;
                sumY += y + 0.5;
                count++;
            }
        }

        Assert.True(count >= 20, $"{context}: маркер не виден (изменилось {count} пикселей)");

        var centreX = (float)(sumX / count);
        var centreY = (float)(sumY / count);

        Assert.True(
            MathF.Abs(centreX - expected.X) <= TolerancePx && MathF.Abs(centreY - expected.Y) <= TolerancePx,
            $"{context}: центр подсветки ({centreX:F2}, {centreY:F2}) не совпадает с точкой ({expected.X:F2}, {expected.Y:F2})");
    }

    /// <summary>Отличается ли пиксель маркера от пикселя фона хотя бы по одному каналу.</summary>
    /// <param name="first">Пиксель кадра без маркера.</param>
    /// <param name="second">Пиксель кадра с маркером.</param>
    /// <returns><c>true</c>, если пиксели отличаются.</returns>
    private static bool Differs(SKColor first, SKColor second) =>
        first.Red != second.Red || first.Green != second.Green || first.Blue != second.Blue || first.Alpha != second.Alpha;

    /// <summary>Рисует доску с выключенными координатами и возвращает снимок.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="material">Материал доски.</param>
    /// <param name="width">Ширина холста.</param>
    /// <param name="height">Высота холста.</param>
    /// <param name="lastMove">Маркер последнего хода или <c>null</c>.</param>
    /// <param name="hint">Маркер подсказки или <c>null</c>.</param>
    /// <returns>Снимок холста; владелец обязан освободить его.</returns>
    private static SKBitmap Render(
        Board board,
        BoardMaterial material,
        int width,
        int height,
        Point? lastMove = null,
        Point? hint = null)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height));
        using var canvas = new SKCanvas(bitmap);

        BoardRenderer.Draw(
            canvas,
            board,
            width,
            height,
            lastMove: lastMove,
            hint: hint,
            showCoordinates: false,
            material: material);

        return bitmap;
    }
}

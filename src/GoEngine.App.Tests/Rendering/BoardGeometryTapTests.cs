using GoEngine.App.Rendering;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Допуск попадания в точку доски: прощающий тап не уводит ход в соседнюю точку.</summary>
/// <remarks>
/// D-157: допуск — треть клетки по каждой оси. Попадание в допуск даёт эту точку, промах
/// за допуском возвращает <c>null</c>, а не ближайшую или соседнюю точку. Правила <c>Core</c>
/// здесь не участвуют: проверяется только геометрия ввода.
/// </remarks>
public sealed class BoardGeometryTapTests
{
    /// <summary>Сторона области рисования проверок в пикселях.</summary>
    private const float CanvasSize = 400f;

    [Fact]
    public void Попадание_В_Допуск_Возвращает_Эту_Точку()
    {
        var geometry = BoardGeometry.Fit(BoardSize.Size9, CanvasSize, CanvasSize);
        var point = new Point(4, 4);
        var center = geometry.Pixel(point);
        var offset = geometry.Cell * BoardGeometry.TapToleranceRatio * 0.9f;

        Assert.Equal(point, geometry.PointAt(center.X + offset, center.Y - offset));
    }

    [Fact]
    public void Промах_За_Допуском_Возвращает_null()
    {
        var geometry = BoardGeometry.Fit(BoardSize.Size9, CanvasSize, CanvasSize);
        var center = geometry.Pixel(new Point(4, 4));
        var offset = geometry.Cell * BoardGeometry.TapToleranceRatio * 1.15f;

        Assert.Null(geometry.PointAt(center.X + offset, center.Y));
    }

    [Fact]
    public void Промах_Между_Соседними_Точками_Не_Попадает_В_Соседнюю()
    {
        // Смещение на 0,45 и 0,55 клетки от точки (4,4): обе позиции ближе к одной из соседних
        // линий, но расстояние до любой точки больше допуска — хода нет вовсе.
        var geometry = BoardGeometry.Fit(BoardSize.Size9, CanvasSize, CanvasSize);
        var center = geometry.Pixel(new Point(4, 4));

        Assert.Null(geometry.PointAt(center.X + (geometry.Cell * 0.45f), center.Y));
        Assert.Null(geometry.PointAt(center.X + (geometry.Cell * 0.55f), center.Y));
    }

    [Fact]
    public void Ближайшая_Точка_При_Перетаскивании_Совпадает_С_Центром()
    {
        var geometry = BoardGeometry.Fit(BoardSize.Size9, CanvasSize, CanvasSize);
        var point = new Point(4, 4);
        var center = geometry.Pixel(point);

        Assert.Equal(point, geometry.NearestPoint(center.X, center.Y));
    }

    [Fact]
    public void Ближайшая_Точка_При_Перетаскивании_Выбирается_И_В_Зазоре_Между_Точками()
    {
        // В отличие от тапа, перетаскиваемый камень не пропадает в зазоре: берётся ближайшее
        // пересечение, иначе на телефоне камень мигал бы при каждом движении пальца.
        var geometry = BoardGeometry.Fit(BoardSize.Size9, CanvasSize, CanvasSize);
        var center = geometry.Pixel(new Point(4, 4));

        Assert.Equal(new Point(4, 4), geometry.NearestPoint(center.X + (geometry.Cell * 0.45f), center.Y));
        Assert.Equal(new Point(5, 4), geometry.NearestPoint(center.X + (geometry.Cell * 0.55f), center.Y));
    }

    [Fact]
    public void Ближайшая_Точка_При_Перетаскивании_Прижимается_К_Краю()
    {
        var geometry = BoardGeometry.Fit(BoardSize.Size9, CanvasSize, CanvasSize);

        Assert.Equal(new Point(0, 0), geometry.NearestPoint(0, 0));
        Assert.Equal(new Point(8, 8), geometry.NearestPoint(CanvasSize, CanvasSize));
    }

    [Fact]
    public void Центр_Точки_Попадает_В_Неё_На_Всех_Размерах()
    {
        // Совместимость с проверочным режимом --check (CheckModes.PointMapping):
        // круг Pixel → PointAt на центрах пересечений не должен расходиться.
        foreach (var size in new[] { BoardSize.Size9, BoardSize.Size13, BoardSize.Size19 })
        {
            var geometry = BoardGeometry.Fit(size, CanvasSize, CanvasSize);

            foreach (var point in new Board(size).AllPoints())
            {
                var pixel = geometry.Pixel(point);

                Assert.Equal(point, geometry.PointAt(pixel.X, pixel.Y));
            }
        }
    }

    /// <summary>В неквадратной области сетка по центру контрола, поля слева/справа и сверху/снизу равны.</summary>
    [Theory]
    [InlineData(600f, 300f)]
    [InlineData(300f, 600f)]
    [InlineData(420f, 280f)]
    public void Неквадратная_Область_Центрирует_Сетку_По_Обеим_Осям(float width, float height)
    {
        var geometry = BoardGeometry.Fit(BoardSize.Size9, width, height);
        var first = geometry.Pixel(new Point(0, 0));
        var last = geometry.Pixel(new Point(8, 8));

        Assert.Equal(width / 2f, (first.X + last.X) / 2f, 2);
        Assert.Equal(height / 2f, (first.Y + last.Y) / 2f, 2);
        Assert.Equal(first.X, width - last.X, 2);
        Assert.Equal(first.Y, height - last.Y, 2);
        Assert.Equal(geometry.CenterX(0), first.X, 3);
        Assert.Equal(geometry.CenterY(0), first.Y, 3);
    }

    /// <summary>Тапы и ближайшая точка в неквадратной области совпадают с отрисованными пересечениями.</summary>
    [Theory]
    [InlineData(600f, 300f)]
    [InlineData(300f, 600f)]
    public void Неквадратная_Область_Тапы_Попадают_В_Те_Же_Клетки(float width, float height)
    {
        var geometry = BoardGeometry.Fit(BoardSize.Size9, width, height);

        foreach (var point in new Board(BoardSize.Size9).AllPoints())
        {
            var pixel = geometry.Pixel(point);

            Assert.Equal(point, geometry.PointAt(pixel.X, pixel.Y));
            Assert.Equal(point, geometry.NearestPoint(pixel.X, pixel.Y));
        }
    }
}

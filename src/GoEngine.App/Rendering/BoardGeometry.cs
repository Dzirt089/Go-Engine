using GoEngine.Core;
using SkiaSharp;

namespace GoEngine.App.Rendering;

/// <summary>Геометрия доски: перевод точек <c>Core.Point</c> в пиксели и обратно.</summary>
/// <remarks>
/// Доска вписывается в отведённую область с полями по краям, поэтому масштаб зависит
/// от размера окна. Геометрия — только вычисления: ни рисования, ни правил здесь нет.
/// </remarks>
public readonly record struct BoardGeometry
{
    /// <summary>Доля меньшей стороны области, занятая полем вокруг сетки с каждой стороны.</summary>
    /// <remarks>
    /// Поле открыто не только для красоты: в нём рисуются подписи координат. Долю читает и
    /// раскладка (<c>BoardLayoutRules.CoordinatesFit</c>), решающая, помещаются ли подписи.
    /// </remarks>
    public const float MarginRatio = 0.08f;

    /// <summary>Доля клетки, которую занимает камень.</summary>
    private const float StoneRadiusRatio = 0.47f;

    /// <summary>Допуск попадания пальцем или указателем в точку доски, в долях клетки.</summary>
    /// <remarks>
    /// Треть клетки — верхняя граница предложения T-086 (D-157): между зонами соседних точек
    /// остаётся зазор в треть клетки, поэтому промах рядом с пересечением не превращается в ход
    /// в соседнюю точку, а честно возвращает <c>null</c>. Увеличенный допуск прощает неточный тап
    /// на телефоне, где клетка 19×19 меньше пальца.
    /// </remarks>
    public const float TapToleranceRatio = 1f / 3f;

    private BoardGeometry(BoardSize size, float cell, float originX, float originY)
    {
        Size = size;
        Cell = cell;
        OriginX = originX;
        OriginY = originY;
    }

    /// <summary>Размер доски.</summary>
    public BoardSize Size { get; }

    /// <summary>Расстояние между линиями сетки в пикселях.</summary>
    public float Cell { get; }

    /// <summary>Горизонтальная координата первой линии сетки в пикселях.</summary>
    /// <remarks>
    /// Оси раздельные: на неквадратной области сетка центрируется по каждой оси отдельно,
    /// иначе при общем <c>Origin = min(...)</c> поле и подсветка уезжают влево/вверх.
    /// </remarks>
    public float OriginX { get; }

    /// <summary>Вертикальная координата первой линии сетки в пикселях.</summary>
    public float OriginY { get; }

    /// <summary>Радиус камня в пикселях.</summary>
    public float StoneRadius => Cell * StoneRadiusRatio;

    /// <summary>Вписывает доску в область рисования.</summary>
    /// <param name="size">Размер доски.</param>
    /// <param name="width">Ширина области в пикселях.</param>
    /// <param name="height">Высота области в пикселях.</param>
    /// <returns>Геометрия доски.</returns>
    /// <remarks>
    /// Сторона сетки считается по меньшей стороне области, а поля по каждой оси свои: на широкой
    /// области сетка центрируется по горизонтали, на высокой — по вертикали. Общий сдвиг по
    /// меньшей оси прижимал доску к левому/верхнему краю и оставлял пустую полосу справа/снизу.
    /// </remarks>
    public static BoardGeometry Fit(BoardSize size, float width, float height)
    {
        var side = Math.Min(width, height);
        var margin = side * MarginRatio;
        var cell = (side - (2 * margin)) / (size.Value - 1);
        var gridSide = cell * (size.Value - 1);

        var originX = (width - gridSide) / 2;
        var originY = (height - gridSide) / 2;

        return new BoardGeometry(size, cell, originX, originY);
    }

    /// <summary>Возвращает горизонтальную координату линии сетки в пикселях.</summary>
    /// <param name="line">Номер линии от 0.</param>
    /// <returns>Пиксельная координата линии по горизонтали.</returns>
    public float CenterX(int line) => OriginX + (Cell * line);

    /// <summary>Возвращает вертикальную координату линии сетки в пикселях.</summary>
    /// <param name="line">Номер линии от 0.</param>
    /// <returns>Пиксельная координата линии по вертикали.</returns>
    public float CenterY(int line) => OriginY + (Cell * line);

    /// <summary>Возвращает центр точки доски в пикселях.</summary>
    /// <param name="point">Точка доски.</param>
    /// <returns>Пиксельные координаты центра.</returns>
    public SKPoint Pixel(Point point) => new(CenterX(point.X), CenterY(point.Y));

    /// <summary>Переводит пиксельные координаты в точку доски.</summary>
    /// <param name="x">Координата по горизонтали в пикселях.</param>
    /// <param name="y">Координата по вертикали в пикселях.</param>
    /// <returns>Точка доски в пределах допуска или <c>null</c>, если щелчок пришёлся мимо.</returns>
    /// <remarks>
    /// Сначала выбирается ближайшая линия, затем проверяется допуск <see cref="TapToleranceRatio"/>
    /// по обеим осям. Проверка нужна, чтобы промах рядом с точкой не ставил камень в соседнюю:
    /// за пределами допуска хода нет вовсе (D-157).
    /// </remarks>
    public Point? PointAt(float x, float y)
    {
        var column = MathF.Round((x - OriginX) / Cell);
        var line = MathF.Round((y - OriginY) / Cell);

        if (column < 0 || column >= Size.Value || line < 0 || line >= Size.Value)
        {
            return null;
        }

        var tolerance = Cell * TapToleranceRatio;

        if (Math.Abs(x - CenterX((int)column)) > tolerance || Math.Abs(y - CenterY((int)line)) > tolerance)
        {
            return null;
        }

        return new Point((byte)column, (byte)line);
    }

    /// <summary>Возвращает ближайшую точку доски для перетаскиваемого камня.</summary>
    /// <param name="x">Координата по горизонтали в пикселях.</param>
    /// <param name="y">Координата по вертикали в пикселях.</param>
    /// <returns>Ближайшее пересечение линий; у края координата прижимается к доске.</returns>
    /// <remarks>
    /// Отличается от <see cref="PointAt"/> отсутствием допуска: пока палец или кнопка удерживаются,
    /// камень должен следовать за указателем и в зазоре между зонами тапа, иначе на телефоне
    /// он мигал бы при каждом движении. Границы элемента проверяет вызывающий код: сама геометрия
    /// не знает размер области рисования.
    /// </remarks>
    public Point NearestPoint(float x, float y)
    {
        var last = Size.Value - 1;
        var column = Math.Clamp((int)MathF.Round((x - OriginX) / Cell), 0, last);
        var line = Math.Clamp((int)MathF.Round((y - OriginY) / Cell), 0, last);

        return new Point((byte)column, (byte)line);
    }
}

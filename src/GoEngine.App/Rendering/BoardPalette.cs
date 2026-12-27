namespace GoEngine.App.Rendering;

using SkiaSharp;

/// <summary>Цвета одного материала доски: поле, рамка, сетка, камни и все метки.</summary>
/// <remarks>
/// Палитра — только значения цветов, без рисования: слои и градиенты строит
/// <see cref="BoardRenderer"/>. Цвета взяты из прототипа <c>design/board-redesign-prototype.html</c>
/// и спецификации редизайна; полупрозрачные токены хранятся вместе с альфой, как в CSS-прототипе.
/// </remarks>
public sealed record BoardPalette
{
    /// <summary>Основной цвет поля доски.</summary>
    public required SKColor Board { get; init; }

    /// <summary>Светлый тон поля: верхняя левая часть градиента и блик лака.</summary>
    public required SKColor BoardLight { get; init; }

    /// <summary>Тёмный тон поля: нижняя правая часть градиента и виньетка.</summary>
    public required SKColor BoardDark { get; init; }

    /// <summary>Цвет линий сетки.</summary>
    public required SKColor Grid { get; init; }

    /// <summary>Светлый кант под линиями сетки: гравировка с лёгким объёмом.</summary>
    public required SKColor GridHighlight { get; init; }

    /// <summary>Цвет звёздных точек (хоси).</summary>
    public required SKColor Star { get; init; }

    /// <summary>Цвет подписей координат.</summary>
    public required SKColor Coordinate { get; init; }

    /// <summary>Цвет подложки под подписью координаты.</summary>
    public required SKColor CoordinatePlate { get; init; }

    /// <summary>Светлый тон рамки доски.</summary>
    public required SKColor FrameLight { get; init; }

    /// <summary>Тёмный тон рамки доски.</summary>
    public required SKColor FrameDark { get; init; }

    /// <summary>Светлый блик поверхности поля (лак).</summary>
    public required SKColor SurfaceLight { get; init; }

    /// <summary>Тёмное затемнение поверхности поля (виньетка).</summary>
    public required SKColor SurfaceDark { get; init; }

    /// <summary>Цвет волокон дерева или камня; альфа задаёт прозрачность.</summary>
    public required SKColor Grain { get; init; }

    /// <summary>Основной цвет тела чёрного камня.</summary>
    public required SKColor BlackCore { get; init; }

    /// <summary>Промежуточный тон между телом и краем чёрного камня.</summary>
    public required SKColor BlackMid { get; init; }

    /// <summary>Тёмный край чёрного камня.</summary>
    public required SKColor BlackEdge { get; init; }

    /// <summary>Цвет контура чёрного камня.</summary>
    public required SKColor BlackRim { get; init; }

    /// <summary>Цвет блика на чёрном камне.</summary>
    public required SKColor BlackHighlight { get; init; }

    /// <summary>Светлый контур чёрного камня в руке: отделяет предпросмотр от тёмного поля.</summary>
    public required SKColor PreviewBlackOutline { get; init; }

    /// <summary>Светлый центр белого камня (или нефрита).</summary>
    public required SKColor WhiteCore { get; init; }

    /// <summary>Промежуточный тон белого камня.</summary>
    public required SKColor WhiteMid { get; init; }

    /// <summary>Тёмный край белого камня.</summary>
    public required SKColor WhiteEdge { get; init; }

    /// <summary>Цвет контура белого камня.</summary>
    public required SKColor WhiteOutline { get; init; }

    /// <summary>Цвет блика на белом камне.</summary>
    public required SKColor WhiteHighlight { get; init; }

    /// <summary>Цвет мягкой падающей тени под камнем.</summary>
    public required SKColor StoneShadow { get; init; }

    /// <summary>Цвет маркера последнего хода.</summary>
    public required SKColor LastMove { get; init; }

    /// <summary>Цвет свечения вокруг маркера последнего хода.</summary>
    public required SKColor LastMoveGlow { get; init; }

    /// <summary>Цвет призрачного камня наведения.</summary>
    public required SKColor Hover { get; init; }

    /// <summary>Цвет кольца подсказки.</summary>
    public required SKColor Hint { get; init; }

    /// <summary>Цвет знака территории белых.</summary>
    public required SKColor TerritoryWhite { get; init; }

    /// <summary>Цвет знака территории чёрных.</summary>
    public required SKColor TerritoryBlack { get; init; }

    /// <summary>Цвет метки мёртвого камня на чёрном камне.</summary>
    public required SKColor DeadOnBlack { get; init; }

    /// <summary>Цвет метки мёртвого камня на белом камне.</summary>
    public required SKColor DeadOnWhite { get; init; }

    /// <summary>Цвет подсветки хорошей формы.</summary>
    public required SKColor ShapeGlow { get; init; }

    /// <summary>Цвет подсветки плохой формы.</summary>
    public required SKColor ShapeGlowBad { get; init; }

    /// <summary>Цвет значка с номером формы.</summary>
    public required SKColor Badge { get; init; }

    /// <summary>Цвет цифры на значке с номером формы.</summary>
    public required SKColor BadgeText { get; init; }

    /// <summary>Цвет знака нейтральной территории.</summary>
    public required SKColor Neutral { get; init; }

    /// <summary>Цвет рамки выигранной партии.</summary>
    public required SKColor WinHighlight { get; init; }

    /// <summary>Цвет рамки проигранной партии.</summary>
    public required SKColor LossHighlight { get; init; }

    /// <summary>Цвет рамки ничьей.</summary>
    public required SKColor DrawHighlight { get; init; }

    /// <summary>Цвет линий курсора клавиатуры.</summary>
    public required SKColor KeyboardCursor { get; init; }

    /// <summary>Цвет контрастной обводки курсора клавиатуры.</summary>
    public required SKColor KeyboardCursorOutline { get; init; }
}

/// <summary>Готовые палитры двух материалов и выбор палитры по теме.</summary>
/// <remarks>
/// Палитры неизменяемы и создаются один раз: рендер только читает цвета, поэтому копий
/// на каждый кадр нет. Значения — из прототипа и спецификации редизайна.
/// </remarks>
public static class BoardPalettes
{
    /// <summary>Палитра «Тёплый кедр»: светлое дерево, графит и слоновая кость.</summary>
    public static BoardPalette Cedar { get; } = new()
    {
        Board = new SKColor(0xE1, 0xB3, 0x6D),
        BoardLight = new SKColor(0xEE, 0xC9, 0x8C),
        BoardDark = new SKColor(0xD1, 0x9D, 0x54),
        Grid = new SKColor(0x3B, 0x2A, 0x17, 0xEB),
        GridHighlight = new SKColor(0xFA, 0xE2, 0xB8, 0x52),
        Star = new SKColor(0x2D, 0x20, 0x12),
        Coordinate = new SKColor(0x5E, 0x43, 0x24),
        CoordinatePlate = new SKColor(0xEE, 0xC9, 0x8C, 0xD1),
        FrameLight = new SKColor(0xC9, 0x8A, 0x46),
        FrameDark = new SKColor(0x7D, 0x4A, 0x1D),
        SurfaceLight = new SKColor(0xFF, 0xF6, 0xE0, 0x57),
        SurfaceDark = new SKColor(0x00, 0x00, 0x00, 0x38),
        Grain = new SKColor(0x8B, 0x56, 0x27, 0x29),
        BlackCore = new SKColor(0x1B, 0x1B, 0x1B),
        BlackMid = new SKColor(0x11, 0x11, 0x11),
        BlackEdge = new SKColor(0x07, 0x07, 0x07),
        BlackRim = new SKColor(0x00, 0x00, 0x00),
        BlackHighlight = new SKColor(0x55, 0x55, 0x55),
        PreviewBlackOutline = new SKColor(0xFF, 0xF2, 0xD9),
        WhiteCore = new SKColor(0xFF, 0xFF, 0xFF),
        WhiteMid = new SKColor(0xF4, 0xEF, 0xE2),
        WhiteEdge = new SKColor(0xE1, 0xD6, 0xBF),
        WhiteOutline = new SKColor(0xC9, 0xBD, 0xA5),
        WhiteHighlight = new SKColor(0xFF, 0xFF, 0xFF, 0xEB),
        StoneShadow = new SKColor(0x1A, 0x0E, 0x05, 0x75),
        LastMove = new SKColor(0xB8, 0x3A, 0x26),
        LastMoveGlow = new SKColor(0xB8, 0x3A, 0x26, 0x47),
        Hover = new SKColor(0x1A, 0x14, 0x0D, 0x47),
        Hint = new SKColor(0x1F, 0x6F, 0xA8),
        TerritoryWhite = new SKColor(0xFF, 0xFF, 0xFF),
        TerritoryBlack = new SKColor(0x2C, 0x24, 0x19),
        DeadOnBlack = new SKColor(0xF5, 0xF5, 0xF0),
        DeadOnWhite = new SKColor(0x1A, 0x1A, 0x1A),
        ShapeGlow = new SKColor(0x2A, 0xFF, 0x8A),
        ShapeGlowBad = new SKColor(0xFF, 0x7A, 0x3C),
        Badge = new SKColor(0x14, 0x7A, 0x46),
        BadgeText = new SKColor(0xFF, 0xFF, 0xFF),
        Neutral = new SKColor(0x5A, 0x5A, 0x5A, 0x99),
        WinHighlight = new SKColor(0x1B, 0x6F, 0xE0),
        LossHighlight = new SKColor(0xB3, 0x26, 0x1E),
        DrawHighlight = new SKColor(0x5B, 0x6B, 0x7C),
        KeyboardCursor = new SKColor(0xFF, 0xF0, 0x66),
        KeyboardCursorOutline = new SKColor(0x1A, 0x1A, 0x1A)
    };

    /// <summary>Палитра «Обсидиан и нефрит»: тёмный камень, латунь и светлый нефрит.</summary>
    public static BoardPalette Obsidian { get; } = new()
    {
        Board = new SKColor(0x18, 0x20, 0x26),
        BoardLight = new SKColor(0x23, 0x2D, 0x35),
        BoardDark = new SKColor(0x10, 0x16, 0x1B),
        Grid = new SKColor(0xCC, 0xAB, 0x68, 0xDB),
        GridHighlight = new SKColor(0xFF, 0xE7, 0xAF, 0x2E),
        Star = new SKColor(0xE3, 0xC2, 0x7F),
        Coordinate = new SKColor(0xB8, 0xA4, 0x7D),
        CoordinatePlate = new SKColor(0x10, 0x16, 0x1C, 0xEB),
        FrameLight = new SKColor(0x26, 0x31, 0x3A),
        FrameDark = new SKColor(0x08, 0x0C, 0x0F),
        SurfaceLight = new SKColor(0xAF, 0xD6, 0xE6, 0x1F),
        SurfaceDark = new SKColor(0x00, 0x00, 0x00, 0x61),
        Grain = new SKColor(0x8C, 0xA0, 0xAA, 0x17),
        // Тело чёрного камня заметно темнее поля (#182026): раньше #121A21 сливался с полем,
        // и на тёмной доске камень читался только по блику — «подсветка косит».
        BlackCore = new SKColor(0x05, 0x08, 0x0C),
        BlackMid = new SKColor(0x02, 0x04, 0x06),
        BlackEdge = new SKColor(0x00, 0x01, 0x02),
        BlackRim = new SKColor(0x34, 0x45, 0x4F),
        BlackHighlight = new SKColor(0x5D, 0x72, 0x82),
        PreviewBlackOutline = new SKColor(0xC9, 0xDC, 0xD2),
        WhiteCore = new SKColor(0xF8, 0xFA, 0xF0),
        WhiteMid = new SKColor(0xDC, 0xE6, 0xD2),
        WhiteEdge = new SKColor(0xB9, 0xCB, 0xB8),
        WhiteOutline = new SKColor(0x8D, 0xA5, 0x8D),
        WhiteHighlight = new SKColor(0xFF, 0xFF, 0xFF, 0xD1),
        StoneShadow = new SKColor(0x00, 0x00, 0x00, 0x9E),
        LastMove = new SKColor(0xE7, 0xB4, 0x55),
        LastMoveGlow = new SKColor(0xE7, 0xB4, 0x55, 0x57),
        Hover = new SKColor(0xF0, 0xF6, 0xEA, 0x52),
        Hint = new SKColor(0x6E, 0xC6, 0xF2),
        TerritoryWhite = new SKColor(0xF8, 0xFA, 0xF0),
        TerritoryBlack = new SKColor(0x5D, 0x72, 0x82),
        DeadOnBlack = new SKColor(0xF5, 0xF5, 0xF0),
        DeadOnWhite = new SKColor(0x1A, 0x1A, 0x1A),
        ShapeGlow = new SKColor(0x2A, 0xFF, 0x8A),
        ShapeGlowBad = new SKColor(0xFF, 0x7A, 0x3C),
        Badge = new SKColor(0x14, 0x7A, 0x46),
        BadgeText = new SKColor(0xFF, 0xFF, 0xFF),
        Neutral = new SKColor(0xA8, 0xB2, 0xB8, 0x99),
        WinHighlight = new SKColor(0x4C, 0x9A, 0xFF),
        LossHighlight = new SKColor(0xE2, 0x5A, 0x50),
        DrawHighlight = new SKColor(0x8C, 0x9C, 0xAB),
        KeyboardCursor = new SKColor(0xFF, 0xF0, 0x66),
        KeyboardCursorOutline = new SKColor(0x1A, 0x1A, 0x1A)
    };

    /// <summary>Выбирает палитру материала с учётом темы интерфейса.</summary>
    /// <param name="material">Выбранный материал; <see cref="BoardMaterial.Auto"/> следует теме.</param>
    /// <param name="darkTheme"><c>true</c>, если тема интерфейса тёмная.</param>
    /// <returns>Палитра «Тёплый кедр» или «Обсидиан и нефрит».</returns>
    /// <exception cref="ArgumentNullException">Материал не задан.</exception>
    public static BoardPalette Resolve(BoardMaterial material, bool darkTheme)
    {
        ArgumentNullException.ThrowIfNull(material);

        if (material == BoardMaterial.Obsidian)
        {
            return Obsidian;
        }

        if (material == BoardMaterial.Cedar)
        {
            return Cedar;
        }

        return darkTheme ? Obsidian : Cedar;
    }
}

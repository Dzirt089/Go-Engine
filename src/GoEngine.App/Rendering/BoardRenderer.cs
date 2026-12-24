using System.Globalization;
using GoEngine.Core;
using SkiaSharp;

namespace GoEngine.App.Rendering;

/// <summary>Рисование доски и камней на холсте Skia.</summary>
/// <remarks>
/// Единственная реализация рисования: её используют и элемент управления на экране
/// (<see cref="Controls.BoardControl"/>), и проверочный рендер в PNG из командной строки.
/// Бизнес-логики здесь нет — только геометрия и краски; правила живут в <c>Core</c>.
/// Прямая работа со SkiaSharp выбрана по D-001: сотни камней и будущая анимация требуют
/// предсказуемой скорости отрисовки.
/// </remarks>
public static class BoardRenderer
{
    /// <summary>Цвет дерева доски.</summary>
    private static readonly SKColor BoardColor = new(0xE3, 0xB6, 0x6E);

    /// <summary>Цвет линий сетки.</summary>
    private static readonly SKColor GridColor = new(0x3A, 0x2A, 0x14);

    /// <summary>Цвет чёрного камня.</summary>
    private static readonly SKColor BlackStoneColor = new(0x1A, 0x1A, 0x1A);

    /// <summary>Цвет белого камня.</summary>
    private static readonly SKColor WhiteStoneColor = new(0xF5, 0xF5, 0xF0);

    /// <summary>Цвет обводки белого камня.</summary>
    private static readonly SKColor WhiteStoneOutline = new(0x8A, 0x8A, 0x8A);

    /// <summary>Толщина линий сетки в пикселях.</summary>
    private const float GridStrokeWidth = 1f;

    /// <summary>Радиус звёздной точки в пикселях.</summary>
    private const float StarRadius = 3f;

    /// <summary>Цвет подсветки точки под курсором.</summary>
    private static readonly SKColor HoverColor = new(0x40, 0x40, 0x40, 0x60);

    /// <summary>Непрозрачность камня в руке при перетаскивании.</summary>
    private const byte PreviewStoneAlpha = 150;

    /// <summary>Цвет маркера последнего хода.</summary>
    private static readonly SKColor LastMoveColor = new(0xC0, 0x28, 0x18);

    /// <summary>Цвет неоновой подсветки хорошей формы: яркий зелёный, как подсветка снизу.</summary>
    private static readonly SKColor ShapeGlowColor = new(0x2A, 0xFF, 0x8A);

    /// <summary>Цвет подсветки плохой формы: тёплый оранжевый, «сюда смотреть не надо».</summary>
    /// <remarks>
    /// Цвет означает <b>смысл</b>, а не «какая это форма»: зелёный — форма хорошая, оранжевый —
    /// плохая (пустой треугольник, кирпич). Различать формы цветом нельзя: оттенков, которые
    /// человек надёжно различает, пять-семь, а на доске уже есть жёлтый фон, чёрные и белые камни,
    /// красная метка хода и синее кольцо подсказки. Если форм несколько, их различают номерами
    /// и списком в разборе, а не цветом.
    /// </remarks>
    private static readonly SKColor ShapeGlowBadColor = new(0xFF, 0x7A, 0x3C);

    /// <summary>Сколько слоёв у свечения: больше — мягче ореол.</summary>
    private const int ShapeGlowLayers = 4;

    /// <summary>Яркость первого слоя свечения.</summary>
    private const byte ShapeGlowAlpha = 150;

    /// <summary>Насколько свечение смещено вниз от центра камня: это подсветка снизу, а не ореол.</summary>
    private const float ShapeGlowDropRatio = 0.30f;

    /// <summary>Радиус значка с номером формы в долях клетки.</summary>
    private const float BadgeRadiusRatio = 0.36f;

    /// <summary>Кегль цифры на значке в долях клетки.</summary>
    private const float BadgeTextRatio = 0.46f;

    /// <summary>Цвет значка с номером формы: тот же зелёный, что и подсветка.</summary>
    private static readonly SKColor BadgeColor = new(0x14, 0x7A, 0x46);

    /// <summary>Толщина маркера последнего хода в пикселях.</summary>
    private const float LastMoveStrokeWidth = 2f;

    /// <summary>Доля радиуса камня, на которой рисуется маркер последнего хода.</summary>
    private const float LastMoveRadiusRatio = 0.35f;

    /// <summary>Доля клетки, которую занимает подпись координаты.</summary>
    /// <remarks>
    /// Долю читает и раскладка (<c>BoardLayoutRules.CoordinatesFit</c>): подписи не рисуются,
    /// когда от неё получается кегль мельче читаемого.
    /// </remarks>
    public const float CoordinateSizeRatio = 0.42f;

    /// <summary>Ширина одной литеры подписи в долях кегля.</summary>
    /// <remarks>
    /// Ширина не замеряется шрифтом: у букв столбцов и цифр строк одного начертания она почти
    /// одинаковая, а замер каждой подписи на каждом кадре — лишняя работа для телефона.
    /// Величину читает и подложка подписи (<see cref="CoordinatePlateRect"/>).
    /// </remarks>
    private const float CoordinateGlyphWidthRatio = 0.62f;

    /// <summary>Поля подложки подписи вокруг литеры в долях кегля.</summary>
    private const float CoordinatePlatePaddingRatio = 0.18f;

    /// <summary>Высота подложки подписи в долях кегля.</summary>
    private const float CoordinatePlateHeightRatio = 1.1f;

    /// <summary>Доля клетки, которую занимает знак территории.</summary>
    private const float TerritorySizeRatio = 0.34f;

    /// <summary>Цвет знака нейтральной точки: серый, полупрозрачный.</summary>
    private static readonly SKColor NeutralColor = new(0x5A, 0x5A, 0x5A, 0x99);

    /// <summary>Толщина линий знака нейтральной точки в пикселях.</summary>
    private const float NeutralStrokeWidth = 1.4f;

    /// <summary>Сдвиг базовой линии подписи к её середине, в долях кегля.</summary>
    private const float CoordinateBaselineRatio = 0.35f;

    /// <summary>Цвет метки мёртвого камня на чёрном камне.</summary>
    private static readonly SKColor DeadMarkOnBlack = new(0xF5, 0xF5, 0xF0);

    /// <summary>Цвет метки мёртвого камня на белом камне.</summary>
    private static readonly SKColor DeadMarkOnWhite = new(0x1A, 0x1A, 0x1A);

    /// <summary>Доля радиуса камня, которую занимает метка мёртвого камня.</summary>
    private const float DeadMarkRadiusRatio = 0.5f;

    /// <summary>Толщина метки мёртвого камня в пикселях.</summary>
    private const float DeadMarkStrokeWidth = 2.5f;

    /// <summary>Непрозрачность приглушения мёртвого камня: камень виден, но явно уходит с доски.</summary>
    private const byte DeadMarkFadeAlpha = 132;

    /// <summary>Цвет маркера подсказки: синий, чтобы не путался с красным маркером последнего хода.</summary>
    private static readonly SKColor HintColor = new(0x0F, 0x6C, 0xBD);

    /// <summary>Толщина кольца подсказки в пикселях.</summary>
    private const float HintStrokeWidth = 3f;

    /// <summary>Доля радиуса камня, которую занимает кольцо подсказки.</summary>
    private const float HintRadiusRatio = 1.3f;

    /// <summary>Цвет подсветки выигранной партии: синий, как акцент приложения.</summary>
    private static readonly SKColor WinHighlightColor = new(0x1B, 0x6F, 0xE0);

    /// <summary>Цвет подсветки проигранной партии.</summary>
    private static readonly SKColor LossHighlightColor = new(0xB3, 0x26, 0x1E);

    /// <summary>Цвет подсветки ничьей.</summary>
    private static readonly SKColor DrawHighlightColor = new(0x5B, 0x6B, 0x7C);

    /// <summary>Толщина рамки подсветки в пикселях.</summary>
    private const float OutcomeStrokeWidth = 3f;

    /// <summary>Насколько отступает рамка подсветки от края доски, в пикселях.</summary>
    private const float OutcomeInset = 1.5f;

    /// <summary>Цвет линий маркера курсора клавиатуры: светлый, заметен на дереве и камнях.</summary>
    private static readonly SKColor KeyboardCursorColor = new(0xFF, 0xF0, 0x66);

    /// <summary>Цвет контрастной обводки маркера курсора клавиатуры.</summary>
    /// <remarks>
    /// Тёмная подложка вокруг светлой линии держит маркер читаемым и на светлом дереве,
    /// и на белом камне: одного цвета не хватило бы (D1, T-086).
    /// </remarks>
    private static readonly SKColor KeyboardCursorOutlineColor = new(0x1A, 0x1A, 0x1A);

    /// <summary>Толщина линии маркера курсора клавиатуры в пикселях.</summary>
    private const float KeyboardCursorStrokeWidth = 2.2f;

    /// <summary>Толщина контрастной обводки маркера курсора клавиатуры в пикселях.</summary>
    private const float KeyboardCursorOutlineWidth = 4.4f;

    /// <summary>Половина стороны рамки курсора в долях клетки.</summary>
    private const float KeyboardCursorRadiusRatio = 0.38f;

    /// <summary>Длина плеча угловой скобки курсора в долях половины стороны рамки.</summary>
    private const float KeyboardCursorArmRatio = 0.55f;

    /// <summary>Направления четырёх углов маркера курсора: по одному на угол рамки.</summary>
    /// <remarks>
    /// Массив статический: маркер рисуется на каждом кадре, и выделять его заново в отрисовке
    /// незачем (замечание ревью D1).
    /// </remarks>
    private static readonly (int X, int Y)[] KeyboardCursorCorners = [(-1, -1), (1, -1), (-1, 1), (1, 1)];

    /// <summary>Буквы столбцов: латинские без «I», как принято в Го.</summary>
    private const string ColumnLetters = "ABCDEFGHJKLMNOPQRST";

    /// <summary>Рисует доску целиком.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="board">Позиция.</param>
    /// <param name="width">Ширина области рисования в пикселях.</param>
    /// <param name="height">Высота области рисования в пикселях.</param>
    /// <param name="lastMove">Точка последнего хода или <c>null</c>.</param>
    /// <param name="hover">Точка под курсором или <c>null</c>.</param>
    /// <param name="animation">Кадр анимации камней или <c>null</c>.</param>
    /// <param name="territory">Владение точками для показа территории или <c>null</c>.</param>
    /// <param name="deadPoints">Камни, помеченные мёртвыми при подсчёте, или <c>null</c>.</param>
    /// <param name="hint">Точка подсказки или <c>null</c>.</param>
    /// <param name="highlights">
    /// Точки, которые надо подсветить, или <c>null</c>. Подсветка отличается от подсказки только
    /// назначением: подсказка — предлагаемый ход, подсветка — то, на что смотрит объяснение урока.
    /// </param>
    /// <param name="shape">
    /// Камни формы решения или <c>null</c>. Под ними рисуется зелёная неоновая подсветка: игрок
    /// видит форму на доске, а не только читает её название (замечание пользователя 2026-10-11).
    /// </param>
    /// <param name="shapeIsGood">Хорошая ли форма решения: у плохой подсветка предупреждающего цвета.</param>
    /// <param name="badges">
    /// Значки с номерами форм или <c>null</c>. Показываются, когда форм больше одной: номер
    /// различает формы, а цвет — нет (замечание пользователя 2026-10-11).
    /// </param>
    /// <param name="showCoordinates">Рисовать ли подписи координат.</param>
    /// <param name="outcome">Итог партии для подсветки края доски; <see cref="BoardOutcome.None"/> — без подсветки.</param>
    /// <param name="cursor">Точка курсора клавиатуры или <c>null</c>, если курсор не показывается.</param>
    /// <param name="preview">Точка камня в руке при перетаскивании или <c>null</c>.</param>
    /// <param name="previewColor">Цвет камня в руке или <c>null</c>, если перетаскивания нет.</param>
    /// <remarks>
    /// Координаты можно выключить: на телефоне доска 19×19 занимает те же точки, что и 9×9,
    /// и подписи в поле вокруг сетки становятся нечитаемыми. Решение принимает раскладка
    /// (<c>BoardLayoutRules.CoordinatesFit</c>), а не отрисовка.
    /// </remarks>
    public static void Draw(
        SKCanvas canvas,
        Board board,
        float width,
        float height,
        Point? lastMove = null,
        Point? hover = null,
        StoneAnimation? animation = null,
        IReadOnlyList<StoneColor>? territory = null,
        IReadOnlyList<Point>? deadPoints = null,
        Point? hint = null,
        IReadOnlyList<Point>? highlights = null,
        IReadOnlyList<Point>? shape = null,
        bool shapeIsGood = true,
        IReadOnlyList<ShapeBadge>? badges = null,
        bool showCoordinates = true,
        BoardOutcome outcome = BoardOutcome.None,
        Point? cursor = null,
        Point? preview = null,
        StoneColor? previewColor = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(board);

        var geometry = BoardGeometry.Fit(board.Size, width, height);

        // Фон рисуется прямоугольником отведённой области, а не canvas.Clear: Clear закрашивает
        // весь холст вместе с частями окна за границами элемента.
        using (var background = new SKPaint { Color = BoardColor, IsAntialias = false, Style = SKPaintStyle.Fill })
        {
            canvas.DrawRect(new SKRect(0, 0, width, height), background);
        }

        // Подсветка итога рисуется после фона (иначе заливка перекрыла бы рамку), но до сетки
        // и камней: это рамка по краю доски, а не плёнка поверх позиции — закрывать камни
        // цветом нельзя, иначе в конце партии позиция становится нечитаемой.
        DrawOutcomeFrame(canvas, width, height, outcome);

        DrawGrid(canvas, board.Size, geometry);

        DrawStarPoints(canvas, board.Size, geometry);

        // Подсветка формы рисуется под камнями: камень закрывает верхнюю часть ореола,
        // и остаётся полоса света снизу — так это читается как подсветка, а не как ореол
        // (замечание пользователя 2026-10-11: «неоновой подсветкой снизу камня, как автомобили внизу»).
        if (shape is not null)
        {
            DrawShapeGlow(canvas, geometry, shape, shapeIsGood);
        }

        DrawStones(canvas, board, geometry, animation);
        DrawTerritory(canvas, board, geometry, territory);
        DrawDeadMarks(canvas, board, geometry, deadPoints);
        DrawMarkers(canvas, geometry, lastMove, hover);

        // Камень в руке рисуется после камней позиции: пока палец или кнопка удерживаются,
        // он должен быть виден поверх доски и не сливаться с уже стоящими камнями.
        if (preview is { } previewPoint && previewColor is { } previewStone)
        {
            DrawPreviewStone(canvas, geometry, previewPoint, previewStone);
        }

        if (badges is not null)
        {
            DrawShapeBadges(canvas, geometry, badges);
        }

        if (hint is { } hintPoint)
        {
            DrawHint(canvas, geometry, hintPoint);
        }

        // Подсветка рисуется тем же знаком, что и подсказка: это одна и та же мысль — «смотри сюда»,
        // и заводить второй значок ради неё незачем.
        if (highlights is not null)
        {
            foreach (var point in highlights)
            {
                DrawHint(canvas, geometry, point);
            }
        }

        // Подписи координат — последними: камень на крайней линии заходит в поле для подписей
        // и закрывал буквы A/B/C и цифру 9 (находка QA 2026-10-17, B3). Подпись рисуется
        // на подложке цветом доски, поэтому читается и на камне (дефект 3 QA 2026-10-17).
        if (showCoordinates)
        {
            DrawCoordinates(canvas, board.Size, geometry);
        }

        // Маркер курсора клавиатуры рисуется последним и отдельно от наведения: его форма —
        // угловые скобки с контрастной обводкой, а не заливка, поэтому он виден и на пустом
        // дереве, и на камне, и не путается с полупрозрачной подсветкой мыши (D1, T-086).
        if (cursor is { } cursorPoint)
        {
            DrawKeyboardCursor(canvas, geometry, cursorPoint);
        }
    }

    /// <summary>Рисует маркер курсора клавиатуры: четыре угловые скобки вокруг точки.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="point">Точка курсора клавиатуры.</param>
    /// <remarks>
    /// Скобки, а не круг и не заливка: форму маркера видно и при слабом различении цвета,
    /// а контрастная тёмная обводка под светлой линией читается на дереве, чёрном и белом камне.
    /// </remarks>
    private static void DrawKeyboardCursor(SKCanvas canvas, BoardGeometry geometry, Point point)
    {
        var center = geometry.Pixel(point);
        var half = geometry.Cell * KeyboardCursorRadiusRatio;
        var arm = half * KeyboardCursorArmRatio;

        using var outline = new SKPaint
        {
            Color = KeyboardCursorOutlineColor,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = KeyboardCursorOutlineWidth,
            StrokeCap = SKStrokeCap.Square
        };
        using var bright = new SKPaint
        {
            Color = KeyboardCursorColor,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = KeyboardCursorStrokeWidth,
            StrokeCap = SKStrokeCap.Square
        };

        foreach (var (sx, sy) in KeyboardCursorCorners)
        {
            var cornerX = center.X + (sx * half);
            var cornerY = center.Y + (sy * half);
            var innerX = cornerX - (sx * arm);
            var innerY = cornerY - (sy * arm);

            canvas.DrawLine(cornerX, cornerY, innerX, cornerY, outline);
            canvas.DrawLine(cornerX, cornerY, cornerX, innerY, outline);
            canvas.DrawLine(cornerX, cornerY, innerX, cornerY, bright);
            canvas.DrawLine(cornerX, cornerY, cornerX, innerY, bright);
        }
    }

    /// <summary>Рисует рамку подсветки итога по краю доски.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="width">Ширина области рисования.</param>
    /// <param name="height">Высота области рисования.</param>
    /// <param name="outcome">Итог партии: <see cref="BoardOutcome.None"/> — рамки нет.</param>
    /// <remarks>
    /// Рамка, а не заливка: заливка цветом поверх дерева делала бы камни и знаки территории
    /// тусклыми, а на телефоне ещё и мешала бы читать позицию. Рамка видна и не мешает.
    /// Цвет — глазами игрока: синий выигрыш, красный проигрыш, серый ничья.
    /// </remarks>
    private static void DrawOutcomeFrame(SKCanvas canvas, float width, float height, BoardOutcome outcome)
    {
        if (outcome == BoardOutcome.None)
        {
            return;
        }

        var color = outcome switch
        {
            BoardOutcome.Win => WinHighlightColor,
            BoardOutcome.Loss => LossHighlightColor,
            _ => DrawHighlightColor
        };

        var half = OutcomeStrokeWidth / 2;

        using var paint = new SKPaint
        {
            Color = color,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = OutcomeStrokeWidth
        };

        canvas.DrawRect(
            new SKRect(
                OutcomeInset + half,
                OutcomeInset + half,
                width - OutcomeInset - half,
                height - OutcomeInset - half),
            paint);
    }

    /// <summary>Помечает камни, отмеченные мёртвыми при подсчёте.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="board">Позиция.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="deadPoints">Точки мёртвых камней или <c>null</c>.</param>
    /// <remarks>
    /// Помеченный камень не просто перечёркивается: он приглушается — поверх камня ложится
    /// полупрозрачный цвет доски, и камень выглядит уходящим с неё. Без приглушения игрок
    /// не отличал бы пометку от знака территории, а подтверждение подсчёта было бы кнопкой вслепую.
    /// Крест поверх камня рисуется обратным цветом: на чёрном белый, на белом чёрный.
    /// Пустые точки пропускаются: мёртвым помечают камень, а не пересечение.
    /// </remarks>
    private static void DrawDeadMarks(SKCanvas canvas, Board board, BoardGeometry geometry, IReadOnlyList<Point>? deadPoints)
    {
        if (deadPoints is null || deadPoints.Count == 0)
        {
            return;
        }

        var half = geometry.StoneRadius * DeadMarkRadiusRatio;
        var radius = geometry.StoneRadius;

        using var fade = new SKPaint
        {
            Color = BoardColor.WithAlpha(DeadMarkFadeAlpha),
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        foreach (var point in deadPoints)
        {
            var stone = board.At(point);

            if (stone == StoneColor.Empty)
            {
                continue;
            }

            using var paint = new SKPaint
            {
                Color = stone == StoneColor.Black ? DeadMarkOnBlack : DeadMarkOnWhite,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = DeadMarkStrokeWidth
            };

            var center = geometry.Pixel(point);

            canvas.DrawCircle(center, radius, fade);
            canvas.DrawLine(center.X - half, center.Y - half, center.X + half, center.Y + half, paint);
            canvas.DrawLine(center.X - half, center.Y + half, center.X + half, center.Y - half, paint);
        }
    }

    /// <summary>Рисует маркер подсказки: кольцо вокруг точки и точку в середине.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="point">Точка подсказки.</param>
    /// <remarks>
    /// Кольцо рисуется снаружи камня и отличается цветом от красного маркера последнего хода:
    /// подсказка и последний ход могут стоять на соседних точках, и их нельзя путать.
    /// </remarks>
    private static void DrawHint(SKCanvas canvas, BoardGeometry geometry, Point point)
    {
        var center = geometry.Pixel(point);

        using var ring = new SKPaint
        {
            Color = HintColor,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = HintStrokeWidth
        };

        using var dot = new SKPaint { Color = HintColor, IsAntialias = true, Style = SKPaintStyle.Fill };

        canvas.DrawCircle(center, geometry.StoneRadius * HintRadiusRatio, ring);
        canvas.DrawCircle(center, geometry.StoneRadius * 0.25f, dot);
    }

    /// <summary>Рисует неоновую подсветку под камнями формы.</summary>
    /// <param name="canvas">Холст.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="points">Камни формы.</param>
    /// <param name="good">Хорошая ли форма: у плохой цвет подсветки предупреждающий.</param>
    /// <remarks>
    /// Свечение — несколько кругов с убывающей яркостью: дешёвая замена размытию, дающая мягкий
    /// край. Цвет выбран ярко-зелёный: он не встречается ни в камнях, ни в разметке территории
    /// и не спорит с красной меткой последнего хода. Подсветка не заменяет текст: форма названа
    /// и в разборе, поэтому смысл не теряется, если цвет не различается.
    /// </remarks>
    private static void DrawShapeGlow(SKCanvas canvas, BoardGeometry geometry, IReadOnlyList<Point> points, bool good)
    {
        var colour = good ? ShapeGlowColor : ShapeGlowBadColor;

        foreach (var point in points)
        {
            var centre = geometry.Pixel(point);
            var drop = geometry.StoneRadius * ShapeGlowDropRatio;

            for (var layer = ShapeGlowLayers; layer >= 1; layer--)
            {
                var radius = geometry.StoneRadius * (1.05f + (layer * 0.18f));
                var alpha = (byte)Math.Max(1, ShapeGlowAlpha / layer);

                using var paint = new SKPaint
                {
                    Color = colour.WithAlpha(alpha),
                    IsAntialias = true,
                    Style = SKPaintStyle.Fill
                };

                canvas.DrawCircle(centre.X, centre.Y + drop, radius, paint);
            }
        }
    }

    /// <summary>Рисует значки с номерами форм: цифра на кружке у первого камня формы.</summary>
    /// <param name="canvas">Холст.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="badges">Значки: камень и номер.</param>
    /// <remarks>
    /// Значок рисуется поверх камней: он должен читаться и на чёрном, и на белом — поэтому круг
    /// тёмно-зелёный, а цифра белая. Смещение к верхнему правому углу камня оставляет сам камень
    /// видимым: игрок видит и форму, и её номер (замечание пользователя 2026-10-11).
    /// </remarks>
    private static void DrawShapeBadges(SKCanvas canvas, BoardGeometry geometry, IReadOnlyList<ShapeBadge> badges)
    {
        var radius = geometry.Cell * BadgeRadiusRatio;
        var shift = geometry.StoneRadius * 0.62f;

        foreach (var badge in badges)
        {
            var centre = geometry.Pixel(badge.Point);
            var x = centre.X + shift;
            var y = centre.Y - shift;

            using (var circle = new SKPaint { Color = BadgeColor, IsAntialias = true, Style = SKPaintStyle.Fill })
            {
                canvas.DrawCircle(x, y, radius, circle);
            }

            using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
            using var font = new SKFont(SKTypeface.Default, geometry.Cell * BadgeTextRatio);
            var metrics = font.Metrics;
            var baseline = y - ((metrics.Ascent + metrics.Descent) / 2);

            canvas.DrawText(badge.Number.ToString(CultureInfo.InvariantCulture), x, baseline, SKTextAlign.Center, font, paint);
        }
    }

    /// <summary>Рисует знаки территории на пустых пересечениях.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="board">Позиция.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="territory">Владение точками или <c>null</c>, если территорию не показываем.</param>
    /// <remarks>
    /// Знаки ставятся только на пустые точки: камни не закрашиваются, иначе позиция стала бы
    /// нечитаемой. Свой знак у каждой стороны и у нейтральных точек — чёрный квадрат, белый
    /// квадрат с обводкой и серый крест: цвет и форма различаются и на светлой доске, и при
    /// плохом зрении. Нейтральные точки рисуются полупрозрачно: в начале партии их почти вся
    /// доска, и плотный знак мешал бы смотреть позицию.
    /// </remarks>
    private static void DrawTerritory(SKCanvas canvas, Board board, BoardGeometry geometry, IReadOnlyList<StoneColor>? territory)
    {
        if (territory is null || territory.Count != board.Size.Area)
        {
            // Список от другой доски не рисуем: лучше пустая разметка, чем знаки не на тех точках.
            return;
        }

        using var black = new SKPaint { Color = BlackStoneColor, IsAntialias = true, Style = SKPaintStyle.Fill };
        using var white = new SKPaint { Color = WhiteStoneColor, IsAntialias = true, Style = SKPaintStyle.Fill };
        using var outline = new SKPaint
        {
            Color = WhiteStoneOutline,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = GridStrokeWidth
        };
        using var neutral = new SKPaint
        {
            Color = NeutralColor,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = NeutralStrokeWidth
        };

        var half = geometry.Cell * TerritorySizeRatio / 2;
        var size = board.Size.Value;

        foreach (var point in board.EmptyPoints())
        {
            var center = geometry.Pixel(point);
            var owner = territory[(point.Y * size) + point.X];

            if (owner == StoneColor.Black)
            {
                canvas.DrawRect(Square(center, half), black);
            }
            else if (owner == StoneColor.White)
            {
                var square = Square(center, half);

                canvas.DrawRect(square, white);
                canvas.DrawRect(square, outline);
            }
            else
            {
                canvas.DrawLine(center.X - half, center.Y - half, center.X + half, center.Y + half, neutral);
                canvas.DrawLine(center.X - half, center.Y + half, center.X + half, center.Y - half, neutral);
            }
        }
    }

    /// <summary>Строит квадрат знака вокруг точки.</summary>
    /// <param name="center">Центр знака.</param>
    /// <param name="half">Половина стороны квадрата.</param>
    /// <returns>Прямоугольник знака.</returns>
    private static SKRect Square(SKPoint center, float half) =>
        new(center.X - half, center.Y - half, center.X + half, center.Y + half);

    /// <summary>Рисует полупрозрачный камень в руке при перетаскивании.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="point">Точка под указателем.</param>
    /// <param name="color">Цвет камня в руке.</param>
    /// <remarks>
    /// Полупрозрачность отличает предпросмотр от уже поставленного камня, а обводка белого
    /// сохраняет его читаемым на светлом дереве. Если цвет не чёрный и не белый, камень не рисуется:
    /// пустой цвет означает, что ход сейчас невозможен.
    /// </remarks>
    private static void DrawPreviewStone(SKCanvas canvas, BoardGeometry geometry, Point point, StoneColor color)
    {
        if (color != StoneColor.Black && color != StoneColor.White)
        {
            return;
        }

        var center = geometry.Pixel(point);
        var fill = color == StoneColor.Black ? BlackStoneColor : WhiteStoneColor;

        using (var paint = new SKPaint
        {
            Color = fill.WithAlpha(PreviewStoneAlpha),
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        })
        {
            canvas.DrawCircle(center, geometry.StoneRadius, paint);
        }

        if (color == StoneColor.White)
        {
            using var outline = new SKPaint
            {
                Color = WhiteStoneOutline.WithAlpha(PreviewStoneAlpha),
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = GridStrokeWidth
            };

            canvas.DrawCircle(center, geometry.StoneRadius, outline);
        }
    }

    /// <summary>Рисует подсветку наведения и маркер последнего хода.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="lastMove">Точка последнего хода или <c>null</c>.</param>
    /// <param name="hover">Точка под курсором или <c>null</c>.</param>
    private static void DrawMarkers(SKCanvas canvas, BoardGeometry geometry, Point? lastMove, Point? hover)
    {
        if (hover is { } hoverPoint)
        {
            using var hoverPaint = new SKPaint { Color = HoverColor, IsAntialias = true, Style = SKPaintStyle.Fill };

            canvas.DrawCircle(geometry.Pixel(hoverPoint), geometry.StoneRadius, hoverPaint);
        }

        if (lastMove is { } last)
        {
            using var lastPaint = new SKPaint
            {
                Color = LastMoveColor,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = LastMoveStrokeWidth
            };

            canvas.DrawCircle(geometry.Pixel(last), geometry.StoneRadius * LastMoveRadiusRatio, lastPaint);
        }
    }

    /// <summary>Рисует сетку доски.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="size">Размер доски.</param>
    /// <param name="geometry">Геометрия доски.</param>
    private static void DrawGrid(SKCanvas canvas, BoardSize size, BoardGeometry geometry)
    {
        using var paint = new SKPaint
        {
            Color = GridColor,
            StrokeWidth = GridStrokeWidth,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke
        };

        var last = size.Value - 1;
        var start = geometry.Center(0);
        var end = geometry.Center(last);

        for (var index = 0; index < size.Value; index++)
        {
            var offset = geometry.Center(index);

            canvas.DrawLine(start, offset, end, offset, paint);
            canvas.DrawLine(offset, start, offset, end, paint);
        }
    }

    /// <summary>Рисует координаты: буквы по горизонтали, числа по вертикали.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="size">Размер доски.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <remarks>
    /// Подписи стоят в поле вокруг сетки: оно уже заложено в геометрию, поэтому место есть всегда
    /// и доска не сдвигается. Номер строки считается сверху вниз — как в <c>Point.ToString()</c>
    /// (<c>DECISIONS.md</c>, D-009), буква «I» пропускается, как в настоящих Го-программах.
    /// Каждая подпись рисуется на подложке цветом доски — см. <see cref="CoordinatePlateRect"/>.
    /// </remarks>
    private static void DrawCoordinates(SKCanvas canvas, BoardSize size, BoardGeometry geometry)
    {
        var textSize = Math.Max(8f, geometry.Cell * CoordinateSizeRatio);
        var first = geometry.Center(0);
        var last = geometry.Center(size.Value - 1);
        var gap = geometry.Origin / 2;
        var baseline = textSize * CoordinateBaselineRatio;

        using var font = new SKFont(SKTypeface.Default, textSize);
        using var paint = new SKPaint { Color = GridColor, IsAntialias = true };
        using var platePaint = new SKPaint
        {
            Color = BoardColor,
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        // Подложка, а не обводка: поле вокруг сетки (8% стороны) уже радиуса камня на досках
        // 9×9 и 13×13, и камень крайней линии заходит под подпись. Обводка цветом доски
        // в пару пикселей не спасала — тёмная литера тонула в чёрном камне (дефект 3 QA
        // 2026-10-17: «подписи координат печатаются поверх камней»). Непрозрачная «пилюля»
        // цветом доски закрывает камень ровно под литерой: на пустом поле её не видно,
        // а на камне подпись читается при любом фоне.
        void Label(string text, float x, float y)
        {
            var centre = new SKPoint(x, y - baseline);
            var plate = CoordinatePlateRect(text, textSize, centre);
            var radius = plate.Height / 2;

            canvas.DrawRoundRect(plate, radius, radius, platePaint);
            canvas.DrawText(text, x, y, SKTextAlign.Center, font, paint);
        }

        for (var index = 0; index < size.Value; index++)
        {
            var center = geometry.Center(index);
            var letter = ColumnLetters[index].ToString();
            var number = (index + 1).ToString(CultureInfo.InvariantCulture);

            Label(letter, center, first - gap + baseline);
            Label(letter, center, last + gap + baseline);
            Label(number, first - gap, center + baseline);
            Label(number, last + gap, center + baseline);
        }
    }

    /// <summary>Прямоугольник подложки под подписью координаты.</summary>
    /// <param name="text">Подпись: буква столбца или число строки.</param>
    /// <param name="textSize">Кегль подписи.</param>
    /// <param name="centre">Середина подписи в пикселях.</param>
    /// <returns>Прямоугольник подложки вокруг середины подписи.</returns>
    /// <remarks>
    /// Подложка нужна потому, что камень крайней линии заходит в поле подписей: на досках 9×9
    /// и 13×13 поле уже радиуса камня, и литера рисовалась прямо по чёрному камню. Размер
    /// считается по кеглю, а не замером текста: ширина литеры у одного начертания почти
    /// постоянна, и замер на каждом кадре телефону не нужен. Открыта тестам: по ней
    /// проверяется, что подпись стоит на цвете доски, а не на камне (дефект 3 QA 2026-10-17).
    /// </remarks>
    internal static SKRect CoordinatePlateRect(string text, float textSize, SKPoint centre)
    {
        var halfWidth = ((text.Length * CoordinateGlyphWidthRatio * textSize) / 2)
            + (textSize * CoordinatePlatePaddingRatio);
        var halfHeight = (textSize * CoordinatePlateHeightRatio) / 2;

        return new SKRect(
            centre.X - halfWidth,
            centre.Y - halfHeight,
            centre.X + halfWidth,
            centre.Y + halfHeight);
    }

    /// <summary>Рисует звёздные точки (хоси).</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="size">Размер доски.</param>
    /// <param name="geometry">Геометрия доски.</param>
    private static void DrawStarPoints(SKCanvas canvas, BoardSize size, BoardGeometry geometry)
    {
        using var paint = new SKPaint
        {
            Color = GridColor,
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        foreach (var (column, line) in StarPoints(size))
        {
            canvas.DrawCircle(geometry.Center(column), geometry.Center(line), StarRadius, paint);
        }
    }

    /// <summary>Рисует камни.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="board">Позиция.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="animation">Кадр анимации камней или <c>null</c>.</param>
    private static void DrawStones(SKCanvas canvas, Board board, BoardGeometry geometry, StoneAnimation? animation)
    {
        using var black = new SKPaint { Color = BlackStoneColor, IsAntialias = true, Style = SKPaintStyle.Fill };
        using var white = new SKPaint { Color = WhiteStoneColor, IsAntialias = true, Style = SKPaintStyle.Fill };
        using var outline = new SKPaint
        {
            Color = WhiteStoneOutline,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = GridStrokeWidth
        };

        var appearing = animation is { IsActive: true } frame ? frame.Appearing : null;

        foreach (var point in board.OccupiedPoints(StoneColor.Black))
        {
            if (point != appearing)
            {
                canvas.DrawCircle(geometry.Pixel(point), geometry.StoneRadius, black);
            }
        }

        foreach (var point in board.OccupiedPoints(StoneColor.White))
        {
            if (point == appearing)
            {
                continue;
            }

            var center = geometry.Pixel(point);
            canvas.DrawCircle(center, geometry.StoneRadius, white);
            canvas.DrawCircle(center, geometry.StoneRadius, outline);
        }

        if (animation is { IsActive: true } current)
        {
            DrawAnimatedStones(canvas, board, geometry, current);
        }
    }

    /// <summary>Рисует кадр анимации: растущий камень и исчезающие снятые.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="board">Позиция после хода.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="animation">Кадр анимации.</param>
    private static void DrawAnimatedStones(SKCanvas canvas, Board board, BoardGeometry geometry, StoneAnimation animation)
    {
        if (animation.Appearing is { } point && board.At(point) != StoneColor.Empty)
        {
            var color = board.At(point);
            var baseColor = color == StoneColor.Black ? BlackStoneColor : WhiteStoneColor;

            using var paint = new SKPaint
            {
                Color = baseColor.WithAlpha(animation.AppearanceAlpha),
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            };

            canvas.DrawCircle(geometry.Pixel(point), geometry.StoneRadius * (float)animation.AppearanceScale, paint);
        }

        if (animation.Disappearing.Count == 0)
        {
            return;
        }

        var ghostColor = animation.DisappearingColor == StoneColor.Black ? BlackStoneColor : WhiteStoneColor;

        using var ghost = new SKPaint
        {
            Color = ghostColor.WithAlpha(animation.DisappearanceAlpha),
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        foreach (var ghostPoint in animation.Disappearing)
        {
            canvas.DrawCircle(geometry.Pixel(ghostPoint), geometry.StoneRadius, ghost);
        }
    }

    /// <summary>Перечисляет звёздные точки доски.</summary>
    /// <param name="size">Размер доски.</param>
    /// <returns>Пары «столбец, строка» от 0.</returns>
    /// <remarks>
    /// 19×19 и 13×13 — девять точек по третьим линиям; 9×9 — четыре угловые точки третьей линии
    /// и центральная: на маленькой доске полный крест из девяти точек не ставится.
    /// </remarks>
    private static IEnumerable<(int Column, int Line)> StarPoints(BoardSize size) => size.Value switch
    {
        var value when value == BoardSize.Size19.Value => Cross([3, 9, 15]),
        var value when value == BoardSize.Size13.Value => Cross([3, 6, 9]),
        _ => [(2, 2), (6, 2), (4, 4), (2, 6), (6, 6)]
    };

    /// <summary>Строит крест звёздных точек по списку линий.</summary>
    /// <param name="lines">Номера линий от 0.</param>
    /// <returns>Все пересечения линий списка.</returns>
    private static IEnumerable<(int Column, int Line)> Cross(int[] lines)
    {
        foreach (var line in lines)
        {
            foreach (var column in lines)
            {
                yield return (column, line);
            }
        }
    }
}

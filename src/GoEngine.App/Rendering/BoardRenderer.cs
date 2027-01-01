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
    /// <summary>Толщина линий сетки в пикселях.</summary>
    private const float GridStrokeWidth = 1f;

    /// <summary>Толщина светлого канта под линией сетки в пикселях.</summary>
    private const float GridHighlightWidth = 1.6f;

    /// <summary>Смещение светлого канта сетки вправо-вниз в пикселях.</summary>
    private const float GridHighlightOffset = 0.8f;

    /// <summary>Радиус звёздной точки в пикселях.</summary>
    private const float StarRadius = 3f;

    /// <summary>Радиус блика на звёздной точке в пикселях.</summary>
    private const float StarHighlightRadius = 1.1f;

    /// <summary>Смещение блика на звёздной точке к верхнему левому краю в пикселях.</summary>
    private const float StarHighlightOffset = 0.8f;

    /// <summary>Толщина рамки доски в долях меньшей стороны области.</summary>
    private const float FrameThicknessRatio = 0.022f;

    /// <summary>Доля смешивания <c>FrameLight</c> и <c>FrameDark</c> для среднего тона рамки.</summary>
    private const float FrameMiddleBlend = 0.46f;

    /// <summary>Радиус скругления внешней рамки в долях меньшей стороны области.</summary>
    private const float FrameCornerRadiusRatio = 0.032f;

    /// <summary>Толщина фаски по внешнему краю рамки в долях меньшей стороны области.</summary>
    private const float FrameBevelWidthRatio = 0.004f;

    /// <summary>Толщина внутренней фаски у края поля в долях меньшей стороны области.</summary>
    private const float FrameInnerBevelWidthRatio = 0.0045f;

    /// <summary>Доля белого в светлой грани фаски.</summary>
    private const float FrameBevelLightBlend = 0.42f;

    /// <summary>Доля чёрного в тёмной грани фаски.</summary>
    private const float FrameBevelDarkBlend = 0.45f;

    /// <summary>Прозрачность светлой части внутренней фаски.</summary>
    private const byte FrameInnerBevelLightAlpha = 120;

    /// <summary>Прозрачность тёмной части внутренней фаски.</summary>
    private const byte FrameInnerBevelDarkAlpha = 170;

    /// <summary>Смещение тени корпуса доски вправо-вниз в долях меньшей стороны области.</summary>
    private const float BoardShadowOffsetRatio = 0.010f;

    /// <summary>Прозрачность основного слоя тени корпуса.</summary>
    private const byte BoardShadowAlpha = 110;

    /// <summary>Прозрачность мягкого слоя тени корпуса.</summary>
    private const byte BoardShadowSoftAlpha = 70;

    /// <summary>Доля смещения мягкого слоя тени корпуса от основного.</summary>
    private const float BoardShadowSoftOffsetRatio = 0.5f;

    /// <summary>Радиус скругления поля доски в долях меньшей стороны поля.</summary>
    private const float FieldCornerRadiusRatio = 0.018f;

    /// <summary>Толщина тёмной линии по краю поля в долях меньшей стороны области.</summary>
    private const float FieldBorderWidthRatio = 0.003f;

    /// <summary>Прозрачность тёмной линии по краю поля.</summary>
    private const byte FieldBorderAlpha = 160;

    /// <summary>Число процедурных линий волокон на поле.</summary>
    private const int GrainLineCount = 15;

    /// <summary>Толщина линии волокон в долях меньшей стороны области.</summary>
    private const float GrainStrokeWidthRatio = 0.003f;

    /// <summary>Выступ линий волокон за поле, в долях его ширины.</summary>
    private const float GrainOverhangRatio = 0.05f;

    /// <summary>Центр блика лака по горизонтали в долях ширины поля.</summary>
    private const float SurfaceSheenCenterXRatio = 0.14f;

    /// <summary>Центр блика лака по вертикали в долях высоты поля.</summary>
    private const float SurfaceSheenCenterYRatio = 0.08f;

    /// <summary>Радиус блика лака по горизонтали в долях ширины поля.</summary>
    private const float SurfaceSheenRadiusXRatio = 1.2f;

    /// <summary>Радиус блика лака по вертикали в долях высоты поля.</summary>
    private const float SurfaceSheenRadiusYRatio = 0.9f;

    /// <summary>Доля радиуса, на которой блик лака полностью растворяется.</summary>
    private const float SurfaceSheenStop = 0.48f;

    /// <summary>Радиус виньетки по краям поля в долях его большей стороны.</summary>
    private const float VignetteRadiusRatio = 0.78f;

    /// <summary>Доля радиуса виньетки, с которой начинается затемнение.</summary>
    private const float VignetteInnerStop = 0.55f;

    /// <summary>Непрозрачность камня в руке при перетаскивании.</summary>
    private const byte PreviewStoneAlpha = 150;

    /// <summary>Толщина контура камня в руке в пикселях.</summary>
    private const float PreviewStoneOutlineWidth = 1.6f;

    /// <summary>Смещение фокуса радиального градиента камня по горизонтали, в долях радиуса.</summary>
    private const float StoneFocusOffsetXRatio = 0.32f;

    /// <summary>Смещение фокуса радиального градиента камня по вертикали, в долях радиуса.</summary>
    private const float StoneFocusOffsetYRatio = 0.36f;

    /// <summary>Радиус радиального градиента камня в долях радиуса камня.</summary>
    private const float StoneGradientRadiusRatio = 1.25f;

    /// <summary>Доля градиента чёрного камня, на которой стоит средний тон.</summary>
    private const float BlackGradientMidStop = 0.40f;

    /// <summary>Доля градиента белого камня, на которой стоит средний тон.</summary>
    private const float WhiteGradientMidStop = 0.55f;

    /// <summary>Толщина контура камня в пикселях.</summary>
    private const float StoneOutlineWidth = 1.2f;

    /// <summary>Смещение блика камня по горизонтали, в долях радиуса.</summary>
    private const float StoneHighlightOffsetXRatio = 0.30f;

    /// <summary>Смещение блика камня по вертикали, в долях радиуса.</summary>
    private const float StoneHighlightOffsetYRatio = 0.34f;

    /// <summary>Полуось блика камня по горизонтали, в долях радиуса.</summary>
    private const float StoneHighlightRadiusXRatio = 0.34f;

    /// <summary>Полуось блика камня по вертикали, в долях радиуса.</summary>
    private const float StoneHighlightRadiusYRatio = 0.20f;

    /// <summary>Угол наклона блика камня в градусах.</summary>
    private const float StoneHighlightAngle = -28f;

    /// <summary>Смещение тени камня по горизонтали, в долях радиуса.</summary>
    private const float StoneShadowOffsetXRatio = 0.09f;

    /// <summary>Смещение тени камня по вертикали, в долях радиуса.</summary>
    private const float StoneShadowOffsetYRatio = 0.14f;

    /// <summary>Полуось основной тени камня по горизонтали, в долях радиуса.</summary>
    private const float StoneShadowRadiusXRatio = 1.02f;

    /// <summary>Полуось основной тени камня по вертикали, в долях радиуса.</summary>
    private const float StoneShadowRadiusYRatio = 0.98f;

    /// <summary>Смещение мягкой тени камня по горизонтали, в долях радиуса.</summary>
    private const float StoneShadowSoftOffsetXRatio = 0.12f;

    /// <summary>Смещение мягкой тени камня по вертикали, в долях радиуса.</summary>
    private const float StoneShadowSoftOffsetYRatio = 0.18f;

    /// <summary>Полуось мягкой тени камня по горизонтали, в долях радиуса.</summary>
    private const float StoneShadowSoftRadiusXRatio = 1.12f;

    /// <summary>Полуось мягкой тени камня по вертикали, в долях радиуса.</summary>
    private const float StoneShadowSoftRadiusYRatio = 1.06f;

    /// <summary>Доля прозрачности токена тени для мягкого внешнего слоя.</summary>
    private const float StoneShadowSoftAlphaRatio = 0.45f;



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

    /// <summary>Толщина маркера последнего хода в пикселях.</summary>
    private const float LastMoveStrokeWidth = 2f;

    /// <summary>Толщина свечения вокруг маркера последнего хода в пикселях.</summary>
    private const float LastMoveGlowWidth = 5f;

    /// <summary>Доля радиуса камня, на которой рисуется маркер последнего хода.</summary>
    private const float LastMoveRadiusRatio = 0.48f;

    /// <summary>Доля клетки, которую занимает подпись координаты.</summary>
    /// <remarks>
    /// Нижний предел кегля — 8 DIP в <c>DrawCoordinates</c>: на телефоне доска 19×19 занимает
    /// те же точки, что и 9×9, и без предела подпись стала бы неразличимой. Подписи рисуются
    /// всегда, когда включён <c>ShowCoordinates</c>.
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

    /// <summary>Толщина линий знака нейтральной точки в пикселях.</summary>
    private const float NeutralStrokeWidth = 1.4f;

    /// <summary>Сдвиг базовой линии подписи к её середине, в долях кегля.</summary>
    private const float CoordinateBaselineRatio = 0.35f;

    /// <summary>Доля радиуса камня, которую занимает метка мёртвого камня.</summary>
    private const float DeadMarkRadiusRatio = 0.5f;

    /// <summary>Толщина метки мёртвого камня в пикселях.</summary>
    private const float DeadMarkStrokeWidth = 2.5f;

    /// <summary>Непрозрачность приглушения мёртвого камня: камень виден, но явно уходит с доски.</summary>
    private const byte DeadMarkFadeAlpha = 132;

    /// <summary>Толщина кольца подсказки в пикселях.</summary>
    private const float HintStrokeWidth = 3f;

    /// <summary>Доля радиуса камня, которую занимает кольцо подсказки.</summary>
    private const float HintRadiusRatio = 1.3f;

    /// <summary>Толщина рамки подсветки в пикселях.</summary>
    private const float OutcomeStrokeWidth = 3f;

    /// <summary>Насколько отступает рамка подсветки от края доски, в пикселях.</summary>
    private const float OutcomeInset = 1.5f;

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

    /// <summary>Сколько наборов кэшированных шейдеров и кистей хранится одновременно.</summary>
    private const int MaxCachedResourceSets = 4;

    /// <summary>Замок доступа к кэшу шейдеров и кистей.</summary>
    private static readonly object ResourceCacheLock = new();

    /// <summary>Кэш шейдеров и кистей по материалу, размеру доски и области рисования.</summary>
    private static readonly Dictionary<RenderKey, RenderResources> ResourceCache = [];

    /// <summary>Порядок создания наборов кэша для вытеснения самого старого.</summary>
    private static readonly Queue<RenderKey> ResourceCacheOrder = new();

    /// <summary>Число наборов шейдеров и кистей в кэше: для проверок ограниченности кэша.</summary>
    internal static int CachedResourceSetCount
    {
        get
        {
            lock (ResourceCacheLock)
            {
                return ResourceCache.Count;
            }
        }
    }

    /// <summary>Ключ кэша: палитра материала, размер доски и размер области рисования.</summary>
    /// <param name="Palette">Палитра материала доски.</param>
    /// <param name="BoardSize">Сторона доски в клетках.</param>
    /// <param name="Width">Ширина области рисования в пикселях.</param>
    /// <param name="Height">Высота области рисования в пикселях.</param>
    private readonly record struct RenderKey(BoardPalette Palette, int BoardSize, float Width, float Height);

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
    /// <param name="material">
    /// Материал доски или <c>null</c>, что значит <see cref="BoardMaterial.Auto"/>: авто следует
    /// теме интерфейса. <c>null</c> вместо значения по умолчанию — ограничение C#: значение
    /// параметра по умолчанию должно быть константой времени компиляции, а <see cref="BoardMaterial"/>
    /// не перечисление, а <see cref="Enumeration"/>.
    /// </param>
    /// <param name="darkTheme"><c>true</c>, если тема интерфейса тёмная: при авто выбирает обсидиан.</param>
    /// <remarks>
    /// Координаты можно выключить параметром <c>showCoordinates</c>, но игровой экран и учебные
    /// экраны держат их включёнными: на телефоне доска 19×19 занимает те же точки, что и 9×9,
    /// поэтому кегль подписи ограничен снизу 8 DIP, а не скрывается порогом по размеру.
    /// Новые параметры материала и темы добавлены в конец сигнатуры, чтобы прежние вызовы без них
    /// рисовали тёплый кедр.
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
        StoneColor? previewColor = null,
        BoardMaterial? material = null,
        bool darkTheme = false)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(board);

        var geometry = BoardGeometry.Fit(board.Size, width, height);
        var palette = BoardPalettes.Resolve(material ?? BoardMaterial.Auto, darkTheme);
        using var lease = AcquireResources(palette, board.Size, width, height);
        var resources = lease.Resources;

        // Фон рисуется прямоугольником отведённой области, а не canvas.Clear: Clear закрашивает
        // весь холст вместе с частями окна за границами элемента. Рамка и поле — из палитры
        // материала: геометрия при этом остаётся плоской и не зависит от объёма.
        DrawBoardBackground(canvas, width, height, resources);

        // Подсветка итога рисуется после фона (иначе заливка перекрыла бы рамку), но до сетки
        // и камней: это рамка по краю доски, а не плёнка поверх позиции — закрывать камни
        // цветом нельзя, иначе в конце партии позиция становится нечитаемой.
        DrawOutcomeFrame(canvas, width, height, outcome, palette);

        DrawGrain(canvas, width, height, resources);

        DrawGrid(canvas, board.Size, geometry, resources);

        DrawStarPoints(canvas, board.Size, geometry, resources);

        // Подсветка формы рисуется под камнями: камень закрывает верхнюю часть ореола,
        // и остаётся полоса света снизу — так это читается как подсветка, а не как ореол
        // (замечание пользователя 2026-10-11: «неоновой подсветкой снизу камня, как автомобили внизу»).
        if (shape is not null)
        {
            DrawShapeGlow(canvas, geometry, shape, shapeIsGood, palette);
        }

        DrawStones(canvas, board, geometry, animation, palette, resources);
        DrawTerritory(canvas, board, geometry, territory, palette);
        DrawDeadMarks(canvas, board, geometry, deadPoints, palette);
        DrawMarkers(canvas, geometry, lastMove, hover, palette);

        // Камень в руке рисуется после камней позиции: пока палец или кнопка удерживаются,
        // он должен быть виден поверх доски и не сливаться с уже стоящими камнями.
        if (preview is { } previewPoint && previewColor is { } previewStone)
        {
            DrawPreviewStone(canvas, geometry, previewPoint, previewStone, resources);
        }

        if (badges is not null)
        {
            DrawShapeBadges(canvas, geometry, badges, palette);
        }

        if (hint is { } hintPoint)
        {
            DrawHint(canvas, geometry, hintPoint, palette);
        }

        // Подсветка рисуется тем же знаком, что и подсказка: это одна и та же мысль — «смотри сюда»,
        // и заводить второй значок ради неё незачем.
        if (highlights is not null)
        {
            foreach (var point in highlights)
            {
                DrawHint(canvas, geometry, point, palette);
            }
        }

        // Подписи координат — последними: камень на крайней линии заходит в поле для подписей
        // и закрывал буквы A/B/C и цифру 9 (находка QA 2026-10-17, B3). Подпись рисуется
        // на подложке из палитры, поэтому читается и на камне (дефект 3 QA 2026-10-17).
        if (showCoordinates)
        {
            DrawCoordinates(canvas, board.Size, geometry, palette);
        }

        // Маркер курсора клавиатуры рисуется последним и отдельно от наведения: его форма —
        // угловые скобки с контрастной обводкой, а не заливка, поэтому он виден и на пустом
        // дереве, и на камне, и не путается с полупрозрачной подсветкой мыши (D1, T-086).
        if (cursor is { } cursorPoint)
        {
            DrawKeyboardCursor(canvas, geometry, cursorPoint, palette);
        }
    }

    /// <summary>Рисует фон доски: рамку с тенью и фаской и поле с бликом лака и виньеткой.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="width">Ширина области рисования.</param>
    /// <param name="height">Высота области рисования.</param>
    /// <param name="resources">Кэшированные шейдеры и кисти этого материала и размера.</param>
    private static void DrawBoardBackground(
        SKCanvas canvas,
        float width,
        float height,
        RenderResources resources)
    {
        DrawBoardFrame(canvas, width, height, resources);

        var field = FieldRect(width, height);
        var corner = FieldCornerRadius(field);

        // Все градиенты поля и рамки созданы один раз в наборе ресурсов: повторный вызов Draw
        // на каждом кадре анимации не пересобирает шейдеры и не плодит нативные кисти.
        canvas.DrawRoundRect(field, corner, corner, resources.FieldPaint);
        canvas.DrawRoundRect(field, corner, corner, resources.SheenPaint);
        canvas.DrawRoundRect(field, corner, corner, resources.VignettePaint);
        canvas.DrawRoundRect(field, corner, corner, resources.InnerBevelPaint);
        canvas.DrawRoundRect(field, corner, corner, resources.FieldBorderPaint);
    }

    /// <summary>Рисует тень корпуса, рамку со скруглением и фаской.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="width">Ширина области рисования.</param>
    /// <param name="height">Высота области рисования.</param>
    /// <param name="resources">Кэшированные кисти рамки и тени.</param>
    /// <remarks>
    /// Рамка занимает всю область минус смещение тени снизу-справа: тень корпуса рисуется
    /// двумя полупрозрачными слоями без размытия, а светлая и тёмная грани фаски дают объём.
    /// Геометрия поля (<see cref="FieldRect"/>) от тени не зависит.
    /// </remarks>
    private static void DrawBoardFrame(
        SKCanvas canvas,
        float width,
        float height,
        RenderResources resources)
    {
        var body = FrameBodyRect(width, height);
        var corner = FrameCornerRadius(width, height);
        var shadowOffset = Math.Min(width, height) * BoardShadowOffsetRatio;
        var softOffset = shadowOffset * BoardShadowSoftOffsetRatio;
        var softRect = body;
        softRect.Offset(softOffset, softOffset);

        canvas.DrawRoundRect(softRect, corner, corner, resources.FrameShadowSoftPaint);

        var shadowRect = body;
        shadowRect.Offset(shadowOffset, shadowOffset);
        canvas.DrawRoundRect(shadowRect, corner, corner, resources.FrameShadowPaint);

        canvas.DrawRoundRect(body, corner, corner, resources.FramePaint);

        var bevelWidth = Math.Max(1f, Math.Min(width, height) * FrameBevelWidthRatio);
        var inset = bevelWidth / 2;
        var bevelRect = new SKRect(
            body.Left + inset,
            body.Top + inset,
            Math.Max(body.Left + inset, body.Right - inset),
            Math.Max(body.Top + inset, body.Bottom - inset));
        var bevelCorner = Math.Max(0f, corner - inset);

        canvas.DrawRoundRect(bevelRect, bevelCorner, bevelCorner, resources.FrameBevelPaint);
    }

    /// <summary>Прямоугольник поля доски внутри рамки.</summary>
    /// <param name="width">Ширина области рисования.</param>
    /// <param name="height">Высота области рисования.</param>
    /// <returns>Прямоугольник поля в пикселях холста.</returns>
    private static SKRect FieldRect(float width, float height)
    {
        var inset = Math.Min(width, height) * FrameThicknessRatio;

        return new SKRect(
            inset,
            inset,
            Math.Max(inset, width - inset),
            Math.Max(inset, height - inset));
    }

    /// <summary>Прямоугольник корпуса доски с местом под тень снизу-справа.</summary>
    /// <param name="width">Ширина области рисования.</param>
    /// <param name="height">Высота области рисования.</param>
    /// <returns>Прямоугольник корпуса в пикселях холста.</returns>
    private static SKRect FrameBodyRect(float width, float height)
    {
        var offset = Math.Min(width, height) * BoardShadowOffsetRatio;

        return new SKRect(
            0f,
            0f,
            Math.Max(0f, width - offset),
            Math.Max(0f, height - offset));
    }

    /// <summary>Радиус скругления поля доски.</summary>
    /// <param name="field">Прямоугольник поля.</param>
    /// <returns>Радиус скругления в пикселях.</returns>
    private static float FieldCornerRadius(SKRect field) =>
        Math.Min(field.Width, field.Height) * FieldCornerRadiusRatio;

    /// <summary>Радиус скругления внешней рамки.</summary>
    /// <param name="width">Ширина области рисования.</param>
    /// <param name="height">Высота области рисования.</param>
    /// <returns>Радиус скругления в пикселях.</returns>
    private static float FrameCornerRadius(float width, float height) =>
        Math.Min(width, height) * FrameCornerRadiusRatio;

    /// <summary>Рисует процедурные волокна дерева или камня на поле.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="width">Ширина области рисования.</param>
    /// <param name="height">Высота области рисования.</param>
    /// <param name="resources">Кэшированные пути и кисти волокон.</param>
    /// <remarks>
    /// Волокна строятся кривыми без растра и без случайности: один и тот же кадр
    /// воспроизводим, а тайл на телефоне не нужен. Пути и кисти линий лежат в кэше
    /// по размеру и материалу, поэтому кадр анимации их не пересоздаёт.
    /// </remarks>
    private static void DrawGrain(SKCanvas canvas, float width, float height, RenderResources resources)
    {
        var field = FieldRect(width, height);

        if (field.Width <= 0f || field.Height <= 0f || resources.GrainPaths.Length == 0)
        {
            return;
        }

        canvas.Save();
        canvas.ClipRect(field);

        for (var index = 0; index < resources.GrainPaths.Length; index++)
        {
            canvas.DrawPath(resources.GrainPaths[index], resources.GrainPaints[index]);
        }

        canvas.Restore();
    }

    /// <summary>Рисует маркер курсора клавиатуры: четыре угловые скобки вокруг точки.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="point">Точка курсора клавиатуры.</param>
    /// <param name="palette">Палитра материала доски.</param>
    /// <remarks>
    /// Скобки, а не круг и не заливка: форму маркера видно и при слабом различении цвета,
    /// а контрастная тёмная обводка под светлой линией читается на дереве, чёрном и белом камне.
    /// </remarks>
    private static void DrawKeyboardCursor(SKCanvas canvas, BoardGeometry geometry, Point point, BoardPalette palette)
    {
        var center = geometry.Pixel(point);
        var half = geometry.Cell * KeyboardCursorRadiusRatio;
        var arm = half * KeyboardCursorArmRatio;

        using var outline = new SKPaint
        {
            Color = palette.KeyboardCursorOutline,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = KeyboardCursorOutlineWidth,
            StrokeCap = SKStrokeCap.Square
        };
        using var bright = new SKPaint
        {
            Color = palette.KeyboardCursor,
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
    /// <param name="palette">Палитра материала доски.</param>
    /// <remarks>
    /// Рамка, а не заливка: заливка цветом поверх дерева делала бы камни и знаки территории
    /// тусклыми, а на телефоне ещё и мешала бы читать позицию. Рамка видна и не мешает.
    /// Цвет — глазами игрока: синий выигрыш, красный проигрыш, серый ничья.
    /// </remarks>
    private static void DrawOutcomeFrame(
        SKCanvas canvas,
        float width,
        float height,
        BoardOutcome outcome,
        BoardPalette palette)
    {
        if (outcome == BoardOutcome.None)
        {
            return;
        }

        var color = outcome switch
        {
            BoardOutcome.Win => palette.WinHighlight,
            BoardOutcome.Loss => palette.LossHighlight,
            _ => palette.DrawHighlight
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
    /// <param name="palette">Палитра материала доски.</param>
    /// <remarks>
    /// Помеченный камень не просто перечёркивается: он приглушается — поверх камня ложится
    /// полупрозрачный цвет доски, и камень выглядит уходящим с неё. Без приглушения игрок
    /// не отличал бы пометку от знака территории, а подтверждение подсчёта было бы кнопкой вслепую.
    /// Крест поверх камня рисуется обратным цветом: на чёрном белый, на белом чёрный.
    /// Пустые точки пропускаются: мёртвым помечают камень, а не пересечение.
    /// </remarks>
    private static void DrawDeadMarks(
        SKCanvas canvas,
        Board board,
        BoardGeometry geometry,
        IReadOnlyList<Point>? deadPoints,
        BoardPalette palette)
    {
        if (deadPoints is null || deadPoints.Count == 0)
        {
            return;
        }

        var half = geometry.StoneRadius * DeadMarkRadiusRatio;
        var radius = geometry.StoneRadius;

        using var fade = new SKPaint
        {
            Color = palette.Board.WithAlpha(DeadMarkFadeAlpha),
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };
        using var onBlack = new SKPaint
        {
            Color = palette.DeadOnBlack,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = DeadMarkStrokeWidth
        };
        using var onWhite = new SKPaint
        {
            Color = palette.DeadOnWhite,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = DeadMarkStrokeWidth
        };

        foreach (var point in deadPoints)
        {
            var stone = board.At(point);

            if (stone == StoneColor.Empty)
            {
                continue;
            }

            var paint = stone == StoneColor.Black ? onBlack : onWhite;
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
    /// <param name="palette">Палитра материала доски.</param>
    /// <remarks>
    /// Кольцо рисуется снаружи камня и отличается цветом от маркера последнего хода:
    /// подсказка и последний ход могут стоять на соседних точках, и их нельзя путать.
    /// </remarks>
    private static void DrawHint(SKCanvas canvas, BoardGeometry geometry, Point point, BoardPalette palette)
    {
        var center = geometry.Pixel(point);

        using var ring = new SKPaint
        {
            Color = palette.Hint,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = HintStrokeWidth
        };

        using var dot = new SKPaint { Color = palette.Hint, IsAntialias = true, Style = SKPaintStyle.Fill };

        canvas.DrawCircle(center, geometry.StoneRadius * HintRadiusRatio, ring);
        canvas.DrawCircle(center, geometry.StoneRadius * 0.25f, dot);
    }

    /// <summary>Рисует неоновую подсветку под камнями формы.</summary>
    /// <param name="canvas">Холст.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="points">Камни формы.</param>
    /// <param name="good">Хорошая ли форма: у плохой цвет подсветки предупреждающий.</param>
    /// <param name="palette">Палитра материала доски.</param>
    /// <remarks>
    /// Свечение — несколько кругов с убывающей яркостью: дешёвая замена размытию, дающая мягкий
    /// край. Цвет означает <b>смысл</b>, а не форму: зелёный — форма хорошая, оранжевый —
    /// плохая (пустой треугольник, кирпич). Различать формы цветом нельзя: оттенков, которые
    /// человек надёжно различает, пять-семь, а на доске уже есть фон, камни, маркер хода
    /// и кольцо подсказки. Подсветка не заменяет текст: форма названа и в разборе, поэтому
    /// смысл не теряется, если цвет не различается.
    /// </remarks>
    private static void DrawShapeGlow(
        SKCanvas canvas,
        BoardGeometry geometry,
        IReadOnlyList<Point> points,
        bool good,
        BoardPalette palette)
    {
        var colour = good ? palette.ShapeGlow : palette.ShapeGlowBad;
        var drop = geometry.StoneRadius * ShapeGlowDropRatio;

        for (var layer = ShapeGlowLayers; layer >= 1; layer--)
        {
            var radius = geometry.StoneRadius * (1.05f + (layer * 0.18f));
            var alpha = ScaleAlpha(colour.Alpha, (float)ShapeGlowAlpha / (layer * byte.MaxValue));

            using var paint = new SKPaint
            {
                Color = colour.WithAlpha(alpha),
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            };

            foreach (var point in points)
            {
                var centre = geometry.Pixel(point);

                canvas.DrawCircle(centre.X, centre.Y + drop, radius, paint);
            }
        }
    }

    /// <summary>Рисует значки с номерами форм: цифра на кружке у первого камня формы.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="badges">Значки: камень и номер.</param>
    /// <param name="palette">Палитра материала доски.</param>
    /// <remarks>
    /// Значок рисуется поверх камней: он должен читаться и на чёрном, и на белом — поэтому круг
    /// и цифра берутся из семантических токенов палитры <c>Badge</c> и <c>BadgeText</c>. Смещение
    /// к верхнему правому углу камня оставляет сам камень видимым: игрок видит и форму, и её
    /// номер (замечание пользователя 2026-10-11).
    /// </remarks>
    private static void DrawShapeBadges(
        SKCanvas canvas,
        BoardGeometry geometry,
        IReadOnlyList<ShapeBadge> badges,
        BoardPalette palette)
    {
        var radius = geometry.Cell * BadgeRadiusRatio;
        var shift = geometry.StoneRadius * 0.62f;

        foreach (var badge in badges)
        {
            var centre = geometry.Pixel(badge.Point);
            var x = centre.X + shift;
            var y = centre.Y - shift;

            using (var circle = new SKPaint { Color = palette.Badge, IsAntialias = true, Style = SKPaintStyle.Fill })
            {
                canvas.DrawCircle(x, y, radius, circle);
            }

            using var paint = new SKPaint { Color = palette.BadgeText, IsAntialias = true };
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
    /// <param name="palette">Палитра материала доски.</param>
    /// <remarks>
    /// Знаки ставятся только на пустые точки: камни не закрашиваются, иначе позиция стала бы
    /// нечитаемой. Свой знак у каждой стороны и у нейтральных точек — квадрат цвета стороны,
    /// светлый квадрат с обводкой и полупрозрачный крест: цвет и форма различаются и на светлом,
    /// и на тёмном материале, и при плохом зрении. Нейтральные точки рисуются полупрозрачно:
    /// в начале партии их почти вся доска, и плотный знак мешал бы смотреть позицию.
    /// </remarks>
    private static void DrawTerritory(
        SKCanvas canvas,
        Board board,
        BoardGeometry geometry,
        IReadOnlyList<StoneColor>? territory,
        BoardPalette palette)
    {
        if (territory is null || territory.Count != board.Size.Area)
        {
            // Список от другой доски не рисуем: лучше пустая разметка, чем знаки не на тех точках.
            return;
        }

        using var black = new SKPaint { Color = palette.TerritoryBlack, IsAntialias = true, Style = SKPaintStyle.Fill };
        using var white = new SKPaint { Color = palette.TerritoryWhite, IsAntialias = true, Style = SKPaintStyle.Fill };
        using var outline = new SKPaint
        {
            Color = palette.WhiteOutline,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = GridStrokeWidth
        };
        using var neutral = new SKPaint
        {
            Color = palette.Neutral,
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
    /// <param name="resources">Кэшированные кисти предпросмотра.</param>
    /// <remarks>
    /// Полупрозрачность отличает предпросмотр от уже поставленного камня. Обводка есть у обоих
    /// цветов: у белого она сохраняет его на светлом материале, а у чёрного на тёмном
    /// (обсидиан) — иначе полупрозрачное тело сливается с полем. Если цвет не чёрный и не белый,
    /// камень не рисуется: пустой цвет означает, что ход сейчас невозможен.
    /// </remarks>
    private static void DrawPreviewStone(
        SKCanvas canvas,
        BoardGeometry geometry,
        Point point,
        StoneColor color,
        RenderResources resources)
    {
        if (color != StoneColor.Black && color != StoneColor.White)
        {
            return;
        }

        var center = geometry.Pixel(point);
        var fill = color == StoneColor.Black ? resources.PreviewBlackPaint : resources.PreviewWhitePaint;
        var outline = color == StoneColor.Black ? resources.PreviewBlackOutlinePaint : resources.PreviewWhiteOutlinePaint;

        canvas.DrawCircle(center, geometry.StoneRadius, fill);
        canvas.DrawCircle(center, geometry.StoneRadius, outline);
    }

    /// <summary>Рисует подсветку наведения и маркер последнего хода.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="lastMove">Точка последнего хода или <c>null</c>.</param>
    /// <param name="hover">Точка под курсором или <c>null</c>.</param>
    /// <param name="palette">Палитра материала доски.</param>
    private static void DrawMarkers(
        SKCanvas canvas,
        BoardGeometry geometry,
        Point? lastMove,
        Point? hover,
        BoardPalette palette)
    {
        if (hover is { } hoverPoint)
        {
            using var hoverPaint = new SKPaint { Color = palette.Hover, IsAntialias = true, Style = SKPaintStyle.Fill };

            canvas.DrawCircle(geometry.Pixel(hoverPoint), geometry.StoneRadius, hoverPaint);
        }

        if (lastMove is { } last)
        {
            DrawLastMove(canvas, geometry, last, palette);
        }
    }

    /// <summary>Рисует маркер последнего хода: печать-кольцо с мягким свечением.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="point">Точка последнего хода.</param>
    /// <param name="palette">Палитра материала доски.</param>
    /// <remarks>
    /// Свечение — второй полупрозрачный круг без размытия: размытие на каждом кадре
    /// недопустимо по производительности (Android 120 Гц), а два штриха дают тот же мягкий край.
    /// </remarks>
    private static void DrawLastMove(SKCanvas canvas, BoardGeometry geometry, Point point, BoardPalette palette)
    {
        var center = geometry.Pixel(point);
        var radius = geometry.StoneRadius * LastMoveRadiusRatio;

        using (var glow = new SKPaint
        {
            Color = palette.LastMoveGlow,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = LastMoveGlowWidth
        })
        {
            canvas.DrawCircle(center, radius, glow);
        }

        using var ring = new SKPaint
        {
            Color = palette.LastMove,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = LastMoveStrokeWidth
        };

        canvas.DrawCircle(center, radius, ring);
    }

    /// <summary>Рисует сетку доски с лёгким светлым кантом.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="size">Размер доски.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="resources">Кэшированные кисти сетки.</param>
    private static void DrawGrid(SKCanvas canvas, BoardSize size, BoardGeometry geometry, RenderResources resources)
    {
        var last = size.Value - 1;
        var startX = geometry.CenterX(0);
        var endX = geometry.CenterX(last);
        var startY = geometry.CenterY(0);
        var endY = geometry.CenterY(last);

        for (var index = 0; index < size.Value; index++)
        {
            var offsetX = geometry.CenterX(index);
            var offsetY = geometry.CenterY(index);

            canvas.DrawLine(
                startX + GridHighlightOffset,
                offsetY + GridHighlightOffset,
                endX + GridHighlightOffset,
                offsetY + GridHighlightOffset,
                resources.GridHighlightPaint);
            canvas.DrawLine(
                offsetX + GridHighlightOffset,
                startY + GridHighlightOffset,
                offsetX + GridHighlightOffset,
                endY + GridHighlightOffset,
                resources.GridHighlightPaint);
            canvas.DrawLine(startX, offsetY, endX, offsetY, resources.GridPaint);
            canvas.DrawLine(offsetX, startY, offsetX, endY, resources.GridPaint);
        }
    }

    /// <summary>Рисует координаты: буквы по горизонтали, числа по вертикали.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="size">Размер доски.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="palette">Палитра материала доски.</param>
    /// <remarks>
    /// Подписи стоят в поле вокруг сетки: оно уже заложено в геометрию, поэтому место есть всегда
    /// и доска не сдвигается. Номер строки считается сверху вниз — как в <c>Point.ToString()</c>
    /// (<c>DECISIONS.md</c>, D-009), буква «I» пропускается, как в настоящих Го-программах.
    /// Каждая подпись рисуется на подложке из палитры — см. <see cref="CoordinatePlateRect"/>.
    /// </remarks>
    private static void DrawCoordinates(SKCanvas canvas, BoardSize size, BoardGeometry geometry, BoardPalette palette)
    {
        var textSize = Math.Max(8f, geometry.Cell * CoordinateSizeRatio);
        var firstX = geometry.CenterX(0);
        var lastX = geometry.CenterX(size.Value - 1);
        var firstY = geometry.CenterY(0);
        var lastY = geometry.CenterY(size.Value - 1);
        var gapX = geometry.OriginX / 2;
        var gapY = geometry.OriginY / 2;
        var baseline = textSize * CoordinateBaselineRatio;

        using var font = new SKFont(SKTypeface.Default, textSize);
        using var paint = new SKPaint { Color = palette.Coordinate, IsAntialias = true };
        using var platePaint = new SKPaint
        {
            Color = palette.CoordinatePlate,
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        // Подложка, а не обводка: поле вокруг сетки (8% стороны) уже радиуса камня на досках
        // 9×9 и 13×13, и камень крайней линии заходит под подпись. Обводка цветом поля
        // в пару пикселей не спасала — тёмная литера тонула в чёрном камне (дефект 3 QA
        // 2026-10-17: «подписи координат печатаются поверх камней»). Плотная «пилюля»
        // из палитры закрывает камень ровно под литерой: на пустом поле её не видно,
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
            var centerX = geometry.CenterX(index);
            var centerY = geometry.CenterY(index);
            var letter = ColumnLetters[index].ToString();
            var number = (index + 1).ToString(CultureInfo.InvariantCulture);

            Label(letter, centerX, firstY - gapY + baseline);
            Label(letter, centerX, lastY + gapY + baseline);
            Label(number, firstX - gapX, centerY + baseline);
            Label(number, lastX + gapX, centerY + baseline);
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
    /// <param name="resources">Кэшированные кисти звёздных точек.</param>
    private static void DrawStarPoints(SKCanvas canvas, BoardSize size, BoardGeometry geometry, RenderResources resources)
    {
        foreach (var (column, line) in StarPoints(size))
        {
            var center = new SKPoint(geometry.CenterX(column), geometry.CenterY(line));

            canvas.DrawCircle(center, StarRadius, resources.StarPaint);
            canvas.DrawCircle(
                center.X - StarHighlightOffset,
                center.Y - StarHighlightOffset,
                StarHighlightRadius,
                resources.StarHighlightPaint);
        }
    }

    /// <summary>Рисует камни: тень, градиентное тело, контур и блик.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="board">Позиция.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="animation">Кадр анимации камней или <c>null</c>.</param>
    /// <param name="palette">Палитра материала доски.</param>
    /// <param name="resources">Кэшированные шейдеры и кисти камней.</param>
    /// <remarks>
    /// Радиальные градиенты и кисти берутся из кэша по материалу и размеру: локальная система
    /// координат переносится в центр камня, поэтому шейдер не нужно строить на каждый камень
    /// и на каждый кадр анимации. Тени рисуются отдельным проходом под всеми камнями,
    /// чтобы тень соседа не ложилась на уже нарисованное тело.
    /// </remarks>
    private static void DrawStones(
        SKCanvas canvas,
        Board board,
        BoardGeometry geometry,
        StoneAnimation? animation,
        BoardPalette palette,
        RenderResources resources)
    {
        var radius = geometry.StoneRadius;
        var appearing = animation is { IsActive: true } frame ? frame.Appearing : null;

        foreach (var point in board.OccupiedPoints(StoneColor.Black))
        {
            if (point != appearing)
            {
                DrawStoneShadow(canvas, geometry.Pixel(point), radius, resources.SoftShadowPaint, resources.ShadowPaint);
            }
        }

        foreach (var point in board.OccupiedPoints(StoneColor.White))
        {
            if (point != appearing)
            {
                DrawStoneShadow(canvas, geometry.Pixel(point), radius, resources.SoftShadowPaint, resources.ShadowPaint);
            }
        }

        foreach (var point in board.OccupiedPoints(StoneColor.Black))
        {
            if (point != appearing)
            {
                DrawStone(
                    canvas,
                    geometry.Pixel(point),
                    radius,
                    resources.BlackBodyPaint,
                    resources.BlackRimPaint,
                    resources.BlackHighlightPaint);
            }
        }

        foreach (var point in board.OccupiedPoints(StoneColor.White))
        {
            if (point != appearing)
            {
                DrawStone(
                    canvas,
                    geometry.Pixel(point),
                    radius,
                    resources.WhiteBodyPaint,
                    resources.WhiteRimPaint,
                    resources.WhiteHighlightPaint);
            }
        }

        if (animation is { IsActive: true } current)
        {
            DrawAnimatedStones(canvas, board, geometry, current, palette, resources);
        }
    }

    /// <summary>Строит радиальный градиент тела камня в локальных координатах центра камня.</summary>
    /// <param name="palette">Палитра материала доски.</param>
    /// <param name="black">Чёрный ли камень.</param>
    /// <param name="radius">Радиус камня в пикселях.</param>
    /// <returns>Шейдер градиента; владелец обязан освободить его.</returns>
    /// <remarks>
    /// Блик не входит в градиент: в палитре он отдельный токен (<c>BlackHighlight</c>
    /// и <c>WhiteHighlight</c>), и рисуется поверх тела отдельным эллипсом.
    /// </remarks>
    private static SKShader CreateStoneShader(BoardPalette palette, bool black, float radius)
    {
        SKColor[] colors = black
            ? [palette.BlackCore, palette.BlackMid, palette.BlackEdge]
            : [palette.WhiteCore, palette.WhiteMid, palette.WhiteEdge];
        float[] positions = black
            ? [0f, BlackGradientMidStop, 1f]
            : [0f, WhiteGradientMidStop, 1f];
        var focus = new SKPoint(-radius * StoneFocusOffsetXRatio, -radius * StoneFocusOffsetYRatio);

        return SKShader.CreateRadialGradient(
            focus,
            radius * StoneGradientRadiusRatio,
            colors,
            positions,
            SKShaderTileMode.Clamp);
    }

    /// <summary>Рисует мягкую и основную тень под камнем.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="center">Центр камня.</param>
    /// <param name="radius">Радиус камня.</param>
    /// <param name="softShadow">Кисть внешнего полупрозрачного слоя тени.</param>
    /// <param name="shadow">Кисть основной тени.</param>
    private static void DrawStoneShadow(
        SKCanvas canvas,
        SKPoint center,
        float radius,
        SKPaint softShadow,
        SKPaint shadow)
    {
        canvas.DrawOval(
            ShadowRect(
                center,
                radius,
                StoneShadowSoftOffsetXRatio,
                StoneShadowSoftOffsetYRatio,
                StoneShadowSoftRadiusXRatio,
                StoneShadowSoftRadiusYRatio),
            softShadow);
        canvas.DrawOval(
            ShadowRect(
                center,
                radius,
                StoneShadowOffsetXRatio,
                StoneShadowOffsetYRatio,
                StoneShadowRadiusXRatio,
                StoneShadowRadiusYRatio),
            shadow);
    }

    /// <summary>Строит прямоугольник эллипса тени вокруг камня.</summary>
    /// <param name="center">Центр камня.</param>
    /// <param name="radius">Радиус камня.</param>
    /// <param name="offsetX">Смещение центра тени по горизонтали в долях радиуса.</param>
    /// <param name="offsetY">Смещение центра тени по вертикали в долях радиуса.</param>
    /// <param name="rx">Полуось по горизонтали в долях радиуса.</param>
    /// <param name="ry">Полуось по вертикали в долях радиуса.</param>
    /// <returns>Прямоугольник для рисования эллипса.</returns>
    private static SKRect ShadowRect(
        SKPoint center,
        float radius,
        float offsetX,
        float offsetY,
        float rx,
        float ry)
    {
        var cx = center.X + (radius * offsetX);
        var cy = center.Y + (radius * offsetY);
        var halfWidth = radius * rx;
        var halfHeight = radius * ry;

        return new SKRect(cx - halfWidth, cy - halfHeight, cx + halfWidth, cy + halfHeight);
    }

    /// <summary>Рисует камень в заданном центре.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="center">Центр камня.</param>
    /// <param name="radius">Радиус камня.</param>
    /// <param name="body">Кисть тела с градиентом.</param>
    /// <param name="rim">Кисть контура.</param>
    /// <param name="highlight">Кисть блика.</param>
    private static void DrawStone(
        SKCanvas canvas,
        SKPoint center,
        float radius,
        SKPaint body,
        SKPaint rim,
        SKPaint highlight)
    {
        canvas.Save();
        canvas.Translate(center.X, center.Y);
        DrawStoneAtOrigin(canvas, radius, body, rim, highlight);
        canvas.Restore();
    }

    /// <summary>Рисует камень в начале текущей локальной системы координат.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="radius">Радиус камня.</param>
    /// <param name="body">Кисть тела с градиентом.</param>
    /// <param name="rim">Кисть контура.</param>
    /// <param name="highlight">Кисть блика.</param>
    /// <remarks>
    /// Вынесено отдельно от <see cref="DrawStone"/>: анимация масштабирует холст вокруг центра
    /// камня, и тот же рисунок ложится на увеличенный или уменьшенный камень.
    /// </remarks>
    private static void DrawStoneAtOrigin(
        SKCanvas canvas,
        float radius,
        SKPaint body,
        SKPaint rim,
        SKPaint highlight)
    {
        canvas.DrawCircle(0f, 0f, radius, body);
        canvas.DrawCircle(0f, 0f, radius, rim);

        canvas.Save();
        canvas.Translate(-radius * StoneHighlightOffsetXRatio, -radius * StoneHighlightOffsetYRatio);
        canvas.RotateDegrees(StoneHighlightAngle);
        canvas.DrawOval(
            new SKRect(
                -radius * StoneHighlightRadiusXRatio,
                -radius * StoneHighlightRadiusYRatio,
                radius * StoneHighlightRadiusXRatio,
                radius * StoneHighlightRadiusYRatio),
            highlight);
        canvas.Restore();
    }

    /// <summary>Рисует кадр анимации: растущий камень и исчезающие снятые.</summary>
    /// <param name="canvas">Холст.</param>
    /// <param name="board">Позиция после хода.</param>
    /// <param name="geometry">Геометрия доски.</param>
    /// <param name="animation">Кадр анимации.</param>
    /// <param name="palette">Палитра материала доски.</param>
    /// <param name="resources">Кэшированные шейдеры и кисти камней.</param>
    private static void DrawAnimatedStones(
        SKCanvas canvas,
        Board board,
        BoardGeometry geometry,
        StoneAnimation animation,
        BoardPalette palette,
        RenderResources resources)
    {
        var radius = geometry.StoneRadius;

        if (animation.Appearing is { } point && board.At(point) != StoneColor.Empty)
        {
            var black = board.At(point) == StoneColor.Black;
            var center = geometry.Pixel(point);
            var scale = (float)animation.AppearanceScale;
            var alpha = animation.AppearanceAlpha;

            using var shadow = new SKPaint
            {
                Color = palette.StoneShadow.WithAlpha(
                    ScaleAlpha(palette.StoneShadow.Alpha, (float)alpha / byte.MaxValue)),
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            };
            var body = black ? resources.BlackBodyPaint : resources.WhiteBodyPaint;
            var rim = black ? resources.BlackRimPaint : resources.WhiteRimPaint;
            var highlight = black ? resources.BlackHighlightPaint : resources.WhiteHighlightPaint;
            using var layer = CreateAlphaLayer(alpha);

            if (alpha > 0)
            {
                canvas.DrawOval(
                    ShadowRect(
                        center,
                        radius * scale,
                        StoneShadowOffsetXRatio,
                        StoneShadowOffsetYRatio,
                        StoneShadowRadiusXRatio,
                        StoneShadowRadiusYRatio),
                    shadow);

                canvas.Save();
                canvas.Translate(center.X, center.Y);
                canvas.Scale(scale);
                DrawStoneLayer(canvas, radius, body, rim, highlight, layer);
                canvas.Restore();
            }
        }

        if (animation.Disappearing.Count == 0)
        {
            return;
        }

        var ghostBlack = animation.DisappearingColor == StoneColor.Black;
        var ghostAlpha = animation.DisappearanceAlpha;
        var ghostBody = ghostBlack ? resources.BlackBodyPaint : resources.WhiteBodyPaint;
        var ghostRim = ghostBlack ? resources.BlackRimPaint : resources.WhiteRimPaint;
        var ghostHighlight = ghostBlack ? resources.BlackHighlightPaint : resources.WhiteHighlightPaint;
        using var ghostLayer = CreateAlphaLayer(ghostAlpha);

        if (ghostAlpha > 0)
        {
            foreach (var ghostPoint in animation.Disappearing)
            {
                var center = geometry.Pixel(ghostPoint);

                canvas.Save();
                canvas.Translate(center.X, center.Y);
                DrawStoneLayer(canvas, radius, ghostBody, ghostRim, ghostHighlight, ghostLayer);
                canvas.Restore();
            }
        }
    }

    /// <summary>Создаёт кисть прозрачного слоя для кадра анимации.</summary>
    /// <param name="alpha">Прозрачность от 0 до 255.</param>
    /// <returns>Кисть слоя или <c>null</c>, если слой не нужен: камень полностью непрозрачен.</returns>
    private static SKPaint? CreateAlphaLayer(byte alpha) =>
        alpha is > 0 and < byte.MaxValue
            ? new SKPaint { Color = SKColors.White.WithAlpha(alpha) }
            : null;

    /// <summary>Рисует камень с общей прозрачностью кадра анимации.</summary>
    /// <param name="canvas">Холст Skia.</param>
    /// <param name="radius">Радиус камня.</param>
    /// <param name="body">Кисть тела с градиентом.</param>
    /// <param name="rim">Кисть контура.</param>
    /// <param name="highlight">Кисть блика.</param>
    /// <param name="layer">Кисть слоя прозрачности или <c>null</c>, если камень непрозрачен.</param>
    private static void DrawStoneLayer(
        SKCanvas canvas,
        float radius,
        SKPaint body,
        SKPaint rim,
        SKPaint highlight,
        SKPaint? layer)
    {
        if (layer is null)
        {
            DrawStoneAtOrigin(canvas, radius, body, rim, highlight);
            return;
        }

        // Слой с прозрачностью нужен только в кадре анимации: статические камни рисуются
        // напрямую, чтобы не платить за лишний слой на каждом кадре позиции. Кисть слоя
        // создаётся один раз на кадр анимации, а не на каждый исчезающий камень.
        canvas.SaveLayer(layer);
        DrawStoneAtOrigin(canvas, radius, body, rim, highlight);
        canvas.Restore();
    }

    /// <summary>Смешивает два цвета: доля 0 даёт первый, доля 1 — второй.</summary>
    /// <param name="first">Первый цвет.</param>
    /// <param name="second">Второй цвет.</param>
    /// <param name="amount">Доля второго цвета от 0 до 1.</param>
    /// <returns>Смешанный цвет.</returns>
    private static SKColor Blend(SKColor first, SKColor second, float amount)
    {
        var value = Math.Clamp(amount, 0f, 1f);

        return new SKColor(
            (byte)Math.Clamp((int)MathF.Round(first.Red + ((second.Red - first.Red) * value)), 0, 255),
            (byte)Math.Clamp((int)MathF.Round(first.Green + ((second.Green - first.Green) * value)), 0, 255),
            (byte)Math.Clamp((int)MathF.Round(first.Blue + ((second.Blue - first.Blue) * value)), 0, 255),
            (byte)Math.Clamp((int)MathF.Round(first.Alpha + ((second.Alpha - first.Alpha) * value)), 0, 255));
    }

    /// <summary>Умножает альфу цвета на долю.</summary>
    /// <param name="alpha">Исходная альфа от 0 до 255.</param>
    /// <param name="ratio">Множитель доли.</param>
    /// <returns>Новая альфа от 0 до 255.</returns>
    private static byte ScaleAlpha(byte alpha, float ratio) =>
        (byte)Math.Clamp((int)MathF.Round(alpha * ratio), 0, 255);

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

    /// <summary>Берёт набор кэшированных ресурсов и увеличивает счётчик его использований.</summary>
    /// <param name="palette">Палитра материала.</param>
    /// <param name="boardSize">Размер доски.</param>
    /// <param name="width">Ширина области рисования.</param>
    /// <param name="height">Высота области рисования.</param>
    /// <returns>Аренда набора; освобождается через <see cref="IDisposable.Dispose"/>.</returns>
    private static ResourceLease AcquireResources(
        BoardPalette palette,
        BoardSize boardSize,
        float width,
        float height)
    {
        var key = new RenderKey(palette, boardSize.Value, width, height);

        lock (ResourceCacheLock)
        {
            if (!ResourceCache.TryGetValue(key, out var resources))
            {
                while (ResourceCache.Count >= MaxCachedResourceSets && ResourceCacheOrder.Count > 0)
                {
                    var oldest = ResourceCacheOrder.Dequeue();

                    if (ResourceCache.Remove(oldest, out var evicted))
                    {
                        evicted.Evicted = true;

                        if (evicted.Leases == 0)
                        {
                            evicted.Dispose();
                        }
                    }
                }

                resources = new RenderResources(palette, boardSize, width, height);
                ResourceCache.Add(key, resources);
                ResourceCacheOrder.Enqueue(key);
            }

            resources.Leases++;
            return new ResourceLease(resources);
        }
    }

    /// <summary>Освобождает аренду набора ресурсов и при вытеснении освобождает сам набор.</summary>
    /// <param name="resources">Набор кэшированных ресурсов.</param>
    private static void ReleaseResources(RenderResources resources)
    {
        lock (ResourceCacheLock)
        {
            resources.Leases--;

            if (resources.Evicted && resources.Leases == 0)
            {
                resources.Dispose();
            }
        }
    }

    /// <summary>Аренда набора ресурсов на время одного вызова отрисовки.</summary>
    /// <remarks>
    /// При вытеснении набора из кэша нативные объекты не освобождаются, пока их использует
    /// текущий кадр: счётчик аренд снимает гонку при параллельной отрисовке в тестах.
    /// </remarks>
    private readonly struct ResourceLease : IDisposable
    {
        /// <summary>Создаёт аренду набора ресурсов.</summary>
        /// <param name="resources">Набор кэшированных ресурсов.</param>
        public ResourceLease(RenderResources resources)
        {
            Resources = resources;
        }

        /// <summary>Набор кэшированных шейдеров и кистей.</summary>
        public RenderResources Resources { get; }

        /// <inheritdoc />
        public void Dispose() => ReleaseResources(Resources);
    }

    /// <summary>Неизменяемые шейдеры, кисти и пути одного материала и размера.</summary>
    /// <remarks>
    /// Набор создаётся один раз на сочетание «палитра + размер доски + область рисования»
    /// и переиспользуется всеми вызовами <see cref="Draw"/>. Внутри нет <c>SKBitmap</c>,
    /// <c>SKSurface</c> и <c>BlurMaskFilter</c>; при вытеснении из кэша все нативные ресурсы
    /// освобождаются.
    /// </remarks>
    private sealed class RenderResources : IDisposable
    {
        /// <summary>Нативные ресурсы набора в порядке создания.</summary>
        private readonly List<IDisposable> _owned = [];

        /// <summary>Освобождён ли набор.</summary>
        private bool _disposed;

        /// <summary>Создаёт набор ресурсов для материала и размера.</summary>
        /// <param name="palette">Палитра материала.</param>
        /// <param name="boardSize">Размер доски.</param>
        /// <param name="width">Ширина области рисования.</param>
        /// <param name="height">Высота области рисования.</param>
        public RenderResources(BoardPalette palette, BoardSize boardSize, float width, float height)
        {
            var minSide = Math.Min(width, height);
            var field = FieldRect(width, height);
            var body = FrameBodyRect(width, height);
            var radius = BoardGeometry.Fit(boardSize, width, height).StoneRadius;

            // Поле: градиент, блик лака, виньетка, край и внутренняя фаска.
            var fieldShader = Track(SKShader.CreateLinearGradient(
                new SKPoint(field.Left, field.Top),
                new SKPoint(field.Right, field.Bottom),
                [palette.BoardLight, palette.Board, palette.BoardDark],
                [0f, 0.5f, 1f],
                SKShaderTileMode.Clamp));
            FieldPaint = Track(new SKPaint { Shader = fieldShader, IsAntialias = true, Style = SKPaintStyle.Fill });

            var sheenCenter = new SKPoint(
                field.Left + (field.Width * SurfaceSheenCenterXRatio),
                field.Top + (field.Height * SurfaceSheenCenterYRatio));
            var sheenRadius = Math.Max(field.Width * SurfaceSheenRadiusXRatio, field.Height * SurfaceSheenRadiusYRatio);
            var sheenShader = Track(SKShader.CreateRadialGradient(
                sheenCenter,
                sheenRadius,
                [palette.SurfaceLight, palette.SurfaceLight.WithAlpha(0)],
                [0f, SurfaceSheenStop],
                SKShaderTileMode.Clamp));
            SheenPaint = Track(new SKPaint { Shader = sheenShader, IsAntialias = true, Style = SKPaintStyle.Fill });

            var vignetteRadius = Math.Max(field.Width, field.Height) * VignetteRadiusRatio;
            var vignetteShader = Track(SKShader.CreateRadialGradient(
                new SKPoint(field.MidX, field.MidY),
                vignetteRadius,
                [palette.SurfaceDark.WithAlpha(0), palette.SurfaceDark],
                [VignetteInnerStop, 1f],
                SKShaderTileMode.Clamp));
            VignettePaint = Track(new SKPaint { Shader = vignetteShader, IsAntialias = true, Style = SKPaintStyle.Fill });

            FieldBorderPaint = Track(new SKPaint
            {
                Color = palette.FrameDark.WithAlpha(FieldBorderAlpha),
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(1f, minSide * FieldBorderWidthRatio)
            });

            // Рамка: средний тон смешивается, как в прототипе; фаски — светлая сверху-слева
            // и тёмная снизу-справа, внутренняя — по краю поля.
            var middle = Blend(palette.FrameLight, palette.FrameDark, FrameMiddleBlend);
            var frameShader = Track(SKShader.CreateLinearGradient(
                new SKPoint(body.Left, body.Top),
                new SKPoint(body.Right, body.Bottom),
                [palette.FrameLight, middle, palette.FrameDark],
                [0f, FrameMiddleBlend, 1f],
                SKShaderTileMode.Clamp));
            FramePaint = Track(new SKPaint { Shader = frameShader, IsAntialias = true, Style = SKPaintStyle.Fill });

            FrameShadowPaint = Track(new SKPaint
            {
                Color = new SKColor(0, 0, 0, BoardShadowAlpha),
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            });
            FrameShadowSoftPaint = Track(new SKPaint
            {
                Color = new SKColor(0, 0, 0, BoardShadowSoftAlpha),
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            });

            var bevelLight = Blend(palette.FrameLight, SKColors.White, FrameBevelLightBlend);
            var bevelDark = Blend(palette.FrameDark, SKColors.Black, FrameBevelDarkBlend);
            var bevelShader = Track(SKShader.CreateLinearGradient(
                new SKPoint(body.Left, body.Top),
                new SKPoint(body.Right, body.Bottom),
                [bevelLight, bevelDark],
                [0f, 1f],
                SKShaderTileMode.Clamp));
            FrameBevelPaint = Track(new SKPaint
            {
                Shader = bevelShader,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(1f, minSide * FrameBevelWidthRatio)
            });

            var innerBevelShader = Track(SKShader.CreateLinearGradient(
                new SKPoint(field.Left, field.Top),
                new SKPoint(field.Right, field.Bottom),
                [bevelLight.WithAlpha(FrameInnerBevelLightAlpha), bevelDark.WithAlpha(FrameInnerBevelDarkAlpha)],
                [0f, 1f],
                SKShaderTileMode.Clamp));
            InnerBevelPaint = Track(new SKPaint
            {
                Shader = innerBevelShader,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(1f, minSide * FrameInnerBevelWidthRatio)
            });

            // Сетка, звёздные точки и волокна.
            GridHighlightPaint = Track(new SKPaint
            {
                Color = palette.GridHighlight,
                StrokeWidth = GridHighlightWidth,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke
            });
            GridPaint = Track(new SKPaint
            {
                Color = palette.Grid,
                StrokeWidth = GridStrokeWidth,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke
            });
            StarPaint = Track(new SKPaint { Color = palette.Star, IsAntialias = true, Style = SKPaintStyle.Fill });
            StarHighlightPaint = Track(new SKPaint
            {
                Color = palette.GridHighlight,
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            });

            var grainPaths = new List<SKPath>(GrainLineCount);
            var grainPaints = new List<SKPaint>(GrainLineCount);

            if (field.Width > 0f && field.Height > 0f)
            {
                var step = field.Height / (GrainLineCount + 1f);
                var overhang = field.Width * GrainOverhangRatio;

                for (var index = 0; index < GrainLineCount; index++)
                {
                    var y = field.Top + (step * (index + 1)) + (step * ((index % 3) - 1) * 0.12f);
                    var amplitude = step * (0.35f + ((index % 4) * 0.12f));
                    var path = Track(new SKPath());

                    path.MoveTo(field.Left - overhang, y);
                    path.CubicTo(
                        field.Left + (field.Width * 0.22f),
                        y - amplitude,
                        field.Left + (field.Width * 0.38f),
                        y + amplitude,
                        field.Left + (field.Width * 0.60f),
                        y - (amplitude * 0.4f));
                    path.CubicTo(
                        field.Left + (field.Width * 0.78f),
                        y + (amplitude * 0.8f),
                        field.Left + (field.Width * 0.90f),
                        y + (amplitude * 0.2f),
                        field.Right + overhang,
                        y - (step * 0.1f));

                    grainPaths.Add(path);
                    grainPaints.Add(Track(new SKPaint
                    {
                        Color = palette.Grain,
                        IsAntialias = true,
                        Style = SKPaintStyle.Stroke,
                        StrokeCap = SKStrokeCap.Round,
                        StrokeWidth = Math.Max(
                            0.8f,
                            minSide * GrainStrokeWidthRatio * (1f + ((index % 3) * 0.35f)))
                    }));
                }
            }

            GrainPaths = [.. grainPaths];
            GrainPaints = [.. grainPaints];

            // Камни: шейдеры строятся один раз на размер камня, кисти неизменяемы.
            var blackShader = Track(CreateStoneShader(palette, black: true, radius));
            var whiteShader = Track(CreateStoneShader(palette, black: false, radius));
            BlackBodyPaint = Track(new SKPaint { Shader = blackShader, IsAntialias = true, Style = SKPaintStyle.Fill });
            WhiteBodyPaint = Track(new SKPaint { Shader = whiteShader, IsAntialias = true, Style = SKPaintStyle.Fill });
            BlackRimPaint = Track(new SKPaint
            {
                Color = palette.BlackRim,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = StoneOutlineWidth
            });
            WhiteRimPaint = Track(new SKPaint
            {
                Color = palette.WhiteOutline,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = StoneOutlineWidth
            });
            BlackHighlightPaint = Track(new SKPaint
            {
                Color = palette.BlackHighlight,
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            });
            WhiteHighlightPaint = Track(new SKPaint
            {
                Color = palette.WhiteHighlight,
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            });
            ShadowPaint = Track(new SKPaint
            {
                Color = palette.StoneShadow,
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            });
            SoftShadowPaint = Track(new SKPaint
            {
                Color = palette.StoneShadow.WithAlpha(
                    ScaleAlpha(palette.StoneShadow.Alpha, StoneShadowSoftAlphaRatio)),
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            });

            // Предпросмотр камня в руке: у чёрного на тёмном материале светлый контур.
            PreviewBlackPaint = Track(new SKPaint
            {
                Color = palette.BlackCore.WithAlpha(PreviewStoneAlpha),
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            });
            PreviewWhitePaint = Track(new SKPaint
            {
                Color = palette.WhiteCore.WithAlpha(PreviewStoneAlpha),
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            });
            PreviewBlackOutlinePaint = Track(new SKPaint
            {
                Color = palette.PreviewBlackOutline.WithAlpha(PreviewStoneAlpha),
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = PreviewStoneOutlineWidth
            });
            PreviewWhiteOutlinePaint = Track(new SKPaint
            {
                Color = palette.WhiteOutline.WithAlpha(PreviewStoneAlpha),
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = PreviewStoneOutlineWidth
            });
        }

        /// <summary>Сколько вызовов отрисовки сейчас использует набор.</summary>
        public int Leases { get; set; }

        /// <summary>Вытеснен ли набор из кэша и ждёт освобождения последней аренды.</summary>
        public bool Evicted { get; set; }

        /// <summary>Кисть поля с линейным градиентом.</summary>
        public SKPaint FieldPaint { get; }

        /// <summary>Кисть блика лака.</summary>
        public SKPaint SheenPaint { get; }

        /// <summary>Кисть виньетки.</summary>
        public SKPaint VignettePaint { get; }

        /// <summary>Кисть внутренней фаски поля.</summary>
        public SKPaint InnerBevelPaint { get; }

        /// <summary>Кисть тёмного края поля.</summary>
        public SKPaint FieldBorderPaint { get; }

        /// <summary>Кисть рамки с линейным градиентом.</summary>
        public SKPaint FramePaint { get; }

        /// <summary>Кисть фаски по внешнему краю рамки.</summary>
        public SKPaint FrameBevelPaint { get; }

        /// <summary>Кисть основного слоя тени корпуса.</summary>
        public SKPaint FrameShadowPaint { get; }

        /// <summary>Кисть мягкого слоя тени корпуса.</summary>
        public SKPaint FrameShadowSoftPaint { get; }

        /// <summary>Кисть линий сетки.</summary>
        public SKPaint GridPaint { get; }

        /// <summary>Кисть светлого канта сетки.</summary>
        public SKPaint GridHighlightPaint { get; }

        /// <summary>Кисть звёздных точек.</summary>
        public SKPaint StarPaint { get; }

        /// <summary>Кисть блика на звёздных точках.</summary>
        public SKPaint StarHighlightPaint { get; }

        /// <summary>Пути линий волокон.</summary>
        public SKPath[] GrainPaths { get; }

        /// <summary>Кисти линий волокон.</summary>
        public SKPaint[] GrainPaints { get; }

        /// <summary>Кисть тела чёрного камня.</summary>
        public SKPaint BlackBodyPaint { get; }

        /// <summary>Кисть тела белого камня.</summary>
        public SKPaint WhiteBodyPaint { get; }

        /// <summary>Кисть контура чёрного камня.</summary>
        public SKPaint BlackRimPaint { get; }

        /// <summary>Кисть контура белого камня.</summary>
        public SKPaint WhiteRimPaint { get; }

        /// <summary>Кисть блика чёрного камня.</summary>
        public SKPaint BlackHighlightPaint { get; }

        /// <summary>Кисть блика белого камня.</summary>
        public SKPaint WhiteHighlightPaint { get; }

        /// <summary>Кисть основной тени камня.</summary>
        public SKPaint ShadowPaint { get; }

        /// <summary>Кисть мягкой тени камня.</summary>
        public SKPaint SoftShadowPaint { get; }

        /// <summary>Кисть заливки чёрного камня в руке.</summary>
        public SKPaint PreviewBlackPaint { get; }

        /// <summary>Кисть заливки белого камня в руке.</summary>
        public SKPaint PreviewWhitePaint { get; }

        /// <summary>Кисть светлого контура чёрного камня в руке.</summary>
        public SKPaint PreviewBlackOutlinePaint { get; }

        /// <summary>Кисть контура белого камня в руке.</summary>
        public SKPaint PreviewWhiteOutlinePaint { get; }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            for (var index = _owned.Count - 1; index >= 0; index--)
            {
                _owned[index].Dispose();
            }

            _owned.Clear();
            GC.SuppressFinalize(this);
        }

        /// <summary>Запоминает нативный ресурс для освобождения вместе с набором.</summary>
        /// <typeparam name="T">Тип ресурса.</typeparam>
        /// <param name="resource">Созданный ресурс.</param>
        /// <returns>Тот же ресурс.</returns>
        private T Track<T>(T resource)
            where T : IDisposable
        {
            _owned.Add(resource);
            return resource;
        }
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Styling;
using Avalonia.Threading;
using GoEngine.App.Rendering;
using GoEngine.Core;
using AvaloniaPoint = Avalonia.Point;
using GoPoint = GoEngine.Core.Point;

namespace GoEngine.App.Controls;

/// <summary>Элемент управления, рисующий доску и принимающий ход перетаскиванием камня.</summary>
/// <remarks>
/// Рисование делегируется <see cref="BoardRenderer"/>, попадание указателя в точку считает
/// <see cref="BoardGeometry"/>. Правил здесь нет: доска сообщает точку событием
/// <see cref="MoveRequested"/> на отпускании указателя, а решает, можно ли туда ходить,
/// партия в <c>Core</c>.
/// </remarks>
public sealed class BoardControl : Control
{
    /// <summary>Свойство позиции: изменение перерисовывает доску.</summary>
    public static readonly StyledProperty<Board?> BoardProperty =
        AvaloniaProperty.Register<BoardControl, Board?>(nameof(Board));

    /// <summary>Свойство последнего хода: изменение перерисовывает доску.</summary>
    public static readonly StyledProperty<GoPoint?> LastMoveProperty =
        AvaloniaProperty.Register<BoardControl, GoPoint?>(nameof(LastMove));

    /// <summary>Свойство точки под курсором: изменение перерисовывает доску.</summary>
    public static readonly StyledProperty<GoPoint?> HoverPointProperty =
        AvaloniaProperty.Register<BoardControl, GoPoint?>(nameof(HoverPoint));

    /// <summary>Свойство курсора клавиатуры: изменение перерисовывает доску.</summary>
    /// <remarks>
    /// Отдельно от <see cref="HoverPoint"/>: подсветка наведения следует за мышью, а курсор
    /// клавиатуры живёт на точке, выбранной стрелками. Смешивать их нельзя — иначе при движении
    /// мыши пропадал бы маркер, которым игрок управляет с клавиатуры.
    /// </remarks>
    public static readonly StyledProperty<GoPoint?> CursorPointProperty =
        AvaloniaProperty.Register<BoardControl, GoPoint?>(nameof(CursorPoint));

    /// <summary>Свойство камня в руке: точка, куда он встанет при отпускании.</summary>
    public static readonly StyledProperty<GoPoint?> PreviewPointProperty =
        AvaloniaProperty.Register<BoardControl, GoPoint?>(nameof(PreviewPoint));

    /// <summary>Свойство цвета камня в руке: цвет стороны, которая сейчас ходит.</summary>
    public static readonly StyledProperty<StoneColor?> PreviewColorProperty =
        AvaloniaProperty.Register<BoardControl, StoneColor?>(nameof(PreviewColor));

    /// <summary>Свойство разметки территории: изменение перерисовывает доску.</summary>
    public static readonly StyledProperty<IReadOnlyList<StoneColor>?> TerritoryProperty =
        AvaloniaProperty.Register<BoardControl, IReadOnlyList<StoneColor>?>(nameof(Territory));

    /// <summary>Свойство пометки мёртвых камней: изменение перерисовывает доску.</summary>
    public static readonly StyledProperty<IReadOnlyList<GoPoint>?> DeadPointsProperty =
        AvaloniaProperty.Register<BoardControl, IReadOnlyList<GoPoint>?>(nameof(DeadPoints));

    /// <summary>Свойство точки подсказки: изменение перерисовывает доску.</summary>
    public static readonly StyledProperty<GoPoint?> HintPointProperty =
        AvaloniaProperty.Register<BoardControl, GoPoint?>(nameof(HintPoint));

    /// <summary>Камни формы: под ними рисуется неоновая подсветка.</summary>
    public static readonly StyledProperty<IReadOnlyList<GoPoint>?> ShapePointsProperty =
        AvaloniaProperty.Register<BoardControl, IReadOnlyList<GoPoint>?>(nameof(ShapePoints));

    /// <summary>Значки с номерами форм: показываются, когда форм больше одной.</summary>
    public static readonly StyledProperty<IReadOnlyList<ShapeBadge>?> ShapeBadgesProperty =
        AvaloniaProperty.Register<BoardControl, IReadOnlyList<ShapeBadge>?>(nameof(ShapeBadges));

    /// <summary>Хорошая ли форма: у плохой подсветка предупреждающего цвета.</summary>
    public static readonly StyledProperty<bool> ShapeIsGoodProperty =
        AvaloniaProperty.Register<BoardControl, bool>(nameof(ShapeIsGood), defaultValue: true);

    /// <summary>Свойство подсвеченных точек урока: изменение перерисовывает доску.</summary>
    public static readonly StyledProperty<IReadOnlyList<GoPoint>?> HighlightPointsProperty =
        AvaloniaProperty.Register<BoardControl, IReadOnlyList<GoPoint>?>(nameof(HighlightPoints));

    /// <summary>Свойство показа координат: выключенные подписи не перерисовываются.</summary>
    public static readonly StyledProperty<bool> ShowCoordinatesProperty =
        AvaloniaProperty.Register<BoardControl, bool>(nameof(ShowCoordinates), defaultValue: true);

    /// <summary>Свойство итога партии: по нему доска подсвечивается по краю.</summary>
    public static readonly StyledProperty<BoardOutcome> OutcomeProperty =
        AvaloniaProperty.Register<BoardControl, BoardOutcome>(nameof(Outcome));

    /// <summary>Свойство материала доски: изменение перерисовывает доску.</summary>
    /// <remarks>
    /// По умолчанию <see cref="BoardMaterial.Auto"/>: в светлой теме это тёплый кедр,
    /// в тёмной — обсидиан и нефрит. Явный выбор от темы не зависит.
    /// </remarks>
    public static readonly StyledProperty<BoardMaterial> MaterialProperty =
        AvaloniaProperty.Register<BoardControl, BoardMaterial>(nameof(Material), defaultValue: BoardMaterial.Auto);

    /// <summary>Свойства, которые доска рисует: изменение любого из них перерисовывает доску.</summary>
    /// <remarks>
    /// Список ведётся руками, поэтому свойство, добавленное в отрисовку и забытое здесь,
    /// оставляет на экране старый кадр. Так вышло с подсветкой форм: выбор чипа менял точки
    /// формы, а доска не перерисовывалась (регрессия 2026-11-06). Список сверяется тестом
    /// со всеми свойствами элемента — новое свойство без регистрации валит проверку.
    /// </remarks>
    internal static readonly IReadOnlyList<AvaloniaProperty> DrawingProperties =
    [
        BoardProperty,
        LastMoveProperty,
        HoverPointProperty,
        CursorPointProperty,
        PreviewPointProperty,
        PreviewColorProperty,
        TerritoryProperty,
        DeadPointsProperty,
        HintPointProperty,
        HighlightPointsProperty,
        ShowCoordinatesProperty,
        OutcomeProperty,
        MaterialProperty,
        ShapePointsProperty,
        ShapeIsGoodProperty,
        ShapeBadgesProperty
    ];

    static BoardControl()
    {
        // Вместо AffectsRender — свой обработчик на каждое рисуемое свойство. Он делает то же
        // (перерисовывает доску), но ещё и считает вызовы: без окна и Avalonia.Headless иначе
        // не проверить, что свойство действительно подписано, — а «свойство изменилось, а кадра
        // нет» и было регрессией выбора формы (D-116).
        foreach (var property in DrawingProperties)
        {
            property.Changed.AddClassHandler<BoardControl>(static (control, _) =>
            {
                control.InvalidateVisual();
                control.RenderRequests++;
            });
        }

        // Курсор клавиатуры принадлежит доске: при смене размера (настройки партии или загрузка
        // SGF меньшего размера) старая точка может оказаться вне новой позиции. Такой курсор
        // обязан исчезнуть до первого Enter, иначе ход уйдёт с координатой вне доски (находка ревью D1).
        BoardProperty.Changed.AddClassHandler<BoardControl>(static (control, _) =>
        {
            control.NormalizeCursor();
            control.CancelDrag();
        });

        // Цвет камня в руке пропадает, когда ход становится недоступен (пауза, итог, решённая
        // задача). Незавершённое перетаскивание обязано отмениться, иначе отпускание поднимет
        // скрытый ход в запрещённом состоянии (A7).
        PreviewColorProperty.Changed.AddClassHandler<BoardControl>(static (control, _) =>
        {
            if (control.PreviewColor is null)
            {
                control.CancelDrag();
            }
        });
    }

    /// <summary>Сколько раз изменение рисуемого свойства запросило перерисовку доски.</summary>
    internal int RenderRequests { get; private set; }

    private static readonly TimeProvider Clock = TimeProvider.System;

    private readonly DispatcherTimer _timer;

    private StoneAnimation _animation = StoneAnimation.None;
    private DateTimeOffset _lastFrame;
    private IPointer? _dragPointer;
    private TopLevel? _themeHost;

    /// <summary>Создаёт доску и запускает таймер кадров анимации.</summary>
    public BoardControl()
    {
        // Доска играбельна без мыши: Tab доводит фокус, стрелки двигают курсор,
        // Enter/Space ставят камень (D1, T-086).
        Focusable = true;
        IsTabStop = true;

        // Кадры двигает таймер: ход не блокирует интерфейс, доска просто перерисовывается.
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += OnAnimationTick;
    }

    /// <summary>Игрок отпустил камень на пустой точке доски (или подтвердил ход с клавиатуры).</summary>
    public event EventHandler<MoveRequestedEventArgs>? MoveRequested;

    /// <summary>Идёт ли сейчас анимация хода: признак для проверок вида без окна.</summary>
    internal bool HasActiveAnimation => _animation.IsActive;

    /// <summary>Запускает анимацию хода: появление камня и исчезновение снятых.</summary>
    /// <param name="appearing">Точка поставленного камня или <c>null</c>.</param>
    /// <param name="disappearing">Точки снятых камней.</param>
    /// <param name="disappearingColor">Цвет снятых камней.</param>
    public void Animate(GoPoint? appearing, IReadOnlyList<GoPoint> disappearing, StoneColor disappearingColor)
    {
        ArgumentNullException.ThrowIfNull(disappearing);

        _animation = new StoneAnimation(appearing, disappearing, disappearingColor, 0);

        if (!_animation.IsActive)
        {
            return;
        }

        _lastFrame = Clock.GetUtcNow();
        _timer.Start();
        InvalidateVisual();
    }

    /// <summary>Позиция, которую рисует элемент.</summary>
    public Board? Board
    {
        get => GetValue(BoardProperty);
        set => SetValue(BoardProperty, value);
    }

    /// <summary>Точка последнего хода или <c>null</c>, если ходов ещё не было.</summary>
    public GoPoint? LastMove
    {
        get => GetValue(LastMoveProperty);
        set => SetValue(LastMoveProperty, value);
    }

    /// <summary>Точка под курсором или <c>null</c>, если курсор вне доски.</summary>
    public GoPoint? HoverPoint
    {
        get => GetValue(HoverPointProperty);
        set => SetValue(HoverPointProperty, value);
    }

    /// <summary>Точка курсора клавиатуры или <c>null</c>, если курсор ещё не выбран.</summary>
    /// <remarks>
    /// Значение не участвует в правилах: Enter/Space только поднимают <see cref="MoveRequested"/>
    /// для этой точки, а легальность хода решают партия в <c>Core</c> и вид.
    /// </remarks>
    public GoPoint? CursorPoint
    {
        get => GetValue(CursorPointProperty);
        set => SetValue(CursorPointProperty, value);
    }

    /// <summary>Точка камня в руке при перетаскивании или <c>null</c>, если перетаскивания нет.</summary>
    public GoPoint? PreviewPoint
    {
        get => GetValue(PreviewPointProperty);
        set => SetValue(PreviewPointProperty, value);
    }

    /// <summary>Цвет камня в руке: цвет стороны, которая сейчас ходит, или <c>null</c>, если ход недоступен.</summary>
    /// <remarks>
    /// <c>null</c> — пауза, итог партии, решённая задача, объяснение урока или позиция вне вопроса:
    /// предпросмотра нет и перетаскивание не начинается (A6).
    /// </remarks>
    public StoneColor? PreviewColor
    {
        get => GetValue(PreviewColorProperty);
        set => SetValue(PreviewColorProperty, value);
    }

    /// <summary>Владение точками для показа территории или <c>null</c>, если её не показываем.</summary>
    public IReadOnlyList<StoneColor>? Territory
    {
        get => GetValue(TerritoryProperty);
        set => SetValue(TerritoryProperty, value);
    }

    /// <summary>Камни, помеченные мёртвыми при подсчёте, или <c>null</c>, если подсчёт не идёт.</summary>
    public IReadOnlyList<GoPoint>? DeadPoints
    {
        get => GetValue(DeadPointsProperty);
        set => SetValue(DeadPointsProperty, value);
    }

    /// <summary>Точка подсказки или <c>null</c>, если подсказки нет.</summary>
    /// <remarks>
    /// Маркер подсказки рисуется поверх позиции и не участвует в правилах: им пользуется
    /// режим задач, чтобы показать первый правильный ход.
    /// </remarks>
    public GoPoint? HintPoint
    {
        get => GetValue(HintPointProperty);
        set => SetValue(HintPointProperty, value);
    }

    /// <summary>Камни формы: под ними рисуется неоновая подсветка.</summary>
    public IReadOnlyList<GoPoint>? ShapePoints
    {
        get => GetValue(ShapePointsProperty);
        set => SetValue(ShapePointsProperty, value);
    }

    /// <summary>Хорошая ли форма: зелёная подсветка у хорошей, предупреждающая у плохой.</summary>
    public bool ShapeIsGood
    {
        get => GetValue(ShapeIsGoodProperty);
        set => SetValue(ShapeIsGoodProperty, value);
    }

    /// <summary>Значки с номерами форм: по одному на форму, когда форм несколько.</summary>
    public IReadOnlyList<ShapeBadge>? ShapeBadges
    {
        get => GetValue(ShapeBadgesProperty);
        set => SetValue(ShapeBadgesProperty, value);
    }

    /// <summary>Точки-подсказки вида: «смотри сюда».</summary>
    public IReadOnlyList<GoPoint>? HighlightPoints
    {
        get => GetValue(HighlightPointsProperty);
        set => SetValue(HighlightPointsProperty, value);
    }

    /// <summary>Рисовать ли подписи координат вокруг сетки.</summary>
    /// <remarks>
    /// По умолчанию включены, и игровой экран держит их включёнными во всех режимах:
    /// на Android в партии с ИИ и с другом разметка «то есть, то нет» пропадала из-за
    /// условного порога по размеру элемента. Кегль подписи отрисовка сама ограничивает
    /// снизу 8 DIP, поэтому подписи остаются различимыми и на 19×19 в телефоне.
    /// </remarks>
    public bool ShowCoordinates
    {
        get => GetValue(ShowCoordinatesProperty);
        set => SetValue(ShowCoordinatesProperty, value);
    }

    /// <summary>Итог партии глазами игрока: доска подсвечивается рамкой по краю.</summary>
    /// <remarks>
    /// На телефоне и в настольном окне рамка одного цвета: синий выигрыш, красный проигрыш,
    /// серый ничья. Решение принимает модель представления, элемент только передаёт его рендереру.
    /// </remarks>
    public BoardOutcome Outcome
    {
        get => GetValue(OutcomeProperty);
        set => SetValue(OutcomeProperty, value);
    }

    /// <summary>Материал доски: авто по теме интерфейса, тёплый кедр или обсидиан и нефрит.</summary>
    /// <remarks>
    /// <see cref="BoardMaterial.Auto"/> разрешается по фактической теме окна: светлая даёт
    /// тёплый кедр, тёмная — обсидиан и нефрит. Явный выбор от темы не зависит.
    /// </remarks>
    public BoardMaterial Material
    {
        get => GetValue(MaterialProperty);
        set => SetValue(MaterialProperty, value);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var board = Board;

        if (board is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        var frame = _animation.IsActive ? _animation : (StoneAnimation?)null;

        // Обрезка по своим границам обязательна: рисование идёт прямо на холсте Skia
        // (ICustomDrawOperation), а он не обрезан по границам элемента. Без неё заливка фона
        // доски закрывала бы соседние элементы — так доска закрашивала строку состояния
        // и фон мобильной раскладки.
        // Маркер курсора клавиатуры виден только у доски в фокусе: так игрок с клавиатуры
        // видит, куда придёт Enter, а после перехода по Tab на кнопку маркер не путает
        // с местом фокуса.
        var cursor = IsFocused ? CursorPoint : null;

        using (context.PushClip(new Rect(Bounds.Size)))
        {
            context.Custom(new BoardDrawOperation(
                board,
                new Rect(Bounds.Size),
                LastMove,
                HoverPoint,
                frame,
                Territory,
                DeadPoints,
                HintPoint,
                HighlightPoints,
                ShapePoints,
                ShapeIsGood,
                ShapeBadges,
                ShowCoordinates,
                Outcome,
                cursor,
                PreviewPoint,
                PreviewColor,
                Material,
                IsDarkTheme));
        }
    }

    /// <summary>Тёмная ли фактическая тема окна, в котором сейчас находится доска.</summary>
    /// <returns><c>true</c>, если тема окна тёмная.</returns>
    private bool IsDarkTheme =>
        TopLevel.GetTopLevel(this)?.ActualThemeVariant == ThemeVariant.Dark;

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnAttachedToVisualTree(e);

        // Тема может смениться на лету (настройки, системная тема): при авто материал обязан
        // последовать за ней сразу, иначе доска осталась бы в прежнем материале до следующего хода.
        DetachThemeHost();
        _themeHost = TopLevel.GetTopLevel(this);

        if (_themeHost is not null)
        {
            _themeHost.ActualThemeVariantChanged += OnActualThemeVariantChanged;
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnDetachedFromVisualTree(e);
        DetachThemeHost();
    }

    /// <summary>Отписывает доску от смены темы верхнего уровня.</summary>
    private void DetachThemeHost()
    {
        if (_themeHost is not null)
        {
            _themeHost.ActualThemeVariantChanged -= OnActualThemeVariantChanged;
            _themeHost = null;
        }
    }

    /// <summary>Перерисовывает доску при смене фактической темы окна.</summary>
    /// <param name="sender">Верхний уровень, чья тема изменилась.</param>
    /// <param name="e">Аргументы события.</param>
    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        InvalidateVisual();
        RenderRequests++;
    }

    /// <summary>Продвигает кадр анимации.</summary>
    /// <param name="sender">Таймер кадров.</param>
    /// <param name="e">Событие таймера.</param>
    private void OnAnimationTick(object? sender, EventArgs e)
    {
        var now = Clock.GetUtcNow();

        _animation = _animation.Advance((now - _lastFrame).TotalSeconds);
        _lastFrame = now;

        if (!_animation.IsActive)
        {
            _timer.Stop();
        }

        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnGotFocus(GotFocusEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnGotFocus(e);

        // Курсор клавиатуры встаёт в центр доски, если его ещё не выбирали или он устарел
        // после смены размера доски: игрок с клавиатуры сразу видит, куда попадёт Enter,
        // и не ждёт первого нажатия стрелки. Приход фокуса мышью курсор не показывает —
        // это был бы лишний маркер поверх наведения.
        if (e.NavigationMethod != NavigationMethod.Pointer && Board is { } board)
        {
            EnsureCursor(board);
        }

        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnLostFocus(RoutedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnLostFocus(e);

        // Маркер рисуется только у доски в фокусе; без перерисовки он оставался бы на экране
        // после перехода по Tab на кнопку и путал бы место фокуса.
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnKeyDown(e);

        if (e.Handled || Board is not { } board)
        {
            return;
        }

        // Стрелки двигают курсор и с Shift/Alt: для игрока с клавиатуры это то же перемещение,
        // а сочетание с модификатором не должно молча теряться. Enter и Space с модификатором
        // не перехватываем — такие сочетания могут быть чужими командами оболочки.
        switch (e.Key)
        {
            case Key.Left:
                MoveCursor(board, -1, 0);
                e.Handled = true;
                break;

            case Key.Right:
                MoveCursor(board, 1, 0);
                e.Handled = true;
                break;

            case Key.Up:
                MoveCursor(board, 0, -1);
                e.Handled = true;
                break;

            case Key.Down:
                MoveCursor(board, 0, 1);
                e.Handled = true;
                break;

            case Key.Enter:
            case Key.Space:
                if (e.KeyModifiers == KeyModifiers.None)
                {
                    RequestCursorMove(board);
                    e.Handled = true;
                }

                break;
        }

        // Остальные клавиши не трогаем: Tab уходит к следующему элементу, Esc — к оболочке.
        // Проглоченная здесь клавиша сломала бы переход по Tab и закрытие слоёв.
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnPointerPressed(e);

        // ЛКМ и касание «берут камень»: ход засчитывается только на отпускании (как в жизни).
        // Правая и средняя кнопки ход не делают (D-084), а второй палец во время перетаскивания
        // игнорируется, иначе два захвата указателя спорили бы за один камень.
        if (_dragPointer is not null)
        {
            return;
        }

        if (e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        // Без цвета камня в руке перетаскивание не начинается: предпросмотра не видно,
        // а отпускание стало бы скрытым ходом в запрещённом состоянии (A6).
        if (PreviewColor is null)
        {
            return;
        }

        if (Board is not { } board
            || PointAt(e.GetPosition(this)) is not { } point
            || !board.IsEmpty(point))
        {
            return;
        }

        _dragPointer = e.Pointer;
        SetCurrentValue(PreviewPointProperty, point);
        SetCurrentValue(HoverPointProperty, null);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnPointerMoved(e);

        if (ReferenceEquals(_dragPointer, e.Pointer))
        {
            UpdatePreview(e.GetPosition(this));
            e.Handled = true;
            return;
        }

        if (_dragPointer is not null)
        {
            return;
        }

        UpdateHover(e.GetPosition(this));
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnPointerReleased(e);

        if (!ReferenceEquals(_dragPointer, e.Pointer))
        {
            return;
        }

        // Цвет мог пропасть между нажатием и отпусканием: ход недоступен, перетаскивание
        // отменяется без запроса хода (A7).
        if (PreviewColor is null)
        {
            CancelDrag();
            return;
        }

        // Отпускание чужой кнопки (правой или средней) при удерживаемой левой — не конец
        // перетаскивания: камень остаётся в руке и встаёт только на отпускании ЛКМ (A2).
        if (e.Pointer.Type == PointerType.Mouse
            && e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonReleased)
        {
            return;
        }

        var position = e.GetPosition(this);
        var release = EmptyPointNear(position);

        _dragPointer = null;
        e.Pointer.Capture(null);
        SetCurrentValue(PreviewPointProperty, null);
        e.Handled = true;

        if (e.Pointer.Type != PointerType.Touch)
        {
            UpdateHover(position);
        }

        if (release is { } point)
        {
            MoveRequested?.Invoke(this, new MoveRequestedEventArgs(point));
        }
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnPointerCaptureLost(e);

        // Захват может пропасть и без отпускания: системный жест, прокрутка, уход приложения.
        // Это отмена, а не ход: камень возвращается «в руку», позиция не меняется. Чужой
        // указатель (второй палец) захват не терял, поэтому проверяется свой указатель по ссылке.
        if (ReferenceEquals(_dragPointer, e.Pointer))
        {
            CancelDrag();
        }
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnPointerExited(e);

        SetCurrentValue(HoverPointProperty, null);

        if (ReferenceEquals(_dragPointer, e.Pointer))
        {
            SetCurrentValue(PreviewPointProperty, null);
        }
    }

    /// <summary>Отменяет перетаскивание без хода: убирает камень в руке, снимает захват и забывает указатель.</summary>
    private void CancelDrag()
    {
        var pointer = _dragPointer;
        _dragPointer = null;
        pointer?.Capture(null);
        SetCurrentValue(PreviewPointProperty, null);
    }

    /// <summary>Обновляет наведение на пустую точку под указателем.</summary>
    /// <param name="position">Координаты указателя внутри элемента.</param>
    private void UpdateHover(AvaloniaPoint position)
    {
        var point = PointAt(position);
        var hover = point is { } candidate && Board?.IsEmpty(candidate) == true ? candidate : (GoPoint?)null;

        if (hover != HoverPoint)
        {
            SetCurrentValue(HoverPointProperty, hover);
        }
    }

    /// <summary>Переводит камень в руке на ближайшую пустую точку под указателем.</summary>
    /// <param name="position">Координаты указателя внутри элемента.</param>
    private void UpdatePreview(AvaloniaPoint position)
    {
        var preview = EmptyPointNear(position);

        if (preview != PreviewPoint)
        {
            SetCurrentValue(PreviewPointProperty, preview);
        }
    }

    /// <summary>Возвращает пустую точку под указателем или <c>null</c>, если её нет.</summary>
    /// <param name="position">Координаты указателя внутри элемента.</param>
    /// <returns>Ближайшая пустая точка доски в границах сетки или <c>null</c>.</returns>
    /// <remarks>
    /// В отличие от нажатия, перетаскивание не требует допуска тапа: камень следует за пальцем
    /// и в зазоре между зонами тапа, но за пределами сетки с половиной клетки (в поле вокруг неё),
    /// за пределами элемента и над занятой точкой он пропадает. Поле вокруг сетки — пространство
    /// подписей координат, и отпускание там отменяет ход (A5).
    /// </remarks>
    private GoPoint? EmptyPointNear(AvaloniaPoint position)
    {
        var board = Board;

        if (board is null || Bounds.Width <= 0 || Bounds.Height <= 0
            || position.X < 0 || position.Y < 0 || position.X > Bounds.Width || position.Y > Bounds.Height)
        {
            return null;
        }

        var geometry = BoardGeometry.Fit(board.Size, (float)Bounds.Width, (float)Bounds.Height);
        var half = geometry.Cell / 2f;
        var firstX = geometry.CenterX(0);
        var firstY = geometry.CenterY(0);
        var lastX = geometry.CenterX(board.Size.Value - 1);
        var lastY = geometry.CenterY(board.Size.Value - 1);

        if (position.X < firstX - half || position.Y < firstY - half
            || position.X > lastX + half || position.Y > lastY + half)
        {
            return null;
        }

        var point = geometry.NearestPoint((float)position.X, (float)position.Y);

        return board.IsEmpty(point) ? point : null;
    }

    /// <summary>Точка в центре доски: с неё начинается курсор клавиатуры.</summary>
    /// <param name="board">Текущая позиция.</param>
    /// <returns>Центральная точка доски.</returns>
    private static GoPoint CenterPoint(Board board)
    {
        var middle = (byte)(board.Size.Value / 2);

        return new GoPoint(middle, middle);
    }

    /// <summary>Проверяет, что точка принадлежит текущей доске.</summary>
    /// <param name="board">Текущая позиция.</param>
    /// <param name="point">Проверяемая точка.</param>
    /// <returns><c>true</c>, если точка внутри доски.</returns>
    private static bool IsValidPoint(Board board, GoPoint point) =>
        point.X < board.Size.Value && point.Y < board.Size.Value;

    /// <summary>Возвращает курсор, действительный для текущей доски.</summary>
    /// <param name="board">Текущая позиция.</param>
    /// <returns>Сохранённый курсор, если он внутри доски, иначе центр доски.</returns>
    /// <remarks>
    /// Одна точка правды для стрелок и Enter: после смены размера доски старая координата
    /// не должна ни уводить ход за границу, ни давать исключение при подписи координаты.
    /// </remarks>
    private GoPoint CursorFor(Board board) =>
        CursorPoint is { } cursor && IsValidPoint(board, cursor) ? cursor : CenterPoint(board);

    /// <summary>Приводит курсор к текущей доске после её смены.</summary>
    /// <remarks>
    /// Доска может смениться с 19×19 на 9×9 при применении настроек или загрузке SGF: курсор
    /// из старого угла становится недействительным. Тогда он сбрасывается в центр новой доски;
    /// при отсутствии доски очищается. Смена курсора сама запросит перерисовку и обновит
    /// состояние для диктора в виде.
    /// </remarks>
    private void NormalizeCursor()
    {
        if (Board is not { } board)
        {
            SetCurrentValue(CursorPointProperty, null);
            return;
        }

        if (CursorPoint is { } cursor && !IsValidPoint(board, cursor))
        {
            SetCurrentValue(CursorPointProperty, CenterPoint(board));
        }
    }

    /// <summary>Гарантирует, что курсор выбран и находится внутри доски.</summary>
    /// <param name="board">Текущая позиция.</param>
    private void EnsureCursor(Board board)
    {
        if (CursorPoint is not { } cursor || !IsValidPoint(board, cursor))
        {
            SetCurrentValue(CursorPointProperty, CenterPoint(board));
        }
    }

    /// <summary>Сдвигает курсор клавиатуры на шаг, не выпуская его за край доски.</summary>
    /// <param name="board">Текущая позиция.</param>
    /// <param name="dx">Смещение по столбцу.</param>
    /// <param name="dy">Смещение по строке.</param>
    private void MoveCursor(Board board, int dx, int dy)
    {
        var current = CursorFor(board);
        var last = board.Size.Value - 1;
        var column = Math.Clamp(current.X + dx, 0, last);
        var line = Math.Clamp(current.Y + dy, 0, last);

        SetCurrentValue(CursorPointProperty, new GoPoint((byte)column, (byte)line));
    }

    /// <summary>Поднимает <see cref="MoveRequested"/> для точки курсора клавиатуры.</summary>
    /// <param name="board">Текущая позиция.</param>
    /// <remarks>
    /// Правил здесь нет: даже занятая точка уходит в партию, и она отвечает отказом —
    /// так же, как щелчок мышью. Точка всегда берётся действительной для доски.
    /// </remarks>
    private void RequestCursorMove(Board board)
    {
        var point = CursorFor(board);

        SetCurrentValue(CursorPointProperty, point);
        MoveRequested?.Invoke(this, new MoveRequestedEventArgs(point));
    }

    /// <summary>Переводит пиксельные координаты окна в точку доски.</summary>
    /// <param name="position">Координаты указателя внутри элемента.</param>
    /// <returns>Точка доски или <c>null</c>, если указатель вне пересечений линий.</returns>
    private GoPoint? PointAt(AvaloniaPoint position)
    {
        var board = Board;

        if (board is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return null;
        }

        var geometry = BoardGeometry.Fit(board.Size, (float)Bounds.Width, (float)Bounds.Height);

        return geometry.PointAt((float)position.X, (float)position.Y);
    }
}

/// <summary>Операция рисования доски прямо на холсте Skia.</summary>
/// <remarks>
/// Прямой доступ к Skia даёт предсказуемую скорость на сотнях камней (D-001).
/// Если хост-платформа не предоставляет Skia, рисование просто пропускается.
/// </remarks>
internal sealed class BoardDrawOperation : ICustomDrawOperation
{
    private readonly Board _board;
    private readonly GoPoint? _lastMove;
    private readonly GoPoint? _hover;
    private readonly StoneAnimation? _animation;
    private readonly IReadOnlyList<StoneColor>? _territory;
    private readonly IReadOnlyList<GoPoint>? _deadPoints;
    private readonly GoPoint? _hint;
    private readonly IReadOnlyList<GoPoint>? _highlights;
    private readonly IReadOnlyList<GoPoint>? _shape;
    private readonly bool _shapeIsGood;
    private readonly IReadOnlyList<ShapeBadge>? _shapeBadges;
    private readonly bool _showCoordinates;
    private readonly BoardOutcome _outcome;
    private readonly GoPoint? _cursor;
    private readonly GoPoint? _preview;
    private readonly StoneColor? _previewColor;
    private readonly BoardMaterial _material;
    private readonly bool _isDarkTheme;

    internal BoardDrawOperation(
        Board board,
        Rect bounds,
        GoPoint? lastMove,
        GoPoint? hover,
        StoneAnimation? animation,
        IReadOnlyList<StoneColor>? territory,
        IReadOnlyList<GoPoint>? deadPoints,
        GoPoint? hint,
        IReadOnlyList<GoPoint>? highlights,
        IReadOnlyList<GoPoint>? shape,
        bool shapeIsGood,
        IReadOnlyList<ShapeBadge>? shapeBadges,
        bool showCoordinates,
        BoardOutcome outcome,
        GoPoint? cursor,
        GoPoint? preview,
        StoneColor? previewColor,
        BoardMaterial material,
        bool isDarkTheme)
    {
        _board = board;
        _lastMove = lastMove;
        _hover = hover;
        _animation = animation;
        _territory = territory;
        _deadPoints = deadPoints;
        _hint = hint;
        _highlights = highlights;
        _shape = shape;
        _shapeIsGood = shapeIsGood;
        _shapeBadges = shapeBadges;
        _showCoordinates = showCoordinates;
        _outcome = outcome;
        _cursor = cursor;
        _preview = preview;
        _previewColor = previewColor;
        _material = material;
        _isDarkTheme = isDarkTheme;
        Bounds = bounds;
    }

    /// <inheritdoc />
    public Rect Bounds { get; }

    /// <inheritdoc />
    public bool HitTest(AvaloniaPoint p) => Bounds.Contains(p);

    /// <inheritdoc />
    public bool Equals(ICustomDrawOperation? other) => false;

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <inheritdoc />
    public void Render(ImmediateDrawingContext context)
    {
        if (context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) is not ISkiaSharpApiLeaseFeature lease)
        {
            return;
        }

        using var api = lease.Lease();

        BoardRenderer.Draw(
            api.SkCanvas,
            _board,
            (float)Bounds.Width,
            (float)Bounds.Height,
            _lastMove,
            _hover,
            _animation,
            _territory,
            _deadPoints,
            _hint,
            _highlights,
            _shape,
            _shapeIsGood,
            _shapeBadges,
            _showCoordinates,
            _outcome,
            _cursor,
            _preview,
            _previewColor,
            material: _material,
            darkTheme: _isDarkTheme);
    }
}

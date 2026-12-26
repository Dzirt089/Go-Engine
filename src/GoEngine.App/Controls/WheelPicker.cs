using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace GoEngine.App.Controls;

/// <summary>Колесо выбора уровня: пять видимых строк по 48 DIP с выбранной строкой в центре.</summary>
/// <remarks>
/// <para>
/// Контрол лёгкий: строки — обычные <see cref="Border"/> с подписью, переставляются по вертикали
/// при прокрутке, а не рисуются заново на каждый сдвиг. Вложенного <see cref="ScrollViewer"/> нет:
/// внешняя прокрутка страницы остаётся у родителя, а колесо забирает только жесты внутри своих
/// пяти строк. Порог 8 DIP отличает щелчок по строке от перетаскивания.
/// </para>
/// <para>
/// Выбор хранится в <see cref="SelectedIndex"/> с двусторонней привязкой по умолчанию, поэтому
/// вид не знает, что именно перечислено в колесе. Доводка после перетаскивания мгновенная:
/// выбранная строка встаёт точно в центр без таймеров и <c>Stopwatch</c>.
/// </para>
/// </remarks>
public sealed class WheelPicker : Panel
{
    /// <summary>Высота одной строки колеса в DIP.</summary>
    public const double RowHeight = 48;

    /// <summary>Число одновременно видимых строк колеса.</summary>
    public const int VisibleRows = 5;

    /// <summary>Подписи строк, которые показывает колесо.</summary>
    public static readonly StyledProperty<IReadOnlyList<string>?> ItemsProperty =
        AvaloniaProperty.Register<WheelPicker, IReadOnlyList<string>?>(nameof(Items));

    /// <summary>Номер выбранной строки, начиная с нуля; привязка по умолчанию двусторонняя.</summary>
    public static readonly StyledProperty<int> SelectedIndexProperty =
        AvaloniaProperty.Register<WheelPicker, int>(
            nameof(SelectedIndex),
            defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Высота колеса: пять строк по 48 DIP.</summary>
    private const double DesiredHeight = VisibleRows * RowHeight;

    /// <summary>Число строк в разметке колеса: пять видимых и по одной запасной сверху и снизу.</summary>
    private const int RowSlots = 7;

    /// <summary>Слот, соответствующий базовой строке (полу целой позиции прокрутки).</summary>
    private const int BaseSlotOffset = 3;

    /// <summary>Порог, отделяющий щелчок по строке от перетаскивания, в DIP.</summary>
    private const double DragThreshold = 8;

    /// <summary>Боковой отступ строки от рамки колеса.</summary>
    private const double RowInset = 4;

    /// <summary>Имя колеса для экранного диктора.</summary>
    private const string AutomationName = "Уровень соперника";

    /// <summary>Подсказка по изменению значения для экранного диктора.</summary>
    private const string AutomationHelpText = "Свайп вверх или вниз, стрелки, Home и End меняют уровень.";

    /// <summary>Состояние выбранной строки для экранного диктора.</summary>
    private const string SelectedStatus = "выбрано";

    /// <summary>Состояние остальных строк для экранного диктора.</summary>
    private const string NotSelectedStatus = "не выбрано";

    private readonly Border _frame;
    private readonly Border _focusRing;
    private readonly Border[] _rows = new Border[RowSlots];
    private readonly TextBlock[] _rowTexts = new TextBlock[RowSlots];
    private readonly int[] _rowItemIndex = new int[RowSlots];
    private readonly double[] _rowTops = new double[RowSlots];

    private IReadOnlyList<string> _items = [];
    private double _position;
    private bool _pressed;
    private bool _dragging;
    private Point _pressPoint;
    private double _pressPosition;
    private bool _scrollGestureActive;
    private double _scrollStartPosition;
    private double _scrollDelta;

    /// <summary>Создаёт колесо с семью строками разметки и рамкой фокуса.</summary>
    public WheelPicker()
    {
        Focusable = true;
        IsTabStop = true;
        ClipToBounds = true;
        Height = DesiredHeight;
        MinHeight = DesiredHeight;
        Background = Brushes.Transparent;

        Array.Fill(_rowItemIndex, -1);
        AutomationProperties.SetName(this, AutomationName);
        AutomationProperties.SetHelpText(this, AutomationHelpText);

        _frame = new Border { IsHitTestVisible = false };
        _frame.Classes.Add("wheel-frame");
        Children.Add(_frame);

        for (var slot = 0; slot < RowSlots; slot++)
        {
            var text = new TextBlock
            {
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
            text.Classes.Add("wheel-row-text");

            var row = new Border
            {
                IsHitTestVisible = false,
                Child = text
            };
            row.Classes.Add("wheel-row");

            _rows[slot] = row;
            _rowTexts[slot] = text;
            Children.Add(row);
        }

        _focusRing = new Border { IsHitTestVisible = false, IsVisible = false };
        _focusRing.Classes.Add("wheel-focus");
        Children.Add(_focusRing);

        // Внутри ScrollViewer его ScrollContentPresenter тоже вешает ScrollGestureRecognizer:
        // без собственного распознавателя touch-драг забирает страница, а колесо остаётся
        // на месте. Свой recognizer поднимает ScrollGestureEvent на колесе, обработчик
        // помечает событие обработанным — родительский презентер его уже не прокручивает.
        GestureRecognizers.Add(new ScrollGestureRecognizer
        {
            CanHorizontallyScroll = false,
            CanVerticallyScroll = true,
            IsScrollInertiaEnabled = false,
            ScrollStartDistance = (int)DragThreshold
        });
        AddHandler(Gestures.ScrollGestureEvent, OnScrollGesture);
        AddHandler(Gestures.ScrollGestureEndedEvent, OnScrollGestureEnded);

        UpdateRows();
    }

    /// <summary>Подписи строк, которые показывает колесо.</summary>
    public IReadOnlyList<string>? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <summary>Номер выбранной строки, начиная с нуля.</summary>
    public int SelectedIndex
    {
        get => GetValue(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new WheelPickerAutomationPeer(this);

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);

        base.OnPropertyChanged(change);

        if (change.Property == ItemsProperty)
        {
            _items = Items ?? [];
            Array.Fill(_rowItemIndex, -1);
            _position = _items.Count == 0 ? 0 : Math.Clamp(SelectedIndex, 0, _items.Count - 1);
            UpdateRows();
        }
        else if (change.Property == SelectedIndexProperty)
        {
            if (!_dragging)
            {
                _position = _items.Count == 0 ? 0 : Math.Clamp(SelectedIndex, 0, _items.Count - 1);
            }

            UpdateRows();
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 320 : availableSize.Width;
        var rowWidth = Math.Max(0, width - (RowInset * 2));

        _frame.Measure(new Size(width, DesiredHeight));
        _focusRing.Measure(new Size(width, DesiredHeight));

        for (var slot = 0; slot < RowSlots; slot++)
        {
            _rows[slot].Measure(new Size(rowWidth, RowHeight));
        }

        return new Size(width, DesiredHeight);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = finalSize.Width;
        var height = finalSize.Height > 0 ? finalSize.Height : DesiredHeight;
        var rowWidth = Math.Max(0, width - (RowInset * 2));

        _frame.Arrange(new Rect(0, 0, width, height));

        for (var slot = 0; slot < RowSlots; slot++)
        {
            if (_rows[slot].IsVisible)
            {
                _rows[slot].Arrange(new Rect(RowInset, _rowTops[slot], rowWidth, RowHeight));
            }
        }

        _focusRing.Arrange(new Rect(0, 0, width, height));

        return finalSize;
    }

    /// <inheritdoc />
    protected override void OnGotFocus(GotFocusEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnGotFocus(e);

        // Рамка фокуса нужна клавиатуре и диктору; после тапа пальцем она выглядела бы
        // залипшей и спорила с рамкой выбранной строки.
        var keyboard = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
        _focusRing.IsVisible = keyboard;
        _focusRing.Classes.Set("visible", keyboard);
    }

    /// <inheritdoc />
    protected override void OnLostFocus(RoutedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnLostFocus(e);
        _focusRing.IsVisible = false;
        _focusRing.Classes.Set("visible", false);
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnPointerPressed(e);

        if (e.Handled || _items.Count == 0)
        {
            return;
        }

        var point = e.GetCurrentPoint(this);

        if (point.Properties.IsRightButtonPressed)
        {
            return;
        }

        if (e.Pointer.Type == PointerType.Mouse && !point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus(NavigationMethod.Pointer);
        _pressed = true;
        _dragging = false;
        _scrollGestureActive = false;
        _scrollDelta = 0;
        _pressPoint = point.Position;
        _pressPosition = _position;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    /// <summary>Ведёт колесо по вертикальной прокрутке, которую распознал его touch-жест.</summary>
    private void OnScrollGesture(object? sender, ScrollGestureEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!_pressed || _items.Count == 0)
        {
            return;
        }

        if (!_scrollGestureActive)
        {
            _scrollGestureActive = true;
            _dragging = true;
            // Отсчёт от позиции нажатия, а не от _position: PointerMoved мог успеть
            // сдвинуть её до порога распознавателя, и полный delta жеста сложился бы дважды.
            _scrollStartPosition = _pressPosition;
            _scrollDelta = 0;
        }

        _scrollDelta += e.Delta.Y;
        var count = _items.Count;
        _position = Math.Clamp(_scrollStartPosition + (_scrollDelta / RowHeight), 0, count - 1);
        var nearest = Math.Clamp((int)Math.Round(_position, MidpointRounding.AwayFromZero), 0, count - 1);

        if (SelectedIndex != nearest)
        {
            SelectedIndex = nearest;
        }

        UpdateRows();
        e.Handled = true;
    }

    /// <summary>Доводит колесо до ближайшей строки после окончания touch-жеста.</summary>
    private void OnScrollGestureEnded(object? sender, ScrollGestureEndedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (_scrollGestureActive)
        {
            FinishScrollGesture();
            e.Handled = true;
        }
    }

    /// <summary>Завершает touch-драг колеса и фиксирует ближайшую строку в центре.</summary>
    private void FinishScrollGesture()
    {
        _scrollGestureActive = false;
        _pressed = false;
        _dragging = false;

        var count = _items.Count;

        if (count > 0)
        {
            var nearest = Math.Clamp((int)Math.Round(_position, MidpointRounding.AwayFromZero), 0, count - 1);
            _position = nearest;

            if (SelectedIndex != nearest)
            {
                SelectedIndex = nearest;
            }

            UpdateRows();
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnPointerMoved(e);

        if (!_pressed)
        {
            return;
        }

        if (_scrollGestureActive)
        {
            // Touch-драг уже ведёт ScrollGestureRecognizer: второй расчёт по PointerMoved
            // удвоил бы сдвиг и уводил колесо на несколько ступеней за один свайп.
            e.Handled = true;
            return;
        }

        var delta = e.GetCurrentPoint(this).Position.Y - _pressPoint.Y;

        if (!_dragging)
        {
            if (Math.Abs(delta) < DragThreshold)
            {
                e.Handled = true;
                return;
            }

            _dragging = true;
        }

        var count = _items.Count;

        if (count == 0)
        {
            return;
        }

        var position = Math.Clamp(_pressPosition - (delta / RowHeight), 0, count - 1);
        _position = position;

        var nearest = Math.Clamp((int)Math.Round(position, MidpointRounding.AwayFromZero), 0, count - 1);

        if (SelectedIndex != nearest)
        {
            SelectedIndex = nearest;
        }

        UpdateRows();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnPointerReleased(e);

        if (!_pressed)
        {
            return;
        }

        if (_scrollGestureActive)
        {
            FinishScrollGesture();
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        _pressed = false;
        e.Pointer.Capture(null);

        var count = _items.Count;

        if (count > 0)
        {
            var nearest = _dragging
                ? Math.Clamp((int)Math.Round(_position, MidpointRounding.AwayFromZero), 0, count - 1)
                : TapIndex(e.GetCurrentPoint(this).Position, count);

            _dragging = false;
            _position = nearest;

            if (SelectedIndex != nearest)
            {
                SelectedIndex = nearest;
            }

            UpdateRows();
        }
        else
        {
            _dragging = false;
        }

        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnPointerCaptureLost(e);

        // При старте touch-драга ScrollGestureRecognizer забирает указатель и присылает
        // PointerCaptureLost раньше первого ScrollGestureEvent. Не сбрасываем нажатие и
        // позицию здесь: иначе колесо отскакивает до ближайшей строки и игнорирует
        // последующие события жеста. Жест завершается по ScrollGestureEnded/Released.
        if (!_pressed)
        {
            return;
        }

        // При старте touch-драга ScrollGestureRecognizer забирает указатель и присылает
        // PointerCaptureLost раньше первого ScrollGestureEvent. Не сбрасываем здесь
        // _pressed: иначе OnScrollGesture выйдет на первой проверке и свайп не сработает.
        // Жест завершается по ScrollGestureEnded/Released; следующий press сбрасывает
        // состояние в любом случае.
        if (_scrollGestureActive)
        {
            FinishScrollGesture();
        }
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnPointerWheelChanged(e);

        if (e.Handled || _items.Count == 0)
        {
            return;
        }

        if (e.Delta.Y != 0)
        {
            var count = _items.Count;
            var current = Math.Clamp(SelectedIndex, 0, count - 1);
            var step = e.Delta.Y > 0 ? -1 : 1;
            var next = Math.Clamp(current + step, 0, count - 1);

            _position = next;

            if (SelectedIndex != next)
            {
                SelectedIndex = next;
            }

            UpdateRows();
        }

        // Событие колеса мыши не уходит родительской прокрутке: иначе страница настройки
        // уезжала бы вместе со сменой уровня.
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnKeyDown(e);

        if (e.Handled || e.KeyModifiers != KeyModifiers.None || _items.Count == 0)
        {
            return;
        }

        var count = _items.Count;
        var current = Math.Clamp(SelectedIndex, 0, count - 1);

        int next;

        switch (e.Key)
        {
            case Key.Up:
                next = current - 1;
                break;
            case Key.Down:
                next = current + 1;
                break;
            case Key.Home:
                next = 0;
                break;
            case Key.End:
                next = count - 1;
                break;
            case Key.PageUp:
                next = current - VisibleRows;
                break;
            case Key.PageDown:
                next = current + VisibleRows;
                break;
            default:
                return;
        }

        e.Handled = true;
        next = Math.Clamp(next, 0, count - 1);
        _position = next;

        if (SelectedIndex != next)
        {
            SelectedIndex = next;
        }

        UpdateRows();
    }

    /// <summary>Пересчитывает видимые строки, их подписи, классы и состояния доступности.</summary>
    private void UpdateRows()
    {
        var count = _items.Count;

        if (count == 0)
        {
            AutomationProperties.SetName(this, AutomationName);

            for (var slot = 0; slot < RowSlots; slot++)
            {
                _rows[slot].IsVisible = false;
            }

            InvalidateArrange();
            return;
        }

        var position = Math.Clamp(_position, 0, count - 1);
        var baseIndex = (int)Math.Floor(position);
        var selected = Math.Clamp(SelectedIndex, 0, count - 1);
        var centerTop = (DesiredHeight / 2) - (RowHeight / 2);

        // Диктор читает не только подпись «Уровень соперника», но и выбранное значение:
        // само по себе имя не меняется при свайпе и не сообщает, какой уровень выбран.
        AutomationProperties.SetName(this, $"{AutomationName}: {_items[selected]}");

        for (var slot = 0; slot < RowSlots; slot++)
        {
            var itemIndex = baseIndex + slot - BaseSlotOffset;
            var row = _rows[slot];

            if (itemIndex < 0 || itemIndex >= count)
            {
                row.IsVisible = false;
                continue;
            }

            var top = centerTop + ((itemIndex - position) * RowHeight);

            if (top >= DesiredHeight || top + RowHeight <= 0)
            {
                row.IsVisible = false;
                continue;
            }

            row.IsVisible = true;
            _rowTops[slot] = top;

            if (_rowItemIndex[slot] != itemIndex)
            {
                _rowItemIndex[slot] = itemIndex;
                var text = _items[itemIndex];
                _rowTexts[slot].Text = text;
                AutomationProperties.SetName(row, text);
            }

            var isSelected = itemIndex == selected;
            var distance = Math.Abs(itemIndex - selected);

            row.Classes.Set("selected", isSelected);
            row.Classes.Set("near", !isSelected && distance == 1);
            row.Classes.Set("far", !isSelected && distance >= 2);
            AutomationProperties.SetItemStatus(row, isSelected ? SelectedStatus : NotSelectedStatus);
        }

        InvalidateArrange();
    }

    /// <summary>Номер строки, по которой пришёлся щелчок без перетаскивания.</summary>
    /// <param name="position">Точка щелчка в координатах колеса.</param>
    /// <param name="count">Число элементов списка.</param>
    /// <returns>Номер выбранной строки.</returns>
    private int TapIndex(Point position, int count)
    {
        var offset = (position.Y - (DesiredHeight / 2)) / RowHeight;

        return Math.Clamp((int)Math.Round(_position + offset, MidpointRounding.AwayFromZero), 0, count - 1);
    }

    /// <summary>Пеер доступности колеса: список с именем «Уровень соперника: выбранный».</summary>
    private sealed class WheelPickerAutomationPeer : ControlAutomationPeer
    {
        private readonly WheelPicker _owner;

        /// <summary>Создаёт пеер для колеса.</summary>
        /// <param name="owner">Колесо уровня.</param>
        public WheelPickerAutomationPeer(WheelPicker owner)
            : base(owner)
        {
            _owner = owner;
        }

        /// <inheritdoc />
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;

        /// <inheritdoc />
        protected override string? GetNameCore() =>
            AutomationProperties.GetName(_owner) ?? base.GetNameCore();

        /// <inheritdoc />
        protected override string? GetHelpTextCore() =>
            AutomationProperties.GetHelpText(_owner) ?? base.GetHelpTextCore();
    }
}

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using GoEngine.App.Controls;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Views;

/// <summary>Вид обучения: доска урока и панель с текстом шага и переходами.</summary>
/// <remarks>
/// <para>
/// Отдельный от партии и задач вид: своя модель (<see cref="LessonViewModel"/>), своя панель,
/// но та же доска <see cref="BoardControl"/>, что и в партии, — второго рендера нет. Раскладка
/// выбирается по размеру вида (<see cref="BoardLayoutRules"/>), поэтому обучение работает
/// и на телефоне.
/// </para>
/// <para>
/// Словарь терминов открывает оболочка (<see cref="ShellView"/>): это отдельный экран, и вид
/// только сообщает о нажатии — тем же способом, что «О программе» в общем меню.
/// </para>
/// </remarks>
public sealed partial class LessonView : UserControl
{
    private readonly BoardControl? _boardControl;
    private readonly Grid? _layout;
    private readonly Border? _panel;
    private readonly ComboBox? _lessonBox;
    private readonly TextBlock? _heading;
    private readonly TextBlock? _lessonTitle;
    private readonly TextBlock? _lessonSummary;
    private readonly TextBlock? _message;
    private readonly ScrollViewer? _noteScroll;
    private readonly StackPanel? _stepDots;

    /// <summary>Состояние списка уроков: программное обновление не считается выбором игрока.</summary>
    private readonly ComboState _lessonCombo = new();

    /// <summary>Раскладка «доска и панель»: общая с задачами, уроками и разбором партий.</summary>
    private readonly BoardPanelLayout? _layoutRules;

    /// <summary>Создаёт вид обучения со встроенной библиотекой уроков.</summary>
    public LessonView()
        : this(new LessonViewModel())
    {
    }

    /// <summary>Создаёт вид обучения с готовой моделью представления.</summary>
    /// <param name="viewModel">Модель представления обучения.</param>
    public LessonView(LessonViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        ViewModel = viewModel;

        AvaloniaXamlLoader.Load(this);

        DataContext = viewModel;

        _boardControl = this.FindControl<BoardControl>("Board");
        _layout = this.FindControl<Grid>("Layout");
        _panel = this.FindControl<Border>("Panel");
        _lessonBox = this.FindControl<ComboBox>("LessonBox");
        _heading = this.FindControl<TextBlock>("Heading");
        _lessonTitle = this.FindControl<TextBlock>("LessonTitleText");
        _lessonSummary = this.FindControl<TextBlock>("LessonSummaryText");
        _message = this.FindControl<TextBlock>("MessageText");
        _noteScroll = this.FindControl<ScrollViewer>("NoteScroll");
        _stepDots = this.FindControl<StackPanel>("StepDots");

        if (_boardControl is not null)
        {
            _boardControl.MoveRequested += OnMoveRequested;
            _boardControl.PropertyChanged += OnBoardPropertyChanged;
            StudyBoardAutomation.Initialize(_boardControl, "Доска урока");
        }

        if (_lessonBox is not null)
        {
            _lessonBox.SelectionChanged += OnLessonChanged;
        }

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;

        Wire("HintButton", OnHintClick);
        Wire("BackButton", OnBackClick);
        Wire("ResetButton", OnResetClick);
        Wire("NextButton", OnNextClick);
        Wire("PreviousLessonButton", OnPreviousLessonClick);
        Wire("NextLessonButton", OnNextLessonClick);
        Wire("GlossaryButton", OnGlossaryClick);

        if (_layout is not null && _boardControl is not null && _panel is not null)
        {
            // На телефоне прячется только длинное описание урока; надзаголовок и название шага
            // остаются в карточке по макету.
            _layoutRules = new BoardPanelLayout(
                _layout,
                _boardControl,
                _panel,
                [.. new Control?[] { _lessonSummary }.OfType<Control>()]);
        }

        SizeChanged += OnViewSizeChanged;
        ApplyLayout(Bounds.Width, Bounds.Height);
        SyncLessonBox();
        RefreshMessage();
        RefreshStepDots();
        RefreshBoardAutomation();
    }

    /// <summary>Запрошен словарь терминов: экран показывает оболочка.</summary>
    public event EventHandler? GlossaryRequested;

    /// <summary>Модель представления обучения.</summary>
    public LessonViewModel ViewModel { get; }

    /// <summary>Обновляет список уроков и цвет сообщения, когда модель сообщает об изменениях.</summary>
    /// <param name="sender">Модель представления.</param>
    /// <param name="e">Имя изменившегося свойства.</param>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Новый шаг показывается с начала: смещение прокрутки относится к прежнему шагу
        // (та же причина, что в разборе партий — жалоба пользователя 2026-10-15).
        if (e.PropertyName is nameof(LessonViewModel.StepCounter) or nameof(LessonViewModel.StepTitle)
            or nameof(LessonViewModel.StepText) or nameof(LessonViewModel.SelectedIndex))
        {
            PanelScroll.Home(_noteScroll);
        }

        if (e.PropertyName is nameof(LessonViewModel.SelectedIndex) or nameof(LessonViewModel.Labels))
        {
            SyncLessonBox();
            RefreshStepDots();
        }

        if (e.PropertyName is nameof(LessonViewModel.StepNumber)
            or nameof(LessonViewModel.StepCount)
            or nameof(LessonViewModel.IsCompleted))
        {
            RefreshStepDots();
        }

        if (e.PropertyName is nameof(LessonViewModel.Board))
        {
            RefreshBoardAutomation();
        }

        if (e.PropertyName is nameof(LessonViewModel.LastMove))
        {
            // Та же анимация, что и в партии: поставленный камень и снятые не должны появляться
            // рывком — жалоба «всё происходит резко в один миг» касается и уроков.
            _boardControl?.Animate(
                ViewModel.LastMove,
                ViewModel.LastCaptured,
                ViewModel.LastCapturedColor);
        }

        if (e.PropertyName is nameof(LessonViewModel.Message) or nameof(LessonViewModel.IsMessageGood))
        {
            RefreshMessage();
        }
    }

    /// <summary>Играет ход игрока по щелчку в доску.</summary>
    /// <param name="sender">Доска.</param>
    /// <param name="e">Точка щелчка.</param>
    private void OnMoveRequested(object? sender, MoveRequestedEventArgs e) => ViewModel.Play(e.Point);

    /// <summary>Показывает подсказку шага.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnHintClick(object? sender, RoutedEventArgs e) => ViewModel.ShowHint();

    /// <summary>Возвращает предыдущий шаг.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnBackClick(object? sender, RoutedEventArgs e) => ViewModel.Back();

    /// <summary>Начинает урок заново.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnResetClick(object? sender, RoutedEventArgs e) => ViewModel.Restart();

    /// <summary>Переходит к следующему шагу.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnNextClick(object? sender, RoutedEventArgs e) => ViewModel.Next();

    /// <summary>Открывает предыдущий урок списка.</summary>
    /// <param name="sender">Стрелка «назад» в шапке панели.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnPreviousLessonClick(object? sender, RoutedEventArgs e) => ViewModel.PreviousLesson();

    /// <summary>Открывает следующий урок списка.</summary>
    /// <param name="sender">Стрелка «вперёд» в шапке панели.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnNextLessonClick(object? sender, RoutedEventArgs e) => ViewModel.NextLesson();

    /// <summary>Просит показать словарь терминов.</summary>
    /// <param name="sender">Кнопка «Словарь терминов».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnGlossaryClick(object? sender, RoutedEventArgs e) =>
        GlossaryRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Переключает урок по выбору в списке.</summary>
    /// <param name="sender">Список уроков.</param>
    /// <param name="e">Событие смены выбора.</param>
    private void OnLessonChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox box || !_lessonCombo.TryAccept(box.SelectedIndex))
        {
            return;
        }

        ViewModel.SelectLesson(box.SelectedIndex);
    }

    /// <summary>Показывает в списке текущий урок.</summary>
    private void SyncLessonBox()
    {
        if (_lessonBox is null)
        {
            return;
        }

        var replace = _lessonCombo.BeginUpdate(ViewModel.Labels, ViewModel.SelectedIndex);

        try
        {
            if (replace)
            {
                _lessonBox.ItemsSource = ViewModel.Labels;
            }

            _lessonBox.SelectedIndex = ViewModel.SelectedIndex;
        }
        finally
        {
            _lessonCombo.EndUpdate();
        }
    }

    /// <summary>Красит сообщение шага: похвала акцентом, отказ — красным.</summary>
    /// <remarks>
    /// Цвет ставит код вида, а не привязка: значение зависит от вердикта, а кисти берутся
    /// из темы — на тёмной теме красный и акцент остаются читаемыми.
    /// </remarks>
    private void RefreshMessage()
    {
        if (_message is null)
        {
            return;
        }

        // Цвет задаётся классами: кисть берётся из темы через DynamicResource. Раньше здесь стоял
        // FindResource без темы — он возвращал null, Foreground становился null, и Skia не рисовал
        // ни одной буквы, хотя место под сообщение было занято (находка ревизии 2026-10-15).
        _message.Classes.Set("message-good", ViewModel.IsMessageGood);
        _message.Classes.Set("message-bad", !ViewModel.IsMessageGood);
    }

    /// <summary>Перестраивает точки прогресса шагов урока по макету.</summary>
    private void RefreshStepDots()
    {
        if (_stepDots is null)
        {
            return;
        }

        _stepDots.Children.Clear();

        var count = Math.Max(1, ViewModel.StepCount);
        var current = ViewModel.IsCompleted ? count : Math.Clamp(ViewModel.StepNumber, 1, count);

        for (var index = 1; index <= count; index++)
        {
            var dot = new Border();
            dot.Classes.Add("step-dot");
            dot.Classes.Set("on", index <= current);
            _stepDots.Children.Add(dot);
        }
    }

    /// <summary>Обновляет состояние доски для диктора при смене позиции курсора.</summary>
    /// <param name="sender">Элемент доски.</param>
    /// <param name="e">Изменившееся свойство.</param>
    private void OnBoardPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == BoardControl.CursorPointProperty)
        {
            RefreshBoardAutomation();
        }
    }

    /// <summary>Обновляет состояние курсора доски для экранного диктора.</summary>
    private void RefreshBoardAutomation()
    {
        if (_boardControl is not null)
        {
            StudyBoardAutomation.RefreshCursor(_boardControl, ViewModel.Board);
        }
    }

    /// <summary>Перестраивает раскладку при изменении размера вида.</summary>
    /// <param name="sender">Вид.</param>
    /// <param name="e">Новый размер.</param>
    private void OnViewSizeChanged(object? sender, SizeChangedEventArgs e) =>
        ApplyLayout(e.NewSize.Width, e.NewSize.Height);

    /// <summary>Раскладывает доску и панель по размеру вида.</summary>
    /// <param name="width">Ширина вида.</param>
    /// <param name="height">Высота вида.</param>
    private void ApplyLayout(double width, double height) => _layoutRules?.Apply(width, height);

    /// <summary>Подписывает кнопку на обработчик, если она есть в разметке.</summary>
    /// <param name="name">Имя кнопки.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void Wire(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click += handler;
        }
    }
}

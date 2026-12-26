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

/// <summary>Вид режима задач: доска задачи и панель с вердиктами и переходами.</summary>
/// <remarks>
/// Отдельный от партии вид: своя модель (<see cref="ProblemViewModel"/>), своя панель, но та же
/// доска <see cref="BoardControl"/>, что и в партии, — второго рендера нет. Раскладка выбирается
/// по размеру вида (<see cref="BoardLayoutRules"/>), поэтому режим работает и на телефоне.
/// </remarks>
public sealed partial class ProblemView : UserControl
{
    private readonly BoardControl? _boardControl;
    private readonly Grid? _layout;
    private readonly Border? _panel;
    private readonly ComboBox? _problemBox;
    private readonly TextBlock? _heading;
    private readonly Border? _verdictChip;
    private readonly Avalonia.Controls.Shapes.Path? _verdictChipCheck;
    private readonly Avalonia.Controls.Shapes.Path? _verdictChipCross;
    private readonly ScrollViewer? _conditionsScroll;

    /// <summary>Состояние списка задач: программное обновление не считается выбором игрока.</summary>
    private readonly ComboState _problemCombo = new();

    /// <summary>Раскладка «доска и панель»: общая с уроками, разбором партий и партией.</summary>
    private readonly BoardPanelLayout? _layoutRules;

    /// <summary>Создаёт вид задач со встроенной библиотекой.</summary>
    public ProblemView() : this(new ProblemViewModel())
    {
    }

    /// <summary>Создаёт вид задач с готовой моделью представления.</summary>
    /// <param name="viewModel">Модель представления задач.</param>
    public ProblemView(ProblemViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        ViewModel = viewModel;

        AvaloniaXamlLoader.Load(this);

        DataContext = viewModel;

        _boardControl = this.FindControl<BoardControl>("Board");
        _conditionsScroll = this.FindControl<ScrollViewer>("Conditions");
        _layout = this.FindControl<Grid>("Layout");
        _panel = this.FindControl<Border>("Panel");
        _problemBox = this.FindControl<ComboBox>("ProblemBox");
        _heading = this.FindControl<TextBlock>("Heading");
        _verdictChip = this.FindControl<Border>("VerdictChip");
        _verdictChipCheck = this.FindControl<Avalonia.Controls.Shapes.Path>("VerdictChipIcon");
        _verdictChipCross = this.FindControl<Avalonia.Controls.Shapes.Path>("VerdictChipCrossIcon");

        if (_boardControl is not null)
        {
            _boardControl.MoveRequested += OnMoveRequested;
            _boardControl.PropertyChanged += OnBoardPropertyChanged;
            StudyBoardAutomation.Initialize(_boardControl, "Доска задачи");
        }

        if (_problemBox is not null)
        {
            _problemBox.SelectionChanged += OnProblemChanged;
        }

        if (_layout is not null && _boardControl is not null && _panel is not null)
        {
            // Заголовок «Задача N» виден и на телефоне: его не прячем на узком экране.
            _layoutRules = new BoardPanelLayout(
                _layout,
                _boardControl,
                _panel,
                []);
        }

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;

        Wire("HintButton", OnHintClick);
        Wire("BackButton", OnBackClick);
        Wire("ResetButton", OnResetClick);
        Wire("NextProblemButton", OnNextClick);

        SizeChanged += OnViewSizeChanged;
        ApplyLayout(Bounds.Width, Bounds.Height);
        SyncProblemBox();
        RefreshVerdictChip();
        RefreshBoardAutomation();
    }

    /// <summary>Модель представления задач.</summary>
    public ProblemViewModel ViewModel { get; }

    /// <summary>Обновляет список задач, когда модель сообщает об изменениях.</summary>
    /// <param name="sender">Модель представления.</param>
    /// <param name="e">Имя изменившегося свойства.</param>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ProblemViewModel.SelectedIndex))
        {
            SyncProblemBox();
            // Условие новой задачи читается с начала: смещение прокрутки относилось к прежней
            // задаче (docs/03-application.md:196, как в LessonView и ReviewView).
            PanelScroll.Home(_conditionsScroll);
        }

        if (e.PropertyName is nameof(ProblemViewModel.Board))
        {
            RefreshBoardAutomation();
        }

        if (e.PropertyName is nameof(ProblemViewModel.LastMove))
        {
            // Та же анимация, что и в партии: ответ соперника и снятие камней не должны
            // появляться рывком — жалоба «всё происходит резко в один миг» касается и задач.
            _boardControl?.Animate(
                ViewModel.LastMove,
                ViewModel.LastCaptured,
                ViewModel.LastCapturedColor);
        }

        if (e.PropertyName is nameof(ProblemViewModel.HasVerdictChip)
            or nameof(ProblemViewModel.IsVerdictCorrect)
            or nameof(ProblemViewModel.VerdictChipText))
        {
            RefreshVerdictChip();
        }
    }

    /// <summary>Красит чип вердикта: «Верно!» зелёный, «Пока не то» опасный.</summary>
    private void RefreshVerdictChip()
    {
        if (_verdictChip is null)
        {
            return;
        }

        var ok = ViewModel.HasVerdictChip && ViewModel.IsVerdictCorrect;
        var bad = ViewModel.HasVerdictChip && !ViewModel.IsVerdictCorrect;

        _verdictChip.Classes.Set("ok", ok);
        _verdictChip.Classes.Set("bad", bad);

        if (_verdictChipCheck is not null)
        {
            _verdictChipCheck.IsVisible = ok;
        }

        if (_verdictChipCross is not null)
        {
            _verdictChipCross.IsVisible = bad;
        }
    }

    /// <summary>Играет ход игрока по щелчку в доску.</summary>
    /// <param name="sender">Доска.</param>
    /// <param name="e">Точка щелчка.</param>
    private void OnMoveRequested(object? sender, MoveRequestedEventArgs e) => ViewModel.Play(e.Point);

    /// <summary>Показывает подсказку: ход словом и точкой на доске.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnHintClick(object? sender, RoutedEventArgs e) => ViewModel.ShowHint();

    /// <summary>Отменяет последний ход.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnBackClick(object? sender, RoutedEventArgs e) => ViewModel.Back();

    /// <summary>Возвращает задачу в начальную позицию.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnResetClick(object? sender, RoutedEventArgs e) => ViewModel.Reset();

    /// <summary>Переходит к предыдущей задаче.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnPreviousClick(object? sender, RoutedEventArgs e) => ViewModel.Previous();

    /// <summary>Переходит к следующей задаче.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnNextClick(object? sender, RoutedEventArgs e) => ViewModel.Next();

    /// <summary>Переключает задачу по выбору в списке.</summary>
    /// <param name="sender">Список задач.</param>
    /// <param name="e">Событие смены выбора.</param>
    private void OnProblemChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox box || !_problemCombo.TryAccept(box.SelectedIndex))
        {
            return;
        }

        ViewModel.SelectedIndex = box.SelectedIndex;
    }

    /// <summary>Показывает в списке текущую задачу.</summary>
    private void SyncProblemBox()
    {
        if (_problemBox is null)
        {
            return;
        }

        var replace = _problemCombo.BeginUpdate(ViewModel.Labels, ViewModel.SelectedIndex);

        try
        {
            if (replace)
            {
                _problemBox.ItemsSource = ViewModel.Labels;
            }

            _problemBox.SelectedIndex = ViewModel.SelectedIndex;
        }
        finally
        {
            _problemCombo.EndUpdate();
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
    /// <remarks>
    /// Правила общие для задач, уроков, разбора партий и партии (<see cref="BoardPanelLayout"/>):
    /// на телефоне доска сверху, панель снизу, на широком экране — доска слева, панель справа.
    /// </remarks>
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

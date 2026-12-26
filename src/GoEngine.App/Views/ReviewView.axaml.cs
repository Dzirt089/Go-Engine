using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using GoEngine.App.Controls;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.ViewModels;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Views;

/// <summary>Вид разбора партии: доска партии и панель с разбором и вопросами.</summary>
/// <remarks>
/// <para>
/// Отдельный от партии, задач и уроков вид: своя модель (<see cref="ReviewViewModel"/>), своя
/// панель, но та же доска <see cref="BoardControl"/>, что и везде, — второго рендера нет.
/// Раскладка общая с уроками (<see cref="BoardPanelLayout"/>), поэтому разбор работает
/// и на телефоне.
/// </para>
/// <para>
/// Словарь терминов открывает оболочка (<see cref="ShellView"/>): это отдельный экран, и вид
/// только сообщает о нажатии — тем же способом, что урок.
/// </para>
/// </remarks>
public sealed partial class ReviewView : UserControl
{
    private readonly BoardControl? _boardControl;
    private readonly Grid? _layout;
    private readonly Border? _panel;
    private readonly ComboBox? _gameBox;
    private readonly ScrollViewer? _noteScroll;
    private readonly TextBlock? _heading;
    private readonly TextBlock? _gameTitle;
    private readonly TextBlock? _gameSummary;
    private readonly TextBlock? _players;
    private readonly TextBlock? _result;
    private readonly TextBlock? _message;
    private readonly TextBlock? _exportMessage;

    /// <summary>Логгер разбора: по нему видно, что случилось с экспортом SGF.</summary>
    private readonly ILogger _log = AppLog.For<ReviewView>();

    /// <summary>Состояние списка партий: программное обновление не считается выбором игрока.</summary>
    private readonly ComboState _gameCombo = new();

    /// <summary>Раскладка «доска и панель»: общая с задачами, уроками и партией.</summary>
    private readonly BoardPanelLayout? _layoutRules;

    /// <summary>Создаёт вид разбора со встроенной библиотекой партий.</summary>
    public ReviewView()
        : this(new ReviewViewModel())
    {
    }

    /// <summary>Создаёт вид разбора с готовой моделью представления.</summary>
    /// <param name="viewModel">Модель представления разбора.</param>
    public ReviewView(ReviewViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        ViewModel = viewModel;

        AvaloniaXamlLoader.Load(this);

        DataContext = viewModel;

        _boardControl = this.FindControl<BoardControl>("Board");
        _layout = this.FindControl<Grid>("Layout");
        _panel = this.FindControl<Border>("Panel");
        _gameBox = this.FindControl<ComboBox>("GameBox");
        _noteScroll = this.FindControl<ScrollViewer>("NoteScroll");
        _heading = this.FindControl<TextBlock>("Heading");
        _gameTitle = this.FindControl<TextBlock>("GameTitleText");
        _gameSummary = this.FindControl<TextBlock>("GameSummaryText");
        _players = this.FindControl<TextBlock>("PlayersText");
        _result = this.FindControl<TextBlock>("ResultText");
        _message = this.FindControl<TextBlock>("MessageText");
        _exportMessage = this.FindControl<TextBlock>("ExportMessageText");

        if (_boardControl is not null)
        {
            _boardControl.MoveRequested += OnMoveRequested;
            _boardControl.PropertyChanged += OnBoardPropertyChanged;
            StudyBoardAutomation.Initialize(_boardControl, "Доска разбора партии");
        }

        if (_gameBox is not null)
        {
            _gameBox.SelectionChanged += OnGameChanged;
        }

        if (_layout is not null && _boardControl is not null && _panel is not null)
        {
            // На телефоне прячутся длинные описания партии; заголовок «Партия №N» и счётчик
            // хода остаются в карточке по макету.
            _layoutRules = new BoardPanelLayout(
                _layout,
                _boardControl,
                _panel,
                [.. new Control?[] { _gameSummary, _players, _result }.OfType<Control>()]);
        }

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;

        Wire("HintButton", OnHintClick);
        Wire("BackButton", OnBackClick);
        Wire("ResetButton", OnResetClick);
        Wire("NextButton", OnNextClick);
        Wire("PreviousGameButton", OnPreviousGameClick);
        Wire("NextGameButton", OnNextGameClick);
        Wire("GlossaryButton", OnGlossaryClick);
        Wire("RetryButton", OnRetryClick);
        Wire("ExportSgfButton", OnExportSgfClick);

        SizeChanged += OnViewSizeChanged;
        ApplyLayout(Bounds.Width, Bounds.Height);
        SyncGameBox();
        RefreshMessage();
        RefreshBoardAutomation();
    }

    /// <summary>Запрошен словарь терминов: экран показывает оболочка.</summary>
    public event EventHandler? GlossaryRequested;

    /// <summary>Модель представления разбора.</summary>
    public ReviewViewModel ViewModel { get; }

    /// <summary>Обновляет список партий и цвет сообщения, когда модель сообщает об изменениях.</summary>
    /// <param name="sender">Модель представления.</param>
    /// <param name="e">Имя изменившегося свойства.</param>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ReviewViewModel.SelectedIndex) or nameof(ReviewViewModel.Labels))
        {
            SyncGameBox();
        }

        if (e.PropertyName is nameof(ReviewViewModel.MoveNumber) or nameof(ReviewViewModel.SelectedIndex))
        {
            PanelScroll.Home(_noteScroll);
        }

        if (e.PropertyName is nameof(ReviewViewModel.Board))
        {
            RefreshBoardAutomation();
        }

        if (e.PropertyName is nameof(ReviewViewModel.LastMove))
        {
            // Та же анимация, что и в партии: поставленный камень и снятые не должны появляться
            // рывком.
            _boardControl?.Animate(
                ViewModel.LastMove,
                ViewModel.LastCaptured,
                ViewModel.LastCapturedColor);
        }

        if (e.PropertyName is nameof(ReviewViewModel.Message) or nameof(ReviewViewModel.IsMessageGood))
        {
            RefreshMessage();
        }
    }

    /// <summary>Принимает ход игрока по щелчку в доску.</summary>
    /// <param name="sender">Доска.</param>
    /// <param name="e">Точка щелчка.</param>
    private void OnMoveRequested(object? sender, MoveRequestedEventArgs e) => ViewModel.Play(e.Point);

    /// <summary>Показывает подсказку к вопросу.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnHintClick(object? sender, RoutedEventArgs e) => ViewModel.ShowHint();

    /// <summary>Возвращает разбор на ход назад.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnBackClick(object? sender, RoutedEventArgs e) => ViewModel.Back();

    /// <summary>Начинает разбор заново.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnResetClick(object? sender, RoutedEventArgs e) => ViewModel.Restart();

    /// <summary>Играет следующий ход партии.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnNextClick(object? sender, RoutedEventArgs e) => ViewModel.Next();

    /// <summary>Пересчитывает цену хода на текущей позиции («Ещё раз»).</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Задача не ожидается видом: модель сама ловит отказы и кладёт их в ответ, а цена
    /// приходит в модель через <c>PropertyChanged</c> — без <c>async void</c> (<c>backend.md</c> §4).
    /// </remarks>
    private void OnRetryClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(() => ViewModel.RetryAsync(), _log, "Пересчёт цены хода");

    /// <summary>Спрашивает файл и сохраняет разбор главной линии партии в SGF.</summary>
    /// <param name="sender">Кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnExportSgfClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(ExportSgfAsync, _log, "Экспорт разбора");

    /// <summary>Спрашивает файл и сохраняет разбор главной линии партии в SGF.</summary>
    /// <returns>Задача сохранения.</returns>
    /// <remarks>
    /// Пишем в поток, а не в путь: на телефоне у выбранного файла локального пути может не быть
    /// (то же решение, что в <c>BoardView.SaveGameAsync</c>).
    /// </remarks>
    public async Task ExportSgfAsync()
    {
        try
        {
            var file = await PickSaveFileAsync();

            if (file is null)
            {
                return;
            }

            await using var stream = await file.OpenWriteAsync();
            ExportToStream(stream, file.Name);
        }
        catch (OperationCanceledException)
        {
            // Отмена диалога выбора файла — ожидаемый исход, игрок ничего не ждёт.
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Отказ хранилища не должен теряться в необработанной задаче, которую вид не ожидает:
            // игрок видит причину в панели разбора, а техническая строка остаётся в логе (G1#7).
            AppLogMessages.SgfFailed(_log, "Экспорт разбора", exception.Message);
            ShowExportError($"Не удалось сохранить разбор: {exception.Message}");
        }
    }

    /// <summary>Записывает разбор в поток и показывает игроку отказ записи.</summary>
    /// <param name="stream">Поток выбранного файла.</param>
    /// <param name="fileName">Имя файла для сообщения и лога.</param>
    /// <remarks>
    /// Открыто проверкам: отказ записи (занятый файл, только чтение) воспроизводится подставным
    /// потоком без хранилища и окна.
    /// </remarks>
    internal void ExportToStream(Stream stream, string fileName)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        var saved = SgfStore.SaveText(ViewModel.ExportSgf(), stream);

        if (saved.IsSuccess)
        {
            AppLogMessages.SgfSaved(_log, fileName, ViewModel.MoveCount);
            ShowExportError(null);
            return;
        }

        var reason = saved.Error ?? "причина неизвестна";
        AppLogMessages.SgfFailed(_log, "Экспорт разбора", reason);
        ShowExportError(saved.Error ?? "Не удалось сохранить разбор.");
    }

    /// <summary>Показывает причину отказа экспорта в панели разбора или прячет сообщение.</summary>
    /// <param name="message">Текст сообщения; <c>null</c> — ошибки нет.</param>
    internal void ShowExportError(string? message)
    {
        if (_exportMessage is null)
        {
            return;
        }

        _exportMessage.Text = message ?? string.Empty;
        _exportMessage.IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    /// <summary>Выбирает файл для сохранения разбора.</summary>
    /// <returns>Файл или <c>null</c>, если игрок отказался.</returns>
    private async Task<IStorageFile?> PickSaveFileAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } provider)
        {
            const string reason = "Система не даёт сохранить файл: нет доступа к выбору файлов.";
            AppLogMessages.SgfFailed(_log, "Экспорт разбора", "нет доступа к выбору файлов");
            ShowExportError(reason);
            return null;
        }

        return await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт разбора",
            SuggestedFileName = "review",
            DefaultExtension = SgfStore.Extension,
            FileTypeChoices = [SgfFileType]
        });
    }

    /// <summary>Тип файла SGF для диалога выбора файла.</summary>
    private static FilePickerFileType SgfFileType => new("Партия Go (SGF)")
    {
        Patterns = [$"*.{SgfStore.Extension}"]
    };

    /// <summary>Открывает предыдущую партию списка.</summary>
    /// <param name="sender">Стрелка «назад» в шапке панели.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnPreviousGameClick(object? sender, RoutedEventArgs e) => ViewModel.PreviousGame();

    /// <summary>Открывает следующую партию списка.</summary>
    /// <param name="sender">Стрелка «вперёд» в шапке панели.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnNextGameClick(object? sender, RoutedEventArgs e) => ViewModel.NextGame();

    /// <summary>Просит показать словарь терминов.</summary>
    /// <param name="sender">Кнопка «Словарь терминов».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnGlossaryClick(object? sender, RoutedEventArgs e) =>
        GlossaryRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Переключает партию по выбору в списке.</summary>
    /// <param name="sender">Список партий.</param>
    /// <param name="e">Событие смены выбора.</param>
    private void OnGameChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox box || !_gameCombo.TryAccept(box.SelectedIndex))
        {
            return;
        }

        ViewModel.SelectGame(box.SelectedIndex);
    }

    /// <summary>Показывает в списке текущую партию.</summary>
    private void SyncGameBox()
    {
        if (_gameBox is null)
        {
            return;
        }

        var replace = _gameCombo.BeginUpdate(ViewModel.Labels, ViewModel.SelectedIndex);

        try
        {
            if (replace)
            {
                _gameBox.ItemsSource = ViewModel.Labels;
            }

            _gameBox.SelectedIndex = ViewModel.SelectedIndex;
        }
        finally
        {
            _gameCombo.EndUpdate();
        }
    }

    /// <summary>Красит сообщение: похвала акцентом, отказ — красным.</summary>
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

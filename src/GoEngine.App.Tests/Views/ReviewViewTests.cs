using Avalonia.Controls;
using Avalonia.Interactivity;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Тесты вида разбора партий: элементы, список партий и переходы по ходам.</summary>
/// <remarks>
/// Вид рисует то, что решила модель (<see cref="ReviewViewModel"/>), поэтому проверяется связь
/// вида с моделью: кнопки, список и доска. Материал партий проверяют тесты <c>GoEngine.Tests</c>.
/// </remarks>
public sealed class ReviewViewTests
{
    [Fact]
    public void Вид_Показывает_Партию_И_Доску()
    {
        var view = new ReviewView();
        var board = view.FindControl<Controls.BoardControl>("Board")!;

        Assert.NotNull(board);
        Assert.Equal(view.ViewModel.MoveCount, view.ViewModel.MoveCount);
        Assert.True(view.ViewModel.MoveCount > 0);
    }

    [Fact]
    public void Кнопка_Далее_Играет_Ход_Партии()
    {
        var view = new ReviewView();

        // Первый ход партии ищет игрок: без ответа «Далее» не двигает разбор.
        view.ViewModel.Play(view.ViewModel.QuizPoints[0]);
        Click(view.FindControl<Button>("NextButton")!);

        Assert.Equal(2, view.ViewModel.MoveNumber);
    }

    [Fact]
    public void Список_Партий_Заполнен()
    {
        var view = new ReviewView();
        var box = view.FindControl<ComboBox>("GameBox")!;

        Assert.Equal(view.ViewModel.Labels, box.ItemsSource);
        Assert.Equal(0, box.SelectedIndex);
    }

    [Fact]
    public void Иконочные_Кнопки_Панели_Круглые()
    {
        var view = new ReviewView();

        foreach (var name in new[] { "HintButton", "ResetButton" })
        {
            var button = view.FindControl<Button>(name)!;

            Assert.Contains("app-icon-btn", button.Classes);
            Assert.DoesNotContain("app-icon", button.Classes);
        }
    }

    [Fact]
    public void Разбор_Показывает_Выбор_Партии_Без_Старых_Стрелок_И_Словаря()
    {
        var view = new ReviewView();

        Assert.NotNull(view.FindControl<ComboBox>("GameBox"));
        Assert.Null(view.FindControl<Button>("GlossaryButton"));
        Assert.Null(view.FindControl<Button>("PreviousGameButton"));
        Assert.Null(view.FindControl<Button>("NextGameButton"));
    }

    [Fact]
    public void Разбор_Показывает_Форматы_Цены_И_Постоянную_Полосу_Оценки()
    {
        var view = new ReviewView(new ReviewViewModel());
        var model = view.ViewModel;

        Assert.Equal("Оценка позиции — · ход 0 из " + model.MoveCount, model.PositionAssessmentText);
        Assert.NotNull(view.FindControl<ProgressBar>("CostProgress"));
        Assert.True(view.FindControl<ProgressBar>("CostProgress")!.IsVisible);
        Assert.NotNull(view.FindControl<TextBlock>("AssessmentText"));
        Assert.NotNull(view.FindControl<TextBlock>("ExpensiveMovesText"));
    }

    [Fact]
    public void Вид_Открывается_На_Первой_Партии_Библиотеки()
    {
        var view = new ReviewView();

        Assert.Equal(ReviewLibrary.All[0].Title, view.ViewModel.GameTitle);
    }

    [Fact]
    public void Узкий_Экран_Прячет_Описание_Партии()
    {
        // На телефоне название и описание дублируют подпись раздела и строку выбора, а их высота
        // нужна тексту разбора (то же решение, что в уроке).
        var view = new ReviewView();

        view.Measure(new Avalonia.Size(380, 780));
        view.Arrange(new Avalonia.Rect(0, 0, 380, 780));

        Assert.False(view.FindControl<TextBlock>("GameSummaryText")!.IsVisible);
        Assert.True(view.FindControl<TextBlock>("MoveCounterText")!.IsVisible);
    }

    [Fact]
    public async Task Ошибка_Экспорта_SGF_Без_Доступа_К_Файлам_Показывается_В_Панели()
    {
        // G1#7: без окна StorageProvider недоступен, и раньше отказ оставался только в логе.
        var view = new ReviewView();

        await view.ExportSgfAsync();

        var message = view.FindControl<TextBlock>("ExportMessageText")!;
        Assert.True(message.IsVisible, "ошибка экспорта не показана в панели разбора");
        Assert.Contains("выбору файлов", message.Text ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Ошибка_Записи_SGF_Показывается_В_Панели()
    {
        // G1#7: занятый или доступный только для чтения файл — отказ записи обязан дойти до игрока.
        var view = new ReviewView();

        view.ExportToStream(new FailingStream(), "review.sgf");

        var message = view.FindControl<TextBlock>("ExportMessageText")!;
        Assert.True(message.IsVisible, "отказ записи не показан в панели разбора");
        Assert.Contains("Не удалось записать партию", message.Text ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Поток, который отказывает при первой же записи, как занятый файл.</summary>
    private sealed class FailingStream : Stream
    {
        /// <inheritdoc />
        public override bool CanRead => false;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => true;

        /// <inheritdoc />
        public override long Length => 0;

        /// <inheritdoc />
        public override long Position { get => 0; set => throw new NotSupportedException(); }

        /// <inheritdoc />
        public override void Flush() => throw new IOException("файл занят другим процессом");

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) =>
            throw new IOException("файл занят другим процессом");
    }
}

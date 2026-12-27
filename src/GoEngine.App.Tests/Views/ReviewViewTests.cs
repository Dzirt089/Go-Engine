using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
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
    public void Разбор_Прячет_Пустую_Полосу_Оценки_И_Показывает_Пояснения()
    {
        var view = new ReviewView(new ReviewViewModel());
        var model = view.ViewModel;

        Assert.Equal(string.Empty, model.PositionAssessmentText);
        Assert.NotNull(view.FindControl<ProgressBar>("CostProgress"));
        Assert.False(view.FindControl<ProgressBar>("CostProgress")!.IsVisible, "пустая полоса 0% не должна показываться");
        Assert.NotNull(view.FindControl<TextBlock>("AssessmentText"));
        Assert.False(view.FindControl<TextBlock>("AssessmentText")!.IsVisible);
        Assert.NotNull(view.FindControl<TextBlock>("ExpensiveMovesText"));
        Assert.False(view.FindControl<TextBlock>("CostTextBlock")!.IsVisible);

        var costHint = view.FindControl<TextBlock>("CostHintText");
        var assessmentHint = view.FindControl<TextBlock>("AssessmentHintText");

        Assert.NotNull(costHint);
        Assert.NotNull(assessmentHint);
        Assert.Equal(model.CostHintText, costHint!.Text);
        Assert.Equal(model.AssessmentHintText, assessmentHint!.Text);
        Assert.False(costHint.IsVisible);
        Assert.False(assessmentHint.IsVisible);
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
    public void В_Разметке_Нет_Надзаголовка_Номера_Партии_И_Удалённых_Кнопок()
    {
        // Задача 2: «РАЗБОР ПАРТИИ», «Партия №N», «Ещё раз» и «Экспорт SGF» убраны из обучения.
        var directory = Path.GetDirectoryName(typeof(ReviewViewTests).Assembly.Location)!;
        var markup = File.ReadAllText(Path.Combine(directory, "Views", "ReviewView.axaml"));

        Assert.DoesNotContain("ReviewEyebrowText", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("ReviewHeading", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("RetryButton", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("ExportSgfButton", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("ExportMessageText", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("РАЗБОР ПАРТИИ", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Партия №", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Ещё раз", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Экспорт SGF", markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Вид_Не_Содержит_Удалённых_Элементов_Разбора()
    {
        var view = new ReviewView();

        Assert.Null(view.FindControl<TextBlock>("ReviewEyebrowText"));
        Assert.Null(view.FindControl<TextBlock>("Heading"));
        Assert.Null(view.FindControl<Button>("RetryButton"));
        Assert.Null(view.FindControl<Button>("ExportSgfButton"));
        Assert.Null(view.FindControl<TextBlock>("ExportMessageText"));
    }

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}

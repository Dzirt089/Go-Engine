using System.IO;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoPoint = GoEngine.Core.Point;

namespace GoEngine.App.Tests;

/// <summary>Тесты вида задач: выбор задачи, цель, чип вердикта и кнопки макета.</summary>
/// <remarks>
/// Жалоба пользователя 2026-10-03: список задач лежал внутри свёртки «Условие», и выбрать задачу
/// было нечем — списка не видно, пока не раскроешь условие. Список переехал в главное окно панели;
/// имена в разметке не менялись, поэтому код вида его по-прежнему находит. Жалоба 2026-10-04:
/// свёртка «Условие» повторяла то же, что цель, и убрана совсем — формулировка задачи показывается
/// целью задачи, а не отдельной строкой.
/// </remarks>
public sealed class ProblemViewTests
{
    [Fact]
    public void Список_Задач_Не_Внутри_Условия()
    {
        var view = new ProblemView(new ProblemViewModel());

        Assert.Null(view.FindControl<ComboBox>("ProblemBox")!.FindLogicalAncestorOfType<Expander>());
    }

    [Fact]
    public void Список_Задач_Стоит_В_Главном_Окне_Панели()
    {
        var view = new ProblemView(new ProblemViewModel());

        Assert.NotNull(view.FindControl<ComboBox>("ProblemBox"));
    }

    [Fact]
    public void Выбор_Задачи_Остался_Без_Старой_Шапки()
    {
        var view = new ProblemView(new ProblemViewModel());
        var box = view.FindControl<ComboBox>("ProblemBox")!;

        Assert.NotNull(box);
        Assert.Null(view.FindControl<Grid>("PanelHeader"));
        Assert.Null(view.FindControl<Button>("PreviousButton"));
        Assert.Null(view.FindControl<Button>("NextButton"));
    }

    [Fact]
    public void Заголовок_Задачи_Виден_На_Телефоне()
    {
        var model = new ProblemViewModel();
        var view = new ProblemView(model);
        Arrange(view);

        var heading = view.FindControl<TextBlock>("Heading")!;
        Assert.True(heading.IsVisible, "заголовок задачи скрыт на телефоне");
        Assert.Equal("Задача 1", heading.Text);
        Assert.Equal("ЗАДАЧА 1 · АТАРИ", model.ProblemEyebrow);
        Assert.Equal("Задача 1", model.ProblemHeading);
    }

    [Fact]
    public void Управление_Задачей_Собрано_В_Одну_Строку()
    {
        // Макет learn-problems: четыре кнопки в одной строке, все с подписями и целью 48 DIP.
        var view = new ProblemView(new ProblemViewModel());
        Arrange(view);

        var actions = view.FindControl<Grid>("PanelActions")!;
        var buttons = actions.GetLogicalChildren().OfType<Button>().ToArray();

        Assert.Equal(4, buttons.Length);
        Assert.True(actions.Bounds.Height <= 56, $"строка управления {actions.Bounds.Height:F0} точек");

        Assert.All(
            buttons,
            button =>
            {
                Assert.True(button.Bounds.Height >= 48, $"{button.Name}: высота {button.Bounds.Height:F0} меньше 48");
                Assert.True(!string.IsNullOrWhiteSpace(button.Content?.ToString()), $"{button.Name}: нет подписи");
                Assert.True(
                    button.Bounds.Right <= actions.Bounds.Width + 1,
                    $"{button.Name} вылезла за строку: {button.Bounds.Right:F0} > {actions.Bounds.Width:F0}");
            });
    }

    [Fact]
    public void Кнопки_Задачи_Идут_Порядком_Макета_И_Имеют_Классы()
    {
        var view = new ProblemView(new ProblemViewModel());
        Arrange(view);

        var actions = view.FindControl<Grid>("PanelActions")!;
        var buttons = actions.GetLogicalChildren().OfType<Button>()
            .OrderBy(button => button.Bounds.Left)
            .ToArray();

        Assert.Equal<string>(
            ["HintButton", "BackButton", "ResetButton", "NextProblemButton"],
            buttons.Select(button => button.Name ?? string.Empty).ToArray());
        Assert.Equal<string>(
            ["Подсказка", "Отменить ход", "Заново", "Ещё задача"],
            buttons.Select(button => button.Content?.ToString() ?? string.Empty).ToArray());

        Assert.Contains("app-ghost", view.FindControl<Button>("HintButton")!.Classes);
        Assert.Contains("app-action", view.FindControl<Button>("BackButton")!.Classes);
        Assert.Contains("app-action", view.FindControl<Button>("ResetButton")!.Classes);
        Assert.Contains("app-primary", view.FindControl<Button>("NextProblemButton")!.Classes);
    }

    [Fact]
    public void Кнопка_Ещё_Задача_Переключает_Задачу()
    {
        var model = new ProblemViewModel();
        var view = new ProblemView(model);
        var button = view.FindControl<Button>("NextProblemButton")!;

        Assert.True(button.IsEnabled, "«Ещё задача» недоступна на первой задаче");
        Assert.Equal(0, model.SelectedIndex);

        Click(button);

        Assert.Equal(1, model.SelectedIndex);
    }

    [Fact]
    public void Чип_Вердикта_Скрыт_До_Попытки()
    {
        var view = new ProblemView(new ProblemViewModel());
        Arrange(view);

        var chip = view.FindControl<Border>("VerdictChip")!;
        var text = view.FindControl<TextBlock>("VerdictChipText")!;

        Assert.False(chip.IsVisible, "чип вердикта виден до первой попытки");
        Assert.Equal(string.Empty, text.Text ?? string.Empty);
    }

    [Fact]
    public void Чип_Вердикта_Берёт_Радиус_Из_Стиля_Без_Локального_999()
    {
        var directory = System.IO.Path.GetDirectoryName(typeof(ProblemViewTests).Assembly.Location)!;
        var markup = File.ReadAllText(System.IO.Path.Combine(directory, "Views", "ProblemView.axaml"));
        var element = Regex.Match(
            markup,
            "<Border\\s+x:Name=\"VerdictChip\"[^>]*>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.True(element.Success, "в ProblemView.axaml нет VerdictChip");
        Assert.DoesNotContain("CornerRadius=", element.Value, StringComparison.Ordinal);

        var style = Regex.Match(
            markup,
            "<Style\\s+Selector=\"Border\\.verdict-chip\"\\s*>(?<body>.*?)</Style>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));
        Assert.True(style.Success, "нет стиля Border.verdict-chip");
        Assert.Contains("Property=\"CornerRadius\" Value=\"{DynamicResource AppRadiusPill}\"", style.Groups["body"].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Чип_Вердикта_Показывает_Отказ_После_Неверного_Хода()
    {
        var model = new ProblemViewModel();
        var view = new ProblemView(model);
        model.Play(ForeignMove(model));

        var chip = view.FindControl<Border>("VerdictChip")!;
        var text = view.FindControl<TextBlock>("VerdictChipText")!;

        Assert.True(chip.IsVisible, "чип вердикта не показан после неверного хода");
        Assert.Equal("Пока не то", text.Text);
        Assert.Contains("bad", chip.Classes);
        Assert.Contains("verdict-chip", chip.Classes);
        Assert.Equal(1, chip.BorderThickness.Left);
        Assert.False(view.FindControl<Avalonia.Controls.Shapes.Path>("VerdictChipIcon")!.IsVisible);
        Assert.True(view.FindControl<Avalonia.Controls.Shapes.Path>("VerdictChipCrossIcon")!.IsVisible);
    }

    [Fact]
    public void Чип_Вердикта_Показывает_Верно_После_Правильного_Хода()
    {
        var model = new ProblemViewModel();
        var view = new ProblemView(model);
        model.Play(model.AcceptedMoves[0].Point);

        var chip = view.FindControl<Border>("VerdictChip")!;
        var text = view.FindControl<TextBlock>("VerdictChipText")!;

        Assert.True(chip.IsVisible, "чип вердикта не показан после верного хода");
        Assert.Equal("Верно!", text.Text);
        Assert.Contains("ok", chip.Classes);
        Assert.Contains("verdict-chip", chip.Classes);
        Assert.Equal(1, chip.BorderThickness.Left);
        Assert.True(view.FindControl<Avalonia.Controls.Shapes.Path>("VerdictChipIcon")!.IsVisible);
        Assert.False(view.FindControl<Avalonia.Controls.Shapes.Path>("VerdictChipCrossIcon")!.IsVisible);
    }

    [Fact]
    public void Чип_Вердикта_Скрывается_После_Смены_Задачи()
    {
        var model = new ProblemViewModel();
        var view = new ProblemView(model);
        model.Play(model.AcceptedMoves[0].Point);
        Assert.True(view.FindControl<Border>("VerdictChip")!.IsVisible);

        model.Next();

        var chip = view.FindControl<Border>("VerdictChip")!;
        Assert.False(chip.IsVisible, "чип прошлой задачи остался после перехода к следующей");
        Assert.Equal(string.Empty, view.FindControl<TextBlock>("VerdictChipText")!.Text ?? string.Empty);
    }

    [Fact]
    public void Подсказка_Не_Показывает_Чип_Вердикта()
    {
        var model = new ProblemViewModel();
        var view = new ProblemView(model);

        model.ShowHint();

        Assert.True(model.HasVerdict, "подсказка не дала строку вердикта");
        Assert.False(view.FindControl<Border>("VerdictChip")!.IsVisible, "подсказка не должна показывать чип вердикта");
    }

    [Fact]
    public void Счётчик_Попыток_Растёт_И_Показывается_В_Панели()
    {
        var model = new ProblemViewModel();
        var view = new ProblemView(model);
        var attempts = view.FindControl<TextBlock>("AttemptsText")!;

        Assert.Equal("Попыток: 0", attempts.Text);

        model.Play(model.AcceptedMoves[0].Point);

        Assert.Equal("Попыток: 1", attempts.Text);
        Assert.Contains("Попыток: 1", attempts.Text);

        model.Next();
        Assert.Equal("Попыток: 0", attempts.Text);

        model.Select(0);
        model.Play(model.AcceptedMoves[0].Point);
        Assert.Equal("Попыток: 1", attempts.Text);
        model.Reset();
        Assert.Equal("Попыток: 0", attempts.Text);

        model.Play(model.AcceptedMoves[0].Point);
        model.Back();
        Assert.Equal("Попыток: 0", attempts.Text);
    }

    [Fact]
    public void Условие_Задачи_Занимает_Большую_Часть_Панели()
    {
        // Полезная площадь важнее управления: текст задачи получает больше половины панели.
        var view = new ProblemView(new ProblemViewModel());
        Arrange(view);

        var panel = view.FindControl<Border>("Panel")!;
        var scroll = view.FindControl<ScrollViewer>("Conditions")!;

        Assert.True(
            scroll.Bounds.Height >= panel.Bounds.Height * 0.5,
            $"текст {scroll.Bounds.Height:F0} из панели {panel.Bounds.Height:F0}");
    }

    [Fact]
    public void Отдельной_Свёртки_Условия_В_Панели_Нет()
    {
        // Свёртка «Условие» говорила то же, что цель, и прятала под своим заголовком формулировку
        // задачи (замечание пользователя 2026-10-04). Разметка больше не знает ни одного Expander.
        var view = new ProblemView(new ProblemViewModel());

        Assert.Empty(view.GetLogicalDescendants().OfType<Expander>());
    }

    [Fact]
    public void Цель_Показывается_Формулировкой_Задачи()
    {
        var view = new ProblemView(new ProblemViewModel());
        var goal = view.FindControl<TextBlock>("Goal")?.Text ?? string.Empty;

        Assert.StartsWith("Цель:", goal, StringComparison.Ordinal);
        Assert.Contains(view.ViewModel.GoalText, goal, StringComparison.Ordinal);
        Assert.DoesNotContain("решение источника", goal, StringComparison.Ordinal);
    }

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Ищет легальный пустой ход, который задача не принимает.</summary>
    /// <param name="model">Модель задачи.</param>
    /// <returns>Точка заведомо неверного хода.</returns>
    private static GoPoint ForeignMove(ProblemViewModel model)
    {
        foreach (var point in model.Board.AllPoints())
        {
            if (!model.Board.IsEmpty(point))
            {
                continue;
            }

            if (model.AcceptedMoves.Any(move => move.Point == point))
            {
                continue;
            }

            if (model.Board.IsLegal(Move.Play(point, model.Current.SolverColor)).IsSuccess)
            {
                return point;
            }
        }

        throw new InvalidOperationException("Нет легального постороннего хода.");
    }

    /// <summary>Укладывает вид в размер телефона: раскладку вид выбирает по своему размеру.</summary>
    /// <param name="view">Вид задач.</param>
    /// <remarks>
    /// Содержимое укладывается напрямую: без окна и темы шаблон <see cref="UserControl"/>
    /// не создаётся, и вложенные элементы остаются нулевого размера (проверено прогоном).
    /// </remarks>
    private static void Arrange(ProblemView view)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            view.Measure(new Size(380, 780));
            view.Arrange(new Rect(0, 0, 380, 780));

            if (view.Content is Control content)
            {
                content.Measure(new Size(380, 780));
                content.Arrange(new Rect(0, 0, 380, 780));
            }
        }
    }
}

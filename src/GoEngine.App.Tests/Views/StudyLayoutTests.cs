using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;

namespace GoEngine.App.Tests;

/// <summary>Тесты раскладки обучения и разбора партий: управление внизу, текст — в середине.</summary>
/// <remarks>
/// Замечание пользователя 2026-10-10: на телефоне управление занимало четверть экрана, а выбор
/// урока и партии «уезжал» при прокрутке текста. Панель перестроена в три полосы: шапка с выбором,
/// прокручиваемый текст и одна строка управления. Эти тесты сторожат решение числами:
/// строка управления — одна и не выше 52 точек, полезный текст занимает больше половины панели,
/// а выбор материала стоит в шапке и не прокручивается.
/// </remarks>
public sealed class StudyLayoutTests
{
    [Fact]
    public void Выбор_Урока_Остался_Без_Старой_Шапки()
    {
        var view = new LessonView(new LessonViewModel());
        var box = view.FindControl<ComboBox>("LessonBox")!;

        Assert.NotNull(box);
        Assert.Null(view.FindControl<Grid>("PanelHeader"));
        Assert.Null(view.FindControl<Button>("GlossaryButton"));
        Assert.Null(view.FindControl<Button>("PreviousLessonButton"));
    }

    [Fact]
    public void Выбор_Партии_Остался_Без_Старой_Шапки()
    {
        var view = new ReviewView(new ReviewViewModel());
        var box = view.FindControl<ComboBox>("GameBox")!;

        Assert.NotNull(box);
        Assert.Null(view.FindControl<Grid>("PanelHeader"));
        Assert.Null(view.FindControl<Button>("GlossaryButton"));
        Assert.Null(view.FindControl<Button>("PreviousGameButton"));
    }

    [Fact]
    public void В_Разборе_Нет_Лишней_Строки_Подсказки_И_Заново()
    {
        var view = new ReviewView(new ReviewViewModel());
        var hint = view.FindControl<Button>("HintButton")!;
        var reset = view.FindControl<Button>("ResetButton")!;

        Assert.Null(hint.FindLogicalAncestorOfType<ScrollViewer>());
        Assert.Null(reset.FindLogicalAncestorOfType<ScrollViewer>());
    }

    [Fact]
    public void Кнопки_Урока_Подписаны_И_Оформлены_По_Макету()
    {
        // Макет learn-lessons: четыре подписанные кнопки одной строки; «Подсказка» — призрачная,
        // «Назад» и «Заново» — вторичные, «Далее» — главная.
        var view = new LessonView(new LessonViewModel());
        var expected = new (string Name, string Label, string Class)[]
        {
            ("HintButton", "Подсказка", "app-ghost"),
            ("BackButton", "Назад", "app-action"),
            ("ResetButton", "Заново", "app-action"),
            ("NextButton", "Далее", "app-primary")
        };

        foreach (var (name, label, cssClass) in expected)
        {
            var button = view.FindControl<Button>(name)!;
            Assert.Equal(label, button.Content);
            Assert.Contains(cssClass, button.Classes);
            Assert.Contains("study-action", button.Classes);
        }
    }

    [Fact]
    public void Кнопки_Урока_Подписаны_И_Цель_Не_Меньше_48()
    {
        var view = new LessonView(new LessonViewModel());
        Arrange(view);

        var actions = view.FindControl<Grid>("PanelActions")!;

        foreach (var name in new[] { "HintButton", "BackButton", "ResetButton", "NextButton" })
        {
            var button = view.FindControl<Button>(name)!;

            Assert.True(!string.IsNullOrWhiteSpace(button.Content?.ToString()), $"{name}: нет подписи");
            Assert.True(button.Bounds.Height >= 48, $"{name}: высота {button.Bounds.Height:F0} меньше 48");
            Assert.True(button.Bounds.Width > 0, $"{name}: кнопка не измерена");
            Assert.True(button.Bounds.Right <= actions.Bounds.Width + 1, $"{name}: кнопка вылезла за строку");
        }
    }

    [Fact]
    public void Урок_Показывает_Верхний_Eyebrow_И_Точки_Шагов()
    {
        var model = new LessonViewModel();
        var view = new LessonView(model);

        var eyebrow = view.FindControl<TextBlock>("LessonEyebrowText")!;
        var dots = view.FindControl<StackPanel>("StepDots")!;

        Assert.Equal(model.LessonEyebrow, eyebrow.Text);
        Assert.Equal(model.LessonEyebrow.ToUpperInvariant(), eyebrow.Text);
        Assert.StartsWith("УРОК ", eyebrow.Text);
        Assert.Equal(model.StepCount, dots.Children.Count);
        Assert.All(dots.Children.OfType<Border>(), dot => Assert.Contains("step-dot", dot.Classes));
        Assert.Equal(model.StepNumber, dots.Children.OfType<Border>().Count(dot => dot.Classes.Contains("on")));

        var before = model.StepNumber;

        if (model.CanGoNext)
        {
            model.Next();
            Assert.NotEqual(before, model.StepNumber);
            Assert.Equal(model.StepNumber, dots.Children.OfType<Border>().Count(dot => dot.Classes.Contains("on")));
        }
    }

    [Fact]
    public void Разбор_Не_Показывает_Надзаголовок_И_Номер_Партии_Но_Оставляет_Оценку()
    {
        var model = new ReviewViewModel();
        var view = new ReviewView(model);

        Assert.Null(view.FindControl<TextBlock>("ReviewEyebrowText"));
        Assert.Null(view.FindControl<TextBlock>("Heading"));
        Assert.DoesNotContain("РАЗБОР ПАРТИИ", AllTexts(view));
        Assert.DoesNotContain(AllTexts(view), text => text.StartsWith("Партия №", StringComparison.Ordinal));

        var bar = view.FindControl<ProgressBar>("CostProgress")!;
        Assert.True(bar.IsVisible);
        Assert.Equal(0d, bar.Value);
        Assert.Equal(model.PositionAssessmentText, view.FindControl<TextBlock>("AssessmentText")!.Text);
        Assert.StartsWith("Оценка позиции ", view.FindControl<TextBlock>("AssessmentText")!.Text);
    }

    [Fact]
    public void Управление_Урока_Собрано_В_Одну_Строку()
    {
        var view = new LessonView(new LessonViewModel());
        Arrange(view);

        WithoutOverflow(view.FindControl<Grid>("PanelActions")!, 4);
    }

    [Fact]
    public void Управление_Разбора_Собрано_В_Одну_Строку()
    {
        var view = new ReviewView(new ReviewViewModel());
        Arrange(view);

        WithoutOverflow(view.FindControl<Grid>("PanelActions")!, 2);
        Assert.Contains("app-action", view.FindControl<Button>("BackButton")!.Classes);
        Assert.Contains("app-primary", view.FindControl<Button>("NextButton")!.Classes);
    }

    [Fact]
    public void Текст_Урока_Занимает_Большую_Часть_Панели()
    {
        var view = new LessonView(new LessonViewModel());
        Arrange(view);

        var panel = view.FindControl<Border>("Panel")!;
        var scroll = view.FindControl<ScrollViewer>("NoteScroll")!;

        Assert.True(
            scroll.Bounds.Height >= panel.Bounds.Height * 0.5,
            $"текст {scroll.Bounds.Height:F0} из панели {panel.Bounds.Height:F0}");
    }

    [Fact]
    public void Текст_Разбора_Занимает_Большую_Часть_Панели()
    {
        var view = new ReviewView(new ReviewViewModel());
        Arrange(view);

        var panel = view.FindControl<Border>("Panel")!;
        var scroll = view.FindControl<ScrollViewer>("NoteScroll")!;

        Assert.True(
            scroll.Bounds.Height >= panel.Bounds.Height * 0.5,
            $"разбор {scroll.Bounds.Height:F0} из панели {panel.Bounds.Height:F0}");
    }

    [Fact]
    public void Главное_Действие_Урока_Основное_И_В_Общей_Строке()
    {
        // Макет learn-lessons: четыре равные кнопки в одной строке, «Далее» — акцентная (app-primary).
        var view = new LessonView(new LessonViewModel());
        Arrange(view);

        var next = view.FindControl<Button>("NextButton")!;
        var hint = view.FindControl<Button>("HintButton")!;

        Assert.Contains("app-primary", next.Classes);
        Assert.True(next.Bounds.Width > 0, "«Далее» не измерена");
        Assert.True(Math.Abs(next.Bounds.Width - hint.Bounds.Width) <= 1, "кнопки строки должны быть равной ширины");
    }

    /// <summary>Проверяет, что управление уложилось в одну строку и ничего не вылезло.</summary>
    /// <param name="actions">Строка управления.</param>
    /// <param name="count">Сколько кнопок в ней ожидается.</param>
    private static void WithoutOverflow(Grid actions, int count)
    {
        var buttons = actions.GetLogicalChildren().OfType<Button>().ToArray();

        Assert.Equal(count, buttons.Length);
        Assert.True(actions.Bounds.Height <= 52, $"строка управления {actions.Bounds.Height:F0} точек");

        Assert.All(
            buttons,
            button => Assert.True(
                button.Bounds.Right <= actions.Bounds.Width + 1,
                $"кнопка вылезла за строку: {button.Bounds.Right:F0} > {actions.Bounds.Width:F0}"));
    }

    /// <summary>Собирает тексты всех надписей вида: по ним видно, что удалённые строки не вернулись.</summary>
    /// <param name="view">Вид раздела.</param>
    /// <returns>Тексты надписей.</returns>
    private static string[] AllTexts(UserControl view) => view
        .GetLogicalDescendants()
        .OfType<TextBlock>()
        .Select(text => text.Text ?? string.Empty)
        .ToArray();

    /// <summary>Укладывает вид в размер телефона: раскладку вид выбирает по своему размеру.</summary>
    /// <param name="view">Вид раздела.</param>
    /// <remarks>
    /// Содержимое вида укладывается напрямую: без окна и темы шаблон <see cref="UserControl"/>
    /// не создаётся, и вложенные элементы остаются нулевого размера — проверка «сколько места
    /// занимает управление» превратилась бы в проверку нулей (проверено прогоном).
    /// </remarks>
    private static void Arrange(UserControl view)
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

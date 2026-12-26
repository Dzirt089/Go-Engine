using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;
using GoEngine.App.Controls;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;

namespace GoEngine.App.Tests;

/// <summary>Вердикт задачи: полный текст в прокрутке, закреплённая полоса — две строки с многоточием.</summary>
/// <remarks>
/// Замечание ревью Task 9: строка вердикта показывала заглушку до первого хода. Теперь чип
/// «Верно!» / «Пока не то» привязан к состоянию реальной попытки
/// (<see cref="ProblemViewModel.HasVerdictChip"/>), скрыт до хода и после смены задачи.
/// По <c>docs/03-application.md:194-195</c> длинный разбор не вытесняет кнопки: в закреплённой
/// полосе вердикт занимает две строки с многоточием, а полный текст остаётся в прокрутке условия.
/// </remarks>
public sealed class ProblemVerdictBarTests
{
    [Fact]
    public void Вердикт_Стоит_Над_Кнопками_Вне_Прокрутки()
    {
        var model = new ProblemViewModel();
        var view = new ProblemView(model);
        Solve(model);
        Arrange(view);

        var bar = view.FindControl<Border>("VerdictBar")!;
        var actions = view.FindControl<Grid>("PanelActions")!;

        Assert.True(bar.IsVisible, "полоса вердикта скрыта после решения");
        Assert.Null(bar.FindLogicalAncestorOfType<ScrollViewer>());
        Assert.True(
            bar.Bounds.Bottom <= actions.Bounds.Top + 0.5,
            $"вердикт ниже кнопок: {bar.Bounds.Bottom:F0} > {actions.Bounds.Top:F0}");
    }

    [Fact]
    public void Вердикт_Скрыт_До_Первого_Хода()
    {
        var view = new ProblemView(new ProblemViewModel());
        Arrange(view);

        var bar = view.FindControl<Border>("VerdictBar")!;
        var pinned = view.FindControl<TextBlock>("VerdictPinned")!;

        Assert.False(bar.IsVisible, "полоса вердикта видна до первого хода");
        Assert.True(string.IsNullOrEmpty(pinned.Text), $"вердикт до хода: «{pinned.Text}»");
    }

    [Fact]
    public void Вердикт_В_Закреплённой_Полосе_Две_Строки_С_Многоточием()
    {
        // Документация (docs/03-application.md:194-195): в закреплённой полосе — две строки
        // с многоточием, чтобы длинный разбор не вытеснял «Задача решена» и кнопки за экран.
        // Полный текст при этом остаётся в прокрутке (см. следующий тест).
        var model = new ProblemViewModel();
        var view = new ProblemView(model);
        Solve(model);

        var pinned = view.FindControl<TextBlock>("VerdictPinned")!;

        Assert.Equal(2, pinned.MaxLines);
        Assert.Equal(TextTrimming.CharacterEllipsis, pinned.TextTrimming);
        Assert.Equal(TextWrapping.Wrap, pinned.TextWrapping);
        Assert.Equal(model.Verdict, pinned.Text ?? string.Empty);
    }

    [Fact]
    public void Решение_Показывает_Вердикт_И_Не_Двигает_Кнопки()
    {
        var model = new ProblemViewModel();
        var view = new ProblemView(model);
        Arrange(view);

        var actions = view.FindControl<Grid>("PanelActions")!;
        var board = view.FindControl<BoardControl>("Board")!;
        var actionsTop = actions.Bounds.Top;
        var boardTop = board.Bounds.Top;
        var boardHeight = board.Bounds.Height;

        Solve(model);
        Arrange(view);

        Assert.True(model.IsSolved, "задача не решена: вердикт решения не проверить");
        Assert.StartsWith(
            ProblemViewModel.SolvedText,
            view.FindControl<TextBlock>("VerdictPinned")!.Text ?? string.Empty,
            StringComparison.Ordinal);
        Assert.Equal(actionsTop, actions.Bounds.Top, 1);
        Assert.Equal(boardTop, board.Bounds.Top, 1);
        Assert.Equal(boardHeight, board.Bounds.Height, 1);
    }

    [Fact]
    public void Полный_Вердикт_Остаётся_В_Прокрутке()
    {
        var model = new ProblemViewModel();
        var view = new ProblemView(model);

        Solve(model);

        var full = view.FindControl<TextBlock>("Verdict")!;
        var scroll = view.FindControl<ScrollViewer>("Conditions")!;

        Assert.Equal(model.Verdict, full.Text ?? string.Empty);
        Assert.Equal(TextWrapping.Wrap, full.TextWrapping);
        Assert.NotEqual(TextTrimming.CharacterEllipsis, full.TextTrimming);
        Assert.Same(scroll, full.FindLogicalAncestorOfType<ScrollViewer>());
    }

    /// <summary>Доводит задачу до решения по принимаемым ходам.</summary>
    /// <param name="model">Модель задач.</param>
    private static void Solve(ProblemViewModel model)
    {
        var guard = 0;

        while (!model.IsSolved && guard++ < 30 && model.AcceptedMoves.Count > 0)
        {
            model.Play(model.AcceptedMoves[0].Point);
        }
    }

    /// <summary>Укладывает вид в размер телефона: раскладку вид выбирает по своему размеру.</summary>
    /// <param name="view">Вид задач.</param>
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

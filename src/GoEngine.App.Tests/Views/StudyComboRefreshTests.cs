using Avalonia.Controls;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Списки уроков и партий обновляют подписи с отметками после хода и завершения.</summary>
/// <remarks>
/// Регрессия аудита режимов обучения: <c>SyncLessonBox</c>/<c>SyncGameBox</c> вызывались только
/// при смене выбранного элемента, а не при изменении <see cref="LessonViewModel.Labels"/> /
/// <see cref="ReviewViewModel.Labels"/>. В поле выбора оставались старые подписи без «▸» и «✓».
/// </remarks>
public sealed class StudyComboRefreshTests
{
    [Fact]
    public void Урок_После_Далее_Показывает_Отметку_Начала()
    {
        var model = new LessonViewModel(LessonLibrary.All, StudyProgress.Empty);
        var view = new LessonView(model);
        var box = view.FindControl<ComboBox>("LessonBox")!;

        model.Next();

        var items = Assert.IsAssignableFrom<IReadOnlyList<string>>(box.ItemsSource);
        Assert.StartsWith("▸", items[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Урок_После_Завершения_Показывает_Галочку()
    {
        var model = new LessonViewModel(LessonLibrary.All, StudyProgress.Empty);
        var view = new LessonView(model);
        var box = view.FindControl<ComboBox>("LessonBox")!;
        var guard = 0;

        while (!model.IsCompleted && guard++ < 300)
        {
            if (model.HintPoint is { } hint)
            {
                model.Play(hint);
                continue;
            }

            if (model.CanHint)
            {
                model.ShowHint();
                continue;
            }

            if (!model.CanGoNext)
            {
                break;
            }

            model.Next();
        }

        Assert.True(model.IsCompleted, "урок не пройден");
        var items = Assert.IsAssignableFrom<IReadOnlyList<string>>(box.ItemsSource);
        Assert.StartsWith("✓", items[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Разбор_После_Далее_Показывает_Отметку_Начала()
    {
        var game = new ReviewGame(
            "test-combo",
            "Тестовая партия",
            "Два хода для проверки подписи.",
            "тест",
            "Чёрные и белые",
            "B+R",
            GoEngine.Core.BoardSize.Size9,
            GoEngine.Core.Komi.For9x9,
            [
                GoEngine.Core.Move.Play(new GoEngine.Core.Point(4, 4), GoEngine.Core.StoneColor.Black),
                GoEngine.Core.Move.Play(new GoEngine.Core.Point(5, 5), GoEngine.Core.StoneColor.White)
            ],
            []);
        var model = new ReviewViewModel([game], StudyProgress.Empty);
        var view = new ReviewView(model);
        var box = view.FindControl<ComboBox>("GameBox")!;

        model.Next();

        var items = Assert.IsAssignableFrom<IReadOnlyList<string>>(box.ItemsSource);
        Assert.StartsWith("▸", items[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Разбор_После_Завершения_Показывает_Галочку()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, StudyProgress.Empty);
        var view = new ReviewView(model);
        var box = view.FindControl<ComboBox>("GameBox")!;
        var guard = 0;

        while (!model.IsCompleted && guard++ < model.MoveCount + 10)
        {
            if (model.IsQuiz)
            {
                model.Play(model.QuizPoints[0]);
            }

            model.Next();
        }

        Assert.True(model.IsCompleted, "партия не разобрана");
        var items = Assert.IsAssignableFrom<IReadOnlyList<string>>(box.ItemsSource);
        Assert.StartsWith("✓", items[0], StringComparison.Ordinal);
    }
}

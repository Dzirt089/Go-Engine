using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Цвет камня в руке: в запрещённых состояниях его нет, а не пустой цвет.</summary>
/// <remarks>
/// <see cref="StoneColor.Empty"/> — цвет пустой точки доски, а не признак «камня в руке нет».
/// Поэтому модели представления отдают <c>null</c>, когда ход недоступен: на паузе, после итога,
/// в решённой задаче, на объяснении урока и вне вопроса разбора (A6).
/// </remarks>
public sealed class PreviewColorTests
{
    [Fact]
    public void В_Партии_На_Паузе_Камня_В_Руке_Нет()
    {
        var model = TestViewModel.Create();

        Assert.Equal(StoneColor.Black, model.ToMoveColor);

        model.StartGame();
        model.PauseGame();

        Assert.True(model.IsGamePaused);
        Assert.Null(model.ToMoveColor);
    }

    [Fact]
    public void После_Итога_Партии_Камня_В_Руке_Нет()
    {
        var model = TestViewModel.Create();
        model.StartGame();

        Assert.True(model.FinishGame());
        Assert.True(model.HasOutcome);
        Assert.Null(model.ToMoveColor);
    }

    [Fact]
    public void На_Объяснении_Урока_Камня_В_Руке_Нет()
    {
        var model = new LessonViewModel();

        Assert.False(model.IsStepTask);
        Assert.Null(model.ToMoveColor);

        model.Next();

        Assert.True(model.IsStepTask);
        Assert.NotNull(model.ToMoveColor);
    }

    [Fact]
    public void В_Решённой_Задаче_Камня_В_Руке_Нет()
    {
        var model = new ProblemViewModel();

        Assert.NotNull(model.ToMoveColor);

        var guard = 0;

        while (!model.IsSolved && guard++ < 8)
        {
            Assert.NotEmpty(model.AcceptedMoves);
            model.Play(model.AcceptedMoves[0].Point);
        }

        Assert.True(model.IsSolved);
        Assert.Null(model.ToMoveColor);
    }

    [Fact]
    public void Вне_Вопроса_Разбора_Камня_В_Руке_Нет()
    {
        var game = new ReviewGame(
            "preview9",
            "Тестовая партия",
            "Проверка предпросмотра",
            "движок",
            "вы и движок",
            "ничья",
            BoardSize.Size9,
            Komi.For(BoardSize.Size9),
            [
                Move.Play(new Point(3, 3), StoneColor.Black),
                Move.Play(new Point(4, 4), StoneColor.White)
            ],
            []);
        var model = new ReviewViewModel([game], null, null);

        Assert.False(model.IsQuiz);
        Assert.Null(model.ToMoveColor);
    }

    [Fact]
    public void На_Вопросе_Разбора_Камень_В_Руке_Есть()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);

        while (!model.IsQuiz && !model.IsCompleted)
        {
            model.Next();
        }

        Assert.True(model.IsQuiz);
        Assert.NotNull(model.ToMoveColor);
    }
}

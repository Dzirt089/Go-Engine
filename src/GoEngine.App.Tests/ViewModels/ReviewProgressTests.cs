using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Прогресс разбора партий: выбор партии помнит место, отметка и последний ход не теряются.</summary>
/// <remarks>
/// Регрессия аудита режимов обучения: «Далее/Назад» по партиям создавали новую сессию с нулевого
/// хода и записывали <c>SaveGame(id, 0, false)</c>, затирая сохранённое место и отметку «✓».
/// </remarks>
public sealed class ReviewProgressTests
{
    [Fact]
    public void Выбор_Партии_Открывает_Сохранённый_Ход_И_Не_Меняет_Прогресс()
    {
        var games = ReviewLibrary.All;
        var progress = StudyProgress.Empty;
        var second = games[1];
        progress.SaveGame(second.Id, 12, completed: false);
        progress.SaveGame(games[0].Id, 0, completed: false);
        var model = new ReviewViewModel(games, progress);

        model.SelectGame(1);

        Assert.Equal(12, model.MoveNumber);
        Assert.Equal(12, progress.ForGame(second.Id)?.Step);
    }

    [Fact]
    public void Стрелка_К_Следующей_Партии_Открывает_Сохранённый_Ход()
    {
        var games = ReviewLibrary.All;
        var progress = StudyProgress.Empty;
        var second = games[1];
        progress.SaveGame(second.Id, 12, completed: false);
        progress.SaveGame(games[0].Id, 0, completed: false);
        var model = new ReviewViewModel(games, progress);

        model.NextGame();

        Assert.Equal(12, model.MoveNumber);
        Assert.Equal(12, progress.ForGame(second.Id)?.Step);
    }

    [Fact]
    public void Возврат_К_Пройденной_Партии_Сохраняет_Галочку_И_Счётчик()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, StudyProgress.Empty);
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
        Assert.True(model.IsGameCompleted, "партия не отмечена как разобранная");
        var caption = model.ListCaption;
        var label = model.Labels[0];

        model.NextGame();
        model.PreviousGame();

        Assert.True(model.IsGameCompleted, "отметка разобранной партии пропала после возврата");
        Assert.Equal(caption, model.ListCaption);
        Assert.Equal(label, model.Labels[0]);
    }

    [Fact]
    public void После_Назад_Метка_Последнего_Хода_Совпадает_С_Ходом()
    {
        var model = new ReviewViewModel([TwoMoveGame()], null, null);
        model.Next();
        model.Next();
        Assert.Equal(new Point(5, 5), model.LastMove);

        model.Back();

        Assert.Equal(1, model.MoveNumber);
        Assert.Equal(new Point(4, 4), model.LastMove);

        model.Back();

        Assert.Equal(0, model.MoveNumber);
        Assert.Null(model.LastMove);
    }

    [Fact]
    public void Восстановленный_Ход_Помнит_Последний_Ход()
    {
        var game = TwoMoveGame();
        var progress = StudyProgress.Empty;
        progress.SaveGame(game.Id, 2, completed: false);

        var model = new ReviewViewModel([game], progress, null);

        Assert.Equal(2, model.MoveNumber);
        Assert.Equal(new Point(5, 5), model.LastMove);
    }

    [Fact]
    public void Переход_Сообщает_О_Цене_Хода()
    {
        var model = new ReviewViewModel([TwoMoveGame()], null, null);
        List<string> changed = [];
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        model.Next();

        Assert.Contains(nameof(ReviewViewModel.Cost), changed);
    }

    [Fact]
    public void Завершение_Партии_Сообщает_О_Смене_Отметки()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, StudyProgress.Empty);
        List<string> changed = [];
        var guard = 0;

        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        while (!model.IsCompleted && guard++ < model.MoveCount + 10)
        {
            if (model.IsQuiz)
            {
                model.Play(model.QuizPoints[0]);
            }

            model.Next();
        }

        Assert.Contains(nameof(ReviewViewModel.IsGameCompleted), changed);
    }

    /// <summary>Партия из двух ходов без вопросов и разбора: нужна только для проверки перехода.</summary>
    private static ReviewGame TwoMoveGame() => new(
        "test-review",
        "Тестовая партия",
        "Два хода для проверки перехода.",
        "тест",
        "Чёрные и белые",
        "B+R",
        BoardSize.Size9,
        Komi.For9x9,
        [Move.Play(new Point(4, 4), StoneColor.Black), Move.Play(new Point(5, 5), StoneColor.White)],
        []);
}

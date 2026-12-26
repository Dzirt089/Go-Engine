using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Анимация последнего хода: событие поднимается при смене хода, а не на каждый NotifyAll.</summary>
/// <remarks>
/// Регрессия аудита режимов обучения: <c>NotifyAll</c> поднимал <c>LastMove</c> всегда, и вид
/// перезапускал анимацию камня на подсказку и прочие действия, не менявшие позицию.
/// </remarks>
public sealed class StudyMoveSignalTests
{
    [Fact]
    public void Разбор_Подсказка_Не_Поднимает_Последний_Ход()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);

        while (!model.IsQuiz && !model.IsCompleted)
        {
            model.Next();
        }

        Assert.True(model.IsQuiz, "в библиотеке нет вопроса разбора");
        List<string?> names = [];
        model.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        model.ShowHint();

        Assert.DoesNotContain(nameof(ReviewViewModel.LastMove), names);
        Assert.DoesNotContain(nameof(ReviewViewModel.LastCaptured), names);
    }

    [Fact]
    public void Урок_Подсказка_Не_Поднимает_Последний_Ход()
    {
        var model = new LessonViewModel();

        while (!model.CanHint && model.CanGoNext)
        {
            model.Next();
        }

        Assert.True(model.CanHint, "в уроке нет подсказки");
        List<string?> names = [];
        model.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        model.ShowHint();

        Assert.DoesNotContain(nameof(LessonViewModel.LastMove), names);
        Assert.DoesNotContain(nameof(LessonViewModel.LastCaptured), names);
    }

    [Fact]
    public void Задача_Подсказка_Не_Поднимает_Последний_Ход()
    {
        var model = new ProblemViewModel([ProblemLibrary.ById("ts-008")!]);
        model.Play(model.AcceptedMoves[0].Point);
        Assert.NotNull(model.LastMove);
        Assert.True(model.CanHint, "в позиции нет подсказки");
        List<string?> names = [];
        model.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        model.ShowHint();

        Assert.DoesNotContain(nameof(ProblemViewModel.LastMove), names);
        Assert.DoesNotContain(nameof(ProblemViewModel.LastCaptured), names);
        Assert.Contains(nameof(ProblemViewModel.Verdict), names);
    }

    [Fact]
    public void Задача_Ход_Поднимает_Последний_Ход()
    {
        var model = new ProblemViewModel([ProblemLibrary.ById("ts-008")!]);
        List<string?> names = [];
        model.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        model.Play(model.AcceptedMoves[0].Point);

        Assert.Contains(nameof(ProblemViewModel.LastMove), names);
        Assert.Contains(nameof(ProblemViewModel.LastCaptured), names);
        Assert.Contains(nameof(ProblemViewModel.LastCapturedColor), names);
    }
}

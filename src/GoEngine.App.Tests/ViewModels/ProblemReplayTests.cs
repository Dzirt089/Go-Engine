using GoEngine.App.ViewModels;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Повторное решение задачи после отмены: разбор не дублирует ответы соперника.</summary>
/// <remarks>
/// Регрессия аудита режимов обучения: <c>Replies</c> накапливались между попытками, и строка
/// «Противодействие» в разборе повторяла один и тот же ответ соперника.
/// </remarks>
public sealed class ProblemReplayTests
{
    [Fact]
    public void После_Отмены_И_Повторного_Решения_Разбор_Не_Дублирует_Ответы()
    {
        var problem = ProblemLibrary.ById("ts-008")!;
        var model = new ProblemViewModel([problem]);
        Solve(model);
        var explanation = model.Explanation;

        Assert.True(model.IsSolved, "задача не решена");
        Assert.Contains("Противодействие", explanation, StringComparison.Ordinal);

        // Две отмены: вторая снимает ход решающего вместе с ответом соперника.
        model.Back();
        model.Back();
        Solve(model);

        Assert.True(model.IsSolved, "задача не решена повторно");
        Assert.Equal(explanation, model.Explanation);
    }

    /// <summary>Решает задачу по принимаемым ходам, пока она не решена.</summary>
    private static void Solve(ProblemViewModel model)
    {
        var guard = 0;

        while (!model.IsSolved && guard++ < 30 && model.AcceptedMoves.Count > 0)
        {
            model.Play(model.AcceptedMoves[0].Point);
        }
    }
}

using System.Globalization;
using System.Text;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.Tests;

/// <summary>Регрессии аудита корректности задач: цвет цели, горизонт 1 и лимиты разбора.</summary>
/// <remarks>
/// Каждая проверка закрывает доказанную находку G6: цели Eyes/Survive относились к чужой группе,
/// перебор при глубине 1 бросал исключение, а разбор SGF задачи не ограничивал вложенность,
/// число узлов и размер текста.
/// </remarks>
public sealed class ProblemAuditFixesTests
{
    [Theory]
    [InlineData("eyes")]
    [InlineData("survive")]
    public void Цели_Eyes_и_Survive_ЦелеваяГруппаЦветаРешающего(string goalName)
    {
        var goal = goalName == "eyes" ? ProblemGoal.Eyes : ProblemGoal.Survive;
        var problem = TwoEyesProblem(goal);

        Assert.Equal(StoneColor.Black, problem.TargetColor);
        Assert.Equal(6, problem.TargetPoints.Count);
    }

    [Theory]
    [InlineData("eyes")]
    [InlineData("survive")]
    public void Цели_Eyes_и_Survive_Проверка_Не_ЖалуетсяНаЦвет(string goalName)
    {
        var goal = goalName == "eyes" ? ProblemGoal.Eyes : ProblemGoal.Survive;
        var problem = TwoEyesProblem(goal);

        var report = ProblemChecker.Check(problem);

        Assert.DoesNotContain(report.Issues, issue => issue.Contains("ожидался", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("eyes")]
    [InlineData("survive")]
    public void Цели_Eyes_и_Survive_Достигнуты_На_ПозицииСДвумяГлазами(string goalName)
    {
        var goal = goalName == "eyes" ? ProblemGoal.Eyes : ProblemGoal.Survive;
        var problem = TwoEyesProblem(goal);
        var board = ProblemSetup.Build(problem.Size, problem.Stones).Value!;

        Assert.True(ProblemGoalCheck.IsAchieved(problem, board));
    }

    [Fact]
    public void ForcedCaptureDetailed_Глубина1_ПриХодеЗащиты_НеБросает()
    {
        var problem = EngineFixtures.Get("nakade");
        var board = ProblemSetup.Build(problem.Size, problem.Stones).Value!;

        var result = ProblemGoalCheck.ForcedCaptureDetailed(board, problem, 1, problem.TargetColor);

        Assert.False(result.Forced);
    }

    [Fact]
    public void ПроверкаDead_СГоризонтом1_НеБросает()
    {
        const string text = "(;SZ[9]GN[Горизонт один]GC[Убить белую группу.]GE[dead]GD[20]GX[1]GW[3]"
            + "PL[B]GT[bb]AB[cb]AB[bc]AW[bb];B[dd])";
        var parsed = ProblemSgf.Parse(text, "dead-depth-1");

        Assert.True(parsed.IsSuccess, parsed.Error);
        var report = ProblemChecker.Check(parsed.Value!);
        Assert.Equal("dead-depth-1", report.ProblemId);
    }

    [Fact]
    public void Разбор_СлишкомГлубокаяВложенность_Отказ()
    {
        var parsed = ProblemSgf.Parse(DeeplyNested(600), "deep");

        Assert.False(parsed.IsSuccess);
        Assert.Contains("глубок", parsed.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Разбор_СлишкомМногоУзлов_Отказ()
    {
        var builder = new StringBuilder("(;SZ[9]GN[Много узлов]GC[Условие]GE[reference]SO[test]PL[B]GT[aa]AB[aa]");

        for (var index = 0; index < 1100; index++)
        {
            builder.Append(";B[aa]");
        }

        builder.Append(')');

        var parsed = ProblemSgf.Parse(builder.ToString(), "many");

        Assert.False(parsed.IsSuccess);
        Assert.Contains("узл", parsed.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Разбор_СлишкомБольшойТекст_Отказ()
    {
        var text = "(;SZ[9]GN[Большой]GC[Условие]GE[reference]SO[test]PL[B]GT[aa]AB[aa];B[ba])"
            + new string(' ', 1_100_000);

        var parsed = ProblemSgf.Parse(text, "big");

        Assert.False(parsed.IsSuccess);
        Assert.Contains("больш", parsed.Error!, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Строит задачу с чёрной группой из трёх настоящих глаз-точек.</summary>
    /// <param name="goal">Цель задачи.</param>
    /// <returns>Задача с решающим чёрным.</returns>
    private static Problem TwoEyesProblem(ProblemGoal goal)
    {
        List<ProblemStone> stones =
        [
            ProblemStone.Black(1, 0),
            ProblemStone.Black(0, 1),
            ProblemStone.Black(1, 1),
            ProblemStone.Black(2, 1),
            ProblemStone.Black(3, 1),
            ProblemStone.Black(3, 0),
        ];
        var root = new ProblemNode([ProblemMove.Play(new Point(8, 8), StoneColor.Black, ProblemNode.Leaf)]);

        return new Problem(
            "audit-target-" + goal.Name,
            "Два глаза чёрных",
            BoardSize.Size9,
            new Komi(0),
            StoneColor.Black,
            goal,
            stones,
            new Point(1, 0),
            30,
            "Условие",
            root,
            checkDepth: 3);
    }

    /// <summary>Строит синтаксически корректное дерево с заданной глубиной вложенности.</summary>
    /// <param name="depth">Число вложенных вариантов.</param>
    /// <returns>Текст SGF задачи.</returns>
    private static string DeeplyNested(int depth)
    {
        var builder = new StringBuilder("(;SZ[9]GN[Глубокая]GC[Условие]GE[reference]SO[test]PL[B]GT[aa]AB[aa];B[aa]");

        for (var index = 0; index < depth; index++)
        {
            var color = index % 2 == 0 ? "W" : "B";
            builder.Append(CultureInfo.InvariantCulture, $"(;{color}[aa]");
        }

        builder.Append(')', depth + 1);

        return builder.ToString();
    }
}

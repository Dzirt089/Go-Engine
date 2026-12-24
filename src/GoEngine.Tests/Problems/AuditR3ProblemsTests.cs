using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.Tests;

/// <summary>Регрессии аудита раунда 3: разбор SGF задачи и JSON разбора партии.</summary>
public sealed class AuditR3ProblemsTests
{
    private const string ValidProblem =
        "(;GM[1]FF[4]CA[UTF-8]SZ[9]KM[5.5]GN[Тестовая задача]GC[Условие]"
        + "GE[capture]GD[25]PL[B]GT[ai]AB[ah]AB[bh]AW[ai]AW[bi];B[ci])";

    private const string ValidReview =
        """{"id":"audit","title":"Тест","summary":"Описание","source":"YouTube","players":"вы","result":"Чёрные +0.5","size":9,"komi":5.5,"moves":["ee"],"notes":[]}""";

    [Fact]
    public void ProblemSgf_СлишкомБольшой_GX_Отказ()
    {
        var text = ReplaceGx(ValidProblem, "1000000");
        var parsed = ProblemSgf.Parse(text, "gx-big");

        Assert.False(parsed.IsSuccess);
        Assert.Contains("GX", parsed.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public void ProblemSgf_Отрицательный_GX_Отказ()
    {
        var text = ReplaceGx(ValidProblem, "-1");
        var parsed = ProblemSgf.Parse(text, "gx-negative");

        Assert.False(parsed.IsSuccess);
        Assert.Contains("GX", parsed.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public void ProblemSgf_Бесконечное_Коми_Отказ()
    {
        var text = ValidProblem.Replace("KM[5.5]", "KM[1e400]", StringComparison.Ordinal);
        var parsed = ProblemSgf.Parse(text, "km-infinite");

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void Problem_Конструктор_Отклоняет_Отрицательный_Горизонт()
    {
        var source = ProblemSgf.Parse(ValidProblem, "negative-depth").Value!;

        Assert.Throws<DomainException>(() => new Problem(
            source.Id,
            source.Name,
            source.Size,
            source.Komi,
            source.SolverColor,
            source.Goal,
            source.Stones,
            source.Target,
            source.Rank,
            source.Description,
            source.Solution,
            checkDepth: -1));
    }

    [Fact]
    public void Problem_Конструктор_Отклоняет_СлишкомБольшой_Горизонт()
    {
        var source = ProblemSgf.Parse(ValidProblem, "big-depth").Value!;

        Assert.Throws<DomainException>(() => new Problem(
            source.Id,
            source.Name,
            source.Size,
            source.Komi,
            source.SolverColor,
            source.Goal,
            source.Stones,
            source.Target,
            source.Rank,
            source.Description,
            source.Solution,
            checkDepth: 1_000_000));
    }

    [Fact]
    public void ProblemSgf_BOM_В_Начале_Читается()
    {
        var parsed = ProblemSgf.Parse("\uFEFF" + ValidProblem, "bom");

        Assert.True(parsed.IsSuccess, parsed.Error);
    }

    [Fact]
    public void ProblemSgf_Незакрытое_Дерево_Отказ()
    {
        var text = ValidProblem[..^1];
        var parsed = ProblemSgf.Parse(text, "unclosed-tree");

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void ProblemSgf_Хвост_После_Дерева_Отказ()
    {
        var parsed = ProblemSgf.Parse(ValidProblem + "лишнее", "trailing");

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void ProblemSgf_Незакрытое_Значение_Свойства_Отказ()
    {
        const string text =
            "(;SZ[9]GN[Тест]GC[Условие]GE[capture]PL[B]GT[ai]AB[ah]AW[ai];B[ci]C[незакрытое значение)";
        var parsed = ProblemSgf.Parse(text, "unclosed-value");

        Assert.False(parsed.IsSuccess);
        Assert.Contains("закрыт", parsed.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReviewJson_Нестроковый_Ход_Отказ()
    {
        var parsed = ReviewJson.Parse(ValidReview.Replace("\"moves\":[\"ee\"]", "\"moves\":[1]", StringComparison.Ordinal));

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void ReviewJson_Нестроковая_Фора_Отказ()
    {
        var text = ValidReview.Replace(
            "\"moves\":[\"ee\"]",
            "\"handicap\":[1],\"moves\":[\"ee\"]",
            StringComparison.Ordinal);
        var parsed = ReviewJson.Parse(text);

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void ReviewJson_Нестроковый_Ответ_Отказ()
    {
        var text = ValidReview.Replace(
            "\"notes\":[]",
            "\"notes\":[{\"before\":0,\"title\":\"Заметка\",\"text\":\"Текст\",\"quiz\":{\"answer\":[true]}}]",
            StringComparison.Ordinal);
        var parsed = ReviewJson.Parse(text);

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void ReviewJson_Нестроковый_ToMove_Отказ()
    {
        var text = ValidReview.Replace(
            "\"notes\":[]",
            "\"notes\":[{\"before\":0,\"title\":\"Заметка\",\"text\":\"Текст\",\"quiz\":{\"toMove\":1,\"answer\":[\"ee\"]}}]",
            StringComparison.Ordinal);
        var parsed = ReviewJson.Parse(text);

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void ReviewJson_Отрицательное_Коми_Отказ()
    {
        var text = ValidReview.Replace("\"komi\":5.5", "\"komi\":-1", StringComparison.Ordinal);
        var parsed = ReviewJson.Parse(text);

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void ReviewJson_Бесконечное_Коми_Отказ()
    {
        var text = ValidReview.Replace("\"komi\":5.5", "\"komi\":1e400", StringComparison.Ordinal);
        var parsed = ReviewJson.Parse(text);

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void ReviewJson_Нечисловое_Коми_Отказ()
    {
        var text = ValidReview.Replace("\"komi\":5.5", "\"komi\":\"5.5\"", StringComparison.Ordinal);
        var parsed = ReviewJson.Parse(text);

        Assert.False(parsed.IsSuccess);
    }

    private static string ReplaceGx(string text, string value) =>
        text.Replace("GD[25]", $"GD[25]GX[{value}]", StringComparison.Ordinal);
}

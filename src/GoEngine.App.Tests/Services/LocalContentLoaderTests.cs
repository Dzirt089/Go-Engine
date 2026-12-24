using GoEngine.App.Services;

namespace GoEngine.App.Tests;

/// <summary>Загрузка локальных наборов задач, уроков и разборов из каталога.</summary>
/// <remarks>
/// Файловое чтение вынесено из слоя <c>Problems</c> в <c>App</c>, а поведение прежнее:
/// отсутствие каталога и битый файл дают отказ словами, файлы читаются по порядку имён,
/// ошибки нескольких файлов объединяются.
/// </remarks>
public sealed class LocalContentLoaderTests
{
    private const string SimpleProblem =
        "(;GM[1]FF[4]CA[UTF-8]SZ[9]KM[5.5]GN[Тестовая задача]GC[Условие]GE[capture]GD[25]PL[B]GT[ai]AB[ah]AB[bh]AW[ai]AW[bi];B[ci])";

    private const string SimpleLesson = """
        {"id":"my-01","title":"Урок","summary":"Описание","size":9,
         "steps":[{"kind":"explain","title":"Шаг","text":"Текст",
                   "position":{"toMove":"B","black":[],"white":[],"highlight":[]}}]}
        """;

    private const string SimpleReview = """
        {"id":"my-game","title":"Партия","summary":"Описание","source":"проверка","players":"я и друг",
         "result":"Чёрные +1.5","size":9,"moves":["aa"]}
        """;

    [Fact]
    public void Задачи_Из_Каталога_Читаются()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "my-001.sgf"), SimpleProblem);

            var loaded = LocalContentLoader.LoadProblems(directory);

            Assert.True(loaded.IsSuccess, loaded.Error);
            Assert.Single(loaded.Value!);
            Assert.Equal("my-001", loaded.Value![0].Id);
        });
    }

    [Fact]
    public void Задачи_Читаются_ВПорядкеИмён()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "z-002.sgf"), SimpleProblem);
            File.WriteAllText(Path.Combine(directory, "a-001.sgf"), SimpleProblem);

            var loaded = LocalContentLoader.LoadProblems(directory);

            Assert.True(loaded.IsSuccess, loaded.Error);
            Assert.Equal(["a-001", "z-002"], loaded.Value!.Select(static problem => problem.Id).ToArray());
        });
    }

    [Fact]
    public void Задачи_ОтсутствующийКаталог_ДаётОтказ()
    {
        var missing = Path.Combine(Path.GetTempPath(), "goengine-missing-" + Guid.NewGuid().ToString("N"));

        var loaded = LocalContentLoader.LoadProblems(missing);

        Assert.False(loaded.IsSuccess);
        Assert.Contains("Каталог задач не найден", loaded.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Задачи_БитыйФайл_ДаётОтказ()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "bad.sgf"), "(;SZ[9]GN[Без цели]PL[B]AB[ai];B[bi])");

            var loaded = LocalContentLoader.LoadProblems(directory);

            Assert.False(loaded.IsSuccess);
            Assert.Contains("bad.sgf", loaded.Error, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Задачи_НесколькоБитыхФайлов_ОшибкиОбъединяются()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "a-bad.sgf"), "(;SZ[9]GN[Без цели]PL[B]AB[ai];B[bi])");
            File.WriteAllText(Path.Combine(directory, "b-bad.sgf"), "(;SZ[9]GN[Без цели]PL[B]AB[ai];B[bi])");

            var loaded = LocalContentLoader.LoadProblems(directory);

            Assert.False(loaded.IsSuccess);
            Assert.Contains("a-bad.sgf", loaded.Error, StringComparison.Ordinal);
            Assert.Contains("b-bad.sgf", loaded.Error, StringComparison.Ordinal);
            Assert.Contains("; ", loaded.Error, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Уроки_ИзКаталога_Читаются()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "my-01.json"), SimpleLesson);

            var loaded = LocalContentLoader.LoadLessons(directory);

            Assert.True(loaded.IsSuccess, loaded.Error);
            Assert.Single(loaded.Value!);
            Assert.Equal("my-01", loaded.Value![0].Id);
        });
    }

    [Fact]
    public void Уроки_ОтсутствующийКаталог_ДаётОтказ()
    {
        var missing = Path.Combine(Path.GetTempPath(), "goengine-missing-" + Guid.NewGuid().ToString("N"));

        var loaded = LocalContentLoader.LoadLessons(missing);

        Assert.False(loaded.IsSuccess);
        Assert.Contains("Каталог уроков не найден", loaded.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Уроки_БитыйФайл_ДаётОтказ()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "bad.json"), "{}");

            var loaded = LocalContentLoader.LoadLessons(directory);

            Assert.False(loaded.IsSuccess);
            Assert.Contains("bad.json", loaded.Error, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Разборы_ИзКаталога_Читаются()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "my-game.json"), SimpleReview);

            var loaded = LocalContentLoader.LoadReviews(directory);

            Assert.True(loaded.IsSuccess, loaded.Error);
            Assert.Single(loaded.Value!);
            Assert.Equal("my-game", loaded.Value![0].Id);
        });
    }

    [Fact]
    public void Разборы_ОтсутствующийКаталог_ДаётОтказ()
    {
        var missing = Path.Combine(Path.GetTempPath(), "goengine-missing-" + Guid.NewGuid().ToString("N"));

        var loaded = LocalContentLoader.LoadReviews(missing);

        Assert.False(loaded.IsSuccess);
        Assert.Contains("Каталог партий не найден", loaded.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Разборы_БитыйФайл_ДаётОтказ()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "bad.json"), "{}");

            var loaded = LocalContentLoader.LoadReviews(directory);

            Assert.False(loaded.IsSuccess);
            Assert.Contains("bad.json", loaded.Error, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Задачи_ПустойФайл_ДаётОтказСИменемФайла()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "empty.sgf"), "  \r\n");

            var loaded = LocalContentLoader.LoadProblems(directory);

            Assert.False(loaded.IsSuccess);
            Assert.Contains("empty.sgf", loaded.Error, StringComparison.Ordinal);
            Assert.Contains("пуст", loaded.Error!, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Уроки_ПустойФайл_ДаётОтказСИменемФайла()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "empty.json"), " \t ");

            var loaded = LocalContentLoader.LoadLessons(directory);

            Assert.False(loaded.IsSuccess);
            Assert.Contains("empty.json", loaded.Error, StringComparison.Ordinal);
            Assert.Contains("пуст", loaded.Error!, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Разборы_ПустойФайл_ДаётОтказСИменемФайла()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "empty.json"), string.Empty);

            var loaded = LocalContentLoader.LoadReviews(directory);

            Assert.False(loaded.IsSuccess);
            Assert.Contains("empty.json", loaded.Error, StringComparison.Ordinal);
            Assert.Contains("пуст", loaded.Error!, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Задачи_ЗанятыйФайл_ДаётОтказЧтенияСИменемФайла()
    {
        WithDirectory(directory =>
        {
            var path = Path.Combine(directory, "locked.sgf");
            File.WriteAllText(path, SimpleProblem);
            using var lockStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

            var loaded = LocalContentLoader.LoadProblems(directory);

            Assert.False(loaded.IsSuccess);
            Assert.Contains("locked.sgf", loaded.Error, StringComparison.Ordinal);
            Assert.Contains("не удалось прочитать", loaded.Error!, StringComparison.Ordinal);
        });
    }

    private static void WithDirectory(Action<string> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), "goengine-content-" + Guid.NewGuid().ToString("N"));

        try
        {
            _ = Directory.CreateDirectory(directory);
            test(directory);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

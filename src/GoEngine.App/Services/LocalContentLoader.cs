using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Services;

/// <summary>Загрузка локальных наборов задач, уроков и разборов из каталога.</summary>
/// <remarks>
/// Файловый ввод-вывод живёт в слое <c>App</c> (<c>backend.md</c>, раздел 1): слой <c>Problems</c>
/// знает только разбор текста, а каталог читает этот сервис. Поведение прежнее: отсутствие каталога
/// и хотя бы один неразобранный файл дают отказ словами, файлы читаются в порядке имён, а ошибки
/// разбора объединяются в одно сообщение — молча пропускать битый файл нельзя, иначе игрок решит,
/// что материал просто исчез.
/// </remarks>
public static class LocalContentLoader
{
    /// <summary>Маска файлов задач.</summary>
    private const string ProblemPattern = "*.sgf";

    /// <summary>Маска файлов уроков и разборов.</summary>
    private const string JsonPattern = "*.json";

    /// <summary>Читает задачи из каталога с файлами <c>*.sgf</c>.</summary>
    /// <param name="directory">Каталог с файлами задач.</param>
    /// <returns>Задачи или причина отказа на русском языке.</returns>
    /// <exception cref="ArgumentException">Путь к каталогу пуст.</exception>
    public static Result<IReadOnlyList<Problem>> LoadProblems(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        if (!Directory.Exists(directory))
        {
            return Result<IReadOnlyList<Problem>>.Fail($"Каталог задач не найден: {directory}");
        }

        List<Problem> problems = [];
        List<string> issues = [];

        foreach (var file in Directory.EnumerateFiles(directory, ProblemPattern).OrderBy(static path => path, StringComparer.Ordinal))
        {
            var id = Path.GetFileNameWithoutExtension(file);
            var parsed = ProblemSgf.Parse(File.ReadAllText(file), id);

            if (parsed.IsSuccess)
            {
                problems.Add(parsed.Value!);
            }
            else
            {
                issues.Add($"{Path.GetFileName(file)}: {parsed.Error}");
            }
        }

        return issues.Count == 0
            ? Result<IReadOnlyList<Problem>>.Ok(problems.AsReadOnly())
            : Result<IReadOnlyList<Problem>>.Fail(string.Join("; ", issues));
    }

    /// <summary>Читает уроки из каталога с файлами <c>*.json</c>.</summary>
    /// <param name="directory">Каталог с файлами уроков.</param>
    /// <returns>Уроки или причина отказа на русском языке.</returns>
    /// <exception cref="ArgumentException">Путь к каталогу пуст.</exception>
    public static Result<IReadOnlyList<Lesson>> LoadLessons(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        if (!Directory.Exists(directory))
        {
            return Result<IReadOnlyList<Lesson>>.Fail($"Каталог уроков не найден: {directory}");
        }

        List<Lesson> lessons = [];
        List<string> issues = [];

        foreach (var file in Directory.EnumerateFiles(directory, JsonPattern).OrderBy(static path => path, StringComparer.Ordinal))
        {
            var parsed = LessonJson.Parse(File.ReadAllText(file), Path.GetFileNameWithoutExtension(file));

            if (parsed.IsSuccess)
            {
                lessons.Add(parsed.Value!);
            }
            else
            {
                issues.Add($"{Path.GetFileName(file)}: {parsed.Error}");
            }
        }

        return issues.Count == 0
            ? Result<IReadOnlyList<Lesson>>.Ok(lessons.AsReadOnly())
            : Result<IReadOnlyList<Lesson>>.Fail(string.Join("; ", issues));
    }

    /// <summary>Читает обучающие партии из каталога с файлами <c>*.json</c>.</summary>
    /// <param name="directory">Каталог с файлами партий.</param>
    /// <returns>Партии или причина отказа на русском языке.</returns>
    /// <exception cref="ArgumentException">Путь к каталогу пуст.</exception>
    public static Result<IReadOnlyList<ReviewGame>> LoadReviews(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        if (!Directory.Exists(directory))
        {
            return Result<IReadOnlyList<ReviewGame>>.Fail($"Каталог партий не найден: {directory}");
        }

        List<ReviewGame> games = [];
        List<string> issues = [];

        foreach (var file in Directory.EnumerateFiles(directory, JsonPattern).OrderBy(static path => path, StringComparer.Ordinal))
        {
            var parsed = ReviewJson.Parse(File.ReadAllText(file), Path.GetFileNameWithoutExtension(file));

            if (parsed.IsSuccess)
            {
                games.Add(parsed.Value!);
            }
            else
            {
                issues.Add($"{Path.GetFileName(file)}: {parsed.Error}");
            }
        }

        return issues.Count == 0
            ? Result<IReadOnlyList<ReviewGame>>.Ok(games.AsReadOnly())
            : Result<IReadOnlyList<ReviewGame>>.Fail(string.Join("; ", issues));
    }
}

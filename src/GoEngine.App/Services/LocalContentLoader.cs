using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Services;

/// <summary>Загрузка локальных наборов задач, уроков и разборов из каталога.</summary>
/// <remarks>
/// Файловый ввод-вывод живёт в слое <c>App</c> (<c>backend.md</c>, раздел 1): слой <c>Problems</c>
/// знает только разбор текста, а каталог читает этот сервис. Поведение прежнее: отсутствие каталога
/// и хотя бы один неразобранный файл дают отказ словами, файлы читаются в порядке имён, а ошибки
/// разбора объединяются в одно сообщение — молча пропускать битый файл нельзя, иначе игрок решит,
/// что материал просто исчез. Отказ доступа и ошибка чтения — тоже <see cref="Result{T}"/>-отказ
/// с именем файла, а не исключение (<c>backend.md</c>, раздел 3).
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

        var files = EnumerateFiles(directory, ProblemPattern, "задач");

        if (!files.IsSuccess)
        {
            return Result<IReadOnlyList<Problem>>.Fail(files.Error!);
        }

        List<Problem> problems = [];
        List<string> issues = [];

        foreach (var file in files.Value!)
        {
            var text = ReadText(file, issues);

            if (text is null)
            {
                continue;
            }

            var id = Path.GetFileNameWithoutExtension(file);
            var parsed = ProblemSgf.Parse(text, id);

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

        var files = EnumerateFiles(directory, JsonPattern, "уроков");

        if (!files.IsSuccess)
        {
            return Result<IReadOnlyList<Lesson>>.Fail(files.Error!);
        }

        List<Lesson> lessons = [];
        List<string> issues = [];

        foreach (var file in files.Value!)
        {
            var text = ReadText(file, issues);

            if (text is null)
            {
                continue;
            }

            var parsed = LessonJson.Parse(text, Path.GetFileNameWithoutExtension(file));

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

        var files = EnumerateFiles(directory, JsonPattern, "партий");

        if (!files.IsSuccess)
        {
            return Result<IReadOnlyList<ReviewGame>>.Fail(files.Error!);
        }

        List<ReviewGame> games = [];
        List<string> issues = [];

        foreach (var file in files.Value!)
        {
            var text = ReadText(file, issues);

            if (text is null)
            {
                continue;
            }

            var parsed = ReviewJson.Parse(text, Path.GetFileNameWithoutExtension(file));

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

    /// <summary>Перечисляет файлы каталога по маске в порядке имён.</summary>
    /// <param name="directory">Каталог.</param>
    /// <param name="pattern">Маска файлов.</param>
    /// <param name="kind">Название набора в родительном падеже для текста ошибки.</param>
    /// <returns>Пути к файлам или причина отказа словами.</returns>
    /// <remarks>
    /// <see cref="Directory.Exists"/> при отказе доступа возвращает <c>false</c>, и игрок увидел бы
    /// «каталог не найден» вместо «нет доступа». Поэтому каталог перечисляется напрямую, а отказы
    /// различаются по исключению: <see cref="DirectoryNotFoundException"/> — «не найден»,
    /// <see cref="UnauthorizedAccessException"/> — «нет доступа», прочий <see cref="IOException"/> —
    /// «не удалось прочитать».
    /// </remarks>
    private static Result<IReadOnlyList<string>> EnumerateFiles(string directory, string pattern, string kind)
    {
        List<string> files;

        try
        {
            files = [.. Directory.EnumerateFiles(directory, pattern).OrderBy(static path => path, StringComparer.Ordinal)];
        }
        catch (DirectoryNotFoundException)
        {
            return Result<IReadOnlyList<string>>.Fail($"Каталог {kind} не найден: {directory}");
        }
        catch (UnauthorizedAccessException exception)
        {
            return Result<IReadOnlyList<string>>.Fail($"Нет доступа к каталогу {kind}: {directory} — {exception.Message}");
        }
        catch (IOException exception)
        {
            return Result<IReadOnlyList<string>>.Fail($"Не удалось прочитать каталог {kind}: {directory} — {exception.Message}");
        }

        return Result<IReadOnlyList<string>>.Ok(files.AsReadOnly());
    }

    /// <summary>Читает текст файла; ошибку чтения или пустой файл записывает в замечания.</summary>
    /// <param name="file">Путь к файлу.</param>
    /// <param name="issues">Список замечаний по файлам.</param>
    /// <returns>Текст файла или <c>null</c>, если файл пропущен.</returns>
    private static string? ReadText(string file, List<string> issues)
    {
        string text;

        try
        {
            text = File.ReadAllText(file);
        }
        catch (UnauthorizedAccessException exception)
        {
            issues.Add($"{Path.GetFileName(file)}: не удалось прочитать файл — {exception.Message}");

            return null;
        }
        catch (IOException exception)
        {
            issues.Add($"{Path.GetFileName(file)}: не удалось прочитать файл — {exception.Message}");

            return null;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            // Пустой файл — ожидаемый отказ, а не ArgumentException из парсера текста.
            issues.Add($"{Path.GetFileName(file)}: файл пуст");

            return null;
        }

        return text;
    }
}

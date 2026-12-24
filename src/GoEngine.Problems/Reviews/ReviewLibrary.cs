namespace GoEngine.Problems;

using GoEngine.Core;

/// <summary>Библиотека обучающих партий: встроенный набор.</summary>
/// <remarks>
/// Устроена как <see cref="LessonLibrary"/>: партии лежат ресурсами сборки (<c>Games/*.json</c>)
/// и потому доступны на всех платформах, включая Android, без правок упаковки. Свой набор
/// автоматически не загружается: файлового ввода-вывода у слоя задач нет. Разбор текста партии —
/// <see cref="ReviewJson.Parse"/> (JSON-объект с полями <c>id</c>, <c>title</c>, <c>summary</c>,
/// <c>size</c>, <c>moves</c> и разбором <c>notes</c>), каталог файлов читает отдельный сервис
/// слоя <c>App</c> (<c>LocalContentLoader</c>), в составе приложения не зарегистрирован.
/// </remarks>
public static class ReviewLibrary
{
    private static IReadOnlyList<ReviewGame>? _all;

    /// <summary>Все встроенные партии в порядке идентификаторов.</summary>
    /// <exception cref="DomainException">Встроенный файл партии не разбирается.</exception>
    public static IReadOnlyList<ReviewGame> All => _all ??= LoadEmbedded();

    /// <summary>Число встроенных партий.</summary>
    public static int Count => All.Count;

    /// <summary>Общее число ходов во встроенных партиях.</summary>
    public static int MoveCount => All.Sum(static game => game.MoveCount);

    /// <summary>Общее число вопросов во встроенных партиях.</summary>
    public static int QuizCount => All.Sum(static game => game.QuizCount);

    /// <summary>Находит встроенную партию по идентификатору.</summary>
    /// <param name="id">Идентификатор партии.</param>
    /// <returns>Партия или <c>null</c>, если такой нет.</returns>
    public static ReviewGame? ById(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        foreach (var game in All)
        {
            if (string.Equals(game.Id, id, StringComparison.Ordinal))
            {
                return game;
            }
        }

        return null;
    }

    private static IReadOnlyList<ReviewGame> LoadEmbedded()
    {
        var assembly = typeof(ReviewLibrary).Assembly;
        List<ReviewGame> games = [];

        foreach (var resource in assembly.GetManifestResourceNames()
            .Where(name => name.Contains(".Games.", StringComparison.Ordinal)
                && name.EndsWith(".json", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(resource)
                ?? throw new DomainException($"Встроенный ресурс партии не найден: {resource}");
            using var reader = new StreamReader(stream);
            var parsed = ReviewJson.Parse(reader.ReadToEnd(), IdOf(resource));

            if (!parsed.IsSuccess)
            {
                throw new DomainException($"Встроенная партия {resource}: {parsed.Error}");
            }

            games.Add(parsed.Value!);
        }

        if (games.Count == 0)
        {
            throw new DomainException("В сборке нет встроенных партий: файлы Games/*.json не попали в ресурсы.");
        }

        return games.AsReadOnly();
    }

    /// <summary>Возвращает идентификатор партии по имени встроенного ресурса.</summary>
    private static string IdOf(string resource)
    {
        var parts = resource.Split('.');

        return parts.Length >= 2 ? parts[^2] : resource;
    }
}

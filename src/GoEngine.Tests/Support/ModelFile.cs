using System.Security.Cryptography;

namespace GoEngine.Tests;

/// <summary>Файл модели KataGo, скачанный в <c>models/</c>.</summary>
/// <remarks>
/// Модель весит около 72 МБ и коммитится в git (`DECISIONS.md`, D-117), поэтому после клона
/// лежит в `models/` без скачивания. Тесты, которым модель нужна для вычислений, без файла
/// пропускаются (см. <see cref="ModelFactAttribute"/>), а контракт самих файлов проверяет
/// <c>ModelFilesTests</c>: удалённый или подменённый файл — красный тест, а не пропуск.
/// </remarks>
internal static class ModelFile
{
    /// <summary>Имя файла модели.</summary>
    public const string Name = "kata1-b28c512nbt-adam-s11165M-d5387M.uint8.onnx";

    /// <summary>Размер основной модели в байтах — часть контракта файла.</summary>
    public const long SizeInBytes = 75_176_902;

    /// <summary>Полный SHA-256 основной модели в верхнем регистре.</summary>
    public const string Sha256 = "D9EA9DB19C59F3934EF566ABB8D296B3E94A22916A88352810499D02C88C5828";

    /// <summary>Полный путь к модели.</summary>
    /// <remarks>
    /// Корень репозитория ищется подъёмом от каталога тестовой сборки по признаку
    /// (`PROJECT.md` и папка `TASKS`): так путь не зависит от конфигурации сборки.
    /// </remarks>
    public static string FullPath { get; } = System.IO.Path.Combine(Root(), "models", Name);

    /// <summary>Имя специализированной модели 9×9 (T-036, <c>DECISIONS.md</c>, D-040).</summary>
    public const string Finetuned9x9Name = "kata9x9-finetuned.uint8.onnx";

    /// <summary>Размер специализированной модели 9×9 в байтах.</summary>
    public const long Finetuned9x9SizeInBytes = 26_831_536;

    /// <summary>Полный SHA-256 специализированной модели 9×9 в верхнем регистре.</summary>
    public const string Finetuned9x9Sha256 = "4EF793FFC3CA9C4FDD5D95F186C3A411129F2A707977227A2262C9F599D3C163";

    /// <summary>Есть ли модель на диске.</summary>
    public static bool Exists => File.Exists(FullPath);

    /// <summary>Полный путь к файлу модели по имени.</summary>
    /// <param name="fileName">Имя файла в каталоге моделей.</param>
    /// <returns>Путь к файлу модели.</returns>
    public static string PathOf(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(FullPath)!, fileName);
    }

    /// <summary>Полный путь к специализированной модели 9×9.</summary>
    public static string Finetuned9x9Path { get; } = PathOf(Finetuned9x9Name);

    /// <summary>Сверяет файл модели с контрактом репозитория: размер и полный SHA-256.</summary>
    /// <param name="path">Путь к проверяемому файлу; имя файла должно быть именем модели.</param>
    /// <returns>
    /// <c>true</c>, если файл есть и совпал с контрактом своего имени; иначе <c>false</c>.
    /// </returns>
    /// <remarks>
    /// Принимается путь, а не имя: так проверяется и файл на диске, и его копия во временном
    /// каталоге. Сначала сравнивается длина (дёшево и отсекает обрезанный файл), затем хеш:
    /// у подменённой копии длина та же, и расхождение ловит именно SHA-256.
    /// </remarks>
    /// <exception cref="ArgumentException">Имя файла не описано контрактом.</exception>
    public static bool VerifySha256(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var (expectedSize, expectedSha256) = ContractOf(System.IO.Path.GetFileName(path));

        if (!File.Exists(path))
        {
            return false;
        }

        var file = new FileInfo(path);

        if (file.Length != expectedSize)
        {
            return false;
        }

        using var stream = file.OpenRead();

        return Convert.ToHexString(SHA256.HashData(stream)) == expectedSha256;
    }

    /// <summary>Возвращает ожидаемые размер и SHA-256 для имени файла модели.</summary>
    /// <param name="fileName">Имя файла в каталоге моделей.</param>
    /// <returns>Размер в байтах и SHA-256 в верхнем регистре.</returns>
    /// <exception cref="ArgumentException">Имя файла не описано контрактом.</exception>
    private static (long SizeInBytes, string Sha256) ContractOf(string fileName) => fileName switch
    {
        Name => (SizeInBytes, Sha256),
        Finetuned9x9Name => (Finetuned9x9SizeInBytes, Finetuned9x9Sha256),
        _ => throw new ArgumentException($"Файл модели не описан контрактом: {fileName}", nameof(fileName)),
    };

    /// <summary>Ищет корень репозитория вверх по каталогам.</summary>
    /// <returns>Каталог с `PROJECT.md` и решением `src/GoEngine.sln`, либо каталог сборки.</returns>
    /// <remarks>
    /// Признаки — только те файлы, что лежат в репозитории: прежде вторым признаком была папка
    /// `TASKS`, но рабочие документы агента из репозитория убрали, и у свежего клона поиск
    /// корня сломался бы (тесты с моделями искали бы их в каталоге сборки).
    /// </remarks>
    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(System.IO.Path.Combine(directory.FullName, "PROJECT.md")) &&
                Directory.Exists(System.IO.Path.Combine(directory.FullName, "src")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return AppContext.BaseDirectory;
    }
}

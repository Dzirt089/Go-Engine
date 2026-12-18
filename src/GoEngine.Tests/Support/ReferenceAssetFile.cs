using System.Security.Cryptography;

namespace GoEngine.Tests;

/// <summary>Эталонные ассеты замеров силы из <c>models/reference</c>.</summary>
/// <remarks>
/// Файлы лежат в репозитории (эталонные модели и сборка KataGo), поэтому их наличие и SHA-256 —
/// свойство репозитория, а не внешней среды. Контракт проверяет <see cref="ReferenceAssetFilesTests"/>.
/// </remarks>
internal static class ReferenceAssetFile
{
    /// <summary>Human SL модель KataGo.</summary>
    public const string HumanSl = "human-sl/b18c384nbt-humanv0.bin.gz";

    /// <summary>Обычная модель KataGo для оценки паса/сдачи в human SL.</summary>
    public const string Normal = "normal/g170e-b10c128-s1141046784-d204142634.txt.gz";

    /// <summary>Архив KataGo v1.19.0 (Eigen/CPU, Windows x64).</summary>
    public const string KataGoZip = "katago/katago-v1.19.0-eigenavx2-windows-x64.zip";

    /// <summary>Базовый конфиг human SL из KataGo v1.19.0.</summary>
    public const string KataGoConfig = "katago/gtp_human5k_example.cfg";

    /// <summary>Пакет GNU Go 3.8 (Linux x64), вспомогательный ориентир.</summary>
    public const string GnuGoDeb = "gnugo/gnugo_3.8-13_amd64.deb";

    /// <summary>Исходный код GNU Go 3.8.</summary>
    public const string GnuGoSource = "gnugo/gnugo-3.8.tar.gz";

    /// <summary>Все эталонные файлы с ожидаемыми размером и SHA-256.</summary>
    public static IReadOnlyList<(string RelativePath, long SizeInBytes, string Sha256)> All { get; } =
    [
        (HumanSl, 99_066_230, "637746E44F0EFE00AD1245A50AA9BBF0716EFE364C43965EAD97BD6835D84AB5"),
        (Normal, 14_466_254, "3D8A24697BA25FE4DA39AF4C2B6BD405907B0AD8295322F5A550FA2D8FE4A2F4"),
        (KataGoZip, 6_051_263, "7588BD946392F8D7F6DC84BBF4420BCD03C6176BB31A2CA38E69DB63A23A89ED"),
        (KataGoConfig, 12_246, "B82B4420A0793874E747AC7D4960C1FC82331DB1CBA835F0BC7420CDF91D8357"),
        (GnuGoDeb, 1_563_570, "A6A0FA9419C85DE3C655BA3D8665D6CF36CAA7EAA2D489C9208738D7F37B160B"),
        (GnuGoSource, 3_200_454, "DA68D7A65F44DCF6CE6E4E630B6F6DD9897249D34425920BFDD4E07FF1866A72")
    ];

    /// <summary>Полный путь к эталонному файлу.</summary>
    /// <param name="relativePath">Путь относительно <c>models/reference</c>.</param>
    /// <returns>Полный путь к файлу.</returns>
    public static string PathOf(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        return System.IO.Path.Combine(
            Root(),
            "models",
            "reference",
            relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
    }

    /// <summary>Сверяет файл с контрактом: наличие, размер и SHA-256.</summary>
    /// <param name="path">Путь к проверяемому файлу; имя должно быть именем эталонного файла.</param>
    /// <returns><c>true</c>, если файл совпал с контрактом своего имени.</returns>
    /// <exception cref="ArgumentException">Имя файла не описано контрактом.</exception>
    public static bool VerifySha256(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fileName = System.IO.Path.GetFileName(path);
        var contract = All.FirstOrDefault(item =>
            string.Equals(System.IO.Path.GetFileName(item.RelativePath), fileName, StringComparison.Ordinal));

        if (contract.RelativePath is null)
        {
            throw new ArgumentException($"Эталонный файл не описан контрактом: {fileName}", nameof(path));
        }

        if (!File.Exists(path))
        {
            return false;
        }

        var file = new FileInfo(path);

        if (file.Length != contract.SizeInBytes)
        {
            return false;
        }

        using var stream = file.OpenRead();

        return Convert.ToHexString(SHA256.HashData(stream)) == contract.Sha256;
    }

    /// <summary>Ищет корень репозитория вверх по каталогам.</summary>
    /// <returns>Каталог с <c>PROJECT.md</c> и папкой <c>src</c>.</returns>
    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(System.IO.Path.Combine(directory.FullName, "PROJECT.md"))
                && Directory.Exists(System.IO.Path.Combine(directory.FullName, "src")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return AppContext.BaseDirectory;
    }
}

using System.Diagnostics.CodeAnalysis;

namespace GoEngine.App.Services.Updates;

/// <summary>Правила допустимых имени файла, адреса и размеров обновления.</summary>
/// <remarks>
/// Манифест приходит из сети: имя файла не должно выводить запись за каталог загрузки,
/// ссылка — вести на сторонний ресурс или не по HTTPS, а размеры — быть неограниченными
/// (регрессия G2#12).
/// </remarks>
internal static class UpdateAssetValidation
{
    /// <summary>Предельный размер тела манифеста обновления.</summary>
    public const int MaxManifestBytes = 64 * 1024;

    /// <summary>Предельный размер скачиваемого файла обновления.</summary>
    public const long MaxDownloadBytes = 300L * 1024 * 1024;

    /// <summary>Предельная длина имени файла обновления.</summary>
    private const int MaxNameLength = 128;

    /// <summary>Хост GitHub.</summary>
    private const string GitHubHost = "github.com";

    /// <summary>Начало пути файла релиза нашего репозитория.</summary>
    private const string ReleasePathPrefix = "/Dzirt089/Go-Engine/releases/download/";

    /// <summary>Хост хранилища файлов GitHub.</summary>
    private const string ObjectsHost = "objects.githubusercontent.com";

    /// <summary>Новый хост хранилища релизных файлов GitHub.</summary>
    private const string ReleaseAssetsHost = "release-assets.githubusercontent.com";

    /// <summary>Начало пути релизного файла в хранилище GitHub.</summary>
    /// <remarks>
    /// GitHub добавляет к имени сегмента суффикс вида <c>-2e65be</c>, поэтому проверяется
    /// только общее начало пути, а не слеш сразу после него.
    /// </remarks>
    private const string ObjectPathPrefix = "/github-production-release-asset";

    /// <summary>Известные ключи платформ манифеста.</summary>
    private static readonly string[] PlatformKeys = ["win-x64", "android", "linux-x64", "osx-x64", "osx-arm64"];

    /// <summary>Проверяет, что имя — простое имя файла без каталога и перехода вверх.</summary>
    /// <param name="name">Имя файла из манифеста.</param>
    /// <returns><c>true</c>, если имя допустимо.</returns>
    public static bool IsValidName([NotNullWhen(true)] string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > MaxNameLength)
        {
            return false;
        }

        if (!string.Equals(name, name.Trim(), StringComparison.Ordinal)
            || name is "." or ".."
            || Path.IsPathRooted(name)
            || name.Contains('/', StringComparison.Ordinal)
            || name.Contains('\\', StringComparison.Ordinal)
            || name.Contains("..", StringComparison.Ordinal)
            || name.Contains(':', StringComparison.Ordinal)
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return false;
        }

        return string.Equals(name, Path.GetFileName(name), StringComparison.Ordinal);
    }

    /// <summary>Проверяет формат контрольной суммы SHA-256.</summary>
    /// <param name="value">Строка из манифеста.</param>
    /// <returns><c>true</c>, если это 64 шестнадцатеричных символа.</returns>
    public static bool IsValidSha256([NotNullWhen(true)] string? value) =>
        value is { Length: 64 } && value.All(static symbol => char.IsAsciiHexDigit(symbol));

    /// <summary>Проверяет формат тега выпуска <c>vX.Y.Z</c>.</summary>
    /// <param name="tag">Тег из манифеста.</param>
    /// <returns><c>true</c>, если тег допустим.</returns>
    public static bool IsValidTag([NotNullWhen(true)] string? tag)
    {
        if (tag is not { Length: >= 6 } || tag[0] != 'v')
        {
            return false;
        }

        var parts = tag[1..].Split('.');

        if (parts.Length != 3)
        {
            return false;
        }

        foreach (var part in parts)
        {
            if (part.Length == 0 || !part.All(static symbol => char.IsAsciiDigit(symbol)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Проверяет, что ключ платформы известен приложению.</summary>
    /// <param name="key">Ключ из раздела <c>assets</c>.</param>
    /// <returns><c>true</c>, если ключ допустим.</returns>
    public static bool IsValidPlatformKey([NotNullWhen(true)] string? key) =>
        key is not null && Array.IndexOf(PlatformKeys, key) >= 0;

    /// <summary>Проверяет, что адрес — HTTPS-ссылка на файл релиза нашего репозитория.</summary>
    /// <param name="url">Адрес из манифеста.</param>
    /// <param name="uri">Разобранный адрес при успехе.</param>
    /// <returns><c>true</c>, если адрес допустим.</returns>
    public static bool TryCreateDownloadUri(string? url, [NotNullWhen(true)] out Uri? uri)
    {
        uri = null;

        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var parsed))
        {
            return false;
        }

        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || parsed.UserInfo.Length > 0
            || !parsed.IsDefaultPort)
        {
            return false;
        }

        var path = parsed.AbsolutePath;

        if (path.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        var host = parsed.Host;
        var allowed = string.Equals(host, GitHubHost, StringComparison.OrdinalIgnoreCase)
            ? path.StartsWith(ReleasePathPrefix, StringComparison.Ordinal)
                && parsed.Query.Length == 0
                && parsed.Fragment.Length == 0
            : (string.Equals(host, ObjectsHost, StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, ReleaseAssetsHost, StringComparison.OrdinalIgnoreCase))
                && path.StartsWith(ObjectPathPrefix, StringComparison.Ordinal);

        if (!allowed)
        {
            return false;
        }

        uri = parsed;

        return true;
    }

    /// <summary>Собирает полный путь к файлу и убеждается, что он внутри каталога загрузки.</summary>
    /// <param name="directory">Каталог загрузки.</param>
    /// <param name="name">Имя файла.</param>
    /// <returns>Полный путь или <c>null</c>, если имя или путь недопустимы.</returns>
    public static string? ResolveTarget(string directory, string name)
    {
        if (!IsValidName(name))
        {
            return null;
        }

        try
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            var target = Path.GetFullPath(Path.Combine(root, name));
            var relative = Path.GetRelativePath(root, target);

            if (relative == "."
                || Path.IsPathRooted(relative)
                || relative == ".."
                || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
            {
                return null;
            }

            return target;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}

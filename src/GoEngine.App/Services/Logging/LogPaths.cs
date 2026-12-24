namespace GoEngine.App.Services.Logging;

/// <summary>Каталог файловых логов приложения.</summary>
/// <remarks>
/// Каталог берётся из того же корня, что и настройки (<see cref="AppDataPaths"/>), и лишь
/// у macOS свой: там принято хранить логи в <c>~/Library/Logs</c>, а не рядом с настройками.
/// Логи не должны мешать игре, поэтому каталог только вычисляется: создаёт его писатель логов,
/// и любая ошибка ввода-вывода там молча пропускается.
/// </remarks>
public static class LogPaths
{
    /// <summary>Имя подпапки логов в каталоге данных приложения.</summary>
    public const string FolderName = "logs";

    /// <summary>Возвращает каталог логов для заданной системы.</summary>
    /// <param name="userProfile">Домашний каталог пользователя.</param>
    /// <param name="applicationData">Каталог данных приложений (используется в Windows).</param>
    /// <param name="isWindows">Система — Windows.</param>
    /// <param name="isMacOs">Система — macOS.</param>
    /// <returns>Полный путь к каталогу логов.</returns>
    /// <exception cref="ArgumentException">Домашний каталог не задан.</exception>
    public static string DirectoryFor(string userProfile, string applicationData, bool isWindows, bool isMacOs)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userProfile);

        return isMacOs
            ? Path.Combine(userProfile, "Library", "Logs", AppDataPaths.FolderName)
            : Path.Combine(AppDataPaths.RootFor(userProfile, applicationData, isWindows, isMacOs), FolderName);
    }

    /// <summary>Возвращает каталог логов с учётом своего каталога данных.</summary>
    /// <param name="dataDirectory">Свой каталог данных; пусто — каталог профиля пользователя.</param>
    /// <param name="userProfile">Домашний каталог пользователя.</param>
    /// <param name="applicationData">Каталог данных приложений (используется в Windows).</param>
    /// <param name="isWindows">Система — Windows.</param>
    /// <param name="isMacOs">Система — macOS.</param>
    /// <returns>Полный путь к каталогу логов.</returns>
    /// <exception cref="ArgumentException">Домашний каталог не задан, а своего каталога нет.</exception>
    /// <remarks>
    /// Свой каталог из <see cref="AppDataPaths.DataDirectoryVariable"/> важнее профиля и на macOS:
    /// переносимая установка и проверки держат логи рядом с настройками, в <c>logs</c>.
    /// </remarks>
    public static string DirectoryOf(
        string? dataDirectory,
        string userProfile,
        string applicationData,
        bool isWindows,
        bool isMacOs) =>
        string.IsNullOrWhiteSpace(dataDirectory)
            ? DirectoryFor(userProfile, applicationData, isWindows, isMacOs)
            : Path.Combine(dataDirectory, FolderName);

    /// <summary>Каталог логов для текущей системы.</summary>
    public static string DefaultDirectory => DirectoryOf(
        Environment.GetEnvironmentVariable(AppDataPaths.DataDirectoryVariable),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        OperatingSystem.IsWindows(),
        OperatingSystem.IsMacOS());
}

using GoEngine.App.Services.Logging;
using GoEngine.Core;

namespace GoEngine.App.Services;

/// <summary>Чтение и запись настроек партии.</summary>
/// <remarks>
/// Ошибки ввода-вывода — ожидаемый исход, а не нарушение инварианта (<c>AGENTS.md</c>, п. 4):
/// отсутствие или порча файла возвращают настройки по умолчанию, а не исключение.
/// </remarks>
public static class SettingsStore
{
    /// <summary>Имя файла настроек.</summary>
    private const string FileName = "settings.json";

    /// <summary>Предельный размер файла настроек: больше — повреждение, а не настройки.</summary>
    internal const long MaxFileBytes = LimitedTextFile.DefaultMaxBytes;

    /// <summary>Причина отказа записи настроек для игрока.</summary>
    internal const string SaveFailedText = "Не удалось сохранить настройки.";

    /// <summary>Причина отказа доступа к файлу настроек для игрока.</summary>
    internal const string AccessFailedText = "Нет доступа к файлу настроек.";

    /// <summary>Причина отказа из-за недопустимого пути к файлу настроек.</summary>
    internal const string PathFailedText = "Недопустимый путь к файлу настроек.";

    /// <summary>Возвращает путь к файлу настроек в профиле пользователя для текущей системы.</summary>
    /// <returns>Полный путь к файлу.</returns>
    /// <remarks>
    /// Путь свой для каждой системы: Windows хранит настройки в <c>%AppData%</c>, Linux —
    /// в <c>~/.config</c>, macOS — в <c>~/Library/Application Support</c>. Свой каталог данных
    /// из <see cref="AppDataPaths.DataDirectoryVariable"/> важнее профиля — так же, как у прогресса
    /// и оформления: переносимая установка хранит все файлы рядом.
    /// </remarks>
    public static string DefaultPath => Path.Combine(AppDataPaths.Root, FileName);

    /// <summary>Строит путь к файлу настроек для заданной системы.</summary>
    /// <param name="userProfile">Домашний каталог пользователя.</param>
    /// <param name="applicationData">Каталог данных приложений (используется в Windows).</param>
    /// <param name="isWindows">Система — Windows.</param>
    /// <param name="isMacOs">Система — macOS.</param>
    /// <returns>Полный путь к файлу настроек.</returns>
    public static string PathFor(string userProfile, string applicationData, bool isWindows, bool isMacOs) =>
        Path.Combine(AppDataPaths.RootFor(userProfile, applicationData, isWindows, isMacOs), FileName);

    /// <summary>Читает настройки из файла.</summary>
    /// <param name="path">Путь к файлу; <c>null</c> — путь по умолчанию.</param>
    /// <param name="recovery">Накопитель уведомлений о восстановлении повреждённых данных; <c>null</c> — не собирать.</param>
    /// <returns>Настройки: из файла, иначе значения по умолчанию.</returns>
    public static AppSettings Load(string? path = null, DataRecoveryNotice? recovery = null)
    {
        var file = path ?? DefaultPath;

        if (!File.Exists(file))
        {
            return AppSettings.Default;
        }

        var read = LimitedTextFile.Read(file, MaxFileBytes);

        if (!read.IsSuccess)
        {
            ReportLoadFailure(file, recovery, read.Error!);

            return AppSettings.Default;
        }

        var text = read.Value!;
        var settings = AppSettings.Parse(text);

        if (settings is null)
        {
            CorruptFileBackup.Preserve(
                file,
                text,
                recovery,
                reason => AppLogMessages.SettingsLoadFailed(AppLog.For(nameof(SettingsStore)), reason));

            return AppSettings.Default;
        }

        // Настройки прошлых версий могли сохранить коми от другой доски (дефект D-051).
        settings.RepairKomi();

        return settings;
    }

    /// <summary>Пишет отказ чтения в лог и сообщает оболочке без копии файла.</summary>
    /// <param name="file">Путь к файлу; в сообщение попадает только имя.</param>
    /// <param name="recovery">Накопитель уведомлений; <c>null</c> — не сообщать.</param>
    /// <param name="reason">Безопасная причина отказа без машинного пути.</param>
    private static void ReportLoadFailure(string file, DataRecoveryNotice? recovery, string reason)
    {
        var name = Path.GetFileName(file);

        AppLogMessages.SettingsLoadFailed(AppLog.For(nameof(SettingsStore)), $"файл не прочитан: {name}; {reason}");
        recovery?.Report(new DataRecovery(name, BackupSaved: false));
    }

    /// <summary>Записывает настройки в файл.</summary>
    /// <param name="settings">Настройки.</param>
    /// <param name="path">Путь к файлу; <c>null</c> — путь по умолчанию.</param>
    /// <returns>Успех или причина отказа словами.</returns>
    public static Result Save(AppSettings settings, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var file = path ?? DefaultPath;

        try
        {
            var folder = Path.GetDirectoryName(file);

            if (!string.IsNullOrEmpty(folder))
            {
                _ = Directory.CreateDirectory(folder);
            }

            AtomicFile.WriteAllText(file, settings.ToJson());

            return Result.Ok();
        }
        catch (IOException exception)
        {
            return SaveFailed(exception, SaveFailedText);
        }
        catch (UnauthorizedAccessException exception)
        {
            return SaveFailed(exception, AccessFailedText);
        }
        catch (ArgumentException exception)
        {
            return SaveFailed(exception, PathFailedText);
        }
        catch (NotSupportedException exception)
        {
            return SaveFailed(exception, PathFailedText);
        }
    }

    /// <summary>Пишет техническую причину отказа в лог и возвращает русский текст игроку.</summary>
    /// <param name="exception">Исключение записи файла.</param>
    /// <param name="message">Русская причина для игрока.</param>
    /// <returns>Неуспешный результат.</returns>
    private static Result SaveFailed(Exception exception, string message)
    {
        AppLogMessages.SettingsSaveFailed(
            AppLog.For(nameof(SettingsStore)),
            $"{exception.GetType().Name}: {exception.Message}");

        return Result.Fail(message);
    }
}

/// <summary>Сведения о повреждённом файле данных, который сброшен к значениям по умолчанию.</summary>
/// <param name="FileName">Имя файла без каталога: путь пользователю не показывается.</param>
/// <param name="BackupSaved">Сохранена ли резервная копия рядом с суффиксом <c>.corrupt</c>.</param>
public sealed record DataRecovery(string FileName, bool BackupSaved);

/// <summary>Накопитель уведомлений о восстановлении повреждённых файлов данных.</summary>
/// <remarks>
/// Создаётся один на запуск композиционным корнем и передаётся хранилищам и оболочке через DI:
/// модель представления не читает статический сервис-локатор (<c>backend.md</c>, п. 6).
/// </remarks>
public sealed class DataRecoveryNotice
{
    /// <summary>Накопленные записи до обновления снимка.</summary>
    private readonly List<DataRecovery> _items = [];

    /// <summary>Неизменяемый снимок последних записей для повторного чтения без аллокаций.</summary>
    private IReadOnlyList<DataRecovery> _snapshot = Array.Empty<DataRecovery>();

    /// <summary>Восстановленные файлы в порядке обнаружения.</summary>
    public IReadOnlyList<DataRecovery> Items => _snapshot;

    /// <summary>Запоминает факт восстановления файла.</summary>
    /// <param name="recovery">Сведения о восстановлении.</param>
    public void Report(DataRecovery recovery)
    {
        ArgumentNullException.ThrowIfNull(recovery);

        _items.Add(recovery);
        _snapshot = Array.AsReadOnly(_items.ToArray());
    }
}

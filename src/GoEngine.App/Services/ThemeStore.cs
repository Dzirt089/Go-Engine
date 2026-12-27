namespace GoEngine.App.Services;

using System.Text.Json;
using System.Text.Json.Serialization;
using GoEngine.App.Services.Logging;
using GoEngine.Core;

/// <summary>Чтение и запись выбранного оформления.</summary>
/// <remarks>
/// <para>
/// Оформление лежит отдельным файлом рядом с настройками партии: тема — свойство приложения,
/// а не партии, и смешивать их в одном файле значило бы сбрасывать тему при каждой правке
/// настроек на доске.
/// </para>
/// <para>
/// Ошибки ввода-вывода — ожидаемый исход, а не нарушение инварианта (<c>AGENTS.md</c>, п. 4):
/// отсутствие или порча файла дают системную тему, а не исключение.
/// </para>
/// </remarks>
public static class ThemeStore
{
    /// <summary>Имя файла оформления.</summary>
    private const string FileName = "theme.json";

    /// <summary>Предельный размер файла оформления: больше — повреждение, а не тема.</summary>
    internal const long MaxFileBytes = LimitedTextFile.DefaultMaxBytes;

    /// <summary>Причина отказа записи оформления для игрока.</summary>
    internal const string SaveFailedText = "Не удалось сохранить оформление.";

    /// <summary>Причина отказа доступа к файлу оформления для игрока.</summary>
    internal const string AccessFailedText = "Нет доступа к файлу оформления.";

    /// <summary>Причина отказа из-за недопустимого пути к файлу оформления.</summary>
    internal const string PathFailedText = "Недопустимый путь к файлу оформления.";

    /// <summary>Параметры записи: отступы, чтобы файл читался человеком.</summary>
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>Возвращает путь к файлу оформления в профиле пользователя.</summary>
    public static string DefaultPath => Path.Combine(AppDataPaths.Root, FileName);

    /// <summary>Читает оформление из файла.</summary>
    /// <param name="path">Путь к файлу; <c>null</c> — путь по умолчанию.</param>
    /// <param name="recovery">Накопитель уведомлений о восстановлении повреждённых данных; <c>null</c> — не собирать.</param>
    /// <returns>Выбор игрока или системная тема, если файла нет или он не разбирается.</returns>
    public static ThemeChoice Load(string? path = null, DataRecoveryNotice? recovery = null)
    {
        var file = path ?? DefaultPath;

        if (!File.Exists(file))
        {
            return ThemeChoice.System;
        }

        var read = LimitedTextFile.Read(file, MaxFileBytes);

        if (!read.IsSuccess)
        {
            var fileName = Path.GetFileName(file);

            AppLogMessages.ThemeLoadFailed(AppLog.For(nameof(ThemeStore)), $"файл не прочитан: {fileName}; {read.Error}");
            recovery?.Report(new DataRecovery(fileName, BackupSaved: false));

            return ThemeChoice.System;
        }

        var text = read.Value!;
        ThemeDocument? document;

        try
        {
            document = JsonSerializer.Deserialize<ThemeDocument>(text);
        }
        catch (JsonException)
        {
            CorruptFileBackup.Preserve(
                file,
                text,
                recovery,
                reason => AppLogMessages.ThemeLoadFailed(AppLog.For(nameof(ThemeStore)), reason));

            return ThemeChoice.System;
        }

        if (document?.Theme is not { } name)
        {
            CorruptFileBackup.Preserve(
                file,
                text,
                recovery,
                reason => AppLogMessages.ThemeLoadFailed(AppLog.For(nameof(ThemeStore)), reason));

            return ThemeChoice.System;
        }

        // Неизвестное, пустое или пробельное имя — испорченные данные, а не нарушение
        // инварианта: файл правлен человеком, и запуск из-за него падать не должен.
        if (ThemeChoice.TryFromName<ThemeChoice>(name) is { } choice)
        {
            return choice;
        }

        CorruptFileBackup.Preserve(
            file,
            text,
            recovery,
            reason => AppLogMessages.ThemeLoadFailed(AppLog.For(nameof(ThemeStore)), reason));

        return ThemeChoice.System;
    }

    /// <summary>Записывает оформление в файл.</summary>
    /// <param name="theme">Выбранная тема.</param>
    /// <param name="path">Путь к файлу; <c>null</c> — путь по умолчанию.</param>
    /// <returns>Успех или причина отказа словами.</returns>
    public static Result Save(ThemeChoice theme, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(theme);

        var file = path ?? DefaultPath;

        try
        {
            var folder = Path.GetDirectoryName(file);

            if (!string.IsNullOrEmpty(folder))
            {
                _ = Directory.CreateDirectory(folder);
            }

            AtomicFile.WriteAllText(file, JsonSerializer.Serialize(new ThemeDocument { Theme = theme.Name }, WriteOptions));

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
        AppLogMessages.ThemeSaveFailed(
            AppLog.For(nameof(ThemeStore)),
            $"{exception.GetType().Name}: {exception.Message}");

        return Result.Fail(message);
    }

    /// <summary>Файл оформления: одно поле, чтобы формат было видно целиком.</summary>
    private sealed record ThemeDocument
    {
        /// <summary>Имя выбранной темы: <c>System</c>, <c>Light</c> или <c>Dark</c>.</summary>
        [JsonPropertyName("theme")]
        public string Theme { get; init; } = nameof(ThemeChoice.System);
    }
}

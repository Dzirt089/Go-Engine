namespace GoEngine.App.Services;

using GoEngine.App.Services.Logging;
using GoEngine.Core;

/// <summary>Чтение и запись прогресса обучения.</summary>
/// <remarks>
/// Прогресс лежит отдельным файлом рядом с настройками партии: он принадлежит обучению, а не партии,
/// и не должен сбрасываться при правке настроек на доске (то же решение, что у оформления).
/// </remarks>
public static class ProgressStore
{
    /// <summary>Имя файла прогресса.</summary>
    private const string FileName = "progress.json";

    /// <summary>Предельный размер файла прогресса: больше — повреждение, а не отметки.</summary>
    internal const long MaxFileBytes = LimitedTextFile.DefaultMaxBytes;

    /// <summary>Возвращает путь к файлу прогресса в профиле пользователя.</summary>
    public static string DefaultPath => Path.Combine(AppDataPaths.Root, FileName);

    /// <summary>Читает прогресс из файла.</summary>
    /// <param name="path">Путь к файлу; <c>null</c> — путь по умолчанию.</param>
    /// <param name="recovery">Накопитель уведомлений о восстановлении повреждённых данных; <c>null</c> — не собирать.</param>
    /// <returns>Прогресс или пустой прогресс, если файла нет или он не разбирается.</returns>
    /// <remarks>
    /// Испорченный файл перед возвратом пустого прогресса сохраняется рядом с суффиксом
    /// <c>.corrupt</c>, а причина пишется в лог: следующая запись не должна молча затереть
    /// единственную копию отметок игрока (регрессия G1#12).
    /// </remarks>
    public static StudyProgress Load(string? path = null, DataRecoveryNotice? recovery = null)
    {
        var file = path ?? DefaultPath;

        if (!File.Exists(file))
        {
            return StudyProgress.Empty;
        }

        var read = LimitedTextFile.Read(file, MaxFileBytes);

        if (!read.IsSuccess)
        {
            var name = Path.GetFileName(file);

            AppLogMessages.ProgressLoadFailed(AppLog.For(nameof(ProgressStore)), $"файл не прочитан: {name}; {read.Error}");
            recovery?.Report(new DataRecovery(name, BackupSaved: false));

            return StudyProgress.Empty;
        }

        var text = read.Value!;

        if (StudyProgress.TryParse(text, out var progress))
        {
            return progress;
        }

        CorruptFileBackup.Preserve(
            file,
            text,
            recovery,
            reason => AppLogMessages.ProgressLoadFailed(AppLog.For(nameof(ProgressStore)), reason));

        return progress;
    }

    /// <summary>Записывает прогресс в файл.</summary>
    /// <param name="progress">Прогресс обучения.</param>
    /// <param name="path">Путь к файлу; <c>null</c> — путь по умолчанию.</param>
    /// <returns>Успех или причина отказа словами.</returns>
    /// <remarks>
    /// Отказ записи не мешает учиться: игрок теряет только отметки, и об этом ему говорит лог.
    /// </remarks>
    public static Result Save(StudyProgress progress, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(progress);

        var file = path ?? DefaultPath;

        try
        {
            var folder = Path.GetDirectoryName(file);

            if (!string.IsNullOrEmpty(folder))
            {
                _ = Directory.CreateDirectory(folder);
            }

            AtomicFile.WriteAllText(file, progress.ToJson());

            return Result.Ok();
        }
        catch (IOException exception)
        {
            return Result.Fail($"Не удалось сохранить прогресс обучения: {exception.Message}");
        }
        catch (UnauthorizedAccessException exception)
        {
            return Result.Fail($"Нет доступа к файлу прогресса обучения: {exception.Message}");
        }
        catch (ArgumentException exception)
        {
            return Result.Fail($"Недопустимый путь к файлу прогресса обучения: {exception.Message}");
        }
        catch (NotSupportedException exception)
        {
            return Result.Fail($"Недопустимый путь к файлу прогресса обучения: {exception.Message}");
        }
    }

}

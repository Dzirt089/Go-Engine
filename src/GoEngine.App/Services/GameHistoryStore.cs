namespace GoEngine.App.Services;

using GoEngine.App.Services.Logging;
using GoEngine.Core;

/// <summary>Чтение и запись истории сыгранных партий.</summary>
/// <remarks>
/// <para>
/// История лежит отдельным файлом <c>games.json</c> рядом с прогрессом и настройками:
/// она принадлежит игроку, а не одной партии, и не должна сбрасываться при правке настроек
/// или прогресса обучения.
/// </para>
/// <para>
/// Устройство повторяет <see cref="ProgressStore"/>: атомарная запись, ограничение размера
/// файла, копия испорченного файла рядом с суффиксом <c>.corrupt</c> и русские причины отказа
/// в <see cref="Result"/>. Экземпляр один на приложение (через композиционный корень), но путь
/// можно задать вручную — так проверки пишут в свой временный каталог и не трогают профиль.
/// </para>
/// </remarks>
public sealed class GameHistoryStore
{
    /// <summary>Имя файла истории партий.</summary>
    private const string FileName = "games.json";

    /// <summary>Суффикс резервной копии испорченного файла.</summary>
    private const string CorruptSuffix = ".corrupt";

    /// <summary>Предельный размер файла истории: больше — повреждение, а не журнал партий.</summary>
    internal const long MaxFileBytes = LimitedTextFile.DefaultMaxBytes;

    /// <summary>Путь, заданный при создании хранилища; <c>null</c> — путь по умолчанию.</summary>
    private readonly string? _path;

    /// <summary>Создаёт хранилище истории партий.</summary>
    /// <param name="path">Путь к файлу; <c>null</c> — <c>games.json</c> в каталоге данных приложения.</param>
    public GameHistoryStore(string? path = null) => _path = path;

    /// <summary>Возвращает путь к файлу истории в профиле пользователя.</summary>
    public static string DefaultPath => Path.Combine(AppDataPaths.Root, FileName);

    /// <summary>Читает историю партий из файла.</summary>
    /// <param name="path">Путь к файлу; <c>null</c> — путь хранилища или путь по умолчанию.</param>
    /// <param name="recovery">Накопитель уведомлений о восстановлении повреждённых данных; <c>null</c> — не собирать.</param>
    /// <returns>История или пустая история, если файла нет или он не разбирается.</returns>
    /// <remarks>
    /// Испорченный файл перед возвратом пустой истории сохраняется рядом с суффиксом
    /// <c>.corrupt</c>, а причина пишется в лог: следующая запись не должна молча затереть
    /// единственную копию истории игрока.
    /// </remarks>
    public GameHistory Load(string? path = null, DataRecoveryNotice? recovery = null)
    {
        var file = Resolve(path);

        if (!File.Exists(file))
        {
            return GameHistory.Empty;
        }

        var read = LimitedTextFile.Read(file, MaxFileBytes);

        if (!read.IsSuccess)
        {
            var name = Path.GetFileName(file);

            AppLogMessages.GameHistoryLoadFailed(AppLog.For(nameof(GameHistoryStore)), $"файл не прочитан: {name}; {read.Error}");
            recovery?.Report(new DataRecovery(name, BackupSaved: false));

            return GameHistory.Empty;
        }

        var text = read.Value!;

        if (GameHistory.TryParse(text, out var history))
        {
            return history;
        }

        // Статистика перечитывает историю при каждом открытии: если рядом уже лежит копия ровно
        // этого испорченного содержимого, не ротируем её и не пишем одно и то же предупреждение снова.
        if (AlreadyPreserved(file, text))
        {
            return history;
        }

        CorruptFileBackup.Preserve(
            file,
            text,
            recovery,
            reason => AppLogMessages.GameHistoryLoadFailed(AppLog.For(nameof(GameHistoryStore)), reason));

        return history;
    }

    /// <summary>Проверяет, что рядом уже сохранена точная копия испорченного файла.</summary>
    /// <param name="file">Путь к испорченному файлу.</param>
    /// <param name="text">Его содержимое.</param>
    /// <returns><c>true</c>, если копия <c>.corrupt</c> есть и совпадает с содержимым файла.</returns>
    private static bool AlreadyPreserved(string file, string text)
    {
        var backup = file + CorruptSuffix;

        if (!File.Exists(backup))
        {
            return false;
        }

        var read = LimitedTextFile.Read(backup, MaxFileBytes);

        return read.IsSuccess && string.Equals(read.Value, text, StringComparison.Ordinal);
    }

    /// <summary>Записывает историю партий в файл атомарно.</summary>
    /// <param name="history">История партий.</param>
    /// <param name="path">Путь к файлу; <c>null</c> — путь хранилища или путь по умолчанию.</param>
    /// <returns>Успех или причина отказа словами.</returns>
    /// <remarks>
    /// Отказ записи не мешает играть: игрок теряет только запись о партии, и об этом говорит лог.
    /// </remarks>
    public Result Save(GameHistory history, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(history);

        var file = Resolve(path);

        try
        {
            var folder = Path.GetDirectoryName(file);

            if (!string.IsNullOrEmpty(folder))
            {
                _ = Directory.CreateDirectory(folder);
            }

            AtomicFile.WriteAllText(file, history.ToJson());

            return Result.Ok();
        }
        catch (IOException exception)
        {
            return Result.Fail($"Не удалось сохранить историю партий: {exception.Message}");
        }
        catch (UnauthorizedAccessException exception)
        {
            return Result.Fail($"Нет доступа к файлу истории партий: {exception.Message}");
        }
        catch (ArgumentException exception)
        {
            return Result.Fail($"Недопустимый путь к файлу истории партий: {exception.Message}");
        }
        catch (NotSupportedException exception)
        {
            return Result.Fail($"Недопустимый путь к файлу истории партий: {exception.Message}");
        }
    }

    /// <summary>Выбирает путь к файлу: аргумент, затем путь хранилища, затем путь по умолчанию.</summary>
    /// <param name="path">Явный путь вызова или <c>null</c>.</param>
    /// <returns>Путь к файлу истории.</returns>
    private string Resolve(string? path) => path ?? _path ?? DefaultPath;
}

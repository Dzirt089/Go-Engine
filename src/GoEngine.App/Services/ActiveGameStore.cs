namespace GoEngine.App.Services;

using GoEngine.App.Services.Logging;
using GoEngine.Core;

/// <summary>Чтение, запись и удаление снимка незавершённой партии.</summary>
/// <remarks>
/// <para>
/// Снимок лежит отдельным файлом <c>active-game.json</c> рядом с настройками, прогрессом
/// и историей партий: он принадлежит одной незавершённой партии и не должен путаться
/// с журналом завершённых. Устройство повторяет <see cref="GameHistoryStore"/>: атомарная
/// запись, копия испорченного файла рядом с суффиксом <c>.corrupt</c>, уведомление и лог,
/// ожидаемые ошибки — в <see cref="Result"/>, без исключений наружу.
/// </para>
/// <para>
/// Экземпляр один на приложение (композиционный корень), но путь можно задать вручную:
/// проверки пишут в свой временный каталог и не трогают профиль игрока.
/// </para>
/// </remarks>
public sealed class ActiveGameStore
{
    /// <summary>Имя файла снимка незавершённой партии.</summary>
    private const string FileName = "active-game.json";

    /// <summary>Суффикс резервной копии испорченного файла.</summary>
    private const string CorruptSuffix = ".corrupt";

    /// <summary>Предельный размер файла снимка: больше — повреждение, а не партия.</summary>
    internal const long MaxFileBytes = LimitedTextFile.DefaultMaxBytes;

    /// <summary>Причина отказа сохранения снимка для игрока.</summary>
    internal const string SaveFailedText = "Не удалось сохранить незавершённую партию.";

    /// <summary>Причина отказа удаления снимка для игрока.</summary>
    internal const string ClearFailedText = "Не удалось удалить файл незавершённой партии.";

    /// <summary>Путь, заданный при создании хранилища; <c>null</c> — путь по умолчанию.</summary>
    private readonly string? _path;

    /// <summary>Создаёт хранилище снимка незавершённой партии.</summary>
    /// <param name="path">Путь к файлу; <c>null</c> — <c>active-game.json</c> в каталоге данных приложения.</param>
    public ActiveGameStore(string? path = null) => _path = path;

    /// <summary>Возвращает путь к файлу снимка в профиле пользователя.</summary>
    public static string DefaultPath => Path.Combine(AppDataPaths.Root, FileName);

    /// <summary>Читает снимок незавершённой партии из файла.</summary>
    /// <param name="path">Путь к файлу; <c>null</c> — путь хранилища или путь по умолчанию.</param>
    /// <param name="recovery">Накопитель уведомлений о восстановлении повреждённых данных; <c>null</c> — не собирать.</param>
    /// <returns>Снимок или <c>null</c>, если файла нет или он не разбирается.</returns>
    /// <remarks>
    /// Испорченный файл перед возвратом <c>null</c> сохраняется рядом с суффиксом <c>.corrupt</c>,
    /// а причина пишется в лог: следующая запись не должна молча затереть единственную копию.
    /// </remarks>
    public ActiveGameSnapshot? Load(string? path = null, DataRecoveryNotice? recovery = null)
    {
        var file = Resolve(path);

        if (!File.Exists(file))
        {
            return null;
        }

        var read = LimitedTextFile.Read(file, MaxFileBytes);

        if (!read.IsSuccess)
        {
            var name = Path.GetFileName(file);

            AppLogMessages.ActiveGameLoadFailed(AppLog.For(nameof(ActiveGameStore)), $"файл не прочитан: {name}; {read.Error}");
            recovery?.Report(new DataRecovery(name, BackupSaved: false));

            return null;
        }

        var text = read.Value!;

        if (ActiveGameSnapshot.TryParse(text, out var snapshot))
        {
            return snapshot;
        }

        if (AlreadyPreserved(file, text))
        {
            return null;
        }

        CorruptFileBackup.Preserve(
            file,
            text,
            recovery,
            reason => AppLogMessages.ActiveGameLoadFailed(AppLog.For(nameof(ActiveGameStore)), reason));

        return null;
    }

    /// <summary>Записывает снимок незавершённой партии в файл атомарно.</summary>
    /// <param name="snapshot">Снимок партии.</param>
    /// <param name="path">Путь к файлу; <c>null</c> — путь хранилища или путь по умолчанию.</param>
    /// <returns>Успех или причина отказа словами.</returns>
    public Result Save(ActiveGameSnapshot snapshot, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var file = Resolve(path);

        try
        {
            var folder = Path.GetDirectoryName(file);

            if (!string.IsNullOrEmpty(folder))
            {
                _ = Directory.CreateDirectory(folder);
            }

            AtomicFile.WriteAllText(file, snapshot.ToJson());

            return Result.Ok();
        }
        catch (IOException exception)
        {
            return SaveFailed(exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            return SaveFailed(exception);
        }
        catch (ArgumentException exception)
        {
            return SaveFailed(exception);
        }
        catch (NotSupportedException exception)
        {
            return SaveFailed(exception);
        }
    }

    /// <summary>Удаляет снимок незавершённой партии.</summary>
    /// <param name="path">Путь к файлу; <c>null</c> — путь хранилища или путь по умолчанию.</param>
    /// <returns>Успех или причина отказа словами.</returns>
    public Result Clear(string? path = null)
    {
        var file = Resolve(path);

        try
        {
            var fullPath = Path.GetFullPath(file);

            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            return Result.Ok();
        }
        catch (IOException exception)
        {
            return ClearFailed(exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            return ClearFailed(exception);
        }
        catch (ArgumentException exception)
        {
            return ClearFailed(exception);
        }
        catch (NotSupportedException exception)
        {
            return ClearFailed(exception);
        }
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

    /// <summary>Пишет техническую причину отказа сохранения в лог и возвращает русский текст игроку.</summary>
    /// <param name="exception">Исключение ввода-вывода или пути.</param>
    /// <returns>Неуспешный результат с русской константой.</returns>
    private static Result SaveFailed(Exception exception)
    {
        AppLogMessages.ActiveGameSaveFailed(
            AppLog.For(nameof(ActiveGameStore)),
            DescribeFailure("сохранение", exception));

        return Result.Fail(SaveFailedText);
    }

    /// <summary>Пишет техническую причину отказа удаления в лог и возвращает русский текст игроку.</summary>
    /// <param name="exception">Исключение ввода-вывода или пути.</param>
    /// <returns>Неуспешный результат с русской константой.</returns>
    private static Result ClearFailed(Exception exception)
    {
        AppLogMessages.ActiveGameSaveFailed(
            AppLog.For(nameof(ActiveGameStore)),
            DescribeFailure("удаление", exception));

        return Result.Fail(ClearFailedText);
    }

    /// <summary>Собирает техническую подробность для лога: операция, тип и текст исключения.</summary>
    /// <param name="operation">Что выполнялось: сохранение или удаление.</param>
    /// <param name="exception">Исключение ввода-вывода или пути.</param>
    /// <returns>Строка для <c>AppLog</c>.</returns>
    private static string DescribeFailure(string operation, Exception exception) =>
        $"{operation}: {exception.GetType().Name}: {exception.Message}";

    /// <summary>Выбирает путь к файлу: аргумент, затем путь хранилища, затем путь по умолчанию.</summary>
    /// <param name="path">Явный путь вызова или <c>null</c>.</param>
    /// <returns>Путь к файлу снимка.</returns>
    private string Resolve(string? path) => path ?? _path ?? DefaultPath;
}

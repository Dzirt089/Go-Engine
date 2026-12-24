namespace GoEngine.App.Services;

/// <summary>Сохранение копии испорченного файла данных рядом с оригиналом.</summary>
/// <remarks>
/// <para>
/// Общая логика хранилищ <see cref="SettingsStore"/>, <see cref="ThemeStore"/> и
/// <see cref="ProgressStore"/>: копия пишется атомарно в <c>имя.corrupt</c>, прежняя копия
/// не затирается, а уходит в ротацию с уникальным суффиксом. Так следующая порча файла
/// не уничтожает единственный след потерянных данных игрока (регрессия G1#12).
/// </para>
/// <para>
/// В лог попадают только имя файла и тип ошибки: сообщение исключения может содержать
/// машинный путь с именем пользователя, а лог игрок присылает разработчику.
/// </para>
/// </remarks>
internal static class CorruptFileBackup
{
    /// <summary>Суффикс резервной копии испорченного файла.</summary>
    private const string CorruptSuffix = ".corrupt";

    /// <summary>Сохраняет копию испорченного файла и сообщает о результате в лог и оболочке.</summary>
    /// <param name="file">Путь к испорченному файлу.</param>
    /// <param name="content">Его содержимое.</param>
    /// <param name="recovery">Накопитель уведомлений; <c>null</c> — не сообщать.</param>
    /// <param name="log">Запись причины в лог конкретного хранилища.</param>
    public static void Preserve(string file, string content, DataRecoveryNotice? recovery, Action<string> log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(log);

        var backup = file + CorruptSuffix;

        try
        {
            RotateExisting(backup);
            AtomicFile.WriteAllText(backup, content);
            log($"файл повреждён; копия сохранена рядом: {Path.GetFileName(backup)}");
            Report(recovery, file, backupSaved: true);
        }
        catch (IOException exception)
        {
            LogFailure(exception, backup, log);
            Report(recovery, file, backupSaved: false);
        }
        catch (UnauthorizedAccessException exception)
        {
            LogFailure(exception, backup, log);
            Report(recovery, file, backupSaved: false);
        }
    }

    /// <summary>Уводит прежнюю копию под уникальное имя, чтобы не потерять её при замене.</summary>
    /// <param name="backup">Путь к заменяемой копии.</param>
    private static void RotateExisting(string backup)
    {
        if (!File.Exists(backup))
        {
            return;
        }

        // Guid вместо времени: имя уникально в пределах каталога, не зависит от часов
        // и не требует TimeProvider в статическом хранилище.
        var rotated = backup + "." + Guid.NewGuid().ToString("N");
        File.Move(backup, rotated);
    }

    /// <summary>Пишет отказ сохранения копии без машинного пути в сообщении.</summary>
    /// <param name="exception">Причина отказа; в лог идёт только её тип.</param>
    /// <param name="backup">Путь к копии; в лог идёт только имя файла.</param>
    /// <param name="log">Запись причины в лог хранилища.</param>
    private static void LogFailure(Exception exception, string backup, Action<string> log) =>
        log($"файл повреждён; копию сохранить не удалось: {Path.GetFileName(backup)} ({exception.GetType().Name})");

    /// <summary>Запоминает восстановление файла для уведомления игроку.</summary>
    /// <param name="recovery">Накопитель уведомлений; <c>null</c> — не сообщать.</param>
    /// <param name="file">Путь к повреждённому файлу.</param>
    /// <param name="backupSaved">Сохранена ли резервная копия рядом.</param>
    private static void Report(DataRecoveryNotice? recovery, string file, bool backupSaved) =>
        recovery?.Report(new DataRecovery(Path.GetFileName(file), backupSaved));
}

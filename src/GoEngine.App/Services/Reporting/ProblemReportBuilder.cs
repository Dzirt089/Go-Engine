using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using GoEngine.App.Services.Logging;
using GoEngine.App.Services.Updates;
using GoEngine.Core;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Services.Reporting;

/// <summary>Собирает отчёт о проблеме: полный текст, zip-архив с логами и краткое письмо.</summary>
/// <remarks>
/// <para>
/// Отчёт адресуется <see cref="ProblemReportTexts.Recipient"/>, а полный текст и логи кладутся
/// в архив <c>problem-report-ГГГГММДД-ЧЧММСС.zip</c> в каталоге логов. Время берётся у
/// <see cref="TimeProvider"/> (по умолчанию <see cref="AppLog.Time"/>), путей домашнего каталога
/// в тексте нет — строки проходят через <see cref="LogSanitizer"/>.
/// </para>
/// <para>
/// Ожидаемые отказы (каталог недоступен, архив не записался) возвращаются значением
/// <see cref="Result{T}"/> и пишутся в лог, а не бросаются наружу (<c>backend.md</c>, п. 3).
/// </para>
/// </remarks>
public sealed class ProblemReportBuilder
{
    /// <summary>Сколько последних строк текущего лога попадает в отчёт.</summary>
    public const int TailLineCount = 150;

    /// <summary>Сколько файлов логов (текущий и копии сбоев) помещается в архив.</summary>
    private const int MaxArchiveLogs = 4;

    /// <summary>Сколько последних копий лога о сбое добавляется в архив.</summary>
    private const int MaxCrashLogs = 3;

    /// <summary>Шаблон имени zip-архива отчёта в каталоге логов.</summary>
    private const string ArchiveStampFormat = "yyyyMMdd-HHmmss";

    private readonly TimeProvider _time;
    private readonly ProblemReportContext? _context;
    private readonly ILogger _log;

    /// <summary>Создаёт сборщик отчёта.</summary>
    /// <param name="time">Источник времени; <c>null</c> — часы логирования приложения.</param>
    /// <param name="context">Явные исходные данные; <c>null</c> — брать из состояния приложения.</param>
    /// <param name="log">Логгер; <c>null</c> — логгер сборщика в <see cref="AppLog"/>.</param>
    public ProblemReportBuilder(TimeProvider? time = null, ProblemReportContext? context = null, ILogger? log = null)
    {
        _time = time ?? AppLog.Time;
        _context = context;
        _log = log ?? AppLog.For<ProblemReportBuilder>();
    }

    /// <summary>Собирает отчёт с контекстом по умолчанию (или явным из конструктора).</summary>
    /// <returns>Пакет отчёта или причина отказа.</returns>
    public Result<ProblemReport> Build() => Build(_context ?? CreateDefaultContext());

    /// <summary>Собирает отчёт по заданному контексту.</summary>
    /// <param name="context">Исходные данные отчёта.</param>
    /// <returns>Пакет отчёта или причина отказа.</returns>
    /// <exception cref="ArgumentNullException">Контекст не задан.</exception>
    public Result<ProblemReport> Build(ProblemReportContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var now = _time.GetLocalNow();

        try
        {
            var directory = context.LogDirectory ?? AppLog.Directory ?? LogPaths.DefaultDirectory;
            var (currentLog, candidates) = FindLogs(directory, context.CurrentLogFile);
            _ = Directory.CreateDirectory(directory);

            var archivePath = Path.Combine(
                directory,
                ProblemReportTexts.ArchivePrefix
                    + now.ToString(ArchiveStampFormat, CultureInfo.InvariantCulture)
                    + ".zip");

            // Хвост читается один раз, и текст отчёта собирается один раз: он же уходит
            // в report.txt архива и в буфер обмена, поэтому разойтись они не могут.
            var tail = currentLog is null ? [] : ReadTail(currentLog);
            var written = WriteArchive(archivePath, context, now, currentLog, candidates, tail);
            var brief = ComposeBrief(now, archivePath, written.Included);
            var report = new ProblemReport(
                ProblemReportTexts.Recipient,
                ProblemReportTexts.ReportSubject,
                written.Body,
                brief,
                archivePath,
                written.Included);

            AppLogMessages.ReportSaved(_log, archivePath, written.Included.Count);

            return Result<ProblemReport>.Ok(report);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            AppLogMessages.ReportBuildFailed(_log, exception.Message);

            // Игроку — понятная русская причина; текст исключения уже в логе.
            return Result<ProblemReport>.Fail(ProblemReportTexts.BuildFailed);
        }
    }

    /// <summary>Находит текущий или последний файл лога приложения.</summary>
    /// <returns>Полный путь к файлу или <c>null</c>, если логов нет.</returns>
    public static string? FindCurrentLogFile() =>
        FindLogFileCore(AppLog.Directory, AppLog.CurrentFile, AppLog.For<ProblemReportBuilder>());

    /// <summary>Находит текущий или последний файл лога с учётом контекста сборщика.</summary>
    /// <returns>Полный путь к файлу или <c>null</c>, если логов нет.</returns>
    public string? FindLogFile()
    {
        var context = _context ?? CreateDefaultContext();

        return FindLogFileCore(context.LogDirectory, context.CurrentLogFile, _log);
    }

    /// <summary>Читает последние строки файла лога, очищая их через <see cref="LogSanitizer"/>.</summary>
    /// <param name="path">Путь к файлу лога.</param>
    /// <param name="maxLines">Сколько последних строк вернуть.</param>
    /// <returns>Строки лога или причина отказа.</returns>
    public static Result<IReadOnlyList<string>> ReadTailLines(string path, int maxLines = TailLineCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLines);

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            Queue<string> lines = new();

            while (reader.ReadLine() is { } line)
            {
                if (lines.Count == maxLines)
                {
                    lines.Dequeue();
                }

                lines.Enqueue(LogSanitizer.PrepareLine(line));
            }

            return Result<IReadOnlyList<string>>.Ok(lines.ToList().AsReadOnly());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLogMessages.ReportBuildFailed(
                AppLog.For(nameof(ProblemReportBuilder)),
                $"лог не прочитан: {Path.GetFileName(path)}; {exception.Message}");

            return Result<IReadOnlyList<string>>.Fail(ProblemReportTexts.ReadFailed);
        }
    }

    /// <summary>Находит текущий или последний лог-файл в каталоге.</summary>
    /// <param name="directory">Каталог логов.</param>
    /// <param name="currentFile">Известный текущий файл.</param>
    /// <param name="log">Логгер для отказа чтения каталога.</param>
    /// <returns>Полный путь или <c>null</c>.</returns>
    private static string? FindLogFileCore(string? directory, string? currentFile, ILogger log)
    {
        if (!string.IsNullOrWhiteSpace(currentFile) && File.Exists(currentFile))
        {
            return currentFile;
        }

        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return null;
        }

        try
        {
            return Directory
                .EnumerateFiles(directory, "*" + FileLogWriter.FileExtension)
                .OrderByDescending(static file => File.GetLastWriteTimeUtc(file))
                .ThenByDescending(static file => Path.GetFileName(file), StringComparer.Ordinal)
                .FirstOrDefault();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLogMessages.ReportBuildFailed(log, $"каталог логов недоступен: {exception.Message}");
            return null;
        }
    }

    /// <summary>Собирает контекст по умолчанию из состояния приложения.</summary>
    /// <returns>Готовый контекст отчёта.</returns>
    private static ProblemReportContext CreateDefaultContext()
    {
        var theme = ThemeStore.Load();

        return new ProblemReportContext
        {
            LogDirectory = AppLog.Directory ?? LogPaths.DefaultDirectory,
            CurrentLogFile = AppLog.CurrentFile,
            Crash = AppLog.LastCrash ?? AppLog.PreviousCrash,
            Settings = SettingsStore.Load(),
            Theme = theme.Descriptions ?? theme.Name
        };
    }

    /// <summary>Отбирает текущий лог и последние копии лога о сбое.</summary>
    /// <param name="directory">Каталог логов.</param>
    /// <param name="currentFile">Текущий файл лога из контекста.</param>
    /// <returns>Текущий лог и список файлов-кандидатов в порядке добавления в архив.</returns>
    private (string? Current, IReadOnlyList<string> Included) FindLogs(string directory, string? currentFile)
    {
        List<string> included = [];

        try
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return (null, included.AsReadOnly());
            }

            var regular = Directory
                .EnumerateFiles(directory, FileLogWriter.FilePrefix + "*" + FileLogWriter.FileExtension)
                .OrderByDescending(static file => File.GetLastWriteTimeUtc(file))
                .ThenByDescending(static file => Path.GetFileName(file), StringComparer.Ordinal)
                .ToList();

            string? current = null;

            if (!string.IsNullOrWhiteSpace(currentFile) && File.Exists(currentFile))
            {
                current = currentFile;
            }
            else if (regular.Count > 0)
            {
                current = regular[0];
            }

            if (current is not null)
            {
                included.Add(current);
            }

            var crashes = Directory
                .EnumerateFiles(directory, FileLogWriter.CrashPrefix + "*" + FileLogWriter.FileExtension)
                .OrderByDescending(static file => Path.GetFileName(file), StringComparer.Ordinal)
                .Take(MaxCrashLogs);

            foreach (var crash in crashes)
            {
                if (included.Count >= MaxArchiveLogs)
                {
                    break;
                }

                if (!included.Contains(crash, StringComparer.OrdinalIgnoreCase))
                {
                    included.Add(crash);
                }
            }

            return (current, included.AsReadOnly());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLogMessages.ReportBuildFailed(_log, $"каталог логов недоступен: {exception.Message}");

            return (null, []);
        }
    }

    /// <summary>Пишет zip-архив: логи и <c>report.txt</c>.</summary>
    /// <param name="archivePath">Путь к архиву.</param>
    /// <param name="context">Контекст отчёта.</param>
    /// <param name="now">Момент сборки.</param>
    /// <param name="currentLog">Текущий лог для хвоста.</param>
    /// <param name="candidates">Файлы логов-кандидатов.</param>
    /// <param name="tail">Уже прочитанный хвост текущего лога.</param>
    /// <returns>Фактически попавшие в архив файлы логов и текст <c>report.txt</c>.</returns>
    private (IReadOnlyList<string> Included, string Body) WriteArchive(
        string archivePath,
        ProblemReportContext context,
        DateTimeOffset now,
        string? currentLog,
        IReadOnlyList<string> candidates,
        IReadOnlyList<string> tail)
    {
        List<string> included = [];

        try
        {
            using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
            {
                foreach (var file in candidates)
                {
                    try
                    {
                        // Файл открывается до создания записи: при отказе чтения в архиве
                        // не останется пустого файла с именем лога.
                        using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        var entry = archive.CreateEntry(Path.GetFileName(file));
                        using var output = entry.Open();
                        input.CopyTo(output);
                        included.Add(file);
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        AppLogMessages.ReportLogSkipped(_log, Path.GetFileName(file), exception.Message);
                    }
                }

                var body = ComposeBody(context, now, currentLog, included, tail);
                var reportEntry = archive.CreateEntry(ProblemReportTexts.ReportEntryName);
                using var writer = new StreamWriter(reportEntry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                writer.Write(body);

                return (included.AsReadOnly(), body);
            }
        }
        catch
        {
            // Архив мог остаться недописанным: удаляем его, чтобы игрок не прислал битый файл.
            TryDelete(archivePath);
            throw;
        }
    }

    /// <summary>Читает хвост лога, пишет отказ чтения в лог.</summary>
    /// <param name="path">Путь к файлу лога.</param>
    /// <returns>Очищенные строки хвоста.</returns>
    private IReadOnlyList<string> ReadTail(string path)
    {
        var read = ReadTailLines(path, TailLineCount);

        if (!read.IsSuccess)
        {
            AppLogMessages.ReportTailSkipped(_log, Path.GetFileName(path), read.Error ?? "причина неизвестна");
            return [];
        }

        return read.Value!;
    }

    /// <summary>Собирает полный текст отчёта для <c>report.txt</c> и буфера обмена.</summary>
    /// <param name="context">Контекст отчёта.</param>
    /// <param name="now">Момент сборки.</param>
    /// <param name="currentLog">Текущий лог.</param>
    /// <param name="logFiles">Файлы логов в архиве.</param>
    /// <param name="tail">Хвост текущего лога.</param>
    /// <returns>Очищенный от путей текст отчёта.</returns>
    private static string ComposeBody(
        ProblemReportContext context,
        DateTimeOffset now,
        string? currentLog,
        IReadOnlyList<string> logFiles,
        IReadOnlyList<string> tail)
    {
        List<string> lines =
        [
            ProblemReportTexts.ReportSubject,
            $"Дата: {now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)}",
            $"Версия: {AppIdentity.Name} {AppVersion.Display}",
            $"Сборка: {AppVersion.InformationalVersion}",
            $"ОС: {RuntimeInformation.OSDescription}",
            $"Архитектура: {RuntimeInformation.ProcessArchitecture}",
            $"Среда: {RuntimeInformation.FrameworkDescription}",
            string.Empty,
            "Настройки и оформление:"
        ];

        AppendSettings(lines, context);

        lines.Add(string.Empty);
        lines.Add("Последний сбой:");

        if (context.Crash is { } crash)
        {
            lines.AddRange(LogSanitizer.RedactUserProfile(crash.ToText()).TrimEnd().Split(Environment.NewLine));
            lines.Add($"Кратко: {LogSanitizer.RedactUserProfile(crash.Summary)}");
        }
        else
        {
            lines.Add("сбоев не зафиксировано.");
        }

        lines.Add(string.Empty);
        lines.Add("Файлы логов в архиве:");

        if (logFiles.Count == 0)
        {
            lines.Add("лог-файлы не найдены.");
        }
        else
        {
            foreach (var file in logFiles)
            {
                lines.Add($"- {Path.GetFileName(file)}");
            }
        }

        lines.Add(string.Empty);
        lines.Add(currentLog is null
            ? "Хвост лога:"
            : $"Хвост лога ({Path.GetFileName(currentLog)}):");

        if (currentLog is null)
        {
            lines.Add("текущий лог не найден.");
        }
        else if (tail.Count == 0)
        {
            lines.Add("лог пуст или не прочитан.");
        }
        else
        {
            lines.Add($"последние {tail.Count.ToString(CultureInfo.InvariantCulture)} строк:");
            lines.AddRange(tail);
        }

        return LogSanitizer.RedactUserProfile(string.Join(Environment.NewLine, lines)) + Environment.NewLine;
    }

    /// <summary>Добавляет в отчёт строки настроек и оформления.</summary>
    /// <param name="lines">Строки отчёта.</param>
    /// <param name="context">Контекст отчёта.</param>
    private static void AppendSettings(List<string> lines, ProblemReportContext context)
    {
        if (context.Settings is not { } settings)
        {
            lines.Add("- настройки недоступны");
        }
        else
        {
            var size = settings.BoardSize.ToString(CultureInfo.InvariantCulture);
            var material = settings.ToBoardMaterial();

            lines.Add($"- Доска: {size}×{size}");
            lines.Add($"- Уровень ИИ: {settings.ToDifficultyLevel().RankKyu.ToString(CultureInfo.InvariantCulture)} кю");
            lines.Add($"- Цвет игрока: {StoneColorLabels.Label(settings.ToPlayerColor())}");
            lines.Add($"- Коми: {settings.Komi.ToString("0.#", CultureInfo.InvariantCulture)}");
            lines.Add($"- Система подсчёта: {settings.ToScoringRule().Name}");
            lines.Add($"- Звук: {(settings.SoundEnabled ? "включён" : "выключен")}");
            lines.Add($"- Материал доски: {material.Descriptions ?? material.Name}");
        }

        if (!string.IsNullOrWhiteSpace(context.Theme))
        {
            lines.Add($"- Тема: {context.Theme}");
        }
    }

    /// <summary>Собирает краткое тело письма с отчётом.</summary>
    /// <param name="now">Момент сборки.</param>
    /// <param name="archivePath">Путь к архиву.</param>
    /// <param name="logFiles">Файлы логов в архиве.</param>
    /// <returns>Краткий текст письма: версия, система и вложение.</returns>
    private static string ComposeBrief(DateTimeOffset now, string archivePath, IReadOnlyList<string> logFiles)
    {
        List<string> lines =
        [
            $"Отчёт о проблеме из приложения «{AppIdentity.Name}».",
            $"Версия: {AppVersion.Display}",
            $"ОС: {RuntimeInformation.OSDescription}",
            $"Дата: {now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}",
            $"Во вложении архив с отчётом и логами: {Path.GetFileName(archivePath)} "
                + $"(файлов логов: {logFiles.Count.ToString(CultureInfo.InvariantCulture)}).",
            $"Файл архива: {archivePath}"
        ];

        // Тело письма, как и report.txt, не должно нести домашний путь пользователя.
        return LogSanitizer.RedactUserProfile(string.Join(Environment.NewLine, lines));
    }

    /// <summary>Удаляет недописанный архив, не мешая исходной ошибке.</summary>
    /// <param name="path">Путь к архиву.</param>
    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Уборка недописанного архива — вспомогательная: игрок увидит исходную ошибку сборки.
        }
    }
}

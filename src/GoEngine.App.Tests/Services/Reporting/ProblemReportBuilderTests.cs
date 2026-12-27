using System.IO.Compression;
using System.Runtime.InteropServices;
using GoEngine.AI;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.Services.Reporting;
using GoEngine.App.Services.Updates;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты сборки отчёта о проблеме: содержимое, архив, санитизация и отказы.</summary>
public sealed class ProblemReportBuilderTests : IDisposable
{
    /// <summary>Момент сборки для проверки имени архива.</summary>
    private static readonly DateTimeOffset Moment = new(2026, 12, 27, 10, 11, 12, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-report-builder",
        Guid.NewGuid().ToString("N"));

    /// <summary>Создаёт временный каталог логов.</summary>
    public ProblemReportBuilderTests()
    {
        _ = Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void Отчёт_Содержит_Имя_Версию_Систему_И_Настройки()
    {
        var logPath = WriteLog("goengine-20261227.log", "строка лога");
        var builder = new ProblemReportBuilder(
            new TestClock(Moment),
            new ProblemReportContext
            {
                LogDirectory = _directory,
                CurrentLogFile = logPath,
                Settings = AppSettings.From(
                    BoardSize.Size9,
                    DifficultyLevel.Kyu20,
                    StoneColor.Black,
                    Komi.For9x9,
                    material: BoardMaterial.Cedar),
                Theme = "тёмная"
            });

        var result = builder.Build();

        Assert.True(result.IsSuccess, result.Error);
        var report = result.Value!;
        Assert.Equal("suoza089@gmail.com", report.Recipient);
        Assert.Equal("Отчёт о проблеме — Го: настольная игра", report.Subject);
        Assert.Contains($"{AppIdentity.Name} {AppVersion.Display}", report.Body, StringComparison.Ordinal);
        Assert.Contains(RuntimeInformation.OSDescription, report.Body, StringComparison.Ordinal);
        Assert.Contains("тёмная", report.Body, StringComparison.Ordinal);
        Assert.Contains("тёплый кедр", report.Body, StringComparison.Ordinal);
        Assert.Contains("9×9", report.Body, StringComparison.Ordinal);
        Assert.Contains("строка лога", report.Body, StringComparison.Ordinal);
        Assert.Contains(AppVersion.Display, report.BriefBody, StringComparison.Ordinal);
        Assert.Contains(RuntimeInformation.OSDescription, report.BriefBody, StringComparison.Ordinal);
        Assert.Contains(Path.GetFileName(report.ArchivePath), report.BriefBody, StringComparison.Ordinal);
        Assert.True(File.Exists(report.ArchivePath));
    }

    [Fact]
    public void Отчёт_Включает_Сведения_О_Сбое_Без_Путей_Пользователя()
    {
        var logPath = WriteLog("goengine-20261227.log", "строка лога");
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var crashFile = Path.Combine(home, "logs", "crash-20261227-090000.log");
        var crash = new CrashReport(Moment.AddHours(-1), "0.2.33", crashFile, "InvalidOperationException: тест");
        var builder = new ProblemReportBuilder(
            new TestClock(Moment),
            new ProblemReportContext
            {
                LogDirectory = _directory,
                CurrentLogFile = logPath,
                Crash = crash
            });

        var result = builder.Build();

        Assert.True(result.IsSuccess, result.Error);
        Assert.Contains("Последний сбой", result.Value!.Body, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException: тест", result.Value.Body, StringComparison.Ordinal);
        Assert.Contains("~", result.Value.Body, StringComparison.Ordinal);

        if (home.Length > 1)
        {
            Assert.DoesNotContain(home, result.Value.Body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Хвост_Лога_Берёт_Последние_Строки_И_Скрывает_Домашний_Путь()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        List<string> lines = [.. Enumerable.Range(1, 200).Select(static index => $"[{index:000}] строка")];
        lines.Add($"файл: {home}\\secret\\game.sgf");
        var logPath = WriteLog("goengine-20261227.log", string.Join(Environment.NewLine, lines));
        var builder = new ProblemReportBuilder(
            new TestClock(Moment),
            new ProblemReportContext { LogDirectory = _directory, CurrentLogFile = logPath });

        var result = builder.Build();

        Assert.True(result.IsSuccess, result.Error);
        var body = result.Value!.Body;
        Assert.Contains("[200] строка", body, StringComparison.Ordinal);
        Assert.DoesNotContain("[001] строка", body, StringComparison.Ordinal);
        Assert.Contains("~", body, StringComparison.Ordinal);

        if (home.Length > 1)
        {
            Assert.DoesNotContain(home, body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Архив_Содержит_Отчёт_И_Логи()
    {
        var logPath = WriteLog("goengine-20261227.log", "текущая строка");

        for (var index = 1; index <= 5; index++)
        {
            _ = WriteLog($"crash-2026122{index}-090000.log", $"сбой {index}");
        }

        var builder = new ProblemReportBuilder(
            new TestClock(Moment),
            new ProblemReportContext { LogDirectory = _directory, CurrentLogFile = logPath });

        var result = builder.Build();

        Assert.True(result.IsSuccess, result.Error);
        var report = result.Value!;
        using var archive = ZipFile.OpenRead(report.ArchivePath);
        var names = archive.Entries.Select(static entry => entry.FullName).ToList();

        Assert.Contains("report.txt", names);
        Assert.Contains("goengine-20261227.log", names);
        Assert.Contains("crash-20261225-090000.log", names);
        Assert.Contains("crash-20261224-090000.log", names);
        Assert.Contains("crash-20261223-090000.log", names);
        Assert.DoesNotContain("crash-20261221-090000.log", names);
        Assert.Equal(5, names.Count);

        using var reportReader = new StreamReader(archive.GetEntry("report.txt")!.Open());
        Assert.Equal(report.Body, reportReader.ReadToEnd());
        using var logReader = new StreamReader(archive.GetEntry("goengine-20261227.log")!.Open());
        Assert.Equal("текущая строка", logReader.ReadToEnd());
    }

    [Fact]
    public void Без_Логов_Архив_Содержит_Только_Отчёт()
    {
        var empty = Path.Combine(_directory, "empty");
        var builder = new ProblemReportBuilder(
            new TestClock(Moment),
            new ProblemReportContext { LogDirectory = empty });

        var result = builder.Build();

        Assert.True(result.IsSuccess, result.Error);
        var report = result.Value!;
        using var archive = ZipFile.OpenRead(report.ArchivePath);
        Assert.Equal(["report.txt"], archive.Entries.Select(static entry => entry.FullName));
        Assert.Empty(report.LogFiles);
        Assert.Contains("лог-файлы не найдены", report.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Имя_Архива_Берёт_Дату_И_Время_Из_Часов()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        var builder = new ProblemReportBuilder(
            clock,
            new ProblemReportContext { LogDirectory = _directory });

        var result = builder.Build();

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(
            "problem-report-20260102-030405.zip",
            Path.GetFileName(result.Value!.ArchivePath));
    }

    [Fact]
    public void Недоступный_Каталог_Возвращает_Отказ_Без_Исключения()
    {
        var blocker = Path.Combine(_directory, "not-a-directory");
        File.WriteAllText(blocker, "файл вместо каталога");
        var builder = new ProblemReportBuilder(
            new TestClock(Moment),
            new ProblemReportContext { LogDirectory = blocker });

        var result = builder.Build();

        Assert.False(result.IsSuccess);
        Assert.Contains("Не удалось собрать отчёт о проблеме", result.Error ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Отказ_Сборки_Не_Показывает_Текст_Исключения()
    {
        var blocker = Path.Combine(_directory, "blocked-report-dir");
        File.WriteAllText(blocker, "файл вместо каталога");
        var builder = new ProblemReportBuilder(
            new TestClock(Moment),
            new ProblemReportContext { LogDirectory = blocker });

        var result = builder.Build();

        // Игроку — только русская константа; путь и текст исключения остаются в логе.
        Assert.Equal(ProblemReportTexts.BuildFailed, result.Error);
        Assert.DoesNotContain("blocked-report-dir", result.Error ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Текущий_Лог_Находится_По_Контексту_Сборщика()
    {
        var logPath = WriteLog("goengine-20261227.log", "строка");
        var builder = new ProblemReportBuilder(
            new TestClock(Moment),
            new ProblemReportContext { LogDirectory = _directory, CurrentLogFile = logPath });

        Assert.Equal(logPath, builder.FindLogFile());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Временный каталог мог остаться занятым: уборка теста не влияет на результат.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Пишет файл лога во временный каталог.</summary>
    /// <param name="name">Имя файла.</param>
    /// <param name="content">Содержимое.</param>
    /// <returns>Полный путь к файлу.</returns>
    private string WriteLog(string name, string content)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllText(path, content);
        return path;
    }
}

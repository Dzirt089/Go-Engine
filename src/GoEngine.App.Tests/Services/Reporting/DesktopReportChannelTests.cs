using GoEngine.App.Services.Reporting;

namespace GoEngine.App.Tests;

/// <summary>Тесты настольного канала отчёта: mailto-ссылка, шов процессов и отказ почты.</summary>
public sealed class DesktopReportChannelTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-desktop-report",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public void Ссылка_Mailto_Кодирует_Получателя_Тему_И_Тело()
    {
        var link = ReportMailLink.Build(
            ProblemReportTexts.Recipient,
            ProblemReportTexts.ReportSubject,
            "Версия 1.0\nОС: Windows");

        Assert.StartsWith("mailto:suoza089%40gmail.com?", link, StringComparison.Ordinal);
        Assert.Contains("subject=" + Uri.EscapeDataString(ProblemReportTexts.ReportSubject), link, StringComparison.Ordinal);
        Assert.Contains("body=" + Uri.EscapeDataString("Версия 1.0\nОС: Windows"), link, StringComparison.Ordinal);
    }

    [Fact]
    public void Отправка_Открывает_Mailto_С_Темой_И_Показывает_Архив()
    {
        var report = MakeReport("/tmp/problem-report-20261227-101112.zip");
        string? opened = null;
        string? revealed = null;
        var channel = new DesktopReportChannel(
            url =>
            {
                opened = url;
                return true;
            },
            path => revealed = path);

        var result = channel.SendReport(report);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProblemReportTexts.SendOpened(report), result.Value);
        Assert.NotNull(opened);
        Assert.StartsWith("mailto:suoza089%40gmail.com?", opened, StringComparison.Ordinal);
        Assert.Contains("subject=" + Uri.EscapeDataString(ProblemReportTexts.ReportSubject), opened!, StringComparison.Ordinal);
        Assert.Contains("body=" + Uri.EscapeDataString(report.BriefBody), opened!, StringComparison.Ordinal);
        Assert.Equal(report.ArchivePath, revealed);
    }

    [Fact]
    public void Отправка_Без_Почтовой_Программы_Возвращает_Отказ_И_Показывает_Архив()
    {
        var report = MakeReport("/tmp/problem-report-20261227-101112.zip");
        string? revealed = null;
        var channel = new DesktopReportChannel(_ => false, path => revealed = path);

        var result = channel.SendReport(report);

        Assert.False(result.IsSuccess);
        Assert.Equal(ProblemReportTexts.MailUnavailable, result.Error);
        Assert.Equal(report.ArchivePath, revealed);
    }

    [Fact]
    public void Сбой_Показа_В_Проводнике_Не_Отменяет_Письмо()
    {
        var report = MakeReport("/tmp/problem-report-20261227-101112.zip");
        var channel = new DesktopReportChannel(
            _ => true,
            _ => throw new InvalidOperationException("нет проводника"));

        var result = channel.SendReport(report);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Поделиться_Логом_Открывает_Письмо_С_Темой_Лог_И_Показывает_Файл()
    {
        _ = Directory.CreateDirectory(_directory);
        var logPath = Path.Combine(_directory, "goengine-20261227.log");
        File.WriteAllText(logPath, "строка лога");
        string? opened = null;
        string? revealed = null;
        var channel = new DesktopReportChannel(
            url =>
            {
                opened = url;
                return true;
            },
            path => revealed = path);

        var result = channel.ShareLog(logPath, MakeReport("/tmp/problem-report.zip"));

        Assert.True(result.IsSuccess);
        Assert.Equal(ProblemReportTexts.ShareLogOpened(logPath), result.Value);
        Assert.NotNull(opened);
        Assert.StartsWith("mailto:suoza089%40gmail.com?", opened, StringComparison.Ordinal);
        Assert.Contains("subject=" + Uri.EscapeDataString(ProblemReportTexts.LogSubject), opened!, StringComparison.Ordinal);
        var body = Uri.UnescapeDataString(opened!.Split("&body=")[1]);
        Assert.Contains(Path.GetFileName(logPath), body, StringComparison.Ordinal);
        Assert.Contains("problem-report.zip", body, StringComparison.Ordinal);
        Assert.Equal(logPath, revealed);
    }

    [Fact]
    public void Поделиться_Логом_Без_Файла_Возвращает_Отказ()
    {
        var called = false;
        var channel = new DesktopReportChannel(
            _ =>
            {
                called = true;
                return true;
            },
            _ => { });

        var result = channel.ShareLog(Path.Combine(_directory, "нет-лога.log"));

        Assert.False(result.IsSuccess);
        Assert.Equal(ProblemReportTexts.LogNotFound, result.Error);
        Assert.False(called);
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

    /// <summary>Создаёт тестовый пакет отчёта.</summary>
    /// <param name="archivePath">Путь к архиву.</param>
    /// <returns>Пакет отчёта.</returns>
    private static ProblemReport MakeReport(string archivePath) => new(
        ProblemReportTexts.Recipient,
        ProblemReportTexts.ReportSubject,
        "Полный текст отчёта",
        "Краткое письмо: версия и ОС",
        archivePath,
        []);
}

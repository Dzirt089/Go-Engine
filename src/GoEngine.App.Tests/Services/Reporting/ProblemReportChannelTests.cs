using GoEngine.App.Services.Reporting;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты статического канала отчёта: регистрация, вызов делегатов и отказ.</summary>
public sealed class ProblemReportChannelTests
{
    [Fact]
    public void Канал_Без_Делегатов_Возвращает_Отказ()
    {
        try
        {
            ProblemReportChannel.Register(null, null);
            var report = MakeReport();

            Assert.False(ProblemReportChannel.IsAvailable);
            Assert.False(ProblemReportChannel.SendReport(report).IsSuccess);
            Assert.False(ProblemReportChannel.ShareLog("/tmp/log.txt").IsSuccess);
        }
        finally
        {
            ProblemReportChannel.Register(null, null);
        }
    }

    [Fact]
    public void Канал_Вызывает_Зарегистрированные_Делегаты()
    {
        ProblemReport? sent = null;
        string? sharedPath = null;
        ProblemReport? sharedPackage = null;

        try
        {
            ProblemReportChannel.Register(
                report =>
                {
                    sent = report;
                    return Result<string>.Ok("отправлено");
                },
                (path, package) =>
                {
                    sharedPath = path;
                    sharedPackage = package;
                    return Result<string>.Ok("поделились");
                });

            var report = MakeReport();
            var sentResult = ProblemReportChannel.SendReport(report);
            var sharedResult = ProblemReportChannel.ShareLog("/tmp/log.txt", report);

            Assert.True(ProblemReportChannel.IsAvailable);
            Assert.Equal("отправлено", sentResult.Value);
            Assert.Equal("поделились", sharedResult.Value);
            Assert.Same(report, sent);
            Assert.Equal("/tmp/log.txt", sharedPath);
            Assert.Same(report, sharedPackage);
        }
        finally
        {
            ProblemReportChannel.Register(null, null);
        }
    }

    [Fact]
    public void Канал_Ловит_Исключение_Делегата_В_Результат()
    {
        try
        {
            ProblemReportChannel.Register(
                _ => throw new InvalidOperationException("сбой почты"),
                (_, _) => throw new InvalidOperationException("сбой лога"));

            var sent = ProblemReportChannel.SendReport(MakeReport());
            var shared = ProblemReportChannel.ShareLog("/tmp/log.txt");

            // Игроку — русская причина, текст исключения (может быть английским) — только в лог.
            Assert.False(sent.IsSuccess);
            Assert.Equal(ProblemReportTexts.SendFailed, sent.Error);
            Assert.DoesNotContain("сбой почты", sent.Error ?? string.Empty, StringComparison.Ordinal);
            Assert.False(shared.IsSuccess);
            Assert.Equal(ProblemReportTexts.ShareLogFailed, shared.Error);
            Assert.DoesNotContain("сбой лога", shared.Error ?? string.Empty, StringComparison.Ordinal);
        }
        finally
        {
            ProblemReportChannel.Register(null, null);
        }
    }

    /// <summary>Создаёт тестовый пакет отчёта.</summary>
    /// <returns>Пакет отчёта.</returns>
    private static ProblemReport MakeReport() => new(
        ProblemReportTexts.Recipient,
        ProblemReportTexts.ReportSubject,
        "Полный текст отчёта",
        "Краткое письмо: версия и ОС",
        "/tmp/problem-report.zip",
        []);
}

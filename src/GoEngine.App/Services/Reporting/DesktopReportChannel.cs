using System.ComponentModel;
using System.Diagnostics;
using GoEngine.App.Services.Logging;
using GoEngine.Core;

namespace GoEngine.App.Services.Reporting;

/// <summary>Настольный канал отчёта о проблеме: почтовая программа и показ файла в проводнике.</summary>
/// <remarks>
/// <para>
/// Письмо открывается системным почтовым клиентом через <c>mailto:</c>
/// (<see cref="ProcessStartInfo.UseShellExecute"/>), архив или лог показываются в проводнике.
/// Автоматически прикрепить файл к <c>mailto:</c> нельзя, поэтому путь к архиву есть и в статусе,
/// и в теле письма: игрок прикладывает архив вручную.
/// </para>
/// <para>
/// Запуск процессов вынесен в делегаты конструктора: тесты подменяют их и не открывают почту
/// и проводник на машине разработчика. Голова Desktop регистрирует канал в <c>Program.Main</c>.
/// </para>
/// </remarks>
public sealed class DesktopReportChannel
{
    private readonly Func<string, bool> _openTarget;
    private readonly Action<string> _reveal;

    /// <summary>Создаёт канал с системными действиями по умолчанию (или подставными для тестов).</summary>
    /// <param name="openTarget">Запуск ссылки системным обработчиком; <c>null</c> — оболочка системы.</param>
    /// <param name="reveal">Показ файла в файловом менеджере; <c>null</c> — проводник или папка.</param>
    public DesktopReportChannel(Func<string, bool>? openTarget = null, Action<string>? reveal = null)
    {
        _openTarget = openTarget ?? OpenWithShell;
        _reveal = reveal ?? RevealInFileManager;
    }

    /// <summary>Открывает письмо с отчётом и показывает архив в проводнике.</summary>
    /// <param name="report">Пакет отчёта.</param>
    /// <returns>Текст статуса для игрока или причина отказа.</returns>
    /// <exception cref="ArgumentNullException">Пакет не задан.</exception>
    public Result<string> SendReport(ProblemReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var url = ReportMailLink.Build(report.Recipient, report.Subject, report.BriefBody);
        var opened = TryOpen(url);
        TryReveal(report.ArchivePath);

        return opened
            ? Result<string>.Ok(ProblemReportTexts.SendOpened(report))
            : Result<string>.Fail(ProblemReportTexts.MailUnavailable);
    }

    /// <summary>Открывает письмо с логом и показывает файл лога в проводнике.</summary>
    /// <param name="logPath">Путь к файлу лога.</param>
    /// <param name="package">Пакет отчёта, если он уже собран; может быть <c>null</c>.</param>
    /// <returns>Текст статуса для игрока или причина отказа.</returns>
    /// <exception cref="ArgumentException">Путь к логу пуст.</exception>
    public Result<string> ShareLog(string logPath, ProblemReport? package = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logPath);

        if (!File.Exists(logPath))
        {
            return Result<string>.Fail(ProblemReportTexts.LogNotFound);
        }

        var body = ComposeLogBody(logPath, package);
        var url = ReportMailLink.Build(ProblemReportTexts.Recipient, ProblemReportTexts.LogSubject, body);
        var opened = TryOpen(url);
        TryReveal(logPath);

        return opened
            ? Result<string>.Ok(ProblemReportTexts.ShareLogOpened(logPath))
            : Result<string>.Fail(ProblemReportTexts.MailUnavailable);
    }

    /// <summary>Собирает текст письма с логом.</summary>
    /// <param name="logPath">Путь к логу.</param>
    /// <param name="package">Пакет отчёта, если есть.</param>
    /// <returns>Краткий текст письма.</returns>
    private static string ComposeLogBody(string logPath, ProblemReport? package)
    {
        List<string> lines =
        [
            $"Лог приложения «{AppIdentity.Name}».",
            $"Файл лога: {Path.GetFileName(logPath)}",
            $"Путь к логу: {logPath}"
        ];

        if (package is not null)
        {
            lines.Add($"Архив отчёта: {package.ArchivePath}");
        }

        lines.Add("Приложите этот файл к письму.");

        // В письмо не должен уходить домашний каталог пользователя (как и в report.txt).
        return LogSanitizer.RedactUserProfile(string.Join(Environment.NewLine, lines));
    }

    /// <summary>Запускает ссылку через системную оболочку.</summary>
    /// <param name="target">Ссылка <c>mailto:</c>.</param>
    /// <returns><c>true</c>, если система приняла запуск.</returns>
    private static bool OpenWithShell(string target) =>
        StartShell(new ProcessStartInfo(target) { UseShellExecute = true }, "Запуск почтового приложения");

    /// <summary>Показывает файл в проводнике (Windows — выделением, macOS — Finder, Linux — папкой).</summary>
    /// <param name="path">Путь к файлу.</param>
    private static void RevealInFileManager(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            _ = StartShell(
                new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true },
                "Показ файла в проводнике");
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            _ = StartShell(
                new ProcessStartInfo("open", $"-R \"{path}\"") { UseShellExecute = true },
                "Показ файла в Finder");
            return;
        }

        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            _ = StartShell(
                new ProcessStartInfo(folder) { UseShellExecute = true },
                "Открытие папки с логами");
        }
    }

    /// <summary>Запускает процесс через оболочку, не роняя приложение при отказе.</summary>
    /// <param name="info">Параметры запуска.</param>
    /// <param name="operation">Что запускалось: для записи в лог.</param>
    /// <returns><c>true</c>, если процесс запущен.</returns>
    private static bool StartShell(ProcessStartInfo info, string operation)
    {
        try
        {
            using var process = Process.Start(info);
            return true;
        }
        catch (Exception exception) when (
            exception is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            AppLogMessages.ReportChannelFailed(AppLog.For<DesktopReportChannel>(), operation, exception.Message);
            return false;
        }
    }

    /// <summary>Открывает ссылку через делегат, не выпуская наружу отказ запуска.</summary>
    /// <param name="target">Ссылка.</param>
    /// <returns><c>true</c>, если ссылка открыта.</returns>
    private bool TryOpen(string target)
    {
        try
        {
            return _openTarget(target);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            AppLogMessages.ReportChannelFailed(AppLog.For<DesktopReportChannel>(), "Запуск почтового приложения", exception.Message);
            return false;
        }
    }

    /// <summary>Показывает файл через делегат; отказ показа не отменяет письмо.</summary>
    /// <param name="path">Путь к файлу.</param>
    private void TryReveal(string path)
    {
        try
        {
            _reveal(path);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            AppLogMessages.ReportChannelFailed(AppLog.For<DesktopReportChannel>(), "Показ файла в проводнике", exception.Message);
        }
    }
}

using GoEngine.App.Services.Logging;
using GoEngine.Core;

namespace GoEngine.App.Services.Reporting;

/// <summary>Точка подключения платформенного канала отчёта о проблеме и отправки лога.</summary>
/// <remarks>
/// <para>
/// Головы регистрируют делегаты при старте: Desktop — почтовый сценарий <c>mailto:</c>
/// и проводник, Android — <c>Intent.ActionSend</c> с <c>FileProvider</c>. Вид «О программе»
/// платформу не знает: он собирает пакет и спрашивает канал, а текст статуса для игрока
/// получает обратно в <see cref="Result{T}"/>.
/// </para>
/// <para>
/// Непредвиденное исключение делегата не выходит наружу: оно пишется в лог, а игрок получает
/// отказ с понятной причиной (<c>backend.md</c>, п. 3).
/// </para>
/// </remarks>
public static class ProblemReportChannel
{
    private static Func<ProblemReport, Result<string>>? _sendReport;
    private static Func<string, ProblemReport?, Result<string>>? _shareLog;

    /// <summary>Платформа зарегистрировала хотя бы одно действие канала.</summary>
    public static bool IsAvailable =>
        Volatile.Read(ref _sendReport) is not null || Volatile.Read(ref _shareLog) is not null;

    /// <summary>Регистрирует действия канала или снимает их.</summary>
    /// <param name="sendReport">Отправка пакета отчёта; <c>null</c> — снять.</param>
    /// <param name="shareLog">Отправка лога (путь и, если собран, пакет отчёта); <c>null</c> — снять.</param>
    public static void Register(
        Func<ProblemReport, Result<string>>? sendReport,
        Func<string, ProblemReport?, Result<string>>? shareLog)
    {
        Volatile.Write(ref _sendReport, sendReport);
        Volatile.Write(ref _shareLog, shareLog);
    }

    /// <summary>Вызывает зарегистрированную отправку отчёта.</summary>
    /// <param name="report">Пакет отчёта.</param>
    /// <returns>Текст статуса для игрока или причина отказа.</returns>
    /// <exception cref="ArgumentNullException">Пакет не задан.</exception>
    public static Result<string> SendReport(ProblemReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var send = Volatile.Read(ref _sendReport);
        if (send is null)
        {
            return Result<string>.Fail(ProblemReportTexts.ChannelUnavailable);
        }

        try
        {
            return send(report);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Игроку — только русская причина: текст исключения может быть английским
            // (backend.md §3). Технические подробности остаются в логе.
            AppLogMessages.ReportChannelFailed(AppLog.For("ProblemReportChannel"), "Отправка отчёта", exception.Message);
            return Result<string>.Fail(ProblemReportTexts.SendFailed);
        }
    }

    /// <summary>Вызывает зарегистрированное действие отправки лога.</summary>
    /// <param name="logPath">Путь к файлу лога.</param>
    /// <param name="package">Пакет отчёта, если он уже собран; может быть <c>null</c>.</param>
    /// <returns>Текст статуса для игрока или причина отказа.</returns>
    /// <exception cref="ArgumentException">Путь к логу пуст.</exception>
    public static Result<string> ShareLog(string logPath, ProblemReport? package = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logPath);

        var share = Volatile.Read(ref _shareLog);
        if (share is null)
        {
            return Result<string>.Fail(ProblemReportTexts.ChannelUnavailable);
        }

        try
        {
            return share(logPath, package);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Игроку — только русская причина: текст исключения может быть английским
            // (backend.md §3). Технические подробности остаются в логе.
            AppLogMessages.ReportChannelFailed(AppLog.For("ProblemReportChannel"), "Отправка лога", exception.Message);
            return Result<string>.Fail(ProblemReportTexts.ShareLogFailed);
        }
    }
}

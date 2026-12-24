using Microsoft.Extensions.Logging;

namespace GoEngine.App.Views;

/// <summary>Сообщения лога для видов: отказы, о которых игрок видит сообщение.</summary>
/// <remarks>
/// Только <c>[LoggerMessage]</c> (<c>AGENTS.md</c>, п. 7). Сообщения видов не входят в общий
/// <c>AppLogMessages</c>, чтобы не менять слой сервисов ради подсказок интерфейса.
/// </remarks>
internal static partial class ViewLogMessages
{
    /// <summary>Настройки партии не записались в файл.</summary>
    /// <param name="logger">Логгер вида.</param>
    /// <param name="reason">Причина отказа словами.</param>
    [LoggerMessage(EventId = 1097, Level = LogLevel.Warning, Message = "Настройки партии не сохранены: {Reason}")]
    internal static partial void SettingsSaveFailed(ILogger logger, string reason);

    /// <summary>Оформление не записалось в файл.</summary>
    /// <param name="logger">Логгер вида.</param>
    /// <param name="reason">Причина отказа словами.</param>
    [LoggerMessage(EventId = 1098, Level = LogLevel.Warning, Message = "Оформление не сохранено: {Reason}")]
    internal static partial void ThemeSaveFailed(ILogger logger, string reason);

    /// <summary>Фоновое действие вида завершилось исключением.</summary>
    /// <param name="logger">Логгер вида.</param>
    /// <param name="operation">Что выполнялось.</param>
    /// <param name="reason">Текст исключения.</param>
    [LoggerMessage(EventId = 1099, Level = LogLevel.Error, Message = "Фоновое действие вида не выполнено ({Operation}): {Reason}")]
    internal static partial void BackgroundOperationFailed(ILogger logger, string operation, string reason);
}

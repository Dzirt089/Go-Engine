using Microsoft.Extensions.Logging;

namespace GoEngine.App.Views;

/// <summary>Безопасный запуск фоновых действий видов без <c>async void</c>.</summary>
/// <remarks>
/// G3#3: обработчики видов запускали задачи через <c>_ = FooAsync()</c>, и исключение такой
/// задачи уходило в никуда до сборки мусора. Единый помощник ожидает задачу, глотает ожидаемую
/// отмену и пишет непредвиденную ошибку в лог, не роняя обработчик события.
/// </remarks>
internal static class ViewTasks
{
    /// <summary>Выполняет действие вида и записывает непредвиденную ошибку в лог.</summary>
    /// <param name="operation">Действие, возвращающее задачу.</param>
    /// <param name="logger">Логгер вида.</param>
    /// <param name="source">Что выполнялось: для записи в лог.</param>
    /// <returns>Задача, завершающаяся без исключения.</returns>
    internal static async Task RunAsync(Func<Task> operation, ILogger logger, string source)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        try
        {
            await operation().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Отмена — ожидаемый исход фонового действия вида.
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ViewLogMessages.BackgroundOperationFailed(logger, source, exception.Message);
        }
    }
}

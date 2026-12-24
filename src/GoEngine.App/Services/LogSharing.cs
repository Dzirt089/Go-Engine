using GoEngine.Core;

namespace GoEngine.App.Services;

/// <summary>Точка подключения платформенного действия «Поделиться логом».</summary>
/// <remarks>
/// Голова Android регистрирует делегат при старте (<c>Intent.ActionSend</c> + <c>FileProvider</c>).
/// Вид «О программе» платформу не знает и сервис-локатор не читает: он спрашивает только
/// <see cref="IsAvailable"/> и вызывает <see cref="Share"/>. Без регистрации кнопка скрыта.
/// </remarks>
public static class LogSharing
{
    private static Func<Result>? _share;

    /// <summary>Платформенное действие шаринга зарегистрировано.</summary>
    public static bool IsAvailable => Volatile.Read(ref _share) is not null;

    /// <summary>Регистрирует действие шаринга или снимает его.</summary>
    /// <param name="share">Действие, возвращающее итог шаринга; <c>null</c> — снять регистрацию.</param>
    public static void Register(Func<Result>? share) => Volatile.Write(ref _share, share);

    /// <summary>Вызывает зарегистрированное действие шаринга.</summary>
    /// <returns>Итог действия; без регистрации — отказ с понятной причиной.</returns>
    public static Result Share()
    {
        var share = Volatile.Read(ref _share);
        if (share is null)
        {
            return Result.Fail("Поделиться логом на этой платформе недоступно.");
        }

        try
        {
            return share();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return Result.Fail($"Не удалось поделиться логом: {exception.Message}");
        }
    }
}

using System.Security.Cryptography;
using System.Text;

namespace GoEngine.Multiplayer;

/// <summary>Сравнение секретных строк за постоянное время.</summary>
/// <remarks>
/// Токен сессии и обязательство нигири не должны раскрывать совпавший префикс по времени
/// ответа: на локальной сети разница мала, но криптографическая гигиена требует постоянного
/// времени сравнения (<see cref="CryptographicOperations.FixedTimeEquals(ReadOnlySpan{byte}, ReadOnlySpan{byte})"/>).
/// </remarks>
internal static class SecretCompare
{
    /// <summary>Сравнивает строки побайтно за постоянное время.</summary>
    /// <param name="left">Первая строка; <c>null</c> не совпадает ни с чем.</param>
    /// <param name="right">Вторая строка; <c>null</c> не совпадает ни с чем.</param>
    /// <returns><c>true</c>, если строки одинаковы.</returns>
    internal static bool FixedTimeEquals(string? left, string? right)
    {
        if (left is null || right is null)
        {
            return false;
        }

        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    /// <summary>Сравнивает hex-строки без учёта регистра за постоянное время.</summary>
    /// <param name="left">Первая hex-строка.</param>
    /// <param name="right">Вторая hex-строка.</param>
    /// <returns><c>true</c>, если hex-строки совпадают без учёта регистра.</returns>
    internal static bool FixedTimeEqualsHex(string? left, string? right) =>
        FixedTimeEquals(left?.ToLowerInvariant(), right?.ToLowerInvariant());
}

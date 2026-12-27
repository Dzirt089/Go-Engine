using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using GoEngine.Multiplayer;

namespace GoEngine.App.ViewModels;

/// <summary>Понятные игроку русские тексты сетевых и TLS-ошибок.</summary>
/// <remarks>
/// Сырые сообщения .NET (<see cref="SocketException"/>, <see cref="IOException"/>,
/// <see cref="CryptographicException"/>, <see cref="AuthenticationException"/>) приходят
/// на английском или в системной формулировке. Маппер переводит их в короткие русские фразы;
/// технические подробности остаются в журнале (AppLog), а неизвестный технический текст
/// с латиницей в интерфейс не попадает (находка UI/UX задачи 6).
/// </remarks>
internal static class NetworkErrorText
{
    /// <summary>Система не дала создать TLS-сертификат (нет доступа к хранилищу ключей).</summary>
    internal const string CertificateFailed = "Система не позволила создать защищённый сертификат для игры по сети.";

    /// <summary>Хост не запущен или адрес неверен: соединение отклонено.</summary>
    internal const string ConnectionRefused = "Соединение отклонено — хост не запущен или адрес неверен.";

    /// <summary>Неожиданный обрыв или сбой защищённого соединения.</summary>
    internal const string ConnectionInterrupted = "Соединение прервано — не удалось установить защищённое соединение.";

    /// <summary>Хост не ответил за отведённое время.</summary>
    internal const string HostNotResponding = "Хост не отвечает — проверь адрес и порт.";

    /// <summary>Адрес или имя хоста не найдены.</summary>
    internal const string HostNotFound = "Комната не найдена — проверь адрес и сеть.";

    /// <summary>Неизвестная сетевая ошибка: технические подробности игроку не показываем.</summary>
    internal const string Unknown = "Сетевая ошибка. Попробуй ещё раз.";

    private static readonly string[] CertificateMarkers =
    [
        "tls-сертификат",
        "tls сертификат",
        "tls certificate",
        "не удалось подготовить tls",
        "сертификат для игры",
        "отказано в доступе",
        "access is denied",
        "access denied",
        "ephemeral key",
        "ephemeral keys",
        "platform does not support",
        "cryptographicexception",
        "cngkey",
        "x509",
        "nt_perm",
        "80090010"
    ];

    private static readonly string[] ConnectionRefusedMarkers =
    [
        "connection refused",
        "actively refused",
        "actively rejected",
        "соединение отклонено",
        "отказано в соединении",
        "активно отклон",
        "отклонил запрос на подключение",
        "отклоняет запрос"
    ];

    private static readonly string[] TimeoutMarkers =
    [
        "timed out",
        "timeout",
        "timedout",
        "истекло время ожидания",
        "время ожидания истекло",
        "превышено время",
        "хост не отвечает",
        "нет ответа от хоста"
    ];

    private static readonly string[] HostNotFoundMarkers =
    [
        "no such host",
        "name or service not known",
        "host not found",
        "nodename nor servname",
        "host unreachable",
        "network is unreachable",
        "network unreachable",
        "узел не найден",
        "сеть недоступна",
        "комната не найдена"
    ];

    private static readonly string[] InterruptedMarkers =
    [
        "unexpected eof",
        "unexpected end of stream",
        "end of stream",
        "eof",
        "0 bytes",
        "transport stream",
        "transport connection",
        "connection reset",
        "reset by peer",
        "broken pipe",
        "forcibly closed",
        "connection closed",
        "connection aborted",
        "authentication failed",
        "authenticationexception",
        "handshake",
        "ssl",
        "tls-рукопожатие",
        "соединение прервано",
        "соединение сброшено",
        "соединение закрыто",
        "принудительно разорвано",
        "принудительно закрыто",
        "неожиданный конец"
    ];

    /// <summary>Переводит исключение сетевого пути в понятный русский текст.</summary>
    /// <param name="exception">Пойманное исключение.</param>
    /// <param name="prefix">Необязательное начало фразы, например «Не удалось подключиться».</param>
    /// <returns>Безопасный для показа текст без английских подробностей.</returns>
    internal static string ForException(Exception exception, string? prefix = null)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return WithPrefix(prefix, Classify(exception));
    }

    /// <summary>Переводит сообщение сетевой ошибки (в том числе с префиксом) в понятный русский текст.</summary>
    /// <param name="message">Текст ошибки из <c>Result</c> или события.</param>
    /// <param name="code">Код из <see cref="LanErrorCodes"/>; используется, если текста нет.</param>
    /// <returns>Безопасный для показа текст; уже понятные русские сообщения не меняются.</returns>
    internal static string ForMessage(string? message, string? code = null)
    {
        var text = NetworkText.Sanitize(message);
        if (text.Length == 0)
        {
            return string.Equals(code, LanErrorCodes.JoinTimeout, StringComparison.Ordinal)
                ? HostNotResponding
                : Unknown;
        }

        var mapped = ClassifyText(text);
        if (mapped is null)
        {
            // Наши собственные сообщения уже на русском — оставляем их как есть;
            // незнакомый технический текст с латиницей игроку не показываем.
            return HasLatinWord(text) ? Unknown : text;
        }

        var prefix = ExtractRussianPrefix(text);
        return prefix is null ? mapped : WithPrefix(prefix, mapped);
    }

    private static string Classify(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case CryptographicException:
                case UnauthorizedAccessException:
                    return CertificateFailed;
                case AuthenticationException:
                    return IsCertificateText(current.Message) ? CertificateFailed : ConnectionInterrupted;
                case TimeoutException:
                    return HostNotResponding;
                case SocketException socket:
                    var bySocket = ClassifySocket(socket.SocketErrorCode);
                    if (bySocket is not null)
                    {
                        return bySocket;
                    }

                    break;
            }

            var byText = ClassifyText(current.Message);
            if (byText is not null)
            {
                return byText;
            }
        }

        return exception is IOException or AuthenticationException or SocketException
            ? ConnectionInterrupted
            : Unknown;
    }

    private static string? ClassifySocket(SocketError error) => error switch
    {
        SocketError.ConnectionRefused => ConnectionRefused,
        SocketError.TimedOut => HostNotResponding,
        SocketError.HostNotFound or SocketError.HostUnreachable or SocketError.NetworkUnreachable
            or SocketError.NetworkDown or SocketError.AddressNotAvailable => HostNotFound,
        SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.Shutdown => ConnectionInterrupted,
        _ => null
    };

    private static string? ClassifyText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (IsCertificateText(text))
        {
            return CertificateFailed;
        }

        if (ContainsAny(text, ConnectionRefusedMarkers))
        {
            return ConnectionRefused;
        }

        if (ContainsAny(text, TimeoutMarkers))
        {
            return HostNotResponding;
        }

        if (ContainsAny(text, HostNotFoundMarkers))
        {
            return HostNotFound;
        }

        if (ContainsAny(text, InterruptedMarkers))
        {
            return ConnectionInterrupted;
        }

        return null;
    }

    private static bool IsCertificateText(string? text) =>
        !string.IsNullOrWhiteSpace(text) && ContainsAny(text, CertificateMarkers);

    private static bool ContainsAny(string text, string[] markers)
    {
        foreach (var marker in markers)
        {
            if (text.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string? ExtractRussianPrefix(string text)
    {
        var index = text.IndexOf(": ", StringComparison.Ordinal);
        if (index <= 0)
        {
            return null;
        }

        var prefix = text[..index].Trim();
        if (prefix.Length == 0)
        {
            return null;
        }

        foreach (var symbol in prefix)
        {
            if (symbol is ' ' or '-' or ',' or '«' or '»' or '—')
            {
                continue;
            }

            if (!(symbol is >= 'А' and <= 'я' || symbol is 'Ё' or 'ё'))
            {
                return null;
            }
        }

        return prefix;
    }

    private static string WithPrefix(string? prefix, string mapped)
    {
        if (string.IsNullOrWhiteSpace(prefix))
        {
            return mapped;
        }

        var trimmed = prefix.Trim().TrimEnd(':', '.', ' ');
        if (trimmed.Length == 0)
        {
            return mapped;
        }

        var lower = char.ToLowerInvariant(mapped[0]) + mapped[1..];
        return $"{trimmed}: {lower}";
    }

    private static bool HasLatinWord(string text)
    {
        var run = 0;
        foreach (var symbol in text)
        {
            if (symbol is >= 'A' and <= 'Z' or >= 'a' and <= 'z')
            {
                run++;
                if (run >= 2)
                {
                    return true;
                }
            }
            else
            {
                run = 0;
            }
        }

        return false;
    }
}

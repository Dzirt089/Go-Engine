using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using GoEngine.App.ViewModels;

namespace GoEngine.App.Tests;

/// <summary>Маппер сетевых/TLS-ошибок: игрок видит понятный русский текст без технических деталей.</summary>
public sealed class NetworkErrorTextTests
{
    [Fact]
    public void Отказ_Доступа_К_TLS_Сертификату_Переводится_В_Понятную_Причину()
    {
        var text = NetworkErrorText.ForMessage("Не удалось подготовить TLS-сертификат: Отказано в доступе.");

        Assert.Equal(NetworkErrorText.CertificateFailed, text);
        Assert.DoesNotContain("TLS", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Отказано в доступе", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Connection_Refused_Переводится_В_Отклонённое_Соединение()
    {
        var text = NetworkErrorText.ForMessage("Не удалось подключиться к комнате: Connection refused");

        Assert.Equal(
            "Не удалось подключиться к комнате: соединение отклонено — хост не запущен или адрес неверен.",
            text);
        Assert.DoesNotContain("Connection", text, StringComparison.Ordinal);
        Assert.DoesNotContain("refused", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Неожиданный_Обрыв_Потока_Переводится_В_Обрыв_Соединения()
    {
        var text = NetworkErrorText.ForMessage(
            "Не удалось подключить гостя: Received an unexpected EOF or 0 bytes from the transport stream.");

        Assert.Contains("соединение прервано", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("защищённое соединение", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("EOF", text, StringComparison.Ordinal);
        Assert.DoesNotContain("bytes", text, StringComparison.Ordinal);
        Assert.DoesNotContain("transport", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Таймаут_Переводится_В_Хост_Не_Отвечает()
    {
        var text = NetworkErrorText.ForException(new TimeoutException("The operation has timed out."));

        Assert.Equal(NetworkErrorText.HostNotResponding, text);
        Assert.DoesNotContain("timed", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SocketException_Соединение_Отклонено_Маппится()
    {
        var text = NetworkErrorText.ForException(new SocketException((int)SocketError.ConnectionRefused));

        Assert.Equal(NetworkErrorText.ConnectionRefused, text);
    }

    [Fact]
    public void CryptographicException_Маппится_В_Ошибку_Сертификата()
    {
        var text = NetworkErrorText.ForException(new CryptographicException("Отказано в доступе."), "Не удалось подключиться");

        Assert.Equal(
            "Не удалось подключиться: система не позволила создать защищённый сертификат для игры по сети.",
            text);
    }

    [Fact]
    public void AuthenticationException_С_Эфемерным_Ключом_Маппится_В_Ошибку_Сертификата()
    {
        var text = NetworkErrorText.ForException(new AuthenticationException(
            "Authentication failed because the platform does not support ephemeral keys."));

        Assert.Equal(NetworkErrorText.CertificateFailed, text);
    }

    [Fact]
    public void Русские_Сообщения_Не_Меняются()
    {
        Assert.Equal("Ход сделан чужим цветом.", NetworkErrorText.ForMessage("Ход сделан чужим цветом."));
        Assert.Equal("Хозяин вышел из игры.", NetworkErrorText.ForMessage("Хозяин вышел из игры."));
        Assert.Equal(
            "Не удалось вернуться в партию за отведённое время.",
            NetworkErrorText.ForMessage("Не удалось вернуться в партию за отведённое время."));
    }

    [Fact]
    public void Неизвестный_Английский_Текст_Не_Попадает_В_Интерфейс()
    {
        var text = NetworkErrorText.ForMessage("Some unexpected English error details");

        Assert.Equal(NetworkErrorText.Unknown, text);
        Assert.DoesNotContain("English", text, StringComparison.Ordinal);
    }
}

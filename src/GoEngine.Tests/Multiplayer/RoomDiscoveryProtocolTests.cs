using GoEngine.Multiplayer;

namespace GoEngine.Tests;

/// <summary>Тесты объявления комнаты в UDP-пакете.</summary>
public sealed class RoomDiscoveryProtocolTests
{
    private const string Fingerprint = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public void Объявление_Кодируется_И_Разбирается()
    {
        var room = new RoomAnnouncement(
            "0123456789abcdef0123456789abcdef",
            hostAvatarId: 3,
            roomNumber: 42,
            boardSize: 9,
            tcpPort: 47810,
            protocolVersion: 1,
            hostFingerprint: Fingerprint);

        var payload = RoomDiscoveryProtocol.Encode(room);
        var decoded = RoomDiscoveryProtocol.TryDecode(payload, out var restored);

        Assert.True(decoded);
        Assert.NotNull(restored);
        Assert.Equal(room.GameId, restored.GameId);
        Assert.Equal(42, restored.RoomNumber);
        Assert.Equal(47810, restored.TcpPort);
        Assert.Equal(Fingerprint, restored.HostFingerprint);
    }

    [Fact]
    public void Шестизначный_Код_Комнаты_Кодируется_И_Разбирается()
    {
        var room = new RoomAnnouncement("042317", 1, 42, 9, 47810, 1, Fingerprint);

        var payload = RoomDiscoveryProtocol.Encode(room);
        var decoded = RoomDiscoveryProtocol.TryDecode(payload, out var restored);

        Assert.True(decoded);
        Assert.NotNull(restored);
        Assert.Equal("042317", restored.GameId);
    }

    [Fact]
    public void Версия_Игрового_Протокола_Не_Ломает_Обнаружение()
    {
        // Регрессия v0.2.129: комната объявляла версию игрового протокола (2), а наблюдатель
        // ждал версию пакета обнаружения (1) и отбрасывал все комнаты — в одной Wi-Fi было пусто.
        var room = new RoomAnnouncement("042317", 1, 42, 9, 47810, protocolVersion: 2, hostFingerprint: Fingerprint);

        var payload = RoomDiscoveryProtocol.Encode(room);
        var decoded = RoomDiscoveryProtocol.TryDecode(payload, out var restored);

        Assert.True(decoded);
        Assert.NotNull(restored);
        Assert.Equal(RoomDiscoveryProtocol.ProtocolVersion, restored.ProtocolVersion);
        Assert.Equal("042317", restored.GameId);
    }

    [Fact]
    public void Версия_Формата_Повышена_Для_Отпечатка_Хозяина()
    {
        // G2#2: старые объявления без привязки к ключу хоста больше не принимаются.
        Assert.Equal(2, RoomDiscoveryProtocol.ProtocolVersion);
    }

    [Fact]
    public void Объявление_Без_Отпечатка_Отклонено()
    {
        var payload = System.Text.Encoding.UTF8.GetBytes(
            """{"magic":"goengine-room","v":2,"game":"042317","avatar":1,"room":42,"board":9,"port":47810}""");

        Assert.False(RoomDiscoveryProtocol.TryDecode(payload, out _));
    }

    [Fact]
    public void Некорректный_Размер_Доски_Отклонён()
    {
        var room = new RoomAnnouncement(
            "0123456789abcdef0123456789abcdef", 0, 42, boardSize: 10, tcpPort: 47810, protocolVersion: 1, hostFingerprint: Fingerprint);
        var payload = RoomDiscoveryProtocol.Encode(room);

        Assert.False(RoomDiscoveryProtocol.TryDecode(payload, out _));
    }

    [Fact]
    public void Мусор_Не_Разбирается()
    {
        Assert.False(RoomDiscoveryProtocol.TryDecode(new byte[] { 1, 2, 3 }, out _));
    }
}

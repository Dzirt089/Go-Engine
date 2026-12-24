using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoEngine.Multiplayer;

/// <summary>Бинарный формат объявления комнаты (JSON в UDP-датаграмме).</summary>
internal static class RoomDiscoveryProtocol
{
    internal const string Magic = "goengine-room";

    /// <summary>Версия формата объявления: 2 добавила отпечаток открытого ключа хозяина.</summary>
    internal const int ProtocolVersion = 2;
    internal const int MaxPacketBytes = 2048;
    private const int FingerprintLength = 64;

    private static readonly JsonSerializerOptions Options = new();

    internal static byte[] Encode(RoomAnnouncement room)
    {
        var packet = new RoomPacket
        {
            Magic = Magic,

            // Версия пакета обнаружения — отдельная от версии игрового протокола. Раньше сюда
            // попадала версия игры; после повышения игрового протокола до 2 объявления перестали
            // приниматься собственным наблюдателем (он ждёт v=1) — комнаты исчезли из списка.
            ProtocolVersion = RoomDiscoveryProtocol.ProtocolVersion,
            GameId = room.GameId,
            HostAvatarId = room.HostAvatarId,
            RoomNumber = room.RoomNumber,
            BoardSize = room.BoardSize,
            TcpPort = room.TcpPort,
            HostFingerprint = room.HostFingerprint.ToLowerInvariant()
        };

        return JsonSerializer.SerializeToUtf8Bytes(packet, Options);
    }

    internal static bool TryDecode(ReadOnlySpan<byte> payload, out RoomAnnouncement? room)
    {
        room = null;
        if (payload.Length is 0 or > MaxPacketBytes)
        {
            return false;
        }

        try
        {
            var packet = JsonSerializer.Deserialize<RoomPacket>(payload, Options);
            if (packet is null
                || !string.Equals(packet.Magic, Magic, StringComparison.Ordinal)
                || packet.ProtocolVersion != ProtocolVersion
                || !IsValidGameId(packet.GameId)
                || packet.HostAvatarId is < 0 or > 7
                || packet.RoomNumber is < 1 or > 999
                || packet.BoardSize is not (9 or 13 or 19)
                || packet.TcpPort is < 1 or > 65535
                || !IsValidFingerprint(packet.HostFingerprint))
            {
                return false;
            }

            room = new RoomAnnouncement(
                packet.GameId!,
                packet.HostAvatarId!.Value,
                packet.RoomNumber!.Value,
                packet.BoardSize!.Value,
                packet.TcpPort!.Value,
                packet.ProtocolVersion!.Value,
                packet.HostFingerprint!.ToLowerInvariant());
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Код комнаты: 6 цифр у новых версий или GUID у старых объявлений.</summary>
    private static bool IsValidGameId(string? gameId) =>
        gameId is not null
        && (gameId.Length == 6 && gameId.All(char.IsAsciiDigit)
            || Guid.TryParseExact(gameId, "N", out _));

    /// <summary>Отпечаток — SHA-256 hex: без него объявление нельзя привязать к сертификату хозяина.</summary>
    private static bool IsValidFingerprint(string? fingerprint) =>
        fingerprint is not null
        && fingerprint.Length == FingerprintLength
        && fingerprint.All(static symbol => char.IsAsciiHexDigit(symbol));

    private sealed record RoomPacket
    {
        [JsonPropertyName("magic")]
        public string? Magic { get; init; }

        [JsonPropertyName("v")]
        public int? ProtocolVersion { get; init; }

        [JsonPropertyName("game")]
        public string? GameId { get; init; }

        [JsonPropertyName("avatar")]
        public int? HostAvatarId { get; init; }

        [JsonPropertyName("room")]
        public int? RoomNumber { get; init; }

        [JsonPropertyName("board")]
        public int? BoardSize { get; init; }

        [JsonPropertyName("port")]
        public int? TcpPort { get; init; }

        [JsonPropertyName("fp")]
        public string? HostFingerprint { get; init; }
    }
}

using System.Net;
using System.Net.Sockets;
using GoEngine.Core;

namespace GoEngine.Multiplayer;

/// <summary>Слушает объявления комнат и поддерживает список доступных партий.</summary>
/// <remarks>
/// Гость занимает один фиксированный UDP-порт; хозяева шлют объявления с эфемерных портов,
/// поэтому несколько комнат в одной сети не конфликтуют. Записи без нового объявления
/// исчезают через <see cref="MultiplayerOptions.RoomLifetime"/>.
/// </remarks>
public sealed class RoomWatcher : IAsyncDisposable
{
    private const int MaxRateWindows = 1024;
    private static readonly TimeSpan RateWindowDuration = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RateWindowIdle = TimeSpan.FromSeconds(2);
    private readonly MultiplayerOptions _options;
    private readonly UdpClient _udp;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Dictionary<string, RoomInfo> _rooms = new(StringComparer.Ordinal);
    private readonly Dictionary<IPAddress, RateWindow> _rateWindows = [];
    private readonly object _sync = new();
    private Task? _receiveLoop;
    private Task? _expiryLoop;
    private Task? _disposal;
    private bool _disposed;

    private RoomWatcher(MultiplayerOptions options, UdpClient udp)
    {
        _options = options;
        _udp = udp;
    }

    /// <summary>Комнаты изменились: список можно перечитать и обновить экран.</summary>
    public event EventHandler? RoomsChanged;

    /// <summary>Фактический UDP-порт прослушивания (полезен, если запрошен порт 0).</summary>
    public int BoundPort => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

    /// <summary>Текущий список комнат, упорядоченный по номеру.</summary>
    /// <returns>Снимок списка; вызывающий не может изменить внутреннее состояние.</returns>
    public IReadOnlyList<RoomInfo> Rooms
    {
        get
        {
            lock (_sync)
            {
                return _rooms.Values
                    .OrderBy(static room => room.RoomNumber)
                    .ThenBy(static room => room.HostAvatarId)
                    .ToArray();
            }
        }
    }

    /// <summary>Запускает прослушивание объявлений комнат.</summary>
    /// <param name="options">Настройки сети; порт 0 означает выбрать свободный порт.</param>
    /// <returns>Активный наблюдатель или типизированная ошибка.</returns>
    public static Result<RoomWatcher> Start(MultiplayerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        try
        {
            // ReuseAddress позволяет двум экземплярам приложения на одной машине (и двум
            // гостевым окнам) слушать один порт объявлений; на разных устройствах конфликта нет.
            var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, options.DiscoveryPort));
            var watcher = new RoomWatcher(options, udp);
            watcher.StartLoops();
            return Result<RoomWatcher>.Ok(watcher);
        }
        catch (SocketException exception)
        {
            return Result<RoomWatcher>.Fail($"Не удалось слушать объявления комнат: {exception.Message}");
        }
    }

    private void StartLoops()
    {
        _receiveLoop = Task.Run(() => ReceiveLoopAsync(_lifetime.Token));
        _expiryLoop = Task.Run(() => ExpiryLoopAsync(_lifetime.Token));
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var received = await _udp.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                if (!RoomDiscoveryProtocol.TryDecode(received.Buffer, out var announcement) || announcement is null)
                {
                    continue;
                }

                var now = _options.TimeProvider.GetUtcNow();
                var address = received.RemoteEndPoint.Address;
                var room = new RoomInfo(
                    announcement.GameId,
                    announcement.HostAvatarId,
                    announcement.RoomNumber,
                    announcement.BoardSize,
                    announcement.TcpPort,
                    address.ToString(),
                    announcement.ProtocolVersion,
                    now,
                    announcement.HostFingerprint);
                var changed = false;
                lock (_sync)
                {
                    if (_disposed || !AllowAnnouncementNoLock(address, now))
                    {
                        continue;
                    }

                    var store = true;
                    if (_rooms.TryGetValue(room.GameId, out var previous))
                    {
                        // Подмена комнаты с другого адреса, порта или ключа не должна
                        // перезаписывать запись (last-wins): оставляем прежнего хозяина (G2#2).
                        if (!string.Equals(previous.HostAddress, room.HostAddress, StringComparison.Ordinal)
                            || previous.TcpPort != room.TcpPort
                            || !string.Equals(previous.HostFingerprint, room.HostFingerprint, StringComparison.Ordinal))
                        {
                            continue;
                        }

                        changed = previous.RoomNumber != room.RoomNumber
                            || previous.HostAvatarId != room.HostAvatarId
                            || previous.BoardSize != room.BoardSize;
                    }
                    else
                    {
                        var limit = Math.Max(1, _options.MaxRooms);
                        if (_rooms.Count >= limit)
                        {
                            // Освобождаем только просроченные записи: поток новых gameId
                            // не должен вытеснять живые комнаты (W2).
                            EvictExpiredNoLock(now);
                        }

                        if (_rooms.Count >= limit)
                        {
                            // Все места заняты живыми комнатами: новое объявление отклоняем,
                            // но сообщаем о разборе пакета, не меняя список.
                            store = false;
                            changed = true;
                        }
                        else
                        {
                            changed = true;
                        }
                    }

                    if (store)
                    {
                        _rooms[room.GameId] = room;
                    }
                }

                if (changed)
                {
                    RaiseRoomsChanged();
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                // Сеть могла исчезнуть: продолжаем слушать, пока наблюдатель не остановят.
            }
        }
    }

    private async Task ExpiryLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), _options.TimeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                var now = _options.TimeProvider.GetUtcNow();
                var changed = false;
                lock (_sync)
                {
                    foreach (var gameId in _rooms
                                 .Where(pair => now - pair.Value.LastSeen > _options.RoomLifetime)
                                 .Select(static pair => pair.Key)
                                 .ToArray())
                    {
                        _ = _rooms.Remove(gameId);
                        changed = true;
                    }

                    PruneRateWindowsNoLock(now);
                }

                if (changed)
                {
                    RaiseRoomsChanged();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Остановка наблюдателя.
        }
    }

    private bool AllowAnnouncementNoLock(IPAddress address, DateTimeOffset now)
    {
        var limit = Math.Max(1, _options.MaxAnnouncementsPerAddressPerSecond);
        if (!_rateWindows.TryGetValue(address, out var window) || now - window.Start >= RateWindowDuration)
        {
            if (!_rateWindows.ContainsKey(address) && _rateWindows.Count >= MaxRateWindows)
            {
                PruneRateWindowsNoLock(now);
                if (_rateWindows.Count >= MaxRateWindows)
                {
                    EvictOldestRateWindowNoLock();
                }
            }

            _rateWindows[address] = new RateWindow(now);
            return true;
        }

        if (window.Count >= limit)
        {
            return false;
        }

        window.Count++;
        return true;
    }

    private void PruneRateWindowsNoLock(DateTimeOffset now)
    {
        foreach (var address in _rateWindows
                     .Where(pair => now - pair.Value.Start > RateWindowIdle)
                     .Select(static pair => pair.Key)
                     .ToArray())
        {
            _ = _rateWindows.Remove(address);
        }
    }

    private void EvictOldestRateWindowNoLock()
    {
        IPAddress? oldest = null;
        var oldestStart = DateTimeOffset.MaxValue;
        foreach (var pair in _rateWindows)
        {
            if (pair.Value.Start < oldestStart)
            {
                oldestStart = pair.Value.Start;
                oldest = pair.Key;
            }
        }

        if (oldest is not null)
        {
            _ = _rateWindows.Remove(oldest);
        }
    }

    private void EvictExpiredNoLock(DateTimeOffset now)
    {
        foreach (var gameId in _rooms
                     .Where(pair => now - pair.Value.LastSeen > _options.RoomLifetime)
                     .Select(static pair => pair.Key)
                     .ToArray())
        {
            _ = _rooms.Remove(gameId);
        }
    }

    private void RaiseRoomsChanged()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }
        }

        RoomsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Task completion;
        lock (_sync)
        {
            _disposal ??= DisposeCoreAsync();
            completion = _disposal;
        }

        return new ValueTask(completion);
    }

    private async Task DisposeCoreAsync()
    {
        Task? receiveLoop;
        Task? expiryLoop;
        lock (_sync)
        {
            _disposed = true;
            receiveLoop = _receiveLoop;
            expiryLoop = _expiryLoop;
        }

        _lifetime.Cancel();
        _udp.Dispose();
        try
        {
            await Task.WhenAll(
                receiveLoop ?? Task.CompletedTask,
                expiryLoop ?? Task.CompletedTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Остановка наблюдателя — ожидаемый исход.
        }

        _lifetime.Dispose();
    }

    /// <summary>Окно частоты объявлений с одного адреса.</summary>
    private sealed class RateWindow
    {
        internal RateWindow(DateTimeOffset start)
        {
            Start = start;
            Count = 1;
        }

        internal DateTimeOffset Start { get; }

        internal int Count { get; set; }
    }
}

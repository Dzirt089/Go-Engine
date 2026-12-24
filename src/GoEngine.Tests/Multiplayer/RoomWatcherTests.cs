using System.Net;
using System.Net.Sockets;
using System.Reflection;
using GoEngine.Multiplayer;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.Tests;

/// <summary>Тесты UDP-обнаружения комнат.</summary>
[Collection("RoomWatcher")]
public sealed class RoomWatcherTests
{
    private const string FingerprintA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string FingerprintB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    // Запас на задержку планировщика под нагрузкой: нормальный прогон ждёт не таймаут,
    // а событие и завершается сразу после прихода объявления.
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Наблюдатель_Показывает_Объявленную_Комнату()
    {
        var options = new MultiplayerOptions { DiscoveryPort = 0, TimeProvider = new FakeTimeProvider() };
        var started = RoomWatcher.Start(options);
        Assert.True(started.IsSuccess, started.Error);
        await using var watcher = started.Value!;

        var payload = RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
            "0123456789abcdef0123456789abcdef", 3, 42, 9, 47810, 1, FingerprintA));
        using var sender = new UdpClient(AddressFamily.InterNetwork);
        _ = await sender.SendAsync(payload, new IPEndPoint(IPAddress.Loopback, watcher.BoundPort));

        await WaitForAsync(
            watcher,
            static rooms => rooms.Any(static room => room.GameId == "0123456789abcdef0123456789abcdef"),
            "комната 0123456789abcdef0123456789abcdef появилась");
        var room = Assert.Single(watcher.Rooms);
        Assert.Equal(42, room.RoomNumber);
        Assert.Equal("0123456789abcdef0123456789abcdef", room.GameId);
        Assert.Equal(FingerprintA, room.HostFingerprint);
    }

    [Fact]
    public async Task Подмена_Той_Же_Комнаты_С_Другого_Порта_Не_Перезаписывает_Запись()
    {
        // G2#2: last-wins позволял подменить адрес/порт комнаты с тем же кодом.
        var options = new MultiplayerOptions { DiscoveryPort = 0, TimeProvider = new FakeTimeProvider() };
        var started = RoomWatcher.Start(options);
        Assert.True(started.IsSuccess, started.Error);
        await using var watcher = started.Value!;
        var changes = 0;
        watcher.RoomsChanged += (_, _) => Interlocked.Increment(ref changes);
        using var sender = new UdpClient(AddressFamily.InterNetwork);
        var endpoint = new IPEndPoint(IPAddress.Loopback, watcher.BoundPort);

        _ = await sender.SendAsync(RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
            "042317", 1, 42, 9, 47810, 1, FingerprintA)), endpoint);
        await WaitForAsync(
            watcher,
            static rooms => rooms.Any(static room => room.GameId == "042317"),
            "комната 042317 появилась");
        Assert.Equal(1, Volatile.Read(ref changes));

        _ = await sender.SendAsync(RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
            "042317", 2, 43, 13, 47811, 1, FingerprintB)), endpoint);
        // Сентинел 042318 идёт тем же сокетом следом: его событие гарантирует,
        // что подменный пакет уже разобран циклом приёма, а не ждёт в очереди.
        _ = await sender.SendAsync(RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
            "042318", 3, 44, 9, 47812, 1, FingerprintB)), endpoint);
        await WaitForAsync(
            watcher,
            static rooms => rooms.Any(static room => room.GameId == "042318"),
            "комната-сентинел 042318 появилась");

        Assert.Equal(2, Volatile.Read(ref changes));
        var original = Assert.Single(watcher.Rooms, static room => room.GameId == "042317");
        Assert.Equal(47810, original.TcpPort);
        Assert.Equal(FingerprintA, original.HostFingerprint);
        Assert.Equal(42, original.RoomNumber);
    }

    [Fact]
    public async Task Число_Комнат_Ограничено_Лимитом()
    {
        // G2#4: UDP-флуд разными кодами комнат не должен расти без предела.
        var options = new MultiplayerOptions
        {
            DiscoveryPort = 0,
            MaxRooms = 2,
            MaxAnnouncementsPerAddressPerSecond = 100,
            TimeProvider = new FakeTimeProvider()
        };
        var started = RoomWatcher.Start(options);
        Assert.True(started.IsSuccess, started.Error);
        await using var watcher = started.Value!;
        var processed = 0;
        watcher.RoomsChanged += (_, _) => Interlocked.Increment(ref processed);
        using var sender = new UdpClient(AddressFamily.InterNetwork);
        var endpoint = new IPEndPoint(IPAddress.Loopback, watcher.BoundPort);

        for (var index = 0; index < 10; index++)
        {
            _ = await sender.SendAsync(RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
                $"04{index:D4}", 1, index + 1, 9, 47810, 1, FingerprintA)), endpoint);
        }

        await WaitForAsync(
            watcher,
            _ => Volatile.Read(ref processed) == 10,
            "обработаны все 10 объявлений");
        Assert.True(watcher.Rooms.Count <= 2, $"ожидали не больше 2 комнат, получили {watcher.Rooms.Count}");
    }

    [Fact]
    public async Task Частота_Объявлений_С_Адреса_Ограничена()
    {
        // G2#4: флуд с одного адреса сверх лимита не добавляет комнаты.
        var time = new FakeTimeProvider();
        var options = new MultiplayerOptions
        {
            DiscoveryPort = 0,
            MaxRooms = 10,
            MaxAnnouncementsPerAddressPerSecond = 1,
            TimeProvider = time
        };
        var started = RoomWatcher.Start(options);
        Assert.True(started.IsSuccess, started.Error);
        await using var watcher = started.Value!;
        var changes = 0;
        watcher.RoomsChanged += (_, _) => Interlocked.Increment(ref changes);
        using var sender = new UdpClient(AddressFamily.InterNetwork);
        var endpoint = new IPEndPoint(IPAddress.Loopback, watcher.BoundPort);

        _ = await sender.SendAsync(RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
            "050001", 1, 1, 9, 47810, 1, FingerprintA)), endpoint);
        await WaitForAsync(
            watcher,
            static rooms => rooms.Any(static room => room.GameId == "050001"),
            "комната 050001 появилась");
        Assert.Equal(1, Volatile.Read(ref changes));

        _ = await sender.SendAsync(RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
            "050002", 2, 2, 9, 47811, 1, FingerprintB)), endpoint);

        // Сентинел с другого адреса не попадает под лимит 127.0.0.1; его событие
        // доказывает, что отклонённый пакет 050002 уже разобран циклом приёма.
        using var sentinelSender = new UdpClient(AddressFamily.InterNetwork);
        sentinelSender.Client.Bind(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0));
        _ = await sentinelSender.SendAsync(RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
            "050003", 3, 3, 9, 47812, 1, FingerprintA)), endpoint);
        await WaitForAsync(
            watcher,
            static rooms => rooms.Any(static room => room.GameId == "050003"),
            "комната-сентинел 050003 появилась");

        Assert.Equal(2, Volatile.Read(ref changes));
        Assert.Equal(2, watcher.Rooms.Count);
        Assert.DoesNotContain(watcher.Rooms, static room => room.GameId == "050002");
        var room = Assert.Single(watcher.Rooms, static room => room.GameId == "050001");
        Assert.Equal(1, room.RoomNumber);
    }

    [Fact]
    public async Task Освобождение_Дожидается_Циклов_Наблюдателя()
    {
        // G3#5: DisposeAsync не должен возвращаться, пока receive/expiry циклы живы.
        var started = RoomWatcher.Start(new MultiplayerOptions
        {
            DiscoveryPort = 0,
            TimeProvider = new FakeTimeProvider()
        });
        Assert.True(started.IsSuccess, started.Error);
        var watcher = started.Value!;
        var receiveField = typeof(RoomWatcher).GetField("_receiveLoop", BindingFlags.Instance | BindingFlags.NonPublic);
        var expiryField = typeof(RoomWatcher).GetField("_expiryLoop", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(receiveField);
        Assert.NotNull(expiryField);
        var receive = Assert.IsAssignableFrom<Task>(receiveField.GetValue(watcher));
        var expiry = Assert.IsAssignableFrom<Task>(expiryField.GetValue(watcher));
        Assert.False(receive.IsCompleted);
        Assert.False(expiry.IsCompleted);

        await watcher.DisposeAsync();

        Assert.True(receive.IsCompleted);
        Assert.True(expiry.IsCompleted);
    }

    [Fact]
    public async Task Поток_Новых_Кодов_Не_Вытесняет_Живую_Комнату()
    {
        // Регрессия W2: каждый новый fake gameId вытеснял старейшую живую комнату.
        var options = new MultiplayerOptions
        {
            DiscoveryPort = 0,
            MaxRooms = 2,
            MaxAnnouncementsPerAddressPerSecond = 100,
            TimeProvider = new FakeTimeProvider()
        };
        var started = RoomWatcher.Start(options);
        Assert.True(started.IsSuccess, started.Error);
        await using var watcher = started.Value!;
        using var sender = new UdpClient(AddressFamily.InterNetwork);
        var endpoint = new IPEndPoint(IPAddress.Loopback, watcher.BoundPort);

        _ = await sender.SendAsync(RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
            "100001", 1, 7, 9, 47810, 1, FingerprintA)), endpoint);
        _ = await sender.SendAsync(RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
            "100002", 2, 8, 9, 47811, 1, FingerprintB)), endpoint);
        await WaitForAsync(watcher, static rooms => rooms.Count == 2, "начальные комнаты появились");

        for (var index = 0; index < 10; index++)
        {
            _ = await sender.SendAsync(RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
                $"20000{index}", 3, index + 1, 9, 47820, 1, FingerprintA)), endpoint);
        }

        _ = await sender.SendAsync(RoomDiscoveryProtocol.Encode(new RoomAnnouncement(
            "100002", 2, 9, 9, 47811, 1, FingerprintB)), endpoint);
        await WaitForAsync(
            watcher,
            static rooms => rooms.Any(static room => room.GameId == "100002" && room.RoomNumber == 9),
            "сентинел обновился после потока fake-кодов");

        Assert.Contains(watcher.Rooms, static room => room.GameId == "100001");
        Assert.True(watcher.Rooms.Count <= 2, $"ожидали не больше 2 комнат, получили {watcher.Rooms.Count}");
    }

    [Fact]
    public async Task Таблица_Частоты_Объявлений_Ограничена_По_Размеру()
    {
        // Регрессия W2: словарь _rateWindows рос на каждый новый IP без предела.
        var options = new MultiplayerOptions { DiscoveryPort = 0, TimeProvider = new FakeTimeProvider() };
        var started = RoomWatcher.Start(options);
        Assert.True(started.IsSuccess, started.Error);
        await using var watcher = started.Value!;
        var method = typeof(RoomWatcher).GetMethod("AllowAnnouncementNoLock", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        const int Limit = 1024;
        var now = options.TimeProvider.GetUtcNow();
        var total = Limit * 2;
        for (var index = 0; index < total; index++)
        {
            var address = new IPAddress(new byte[] { 10, (byte)(index >> 16), (byte)(index >> 8), (byte)index });
            _ = method.Invoke(watcher, [address, now]);
        }

        var field = typeof(RoomWatcher).GetField("_rateWindows", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        var windows = Assert.IsAssignableFrom<System.Collections.ICollection>(field.GetValue(watcher));
        Assert.True(windows.Count <= Limit, $"таблица выросла до {windows.Count}");
    }

    private static async Task WaitForAsync(
        RoomWatcher watcher,
        Func<IReadOnlyList<RoomInfo>, bool> condition,
        string description)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnRoomsChanged(object? sender, EventArgs e)
        {
            if (condition(watcher.Rooms))
            {
                reached.TrySetResult();
            }
        }

        watcher.RoomsChanged += OnRoomsChanged;
        try
        {
            if (condition(watcher.Rooms))
            {
                reached.TrySetResult();
            }

            try
            {
                await reached.Task.WaitAsync(WaitTimeout);
            }
            catch (TimeoutException)
            {
                var rooms = string.Join(", ", watcher.Rooms.Select(static room => room.GameId));
                Assert.Fail($"Не дождались условия «{description}» за {WaitTimeout.TotalSeconds:0} с. Комнаты: [{rooms}].");
            }
        }
        finally
        {
            watcher.RoomsChanged -= OnRoomsChanged;
        }
    }
}

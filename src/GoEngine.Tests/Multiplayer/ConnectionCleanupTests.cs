using System.Reflection;
using GoEngine.Core;
using GoEngine.Multiplayer;

namespace GoEngine.Tests;

/// <summary>Потеря связи освобождает сетевое соединение, а не только обнуляет ссылку.</summary>
[Collection("TLS-loopback")]
public sealed class ConnectionCleanupTests
{
    [TlsFact]
    public async Task Хозяин_Освобождает_Соединение_После_Прощания()
    {
        // Регрессия W2: после Bye соединение оставалось открытым до StopAsync.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = CleanupOptions();
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 72, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);

        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        host.GuestDisconnected += (_, _) => disconnected.TrySetResult();

        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);

        var connection = Assert.IsAssignableFrom<LanTlsConnection>(GetField(host, "_connection"));
        await guest.LeaveAsync();
        await disconnected.Task.WaitAsync(timeout.Token);

        Assert.True(connection.IsClosed);
        Assert.False(host.IsConnected);
    }

    [TlsFact]
    public async Task Гость_Освобождает_Соединение_После_Обрыва()
    {
        // Регрессия W2: при ошибке приёма клиент только обнулял _connection.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = CleanupOptions();
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 73, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);

        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);

        var clientConnection = Assert.IsAssignableFrom<LanTlsConnection>(GetField(guest, "_connection"));
        var hostConnection = Assert.IsAssignableFrom<LanTlsConnection>(GetField(host, "_connection"));
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        guest.Disconnected += (_, _) => disconnected.TrySetResult();

        await hostConnection.DisposeAsync();
        await disconnected.Task.WaitAsync(timeout.Token);

        Assert.True(clientConnection.IsClosed);
        Assert.False(guest.IsConnected);
    }

    private static MultiplayerOptions CleanupOptions() => new()
    {
        PreferredTcpPort = 0,
        HeartbeatInterval = TimeSpan.FromDays(1),
        HeartbeatTimeout = TimeSpan.FromDays(1),
        ReconnectRetryInterval = TimeSpan.FromSeconds(1),
        ReconnectTimeout = TimeSpan.FromSeconds(1)
    };

    private static object? GetField(object target, string name)
    {
        var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return field.GetValue(target);
    }
}

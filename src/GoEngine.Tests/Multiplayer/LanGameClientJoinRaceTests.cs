using System.Reflection;
using GoEngine.Core;
using GoEngine.Multiplayer;

namespace GoEngine.Tests;

/// <summary>Гонка выхода и подключения клиента не должна оставлять живое соединение.</summary>
[Collection("TLS-loopback")]
public sealed class LanGameClientJoinRaceTests
{
    [TlsFact]
    public async Task Leave_Во_Время_Join_Не_Оставляет_Успешное_Подключение()
    {
        // Регрессия W2: LeaveAsync успевал проскочить между проверкой _disposed и
        // регистрацией join-lifetime; JoinAsync затем публиковал соединение и возвращал Ok.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var hostOptions = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(hostOptions);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 71, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);

        var time = new JoinRaceTimeProvider();
        var guestOptions = new MultiplayerOptions { TimeProvider = time, PreferredTcpPort = 0 };
        await using var guest = new LanGameClient(guestOptions);
        time.Client = guest;

        var join = guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        var result = await join.WaitAsync(timeout.Token);

        Assert.False(result.IsSuccess, "Leave во время Join не должен оставлять Ok.");
        await time.LeaveTask.WaitAsync(timeout.Token);
        Assert.False(guest.IsConnected);
    }

    /// <summary>Часы, которые запускают <see cref="LanGameClient.LeaveAsync"/> в момент публикации join.</summary>
    private sealed class JoinRaceTimeProvider : TimeProvider
    {
        private static readonly FieldInfo JoinConnectionField =
            typeof(LanGameClient).GetField("_joinConnection", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Не найдено поле _joinConnection.");

        private int _triggered;

        public LanGameClient? Client { get; set; }

        public Task LeaveTask { get; private set; } = Task.CompletedTask;

        public override DateTimeOffset GetUtcNow()
        {
            var now = TimeProvider.System.GetUtcNow();
            var client = Client;
            if (client is not null
                && Volatile.Read(ref _triggered) == 0
                && JoinConnectionField.GetValue(client) is not null
                && Interlocked.CompareExchange(ref _triggered, 1, 0) == 0)
            {
                LeaveTask = client.LeaveAsync();
            }

            return now;
        }
    }
}

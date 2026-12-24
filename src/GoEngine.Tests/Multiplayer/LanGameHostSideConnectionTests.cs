using System.Net.Sockets;
using GoEngine.Core;
using GoEngine.Multiplayer;

namespace GoEngine.Tests;

/// <summary>Побочные подключения к комнате не должны обрывать уже идущую партию.</summary>
[Collection("TLS-loopback")]
public sealed class LanGameHostSideConnectionTests
{
    [TlsFact]
    public async Task Побочное_Подключение_Во_Время_Партии_Не_Обрывает_Игру()
    {
        // Регрессия W2: таймаут рукопожатия постороннего TCP-клиента поднимал Failed
        // и модель представления показывала терминальный обрыв посреди партии.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        // Двух секунд хватает и медленному Windows-CI: 200 мс обрывали рукопожатие
        // штатного гостя раньше, чем хозяин успевал ответить.
        var options = new MultiplayerOptions
        {
            PreferredTcpPort = 0,
            HandshakeTimeout = TimeSpan.FromSeconds(2)
        };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 70, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        var room = hostRoom.Value!;

        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failed = new TaskCompletionSource<LanErrorEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        host.GuestConnected += (_, _) => connected.TrySetResult();
        host.Failed += (_, args) => failed.TrySetResult(args);

        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(room, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);
        await connected.Task.WaitAsync(timeout.Token);

        using var stray = new TcpClient();
        await stray.ConnectAsync(room.HostAddress, room.TcpPort, timeout.Token);

        // Ждём заведомо дольше HandshakeTimeout постороннего соединения.
        await Task.Delay(options.HandshakeTimeout + TimeSpan.FromMilliseconds(500), timeout.Token);

        LanErrorEventArgs? failure = null;

        if (failed.Task.IsCompletedSuccessfully)
        {
            failure = await failed.Task;
        }

        Assert.Null(failure);
        Assert.False(failed.Task.IsCompleted);
        Assert.True(host.IsInGame);
        Assert.True(host.IsConnected);
    }
}

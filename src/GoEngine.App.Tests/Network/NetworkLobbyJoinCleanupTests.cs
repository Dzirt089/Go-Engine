using System.Net;
using System.Net.Sockets;
using System.Reflection;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Multiplayer;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.App.Tests;

/// <summary>Неудачное подключение из лобби освобождает созданный клиент и снимает подписку.</summary>
public sealed class NetworkLobbyJoinCleanupTests
{
    [Fact]
    public async Task Отмена_Подключения_Освобождает_Клиента_И_Отписывает_От_Событий()
    {
        // Регрессия W2: при OperationCanceledException/Exception клиент оставался
        // подписанным на OnClientFailed и с живым CTS/сокетом.
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(
            AppSettings.Default,
            new Random(7),
            time: time,
            networkOptions: new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var acceptTask = Task.Run(async () =>
        {
            try
            {
                using var tcp = await listener.AcceptTcpClientAsync();
                accepted.TrySetResult();
                await release.Task;
            }
            catch (SocketException)
            {
                // Слушатель закрыли при уборке.
            }
            catch (ObjectDisposedException)
            {
                // Слушатель закрыли при уборке.
            }
        });

        LanGameClient? created = null;
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            await using var lobby = new NetworkLobbyViewModel(
                game,
                new Random(TestViewModel.Seed),
                new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 },
                startHostingAsync: null,
                createClient: options =>
                {
                    created = new LanGameClient(options);
                    return created;
                });
            var room = lobby.CreateManualRoom("127.0.0.1", port, "012345");
            var card = new RoomCard(room, NetworkAvatars.All[0]);

            var join = lobby.JoinAsync(card);
            await accepted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.NotNull(created);
            await lobby.CancelAsync();
            await join.WaitAsync(TimeSpan.FromSeconds(5));

            var disposed = typeof(LanGameClient).GetField("_disposed", BindingFlags.Instance | BindingFlags.NonPublic);
            var failed = typeof(LanGameClient).GetField("Failed", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(disposed);
            Assert.NotNull(failed);
            Assert.True(Assert.IsType<bool>(disposed.GetValue(created)));
            Assert.Null(failed.GetValue(created));
        }
        finally
        {
            release.TrySetResult();
            listener.Stop();
            await acceptTask.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task Успешное_Подключение_Отписывает_Лобби_От_Клиента_И_Передаёт_Его_Игре()
    {
        // Регрессия W6: после передачи клиента игре закрытая модель лобби оставалась
        // подписанной на client.Failed и могла повторно логировать/показывать ошибку.
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0, PreferredTcpPort = 0 };
        using var game = new MainViewModel(
            AppSettings.Default,
            new Random(7),
            time: time,
            networkOptions: new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        await using var host = new LanGameHost(options);
        var hosted = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 42, boardSize: 9, timeout.Token);
        Assert.True(hosted.IsSuccess, hosted.Error);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        LanGameClient? created = null;
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(TestViewModel.Seed),
            options,
            startHostingAsync: null,
            createClient: clientOptions =>
            {
                created = new LanGameClient(clientOptions);
                return created;
            });
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lobby.Closed += (_, _) => closed.TrySetResult();
        var card = new RoomCard(hosted.Value!, NetworkAvatars.All[1]);

        await lobby.JoinAsync(card).WaitAsync(timeout.Token);

        Assert.NotNull(created);
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(game.IsNetworkGame);
        var disposed = typeof(LanGameClient).GetField("_disposed", BindingFlags.Instance | BindingFlags.NonPublic);
        var failed = typeof(LanGameClient).GetField("Failed", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(disposed);
        Assert.NotNull(failed);
        Assert.False(Assert.IsType<bool>(disposed.GetValue(created)));
        var handlers = Assert.IsAssignableFrom<Delegate>(failed.GetValue(created));
        Assert.DoesNotContain(handlers.GetInvocationList(), handler => ReferenceEquals(handler.Target, lobby));

        await game.LeaveNetworkGameAsync();
    }
}

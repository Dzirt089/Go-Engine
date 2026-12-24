using System.Reflection;
using GoEngine.Core;
using GoEngine.Multiplayer;

namespace GoEngine.Tests;

/// <summary>Терминальный исход хозяина снимает соединение до события <see cref="LanGameClient.Failed"/>.</summary>
/// <remarks>
/// <para>
/// Регрессия G6#9: раньше <c>Error</c> и <c>Bye</c> поднимали <c>Failed</c>, пока <c>_connection</c>
/// ещё был жив. Обработчик события или heartbeat успевали увидеть живое соединение и поднять
/// <c>Disconnected</c> с переподключением после уже терминальной ошибки.
/// </para>
/// <para>
/// Тест детерминирован: heartbeat практически отключён большим интервалом (короткий таймаут
/// 10 мс против интервала 50 мс давал гонку), синхронизация идёт по событиям и завершению цикла
/// приёма, без <c>Thread.Sleep</c> и <c>Task.Delay</c>.
/// </para>
/// </remarks>
[Collection("TLS-loopback")]
public sealed class LanGameClientTerminalErrorTests
{
    [TlsFact]
    public async Task Ошибка_Хозяина_Снимает_Соединение_До_Failed_Без_Обрыва()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = TerminalOptions();
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 66, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);

        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);

        var probe = new TerminalProbe(guest);
        var sent = await host.SendErrorAsync(LanErrorCodes.Stalled, "Игра прервана.", timeout.Token);
        Assert.True(sent.IsSuccess, sent.Error);

        var error = await probe.AwaitTerminalAsync(timeout.Token);

        Assert.Equal(LanErrorCodes.Stalled, error.Code);
        Assert.Equal("Игра прервана.", error.Message);
        probe.AssertTerminal();
    }

    [TlsFact]
    public async Task Прощание_Хозяина_Снимает_Соединение_До_Failed_Без_Обрыва()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = TerminalOptions();
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 67, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);

        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);

        var probe = new TerminalProbe(guest);
        await host.StopAsync();

        var error = await probe.AwaitTerminalAsync(timeout.Token);

        Assert.Equal(LanErrorCodes.HostLeft, error.Code);
        Assert.Equal("Хозяин вышел из игры.", error.Message);
        probe.AssertTerminal();
    }

    /// <summary>Настройки, в которых heartbeat не успевает вмешаться за время теста.</summary>
    /// <returns>Опции сети с большим интервалом heartbeat.</returns>
    private static MultiplayerOptions TerminalOptions() => new()
    {
        PreferredTcpPort = 0,
        HeartbeatInterval = TimeSpan.FromDays(1),
        HeartbeatTimeout = TimeSpan.FromDays(1),
        ReconnectRetryInterval = TimeSpan.FromSeconds(1),
        ReconnectTimeout = TimeSpan.FromSeconds(1)
    };

    /// <summary>Наблюдает события клиента и проверяет терминальный исход без гонок.</summary>
    private sealed class TerminalProbe
    {
        private readonly LanGameClient _client;
        private readonly Task _receiveLoop;
        private readonly TaskCompletionSource<bool> _connectedInsideFailed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _failed;
        private int _disconnected;
        private int _reconnected;

        /// <summary>Подписывается на события клиента до прихода терминального сообщения.</summary>
        /// <param name="client">Подключённый гость.</param>
        public TerminalProbe(LanGameClient client)
        {
            _client = client;
            _receiveLoop = Assert.IsAssignableFrom<Task>(GetField(client, "_receiveLoop"));
            client.Failed += (_, args) =>
            {
                _connectedInsideFailed.TrySetResult(client.IsConnected);
                Interlocked.Increment(ref _failed);
                Failed.TrySetResult(args);
            };
            client.Disconnected += (_, _) => Interlocked.Increment(ref _disconnected);
            client.Reconnected += (_, _) => Interlocked.Increment(ref _reconnected);
        }

        /// <summary>Событие терминальной ошибки.</summary>
        public TaskCompletionSource<LanErrorEventArgs> Failed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Ждёт <see cref="Failed"/> и завершения цикла приёма, обработавшего терминальное сообщение.</summary>
        /// <param name="cancellationToken">Отмена ожидания.</param>
        /// <returns>Аргументы терминальной ошибки.</returns>
        public async Task<LanErrorEventArgs> AwaitTerminalAsync(CancellationToken cancellationToken)
        {
            var error = await Failed.Task.WaitAsync(cancellationToken);
            await _receiveLoop.WaitAsync(cancellationToken);
            return error;
        }

        /// <summary>Проверяет, что соединение снято до события и обрыв с переподключением не подняты.</summary>
        public void AssertTerminal()
        {
            Assert.True(_connectedInsideFailed.Task.IsCompleted, "событие Failed не поднято");
            Assert.False(_connectedInsideFailed.Task.Result, "соединение ещё живо во время Failed");
            Assert.Equal(1, Volatile.Read(ref _failed));
            Assert.False(_client.IsConnected);
            Assert.Equal(0, Volatile.Read(ref _disconnected));
            Assert.Equal(0, Volatile.Read(ref _reconnected));
            Assert.False(Assert.IsType<bool>(GetField(_client, "_reconnecting")));
            Assert.Null(GetField(_client, "_reconnectLoop"));
        }

        private static object? GetField(LanGameClient client, string name)
        {
            var field = typeof(LanGameClient).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field);
            return field.GetValue(client);
        }
    }
}

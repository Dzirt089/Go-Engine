using System.Reflection;
using GoEngine.Core;
using GoEngine.Multiplayer;

namespace GoEngine.Tests;

[Collection("TLS-loopback")]

/// <summary>Loopback-тест сетевой партии: хозяин и гость обмениваются ходом.</summary>
public sealed class LanSessionLoopbackTests
{
    [TlsFact]
    public async Task Хозяин_И_Гость_Обмениваются_Ходом()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 42, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        var room = hostRoom.Value!;
        Assert.NotNull(room);

        var hostConnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var moveRequest = new TaskCompletionSource<GuestMoveRequestEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        host.GuestConnected += (_, _) => hostConnected.TrySetResult();
        host.GuestMoveRequested += (_, args) => moveRequest.TrySetResult(args);

        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(room, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);
        await hostConnected.Task.WaitAsync(timeout.Token);

        var applied = new TaskCompletionSource<MoveAppliedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        var guestFailed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var guestDisconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        guest.MoveApplied += (_, args) => applied.TrySetResult(args);
        guest.Failed += (_, args) => guestFailed.TrySetResult($"{args.Code}: {args.Message}");
        guest.Disconnected += (_, _) => guestDisconnected.TrySetResult();

        var requested = await guest.RequestMoveAsync(Move.Play(new Point(4, 4), StoneColor.White), moveNumber: 1, timeout.Token);
        Assert.True(requested.IsSuccess, requested.Error);
        var request = await moveRequest.Task.WaitAsync(timeout.Token);
        Assert.Equal(MoveType.Play, request.Move.Type);

        var sent = await host.SendMoveAppliedAsync(request.Move, autoPass: false, moveNumber: request.MoveNumber, remainingMs: 90_000, timeout.Token);
        Assert.True(sent.IsSuccess, sent.Error);
        var completed = await Task.WhenAny(applied.Task, guestFailed.Task, guestDisconnected.Task).WaitAsync(timeout.Token);
        if (completed != applied.Task)
        {
            var reason = guestFailed.Task.IsCompleted ? await guestFailed.Task : "соединение закрыто";
            Assert.Fail($"Гость не получил ход: {reason}");
        }

        var answer = await applied.Task;
        Assert.Equal(MoveType.Play, answer.Move.Type);
        Assert.Equal(90_000, answer.RemainingMs);
    }

    [TlsFact]
    public async Task Гость_Ждёт_Решения_Хозяина_Дольше_Рукопожатия()
    {
        // Регрессия живого прогона: гость обрывал ожидание через HandshakeTimeout в 15 секунд,
        // хотя хозяин ещё мог нажать «Пустить». Решение человека живёт отдельный таймаут.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var options = new MultiplayerOptions
        {
            PreferredTcpPort = 0,
            HandshakeTimeout = TimeSpan.FromMilliseconds(300),
            JoinDecisionTimeout = TimeSpan.FromSeconds(10)
        };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 43, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);

        var requested = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => requested.TrySetResult(true);

        await using var guest = new LanGameClient(options);
        var join = guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);

        // Хозяин получил заявку, но думает дольше HandshakeTimeout: гость обязан ждать
        // решения человека (JoinDecisionTimeout), а не обрывать соединение.
        await requested.Task.WaitAsync(TimeSpan.FromSeconds(15), timeout.Token);
        await Task.Delay(TimeSpan.FromMilliseconds(700), timeout.Token);

        var accepted = await host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        Assert.True(accepted.IsSuccess, accepted.Error);

        var started = await join;
        Assert.True(started.IsSuccess, started.Error);
    }

    [TlsFact]
    public async Task Заявка_Снимается_Когда_Гость_Закрыл_Соединение()
    {
        // R-007: хозяин не должен висеть на «хочет играть», если гость уже ушёл.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 44, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);

        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => requested.TrySetResult();
        host.GuestJoinCancelled += (_, _) => cancelled.TrySetResult();

        var guest = new LanGameClient(options);
        var join = guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        await requested.Task.WaitAsync(timeout.Token);

        await guest.DisposeAsync();

        try
        {
            await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5), timeout.Token);
        }
        catch (TimeoutException)
        {
            Assert.Fail("хозяин не снял заявку после закрытия гостя");
        }

        try
        {
            _ = await join;
        }
        catch (OperationCanceledException)
        {
            // Гость закрыл соединение в ожидании решения: отмена ожидаема.
        }
    }

    [TlsFact]
    public async Task Заявка_Истекает_Без_Ответа_Хозяина()
    {
        // R-007: ожидание решения хозяина ограничено JoinDecisionTimeout.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions
        {
            PreferredTcpPort = 0,
            JoinDecisionTimeout = TimeSpan.FromSeconds(2)
        };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 45, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);

        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => requested.TrySetResult();
        host.GuestJoinCancelled += (_, _) => cancelled.TrySetResult();

        await using var guest = new LanGameClient(options);
        var join = guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        await requested.Task.WaitAsync(timeout.Token);

        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), timeout.Token);
        _ = join;
    }

    [TlsFact]
    public async Task Resume_После_Конца_Партии_Не_Оживляет_Партию()
    {
        // R-007: после MarkFinished() resume отклоняется, партия не оживает.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 46, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        var room = hostRoom.Value!;

        string? gameId;
        string? token;
        var first = await LanTlsConnection.ConnectAsync(room.HostAddress, room.TcpPort, options.TimeProvider, timeout.Token);
        try
        {
            await first.SendAsync(new LanMessage
            {
                Type = LanMessageTypes.Join,
                ProtocolVersion = options.ProtocolVersion,
                GameId = room.GameId,
                AvatarId = 1
            }, timeout.Token);
            var accepted = await first.ReceiveAsync(timeout.Token);
            Assert.True(accepted.Accepted);
            gameId = accepted.GameId;
            token = accepted.Token;
            host.MarkFinished();
        }
        finally
        {
            await first.DisposeAsync();
        }

        var resume = await LanTlsConnection.ConnectAsync(room.HostAddress, room.TcpPort, options.TimeProvider, timeout.Token);
        try
        {
            await resume.SendAsync(new LanMessage
            {
                Type = LanMessageTypes.Resume,
                ProtocolVersion = options.ProtocolVersion,
                GameId = gameId,
                Token = token,
                AvatarId = 1
            }, timeout.Token);
            var rejected = await resume.ReceiveAsync(timeout.Token);

            Assert.False(rejected.Accepted);
            Assert.Equal(LanErrorCodes.GameNotFound, rejected.Code);
            Assert.Equal("Партия уже окончена.", rejected.Message);
        }
        finally
        {
            await resume.DisposeAsync();
        }
    }

    [TlsFact]
    public async Task Второй_Гость_Получает_Отказ_Занятой_Комнаты()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 50, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        var room = hostRoom.Value!;
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);

        await using var firstGuest = new LanGameClient(options);
        var started = await firstGuest.JoinAsync(room, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);

        var rejected = await LanTlsConnection.ConnectAsync(room.HostAddress, room.TcpPort, options.TimeProvider, timeout.Token);
        try
        {
            await rejected.SendAsync(new LanMessage
            {
                Type = LanMessageTypes.Join,
                ProtocolVersion = options.ProtocolVersion,
                GameId = room.GameId,
                AvatarId = 2
            }, timeout.Token);
            var answer = await rejected.ReceiveAsync(timeout.Token);

            Assert.False(answer.Accepted);
            Assert.Equal(LanErrorCodes.RoomBusy, answer.Code);
            Assert.Equal("Комната уже занята.", answer.Message);
        }
        finally
        {
            await rejected.DisposeAsync();
        }
    }

    [TlsFact]
    public async Task Уход_Во_Время_Ожидания_Join_Не_Бросает_Наружу()
    {
        // A16: при освобождении соединения, пока JoinAsync ждёт решения хозяина, гость
        // не бросает ObjectDisposedException наружу, а возвращает точное сообщение.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 51, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);

        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => requested.TrySetResult();

        await using var guest = new LanGameClient(options);
        var join = guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        await requested.Task.WaitAsync(timeout.Token);

        var joinConnectionField = typeof(LanGameClient).GetField("_joinConnection", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(joinConnectionField);
        var connection = Assert.IsType<LanTlsConnection>(joinConnectionField.GetValue(guest));
        var receiveLockField = typeof(LanTlsConnection).GetField("_receiveLock", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(receiveLockField);
        var receiveLock = Assert.IsType<SemaphoreSlim>(receiveLockField.GetValue(connection));

        // Токены не отменяем: освобождаем соединение, как при гонке DisposeAsync во время
        // ReceiveAsync. Закрытый поток прерывает чтение, а освобождённый семафор делает
        // исключение в finally именно ObjectDisposedException — JoinAsync ловит его сам.
        // Если ReceiveAsync ещё не успел войти, ObjectDisposedException даёт уже ожидание
        // уничтоженного семафора; результат контракта тот же — точное сообщение без утечки.
        receiveLock.Dispose();
        await connection.DisposeAsync();

        var result = await join.WaitAsync(timeout.Token);

        Assert.False(result.IsSuccess);
        Assert.Equal("Соединение закрыто.", result.Error);
    }

    [TlsFact]
    public async Task Терминальная_Ошибка_Не_Запускает_Переподключение()
    {
        // Регрессия G6#9: сообщение Error терминально — клиент не должен поднимать
        // Disconnected, повторять Resume или получать Reconnected.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions
        {
            PreferredTcpPort = 0,
            ReconnectRetryInterval = TimeSpan.FromMilliseconds(100),
            ReconnectTimeout = TimeSpan.FromSeconds(2)
        };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 52, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);

        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);

        var receiveLoopField = typeof(LanGameClient).GetField("_receiveLoop", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(receiveLoopField);
        var receiveLoop = Assert.IsAssignableFrom<Task>(receiveLoopField.GetValue(guest));

        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failedCount = 0;
        guest.Failed += (_, _) =>
        {
            Interlocked.Increment(ref failedCount);
            failed.TrySetResult();
        };
        guest.Disconnected += (_, _) => disconnected.TrySetResult();
        guest.Reconnected += (_, _) => reconnected.TrySetResult();

        var sent = await host.SendErrorAsync(LanErrorCodes.Stalled, "Игра прервана.", timeout.Token);
        Assert.True(sent.IsSuccess, sent.Error);
        await failed.Task.WaitAsync(timeout.Token);

        // Терминальная обработка завершается выходом цикла приёма; ждём его детерминированно,
        // вместо фиксированной паузы на возможное переподключение.
        await receiveLoop.WaitAsync(timeout.Token);

        Assert.Equal(1, Volatile.Read(ref failedCount));
        Assert.False(disconnected.Task.IsCompleted, "клиент поднял Disconnected на терминальной ошибке");
        Assert.False(reconnected.Task.IsCompleted, "клиент переподключился после терминальной ошибки");
        Assert.False(guest.IsConnected);
        Assert.False(Assert.IsType<bool>(typeof(LanGameClient).GetField("_reconnecting", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(guest)));
        Assert.Null(typeof(LanGameClient).GetField("_reconnectLoop", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(guest));
    }

    [TlsFact]
    public async Task Нигири_Проходит_Через_Сеть_От_Предложения_До_Цветов()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 47, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);

        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);

        var random = new Random(7);
        var count = ColorDraw.CreateCount(random);
        var nonce = ColorDraw.CreateNonce(random);
        var commitment = ColorDraw.Commitment(count, nonce);
        var offer = new TaskCompletionSource<ColorDrawOfferEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reveal = new TaskCompletionSource<ColorDrawRevealEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        var done = new TaskCompletionSource<ColorDrawDoneEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        var guess = new TaskCompletionSource<ColorDrawGuessEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        var choice = new TaskCompletionSource<ColorDrawChoiceEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        guest.ColorDrawOfferReceived += (_, args) => offer.TrySetResult(args);
        guest.ColorDrawRevealReceived += (_, args) => reveal.TrySetResult(args);
        guest.ColorDrawDoneReceived += (_, args) => done.TrySetResult(args);
        host.ColorDrawGuessReceived += (_, args) => guess.TrySetResult(args);
        host.ColorDrawChoiceReceived += (_, args) => choice.TrySetResult(args);

        Assert.True((await host.SendColorDrawOfferAsync(commitment, 15_000, timeout.Token)).IsSuccess);
        var offerArgs = await offer.Task.WaitAsync(timeout.Token);
        Assert.Equal(commitment, offerArgs.Commitment);

        Assert.True((await guest.SendColorDrawGuessAsync(ColorDraw.GuessOdd, timeout.Token)).IsSuccess);
        var guessArgs = await guess.Task.WaitAsync(timeout.Token);
        Assert.Equal(ColorDraw.GuessOdd, guessArgs.Parity);

        var winnerIsGuest = ColorDraw.IsGuessCorrect(count, guessArgs.Parity);
        Assert.True((await host.SendColorDrawRevealAsync(count, nonce, winnerIsGuest, timeout.Token)).IsSuccess);
        var revealArgs = await reveal.Task.WaitAsync(timeout.Token);
        Assert.True(ColorDraw.Verify(revealArgs.Count, revealArgs.Nonce, commitment));
        Assert.Equal(winnerIsGuest, revealArgs.WinnerIsGuest);

        Assert.True((await guest.SendColorDrawChoiceAsync(StoneColor.White, timeout.Token)).IsSuccess);
        var choiceArgs = await choice.Task.WaitAsync(timeout.Token);
        Assert.Equal(StoneColor.White, choiceArgs.Color);

        Assert.True((await host.SendColorDrawDoneAsync(StoneColor.Black, StoneColor.White, timeout.Token)).IsSuccess);
        var doneArgs = await done.Task.WaitAsync(timeout.Token);
        Assert.Equal(StoneColor.Black, doneArgs.HostColor);
        Assert.Equal(StoneColor.White, doneArgs.GuestColor);
    }

    [TlsFact]
    public async Task Старый_Клиент_Получает_Понятную_Ошибку_Версии()
    {
        // Версия 2 добавила нигири: клиент версии 1 должен получить отказ с объяснением.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 48, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        var room = hostRoom.Value!;

        var connection = await LanTlsConnection.ConnectAsync(room.HostAddress, room.TcpPort, options.TimeProvider, timeout.Token);
        try
        {
            await connection.SendAsync(new LanMessage
            {
                Type = LanMessageTypes.Join,
                ProtocolVersion = 1,
                GameId = room.GameId,
                AvatarId = 1
            }, timeout.Token);
            var rejected = await connection.ReceiveAsync(timeout.Token);

            Assert.False(rejected.Accepted);
            Assert.Equal(LanErrorCodes.ProtocolMismatch, rejected.Code);
            Assert.Contains("версия", rejected.Message ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }

    [TlsFact]
    public async Task Хозяин_Отклоняет_Некорректный_Выбор_Цвета()
    {
        // F2: choice «Empty» не должен приниматься хозяином-арбитром.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 49, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        var room = hostRoom.Value!;

        var failed = new TaskCompletionSource<LanErrorEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Failed += (_, args) => failed.TrySetResult(args);

        var connection = await LanTlsConnection.ConnectAsync(
            room.HostAddress, room.TcpPort, options.TimeProvider, timeout.Token, room.HostFingerprint);
        try
        {
            await connection.SendAsync(new LanMessage
            {
                Type = LanMessageTypes.Join,
                ProtocolVersion = options.ProtocolVersion,
                GameId = room.GameId,
                AvatarId = 1
            }, timeout.Token);
            var accepted = await connection.ReceiveAsync(timeout.Token);
            Assert.True(accepted.Accepted);

            await connection.SendAsync(new LanMessage
            {
                Type = LanMessageTypes.ColorDrawChoice,
                ProtocolVersion = options.ProtocolVersion,
                GameId = room.GameId,
                Color = "Empty"
            }, timeout.Token);

            var error = await failed.Task.WaitAsync(timeout.Token);
            Assert.Equal(LanErrorCodes.ProtocolError, error.Code);
            Assert.Contains("цвет", error.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }

    [TlsFact]
    public async Task Молчащий_Tcp_Клиент_Не_Задерживает_Подключение_Гостя()
    {
        // G6#7/G2#3: молчащий клиент не должен занимать accept-loop на 15 секунд.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 60, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        var room = hostRoom.Value!;
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);

        using var silent = new System.Net.Sockets.TcpClient();
        await silent.ConnectAsync(room.HostAddress, room.TcpPort, timeout.Token);
        await Task.Delay(100, timeout.Token);

        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(room, avatarId: 1, timeout.Token)
            .WaitAsync(TimeSpan.FromSeconds(5), timeout.Token);

        Assert.True(started.IsSuccess, started.Error);
    }

    [TlsFact]
    public async Task Второй_Гость_Получает_Отказ_Занятости_Пока_Первый_Ждёт_Решения()
    {
        // G6#7/G2#3: пока хозяин думает над первой заявкой, второй гость сразу получает RoomBusy.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions
        {
            PreferredTcpPort = 0,
            JoinDecisionTimeout = TimeSpan.FromSeconds(20),
            HandshakeTimeout = TimeSpan.FromSeconds(5)
        };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 61, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        var room = hostRoom.Value!;
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => requested.TrySetResult();

        await using var firstGuest = new LanGameClient(options);
        var firstJoin = firstGuest.JoinAsync(room, avatarId: 1, timeout.Token);
        await requested.Task.WaitAsync(timeout.Token);

        var second = await LanTlsConnection.ConnectAsync(
            room.HostAddress, room.TcpPort, options.TimeProvider, timeout.Token, room.HostFingerprint)
            .WaitAsync(TimeSpan.FromSeconds(3), timeout.Token);
        try
        {
            await second.SendAsync(new LanMessage
            {
                Type = LanMessageTypes.Join,
                ProtocolVersion = options.ProtocolVersion,
                GameId = room.GameId,
                AvatarId = 2
            }, timeout.Token);
            var answer = await second.ReceiveAsync(timeout.Token).WaitAsync(TimeSpan.FromSeconds(3), timeout.Token);

            Assert.False(answer.Accepted);
            Assert.Equal(LanErrorCodes.RoomBusy, answer.Code);
        }
        finally
        {
            await second.DisposeAsync();
        }

        await firstGuest.DisposeAsync();
        _ = await firstJoin.WaitAsync(timeout.Token);
    }

    [TlsFact]
    public async Task Отпечаток_Хозяина_Проверяется_После_Рукопожатия()
    {
        // G2#2: гость обязан сверить ключ сертификата с отпечатком из объявления комнаты.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 62, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        var room = hostRoom.Value!;
        Assert.NotNull(room.HostFingerprint);
        Assert.Equal(64, room.HostFingerprint!.Length);

        var forged = new RoomInfo(
            room.GameId,
            room.HostAvatarId,
            room.RoomNumber,
            room.BoardSize,
            room.TcpPort,
            room.HostAddress,
            room.ProtocolVersion,
            room.LastSeen,
            new string('0', 64));
        await using var guest = new LanGameClient(options);
        var result = await guest.JoinAsync(forged, avatarId: 1, timeout.Token);

        Assert.False(result.IsSuccess);
    }

    [TlsFact]
    public async Task Ошибка_Отправки_Resume_Не_Оставляет_Мёртвое_Соединение()
    {
        // G6#6: ошибка отправки JoinResult не должна оставлять _connection на мёртвом сокете.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 63, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        var room = hostRoom.Value!;
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        host.GuestConnected += (_, _) => connected.TrySetResult();
        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(room, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);
        await connected.Task.WaitAsync(timeout.Token);

        var tokenField = typeof(LanGameHost).GetField("_sessionToken", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(tokenField);
        var sessionToken = Assert.IsType<string>(tokenField.GetValue(host));
        var method = typeof(LanGameHost).GetMethod("HandleResumeAsync", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);

        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestDisconnected += (_, _) => disconnected.TrySetResult();
        host.Failed += (_, _) => failed.TrySetResult();
        host.GuestReconnected += (_, _) => reconnected.TrySetResult();

        var failingConnection = await CreateLoopbackServerConnectionAsync(options.TimeProvider, timeout.Token);
        await failingConnection.DisposeAsync();
        var resumeTask = (Task<bool>)method.Invoke(host, [
            failingConnection,
            new LanMessage
            {
                Type = LanMessageTypes.Resume,
                ProtocolVersion = options.ProtocolVersion,
                GameId = room.GameId,
                Token = sessionToken,
                AvatarId = 1
            },
            timeout.Token
        ])!;
        var resumed = await resumeTask;

        Assert.False(resumed);
        Assert.False(host.IsConnected);
        Assert.True(disconnected.Task.IsCompleted);
        Assert.True(failed.Task.IsCompleted);
        Assert.False(reconnected.Task.IsCompleted);

        var livePair = await CreateLoopbackPairAsync(options.TimeProvider, timeout.Token);
        try
        {
            var liveResume = (Task<bool>)method.Invoke(host, [
                livePair.Server,
                new LanMessage
                {
                    Type = LanMessageTypes.Resume,
                    ProtocolVersion = options.ProtocolVersion,
                    GameId = room.GameId,
                    Token = sessionToken,
                    AvatarId = 1
                },
                timeout.Token
            ])!;
            Assert.True(await liveResume);
            var answer = await livePair.Client.ReceiveAsync(timeout.Token);
            Assert.True(answer.Accepted);
            Assert.True(reconnected.Task.IsCompleted);
            Assert.True(host.IsConnected);
        }
        finally
        {
            await livePair.Client.DisposeAsync();
            await livePair.Server.DisposeAsync();
        }
    }

    [TlsFact]
    public async Task Resume_С_Чужим_Токеном_Отклоняется()
    {
        // G2#5: сравнение токена сессии не должно принимать неверный ключ.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 65, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        var room = hostRoom.Value!;
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(room, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);

        var connection = await LanTlsConnection.ConnectAsync(
            room.HostAddress, room.TcpPort, options.TimeProvider, timeout.Token, room.HostFingerprint);
        try
        {
            await connection.SendAsync(new LanMessage
            {
                Type = LanMessageTypes.Resume,
                ProtocolVersion = options.ProtocolVersion,
                GameId = room.GameId,
                Token = new string('0', 32),
                AvatarId = 1
            }, timeout.Token);
            var rejected = await connection.ReceiveAsync(timeout.Token);

            Assert.False(rejected.Accepted);
            Assert.Equal(LanErrorCodes.GameNotFound, rejected.Code);
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }

    [TlsFact]
    public async Task Остановка_Хозяина_Дожидается_Фоновых_Циклов()
    {
        // G3#4: после StopAsync циклы приёма и heartbeat завершены и не поднимают событий.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 64, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);
        var room = hostRoom.Value!;
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        host.GuestConnected += (_, _) => connected.TrySetResult();
        await using var guest = new LanGameClient(options);
        var started = await guest.JoinAsync(room, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);
        await connected.Task.WaitAsync(timeout.Token);

        var receiveField = typeof(LanGameHost).GetField("_receiveLoop", BindingFlags.Instance | BindingFlags.NonPublic);
        var monitorField = typeof(LanGameHost).GetField("_monitorLoop", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(receiveField);
        Assert.NotNull(monitorField);
        var receive = Assert.IsAssignableFrom<Task>(receiveField.GetValue(host));
        var monitor = Assert.IsAssignableFrom<Task>(monitorField.GetValue(host));

        await host.StopAsync();

        Assert.True(receive.IsCompleted);
        Assert.True(monitor.IsCompleted);
        await host.DisposeAsync();
    }

    [TlsFact]
    public async Task Гость_После_Нигири_Первым_Ходом_Чёрным_Принят()
    {
        // Регрессия жалобы владельца: после розыгрыша цвета гость становился чёрным,
        // но хозяин на проводе помнил цвет из JoinResult (белый) и отвечал
        // «Ход сделан чужим цветом.», партия прерывалась на первом же ходу.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 71, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);

        var hostConnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var moveRequest = new TaskCompletionSource<GuestMoveRequestEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        host.GuestConnected += (_, _) => hostConnected.TrySetResult();
        host.GuestMoveRequested += (_, args) => moveRequest.TrySetResult(args);

        await using var guest = new LanGameClient(options);
        var failed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        guest.Failed += (_, args) => failed.TrySetResult($"{args.Code}: {args.Message}");
        var started = await guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);
        await hostConnected.Task.WaitAsync(timeout.Token);

        var done = await host.SendColorDrawDoneAsync(StoneColor.White, StoneColor.Black, timeout.Token);
        Assert.True(done.IsSuccess, done.Error);

        var requested = await guest.RequestMoveAsync(Move.Play(new Point(4, 4), StoneColor.Black), moveNumber: 1, timeout.Token);
        Assert.True(requested.IsSuccess, requested.Error);

        var completed = await Task.WhenAny(moveRequest.Task, failed.Task).WaitAsync(timeout.Token);
        if (completed == failed.Task)
        {
            Assert.Fail("Гость получил отказ на свой первый ход: " + await failed.Task);
        }

        var request = await moveRequest.Task;
        Assert.Equal(StoneColor.Black, request.Move.Color);
        Assert.Equal(1, request.MoveNumber);
    }

    [TlsFact]
    public async Task Гость_После_Нигири_Первым_Ходом_Белым_Принят()
    {
        // Обратная раскладка нигири: гость пришёл чёрным, а после розыгрыша играет белыми.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 72, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);

        var hostConnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var moveRequest = new TaskCompletionSource<GuestMoveRequestEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.Black, 5.5, timeout.Token);
        host.GuestConnected += (_, _) => hostConnected.TrySetResult();
        host.GuestMoveRequested += (_, args) => moveRequest.TrySetResult(args);

        await using var guest = new LanGameClient(options);
        var failed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        guest.Failed += (_, args) => failed.TrySetResult($"{args.Code}: {args.Message}");
        var started = await guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);
        await hostConnected.Task.WaitAsync(timeout.Token);

        var done = await host.SendColorDrawDoneAsync(StoneColor.Black, StoneColor.White, timeout.Token);
        Assert.True(done.IsSuccess, done.Error);

        var requested = await guest.RequestMoveAsync(Move.Play(new Point(4, 4), StoneColor.White), moveNumber: 1, timeout.Token);
        Assert.True(requested.IsSuccess, requested.Error);

        var completed = await Task.WhenAny(moveRequest.Task, failed.Task).WaitAsync(timeout.Token);
        if (completed == failed.Task)
        {
            Assert.Fail("Гость получил отказ на свой первый ход: " + await failed.Task);
        }

        var request = await moveRequest.Task;
        Assert.Equal(StoneColor.White, request.Move.Color);
    }

    [TlsFact]
    public async Task Гость_Первым_Ходом_Играет_Своим_Цветом_При_Обоих_Вариантах()
    {
        foreach (var guestColor in new[] { StoneColor.Black, StoneColor.White })
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var options = new MultiplayerOptions { PreferredTcpPort = 0 };
            await using var host = new LanGameHost(options);
            var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 73, boardSize: 9, timeout.Token);
            Assert.True(hostRoom.IsSuccess, hostRoom.Error);

            var hostConnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var moveRequest = new TaskCompletionSource<GuestMoveRequestEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
            host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(guestColor, 5.5, timeout.Token);
            host.GuestConnected += (_, _) => hostConnected.TrySetResult();
            host.GuestMoveRequested += (_, args) => moveRequest.TrySetResult(args);

            await using var guest = new LanGameClient(options);
            var failed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            guest.Failed += (_, args) => failed.TrySetResult($"{args.Code}: {args.Message}");
            var started = await guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
            Assert.True(started.IsSuccess, started.Error);
            await hostConnected.Task.WaitAsync(timeout.Token);

            var requested = await guest.RequestMoveAsync(Move.Play(new Point(4, 4), guestColor), moveNumber: 1, timeout.Token);
            Assert.True(requested.IsSuccess, requested.Error);
            var completed = await Task.WhenAny(moveRequest.Task, failed.Task).WaitAsync(timeout.Token);
            if (completed == failed.Task)
            {
                Assert.Fail($"Гость {guestColor.Name} получил отказ на первый ход: " + await failed.Task);
            }

            var request = await moveRequest.Task;
            Assert.Equal(guestColor, request.Move.Color);
            Assert.Equal(1, request.MoveNumber);
        }
    }

    [TlsFact]
    public async Task После_Нигири_Чужой_Цвет_Первого_Хода_Отклоняется()
    {
        // Строгость проверки сохраняется: после нигири (гость — чёрные) ход белыми
        // отклоняется с понятным кодом и текстом, а до модели партии не доходит.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var options = new MultiplayerOptions { PreferredTcpPort = 0 };
        await using var host = new LanGameHost(options);
        var hostRoom = await host.StartHostingAsync(hostAvatarId: 0, roomNumber: 74, boardSize: 9, timeout.Token);
        Assert.True(hostRoom.IsSuccess, hostRoom.Error);

        var hostConnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var moveRequest = new TaskCompletionSource<GuestMoveRequestEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.GuestJoinRequested += (_, _) => _ = host.AcceptGuestAsync(StoneColor.White, 5.5, timeout.Token);
        host.GuestConnected += (_, _) => hostConnected.TrySetResult();
        host.GuestMoveRequested += (_, args) => moveRequest.TrySetResult(args);

        await using var guest = new LanGameClient(options);
        var failed = new TaskCompletionSource<LanErrorEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        guest.Failed += (_, args) => failed.TrySetResult(args);
        var started = await guest.JoinAsync(hostRoom.Value!, avatarId: 1, timeout.Token);
        Assert.True(started.IsSuccess, started.Error);
        await hostConnected.Task.WaitAsync(timeout.Token);

        var done = await host.SendColorDrawDoneAsync(StoneColor.White, StoneColor.Black, timeout.Token);
        Assert.True(done.IsSuccess, done.Error);

        var requested = await guest.RequestMoveAsync(Move.Play(new Point(4, 4), StoneColor.White), moveNumber: 1, timeout.Token);
        Assert.True(requested.IsSuccess, requested.Error);

        var completed = await Task.WhenAny(moveRequest.Task, failed.Task).WaitAsync(timeout.Token);
        Assert.Same(failed.Task, completed);
        var error = await failed.Task;
        Assert.Equal(LanErrorCodes.ProtocolError, error.Code);
        Assert.Contains("чужим цветом", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(moveRequest.Task.IsCompleted, "чужой ход не должен доходить до модели партии");
    }

    private static async Task<LanTlsConnection> CreateLoopbackServerConnectionAsync(
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            var accept = Task.Run(async () =>
            {
                var tcp = await listener.AcceptTcpClientAsync(cancellationToken);
                return await LanTlsConnection.AcceptAsync(tcp, timeProvider, cancellationToken);
            }, cancellationToken);
            await using var client = await LanTlsConnection.ConnectAsync("127.0.0.1", port, timeProvider, cancellationToken);
            return await accept;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task<(LanTlsConnection Server, LanTlsConnection Client)> CreateLoopbackPairAsync(
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            var accept = Task.Run(async () =>
            {
                var tcp = await listener.AcceptTcpClientAsync(cancellationToken);
                return await LanTlsConnection.AcceptAsync(tcp, timeProvider, cancellationToken);
            }, cancellationToken);
            var client = await LanTlsConnection.ConnectAsync("127.0.0.1", port, timeProvider, cancellationToken);
            var server = await accept;
            return (server, client);
        }
        finally
        {
            listener.Stop();
        }
    }
}

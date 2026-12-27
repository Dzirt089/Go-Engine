using System.Reflection;
using GoEngine.Core;
using GoEngine.Multiplayer;

namespace GoEngine.Tests;

/// <summary>Арбитраж цвета гостя на хозяине без сети: нигири фиксирует цвет для проверки ходов.</summary>
public sealed class LanGameHostColorTests
{
    [Fact]
    public async Task Нигири_Фиксирует_Новый_Цвет_Гостя_Для_Проверки_Первого_Хода()
    {
        // Регрессия жалобы владельца: после нигири гость мог стать чёрным, а проводной
        // хозяин продолжал проверять ходы по цвету из JoinResult (белому) и отклонял
        // первый ход гостя «Ход сделан чужим цветом.», прерывая партию.
        await using var host = new LanGameHost(new MultiplayerOptions { PreferredTcpPort = 0 });
        GuestMoveRequestEventArgs? requested = null;
        host.GuestMoveRequested += (_, args) => requested = args;

        // Без соединения отправка вернёт отказ, но итог нигири обязан зафиксировать цвет
        // гостя до отправки: иначе ход, присланный гостем сразу после получения цветов,
        // успеет прийти раньше, чем хозяин обновит _guestColor.
        _ = await host.SendColorDrawDoneAsync(StoneColor.White, StoneColor.Black, CancellationToken.None);

        InvokeMoveRequest(host, Move.Play(new Point(4, 4), StoneColor.Black), moveNumber: 1);

        Assert.NotNull(requested);
        Assert.Equal(StoneColor.Black, requested!.Move.Color);
        Assert.Equal(1, requested.MoveNumber);
    }

    [Fact]
    public async Task После_Нигири_Чужой_Цвет_Первого_Хода_Отклоняется()
    {
        // Строгость проверки не ослабевает: после нигири (гость — чёрные) ход белыми
        // по-прежнему не доходит до модели партии.
        await using var host = new LanGameHost(new MultiplayerOptions { PreferredTcpPort = 0 });
        GuestMoveRequestEventArgs? requested = null;
        host.GuestMoveRequested += (_, args) => requested = args;

        _ = await host.SendColorDrawDoneAsync(StoneColor.White, StoneColor.Black, CancellationToken.None);

        InvokeMoveRequest(host, Move.Play(new Point(4, 4), StoneColor.White), moveNumber: 1);

        Assert.Null(requested);
    }

    private static void InvokeMoveRequest(LanGameHost host, Move move, int moveNumber)
    {
        var method = typeof(LanGameHost).GetMethod("HandleMoveRequest", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        var message = new LanMessage
        {
            Type = LanMessageTypes.MoveRequest,
            ProtocolVersion = new MultiplayerOptions().ProtocolVersion,
            GameId = "0123456789abcdef0123456789abcdef",
            MoveNumber = moveNumber,
            MoveType = move.Type.Name,
            Color = move.Color.Name,
            X = move.Type == MoveType.Play ? move.Point.X : null,
            Y = move.Type == MoveType.Play ? move.Point.Y : null
        };
        method.Invoke(host, [null, message]);
    }
}

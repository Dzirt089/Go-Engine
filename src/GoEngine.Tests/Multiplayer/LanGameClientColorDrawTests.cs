using System.Reflection;
using GoEngine.Core;
using GoEngine.Multiplayer;

namespace GoEngine.Tests;

/// <summary>Буферизация предложения нигири и запоминание итогового цвета гостя на клиенте.</summary>
public sealed class LanGameClientColorDrawTests
{
    [Fact]
    public void Итог_Нигири_Запоминает_Цвет_Гостя_До_События()
    {
        // Гость обязан помнить тот же цвет, что и хозяин: после нигири клиент
        // переподключается и продолжает партию уже с новым цветом.
        var client = new LanGameClient();
        ColorDrawDoneEventArgs? received = null;
        client.ColorDrawDoneReceived += (_, args) => received = args;

        client.HandleColorDrawDone(new LanMessage
        {
            Type = LanMessageTypes.ColorDrawDone,
            HostColor = StoneColor.White.Name,
            GuestColor = StoneColor.Black.Name
        });

        Assert.Equal(StoneColor.Black, ReadGuestColor(client));
        Assert.Equal(StoneColor.Black, received!.GuestColor);
    }

    [Fact]
    public void Итог_Нигири_С_Одинаковыми_Цветами_Не_Меняет_Цвет_Гостя()
    {
        var client = new LanGameClient();
        client.HandleColorDrawDone(new LanMessage
        {
            Type = LanMessageTypes.ColorDrawDone,
            HostColor = StoneColor.Black.Name,
            GuestColor = StoneColor.Black.Name
        });

        Assert.Equal(StoneColor.White, ReadGuestColor(client));
    }

    private static StoneColor ReadGuestColor(LanGameClient client)
    {
        var field = typeof(LanGameClient).GetField("_guestColor", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);

        return Assert.IsAssignableFrom<StoneColor>(field.GetValue(client));
    }

    [Fact]
    public void Предложение_До_Подписки_Доставляется_Первому_Подписчику()
    {
        var client = new LanGameClient();
        ColorDrawOfferEventArgs? received = null;
        client.DispatchColorDrawOffer(new ColorDrawOfferEventArgs("commitment-1", 15_000));

        client.ColorDrawOfferReceived += (_, args) => received = args;

        Assert.NotNull(received);
        Assert.Equal("commitment-1", received!.Commitment);
        Assert.Equal(15_000, received.TimeoutMs);
    }

    [Fact]
    public void Предложения_После_Подписки_Идут_Без_Дублей()
    {
        var client = new LanGameClient();
        var offers = new List<ColorDrawOfferEventArgs>();
        client.ColorDrawOfferReceived += (_, args) => offers.Add(args);

        client.DispatchColorDrawOffer(new ColorDrawOfferEventArgs("a", 1));
        client.DispatchColorDrawOffer(new ColorDrawOfferEventArgs("b", 2));

        Assert.Equal(2, offers.Count);
        Assert.Equal(["a", "b"], offers.Select(offer => offer.Commitment));
    }
}

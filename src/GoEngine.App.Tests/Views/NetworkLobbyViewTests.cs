using Avalonia.Automation;
using Avalonia.Controls;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Multiplayer;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.App.Tests;

/// <summary>Тесты экрана сетевого лобби: разметка загружается и показывает выбор аватара.</summary>
public sealed class NetworkLobbyViewTests
{
    [Fact]
    public async Task Лобби_Загружается_И_Показывает_Выбор_Аватара()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(TestViewModel.Seed),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });

        var view = new NetworkLobbyView(lobby);

        Assert.NotNull(view.FindControl<ComboBox>("AvatarBox"));
        Assert.NotNull(view.FindControl<Button>("CreateButton"));
    }

    [Theory]
    [InlineData("AvatarBox", "Твой зверь")]
    [InlineData("BoardBox", "Размер доски")]
    [InlineData("ManualAddressBox", "Адрес комнаты")]
    [InlineData("ManualPortBox", "Порт комнаты")]
    [InlineData("ManualCodeBox", "Код комнаты")]
    public async Task Поле_Лобби_Имеет_Доступное_Имя(string controlName, string expectedName)
    {
        // G1#5: у полей был только Watermark — диктор не называл ни адреса, ни порта, ни кода,
        // и ручное подключение без зрения было недоступно.
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(TestViewModel.Seed),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });

        var view = new NetworkLobbyView(lobby);

        Assert.Equal(expectedName, AutomationProperties.GetName(view.FindControl<Control>(controlName)!));
    }

    [Fact]
    public async Task Ошибка_И_Статус_Лобби_Объявляются_Диктору()
    {
        // G1#4: смена статуса и ошибки лобби должна объявляться экранным диктором.
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(TestViewModel.Seed),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });

        var view = new NetworkLobbyView(lobby);

        Assert.NotEqual(
            AutomationLiveSetting.Off,
            AutomationProperties.GetLiveSetting(view.FindControl<TextBlock>("StatusText")!));
        Assert.NotEqual(
            AutomationLiveSetting.Off,
            AutomationProperties.GetLiveSetting(view.FindControl<TextBlock>("ErrorText")!));
    }
}

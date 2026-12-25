using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoEngine.Multiplayer;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.App.Tests;

/// <summary>Тесты экрана сетевого лобби по макету network: шапка, две карточки, чипы, сегменты и заявка гостя.</summary>
public sealed class NetworkLobbyViewTests
{
    /// <summary>Порядок зверей-чипов по макету network.</summary>
    private static readonly string[] AvatarNames =
        ["Лисица", "Енот", "Волк", "Заяц", "Сова", "Барс", "Медведь", "Выдра"];

    [Fact]
    public async Task Лобби_Загружается_И_Показывает_Выбор_Зверя()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);

        var view = new NetworkLobbyView(lobby);

        Assert.NotNull(view.FindControl<WrapPanel>("AvatarChips"));
        Assert.NotNull(view.FindControl<Button>("CreateButton"));
    }

    [Fact]
    public async Task Шапка_Показывает_Возврат_Заголовок_И_Переключатель_Скина()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);

        var view = new NetworkLobbyView(lobby);
        var bar = view.FindControl<Border>("NetworkTopBar")!;
        var back = view.FindControl<Button>("NetworkBackButton")!;
        var title = view.FindControl<TextBlock>("NetworkShellTitle")!;
        var cedar = view.FindControl<Button>("SkinCedarButton")!;
        var obsidian = view.FindControl<Button>("SkinObsidianButton")!;

        Assert.Contains("network-topbar", bar.Classes);
        Assert.Contains("app-icon-btn", back.Classes);
        Assert.Equal("Назад", AutomationProperties.GetName(back));
        Assert.Equal("Партия с другом", title.Text);
        Assert.Equal("Тёплый кедр", AutomationProperties.GetName(cedar));
        Assert.Equal("Обсидиан и нефрит", AutomationProperties.GetName(obsidian));
    }

    [Fact]
    public async Task Кнопка_Назад_В_Шапке_Лобби_Поднимает_Событие()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);
        var view = new NetworkLobbyView(lobby);
        var requested = false;
        view.BackRequested += (_, _) => requested = true;

        Click(view.FindControl<Button>("NetworkBackButton")!);

        Assert.True(requested);
    }

    [Fact]
    public async Task Клик_По_Кедру_Просит_Светлую_Тему()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);
        var view = new NetworkLobbyView(lobby);
        ThemeChoice? reported = null;
        view.ThemeRequested += (_, choice) => reported = choice;

        Click(view.FindControl<Button>("SkinCedarButton")!);

        Assert.Equal(ThemeChoice.Light, reported);
    }

    [Fact]
    public async Task Клик_По_Обсидиану_Просит_Тёмную_Тему()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);
        var view = new NetworkLobbyView(lobby);
        ThemeChoice? reported = null;
        view.ThemeRequested += (_, choice) => reported = choice;

        Click(view.FindControl<Button>("SkinObsidianButton")!);

        Assert.Equal(ThemeChoice.Dark, reported);
    }

    [Fact]
    public async Task Тёмная_Тема_Отмечает_Обсидиан_В_Шапке_Лобби()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);
        var view = new NetworkLobbyView(lobby);

        view.SetTheme(ThemeChoice.Dark);

        Assert.Contains("active", view.FindControl<Button>("SkinObsidianButton")!.Classes);
        Assert.DoesNotContain("active", view.FindControl<Button>("SkinCedarButton")!.Classes);
    }

    [Theory]
    [InlineData("AvatarChips", "Твой зверь")]
    [InlineData("BoardSizeSegments", "Размер доски")]
    [InlineData("ManualAddressBox", "Адрес комнаты")]
    [InlineData("ManualPortBox", "Порт комнаты")]
    [InlineData("ManualCodeBox", "Код комнаты")]
    public async Task Поле_Лобби_Имеет_Доступное_Имя(string controlName, string expectedName)
    {
        // G1#5: у полей был только Watermark — диктор не называл ни адреса, ни порта, ни кода,
        // и ручное подключение без зрения было недоступно.
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);

        var view = new NetworkLobbyView(lobby);

        Assert.Equal(expectedName, AutomationProperties.GetName(view.FindControl<Control>(controlName)!));
    }

    [Fact]
    public async Task Ошибка_И_Статус_Лобби_Объявляются_Диктору()
    {
        // G1#4: смена статуса и ошибки лобби должна объявляться экранным диктором.
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);

        var view = new NetworkLobbyView(lobby);

        Assert.NotEqual(
            AutomationLiveSetting.Off,
            AutomationProperties.GetLiveSetting(view.FindControl<TextBlock>("StatusText")!));
        Assert.NotEqual(
            AutomationLiveSetting.Off,
            AutomationProperties.GetLiveSetting(view.FindControl<TextBlock>("ErrorText")!));
    }

    [Fact]
    public async Task Лобби_Показывает_Две_Карточки_С_Заголовками_Макета()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);

        var view = new NetworkLobbyView(lobby);
        var create = view.FindControl<Border>("CreateCard")!;
        var rooms = view.FindControl<Border>("RoomsCard")!;

        Assert.Contains("app-card", create.Classes);
        Assert.Contains("app-card", rooms.Classes);
        Assert.Equal(460, create.MaxWidth);
        Assert.Equal(460, rooms.MaxWidth);
        Assert.Equal("Создать комнату", view.FindControl<TextBlock>("CreateTitleText")!.Text);
        Assert.Equal("Комнаты рядом", view.FindControl<TextBlock>("RoomsTitleText")!.Text);
        Assert.Equal("СЕТЕВАЯ ИГРА", view.FindControl<TextBlock>("CreateEyebrowText")!.Text);
        Assert.Contains("app-eyebrow", view.FindControl<TextBlock>("CreateEyebrowText")!.Classes);
        Assert.Equal("РЯДОМ", view.FindControl<TextBlock>("RoomsEyebrowText")!.Text);
        Assert.Contains("app-eyebrow", view.FindControl<TextBlock>("RoomsEyebrowText")!.Classes);
    }

    [Fact]
    public async Task Подсказки_Карточек_Приходят_Из_Модели()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);

        var view = new NetworkLobbyView(lobby);

        Assert.Equal(
            "Выбери зверя. Потом создай комнату или подключись к другу.",
            view.FindControl<TextBlock>("CreateHintText")!.Text);
        Assert.Equal(
            "Устройства в этой сети, где уже ждут соперника.",
            view.FindControl<TextBlock>("RoomsHintText")!.Text);
    }

    [Fact]
    public async Task Лобби_Показывает_Восемь_Чипов_С_Новыми_Именами()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);

        var view = new NetworkLobbyView(lobby);
        var chips = view.FindControl<WrapPanel>("AvatarChips")!.Children.OfType<Button>().ToArray();

        Assert.Equal(8, chips.Length);
        Assert.Equal(AvatarNames, chips.Select(ButtonText).ToArray());
        Assert.All(chips, chip => Assert.Contains("app-chip", chip.Classes));
    }

    [Fact]
    public async Task Выбор_Чипа_Меняет_Выбранного_Зверя()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);
        var view = new NetworkLobbyView(lobby);
        var chips = view.FindControl<WrapPanel>("AvatarChips")!.Children.OfType<Button>().ToArray();
        var chosen = (lobby.SelectedAvatarId + 1) % NetworkAvatars.All.Count;

        Click(chips[chosen]);

        Assert.Equal(chosen, lobby.SelectedAvatarId);
        Assert.Contains("selected", chips[chosen].Classes);
        Assert.All(
            chips.Where((_, index) => index != chosen),
            chip => Assert.DoesNotContain("selected", chip.Classes));
        Assert.Equal(NetworkAvatars.All[chosen].Name, view.FindControl<TextBlock>("SelectedAvatarText")!.Text);
    }

    [Fact]
    public async Task Лобби_Показывает_Три_Сегмента_Размера_Доски()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);

        var view = new NetworkLobbyView(lobby);
        var segments = view.FindControl<Border>("BoardSizeSegments")!;
        var size9 = view.FindControl<Button>("Size9Button")!;
        var size13 = view.FindControl<Button>("Size13Button")!;
        var size19 = view.FindControl<Button>("Size19Button")!;

        Assert.Contains("app-segmented", segments.Classes);
        Assert.Equal("9×9", ButtonText(size9));
        Assert.Equal("13×13", ButtonText(size13));
        Assert.Equal("19×19", ButtonText(size19));
        Assert.All(new[] { size9, size13, size19 }, button => Assert.Contains("app-seg-btn", button.Classes));
    }

    [Fact]
    public async Task Клик_По_Сегменту_Меняет_Размер_Доски()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);
        var view = new NetworkLobbyView(lobby);
        var size13 = view.FindControl<Button>("Size13Button")!;

        Click(size13);

        Assert.Equal(13, lobby.SelectedBoardSize);
        Assert.Contains("selected", size13.Classes);
        Assert.Equal("13×13", view.FindControl<TextBlock>("BoardSizeValueText")!.Text);
    }

    [Fact]
    public async Task Подпись_Ручного_Адреса_Приходит_Из_Модели_Без_Старой_Формулировки()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(TestViewModel.Seed),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0, PreferredTcpPort = 0 });
        await lobby.CreateRoomAsync();
        Assert.True(lobby.IsHosting, lobby.ErrorText);

        var view = new NetworkLobbyView(lobby);
        var text = view.FindControl<TextBlock>("ManualHostText")!;

        Assert.Equal(lobby.ManualHostText, text.Text);
        Assert.StartsWith("Адрес для ручного подключения: ", text.Text ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain("Для взрослых", text.Text ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Зазор_Между_Кнопками_Скина_И_Сегментами_Не_Меньше_8()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);

        var view = new NetworkLobbyView(lobby);

        Assert.True(view.FindControl<StackPanel>("SkinSwitchButtons")!.Spacing >= 8);
        Assert.True(view.FindControl<Grid>("BoardSizeGrid")!.ColumnSpacing >= 8);
        Assert.True(view.FindControl<StackPanel>("ManualPanel")!.Margin.Top >= 8);
    }

    [Fact]
    public async Task После_Создания_Комнаты_Показан_Код_KEDR()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateHostingLobby(game, time, roomNumber: 42);
        var view = new NetworkLobbyView(lobby);

        Click(view.FindControl<Button>("CreateButton")!);

        Assert.True(lobby.IsHosting, lobby.ErrorText);
        Assert.True(view.FindControl<Border>("HostingPanel")!.IsVisible);
        Assert.Equal("KEDR-42", view.FindControl<TextBlock>("HostingText")!.Text);
        Assert.Equal("Комната создана · код", view.FindControl<TextBlock>("HostingCaptionText")!.Text);
    }

    [Fact]
    public async Task Панель_Запроса_Гостя_Показывает_Текст_И_Кнопки_Макета()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateHostingLobby(game, time);
        var view = new NetworkLobbyView(lobby);

        lobby.OnGuestJoinRequested(null, new GuestJoinRequestEventArgs(1, "127.0.0.1"));

        var panel = view.FindControl<Border>("JoinRequestPanel")!;
        var accept = view.FindControl<Button>("AcceptGuestButton")!;
        var reject = view.FindControl<Button>("RejectGuestButton")!;

        Assert.True(panel.IsVisible);
        Assert.Equal("Енот просится в комнату", view.FindControl<TextBlock>("GuestRequestText")!.Text);
        Assert.Equal("Е", view.FindControl<TextBlock>("GuestAvatarText")!.Text);
        Assert.Equal("Пустить", ButtonText(accept));
        Assert.Contains("app-primary", accept.Classes);
        Assert.Equal("Не сейчас", ButtonText(reject));
        Assert.Contains("app-ghost", reject.Classes);
    }

    [Fact]
    public async Task Пустое_Состояние_Показывает_Текст_Макета()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);

        var view = new NetworkLobbyView(lobby);
        var empty = view.FindControl<TextBlock>("EmptyRoomsText")!;

        Assert.True(empty.IsVisible);
        Assert.Equal("Никого рядом? Создай комнату слева — её увидят в этой сети.", empty.Text);
    }

    [Fact]
    public async Task Ссылка_Подключиться_По_Адресу_Раскрывает_Поля_Ручного_Адреса()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);
        var view = new NetworkLobbyView(lobby);
        var toggle = view.FindControl<Button>("ManualToggleButton")!;
        var panel = view.FindControl<StackPanel>("ManualPanel")!;

        Assert.Equal("Подключиться по адресу", ButtonText(toggle));
        Assert.False(panel.IsVisible);

        Click(toggle);

        Assert.True(panel.IsVisible);
    }

    [Fact]
    public async Task На_Широком_Экране_Две_Карточки_Стоят_Рядом()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);
        var view = new NetworkLobbyView(lobby);

        view.ApplyLayout(1280);

        var body = view.FindControl<Grid>("NetworkBody")!;
        Assert.False(view.IsCompactLayout);
        Assert.Equal(2, body.ColumnDefinitions.Count);
        Assert.Single(body.RowDefinitions);
        Assert.Equal(0, Grid.GetColumn(view.FindControl<Border>("CreateCard")!));
        Assert.Equal(1, Grid.GetColumn(view.FindControl<Border>("RoomsCard")!));
        Assert.DoesNotContain("compact", view.FindControl<Border>("NetworkTopBar")!.Classes);
        Assert.DoesNotContain("compact", view.FindControl<TextBlock>("CreateTitleText")!.Classes);
    }

    [Fact]
    public async Task На_Телефоне_Карточки_Встают_В_Столбец_И_Заголовки_Компактные()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(AppSettings.Default, new Random(TestViewModel.Seed), time: time);
        await using var lobby = CreateLobby(game, time);
        var view = new NetworkLobbyView(lobby);

        view.ApplyLayout(390);

        var body = view.FindControl<Grid>("NetworkBody")!;
        Assert.True(view.IsCompactLayout);
        Assert.Single(body.ColumnDefinitions);
        Assert.Equal(2, body.RowDefinitions.Count);
        Assert.Equal(0, Grid.GetRow(view.FindControl<Border>("CreateCard")!));
        Assert.Equal(1, Grid.GetRow(view.FindControl<Border>("RoomsCard")!));
        Assert.Contains("compact", view.FindControl<Border>("NetworkTopBar")!.Classes);
        Assert.Contains("compact", view.FindControl<TextBlock>("CreateTitleText")!.Classes);
        Assert.Contains("compact", view.FindControl<Border>("BoardSizeSegments")!.Classes);
        Assert.Equal(HorizontalAlignment.Stretch, body.HorizontalAlignment);
    }

    /// <summary>Собирает модель лобби без живого наблюдателя комнат.</summary>
    /// <param name="game">Модель партии.</param>
    /// <param name="time">Часы лобби.</param>
    /// <returns>Модель лобби.</returns>
    private static NetworkLobbyViewModel CreateLobby(MainViewModel game, FakeTimeProvider time) =>
        new(
            game,
            new Random(TestViewModel.Seed),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });

    /// <summary>Собирает модель лобби с подменённым запуском комнаты.</summary>
    /// <param name="game">Модель партии.</param>
    /// <param name="time">Часы лобби.</param>
    /// <param name="roomNumber">Номер создаваемой комнаты.</param>
    /// <returns>Модель лобби, создающая комнату с заданным номером.</returns>
    private static NetworkLobbyViewModel CreateHostingLobby(
        MainViewModel game,
        FakeTimeProvider time,
        int roomNumber = 42) =>
        new(
            game,
            new Random(TestViewModel.Seed),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0, PreferredTcpPort = 0 },
            (_, avatarId, _, boardSize, _) => Task.FromResult(Result<RoomInfo>.Ok(new RoomInfo(
                "0123456789abcdef",
                avatarId,
                roomNumber,
                boardSize,
                47810,
                "127.0.0.1",
                2,
                time.GetUtcNow(),
                new string('a', 64)))));

    /// <summary>Видимая подпись кнопки: строка содержимого или текст вложенных надписей.</summary>
    /// <param name="button">Кнопка разметки.</param>
    /// <returns>Текст подписи.</returns>
    private static string ButtonText(Button button) =>
        button.Content as string
        ?? string.Join(" ", button.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text));

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}

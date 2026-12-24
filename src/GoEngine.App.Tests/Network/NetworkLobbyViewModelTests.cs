using System.Reflection;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Multiplayer;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.App.Tests;

/// <summary>Тесты лобби: запуск поиска комнат и корректное закрытие.</summary>
public sealed class NetworkLobbyViewModelTests
{
    [Fact]
    public async Task Лобби_Запускает_Поиск_И_Закрывается()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(
            AppSettings.Default,
            new Random(7),
            time: time,
            networkOptions: new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(TestViewModel.Seed),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lobby.Closed += (_, _) => closed.TrySetResult();

        await lobby.ActivateAsync();
        await lobby.CancelAsync();

        await closed.Task.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Снятая_Заявка_Гостя_Скрывает_Карточку()
    {
        // R-007: гость закрыл соединение или истёк срок — карточка «хочет играть» убирается.
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(
            AppSettings.Default,
            new Random(7),
            time: time,
            networkOptions: new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(TestViewModel.Seed),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0, PreferredTcpPort = 0 });
        await lobby.ActivateAsync();
        await lobby.CreateRoomAsync();
        Assert.True(lobby.IsHosting);

        lobby.OnGuestJoinCancelled(null, EventArgs.Empty);

        Assert.False(lobby.IsJoinRequestVisible);
        Assert.Contains("закрыл", lobby.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void Розыгрыш_Цвета_Называет_Роли_Без_Имён_Зверей()
    {
        // R-010: звери у обоих могут совпасть (например, оба выбрали «Лису»), поэтому роли и цвета названы явно.
        var text = NetworkLobbyViewModel.ColorDrawLabel(StoneColor.Black, StoneColor.White);

        Assert.Contains("Ты — чёрные", text, StringComparison.Ordinal);
        Assert.Contains("соперник — белые", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Лиса", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Заявка_Гостя_Называет_Роль_Соперника()
    {
        var guest = NetworkAvatars.All[0];

        var text = NetworkLobbyViewModel.GuestRequestLabel(guest);

        Assert.StartsWith("Соперник", text, StringComparison.Ordinal);
        Assert.Contains(guest.Name, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task По_Умолчанию_Зверь_Выбирается_Случайно()
    {
        // R-013: раньше все открывали лобби «Лисой»; теперь зверь выбирается случайно.
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(
            AppSettings.Default,
            new Random(7),
            time: time,
            networkOptions: new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        var random = new Random(20261111);
        var ids = new HashSet<int>();

        for (var i = 0; i < 20; i++)
        {
            await using var lobby = new NetworkLobbyViewModel(
                game,
                random,
                new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
            ids.Add(lobby.SelectedAvatarId);
        }

        Assert.True(ids.Count > 1, "зверь по умолчанию всегда один и тот же — выбор не случайный");
        Assert.Contains(ids, id => id != 0);
        Assert.All(ids, id => Assert.InRange(id, 0, NetworkAvatars.All.Count - 1));
    }

    [Fact]
    public async Task Выбор_Зверя_Ограничен_Числом_Аватаров()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(
            AppSettings.Default,
            new Random(7),
            time: time,
            networkOptions: new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(20261111),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        var last = NetworkAvatars.All.Count - 1;

        lobby.SelectedAvatarId = last;
        Assert.Equal(last, lobby.SelectedAvatarId);

        lobby.SelectedAvatarId = NetworkAvatars.All.Count;
        Assert.Equal(last, lobby.SelectedAvatarId);

        lobby.SelectedAvatarId = -1;
        Assert.Equal(last, lobby.SelectedAvatarId);
    }

    [Fact]
    public async Task Номер_Комнаты_Берётся_Из_Переданного_Генератора()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(
            AppSettings.Default,
            new Random(7),
            time: time,
            networkOptions: new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        const int seed = 20261223;
        var expected = new Random(seed);
        _ = expected.Next(NetworkAvatars.All.Count);
        var roomNumber = expected.Next(1, 1000);
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(seed),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0, PreferredTcpPort = 0 });

        await lobby.CreateRoomAsync();

        Assert.True(lobby.IsHosting, lobby.ErrorText);
        Assert.Equal($"Комната №{roomNumber}", lobby.HostRoomText);
    }

    [Fact]
    public async Task Ручное_Подключение_Берёт_Время_Из_Часов_Лобби()
    {
        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var time = new FakeTimeProvider(now);
        using var game = new MainViewModel(
            AppSettings.Default,
            new Random(7),
            time: time,
            networkOptions: new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(20261111),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });

        var room = lobby.CreateManualRoom("192.168.1.2", 47810, "abc");

        Assert.Equal(now, room.LastSeen);
    }

    [Fact]
    public async Task Закрытие_Лобби_Во_Время_Создания_Комнаты_Освобождает_Хозяина()
    {
        // G1#3: продолжение CreateRoomAsync после закрытия лобби не должно публиковать
        // «комнату-призрак» и оставлять слушатель/анонсер живыми.
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(
            AppSettings.Default,
            new Random(7),
            time: time,
            networkOptions: new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<Result<RoomInfo>>(TaskCreationOptions.RunContinuationsAsynchronously);
        LanGameHost? createdHost = null;
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(TestViewModel.Seed),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0, PreferredTcpPort = 0 },
            (host, _, _, _, _) =>
            {
                createdHost = host;
                entered.TrySetResult();
                return release.Task;
            });

        var create = lobby.CreateRoomAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await lobby.CancelAsync();
        var room = new RoomInfo(
            "042317",
            0,
            1,
            9,
            47810,
            "127.0.0.1",
            2,
            time.GetUtcNow(),
            new string('a', 64));
        release.TrySetResult(Result<RoomInfo>.Ok(room));
        await create.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.False(lobby.IsHosting);
        Assert.Null(lobby.HostAddress);
        Assert.NotNull(createdHost);
        var disposedField = typeof(LanGameHost).GetField("_disposed", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(disposedField);
        Assert.True(Assert.IsType<bool>(disposedField.GetValue(createdHost)));
    }

    [Fact]
    public async Task Закрытие_Лобби_Дожидается_Освобождения_Наблюдателя()
    {
        // G3#5: StopWatcher больше не fire-and-forget — циклы наблюдателя завершены к закрытию.
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(
            AppSettings.Default,
            new Random(7),
            time: time,
            networkOptions: new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(TestViewModel.Seed),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        await lobby.ActivateAsync();
        var watcherField = typeof(NetworkLobbyViewModel).GetField("_watcher", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(watcherField);
        var watcher = Assert.IsType<RoomWatcher>(watcherField.GetValue(lobby));
        var receiveField = typeof(RoomWatcher).GetField("_receiveLoop", BindingFlags.Instance | BindingFlags.NonPublic);
        var expiryField = typeof(RoomWatcher).GetField("_expiryLoop", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(receiveField);
        Assert.NotNull(expiryField);
        var receive = Assert.IsAssignableFrom<Task>(receiveField.GetValue(watcher));
        var expiry = Assert.IsAssignableFrom<Task>(expiryField.GetValue(watcher));

        await lobby.CancelAsync();

        Assert.True(receive.IsCompleted);
        Assert.True(expiry.IsCompleted);
    }

    [Fact]
    public void Сетевые_Строки_Очищаются_От_Управляющих_Символов()
    {
        // G2#11: peer не должен вставлять переводы строк и управляющие символы в лог/экран.
        var sanitized = NetworkText.Sanitize("Ошибка\r\nПодделка\u0007");

        Assert.DoesNotContain('\r', sanitized);
        Assert.DoesNotContain('\n', sanitized);
        Assert.DoesNotContain('\u0007', sanitized);
        Assert.Contains("Подделка", sanitized, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ручной_Выбор_Зверя_Сохраняется()
    {
        var time = new FakeTimeProvider();
        using var game = new MainViewModel(
            AppSettings.Default,
            new Random(7),
            time: time,
            networkOptions: new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });
        await using var lobby = new NetworkLobbyViewModel(
            game,
            new Random(20261111),
            new MultiplayerOptions { TimeProvider = time, DiscoveryPort = 0 });

        var chosen = (lobby.SelectedAvatarId + 3) % NetworkAvatars.All.Count;
        lobby.SelectedAvatarId = chosen;

        Assert.Equal(chosen, lobby.SelectedAvatarId);

        var other = (chosen + 1) % NetworkAvatars.All.Count;
        lobby.SelectedAvatarId = other;

        Assert.Equal(other, lobby.SelectedAvatarId);
    }
}

using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using GoEngine.App.Services.Logging;
using GoEngine.Core;
using GoEngine.Multiplayer;

namespace GoEngine.App.ViewModels;

/// <summary>Один зверь-аватар для выбора ребёнком.</summary>
public sealed class AvatarChoice
{
    /// <summary>Создаёт вариант аватара.</summary>
    /// <param name="id">Номер аватара.</param>
    /// <param name="name">Короткое имя.</param>
    /// <param name="glyph">Крупный значок для карточки.</param>
    public AvatarChoice(int id, string name, string glyph)
    {
        Id = id;
        Name = name;
        Glyph = glyph;
    }

    /// <summary>Номер аватара.</summary>
    public int Id { get; }

    /// <summary>Короткое имя, например «Лисица».</summary>
    public string Name { get; }

    /// <summary>Крупный значок для карточки.</summary>
    public string Glyph { get; }

    /// <summary>Первая буква имени — круглая метка гостя в панели заявки.</summary>
    /// <remarks>Макет network показывает в круге заявки одну букву имени зверя.</remarks>
    public string Initial => Name.Length > 0 ? Name[..1] : string.Empty;

    /// <summary>Две первые буквы имени — круглая метка зверя в строке комнаты.</summary>
    /// <remarks>Макет network показывает в круге строки комнаты две буквы: «Ба», «Со», «Вы», «За».</remarks>
    public string Initials => Name.Length > 1 ? Name[..2] : Name;

    /// <inheritdoc />
    public override string ToString() => $"{Glyph} {Name}";
}

/// <summary>Карточка найденной комнаты.</summary>
public sealed class RoomCard
{
    internal RoomCard(RoomInfo room, AvatarChoice host)
    {
        Room = room;
        Host = host;
    }

    /// <summary>Данные комнаты для подключения.</summary>
    public RoomInfo Room { get; }

    /// <summary>Аватар хозяина.</summary>
    public AvatarChoice Host { get; }

    /// <summary>Две буквы аватара хозяина для круглой метки строки комнаты.</summary>
    public string HostInitials => Host.Initials;

    /// <summary>Подпись комнаты: зверь хозяина и размер доски, как в макете «Барс · 9×9».</summary>
    public string Title => $"{Host.Name} · {Room.BoardSize}×{Room.BoardSize}";

    /// <summary>Состояние комнаты: место для гостя свободно.</summary>
    /// <remarks>
    /// Объявление комнаты в сети не несёт числа игроков: хозяин ждёт одного соперника, поэтому
    /// найденная комната всегда показывает «свободно · 1/2». Строка вынесена в модель, чтобы
    /// разметка не собирала текст сама.
    /// </remarks>
    public string StatusText => "свободно · 1/2";

    /// <inheritdoc />
    public override string ToString() => $"{Title} · {StatusText}";
}

/// <summary>Лобби сетевой игры: список комнат, создание комнаты и подключение.</summary>
/// <remarks>
/// Модель не рисует и не знает Avalonia: она ведёт обнаружение комнат и сетевые сессии,
/// а после успешного подключения передаёт их <see cref="MainViewModel"/>. События сети
/// приходят с фоновых потоков; для интерфейса они перекладываются в захваченный контекст.
/// </remarks>
public sealed class NetworkLobbyViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private static readonly Microsoft.Extensions.Logging.ILogger Log = AppLog.For<NetworkLobbyViewModel>();
    private readonly MainViewModel _game;
    private readonly MultiplayerOptions _options;
    private readonly Random _random;
    private readonly Action<Action>? _dispatch;
    private readonly Func<LanGameHost, int, int, int, CancellationToken, Task<Result<RoomInfo>>>? _startHostingAsync;
    private readonly Func<MultiplayerOptions, LanGameClient>? _createClient;
    private List<RoomCard> _rooms = [];
    private IReadOnlyList<RoomCard> _roomsView = [];
    private RoomWatcher? _watcher;
    private LanGameHost? _host;
    private LanGameClient? _client;
    private CancellationTokenSource? _lifetime;
    private bool _hosting;
    private bool _busy;
    private bool _joinRequestVisible;
    private bool _closed;
    private int _selectedAvatarId;
    private int _selectedBoardSize = 9;
    private int _guestAvatarId;
    private string _status = "Ищем комнаты рядом…";
    private string? _error;
    private string _hostRoomText = string.Empty;
    private string _guestRequestText = string.Empty;
    private string _guestAvatarText = string.Empty;
    private StoneColor _hostColor = StoneColor.Black;
    private StoneColor _guestColor = StoneColor.White;
    private string? _colorDrawText;

    /// <summary>Создаёт лобби для модели партии.</summary>
    /// <param name="game">Модель партии, которой после подключения передаются сессии.</param>
    /// <param name="random">Источник случайности для зверя по умолчанию и номера комнаты.</param>
    /// <param name="options">Настройки сети; <c>null</c> — значения по умолчанию.</param>
    /// <remarks>
    /// Зверь по умолчанию выбирается случайно при каждом открытии лобби: раньше все заходили
    /// «Лисой», и в комнате встречались два одинаковых аватара. Ручной выбор игрока
    /// по-прежнему главнее и сохраняется, пока лобби открыто. Генератор приходит снаружи:
    /// скрытого общего генератора у лобби нет, поэтому выбор детерминирован в проверках.
    /// </remarks>
    public NetworkLobbyViewModel(MainViewModel game, Random random, MultiplayerOptions? options = null)
        : this(game, random, options, startHostingAsync: null)
    {
    }

    /// <summary>Создаёт лобби с подменяемым запуском комнаты для проверки гонки закрытия.</summary>
    /// <param name="game">Модель партии.</param>
    /// <param name="random">Источник случайности.</param>
    /// <param name="options">Настройки сети.</param>
    /// <param name="startHostingAsync">Подмена <see cref="LanGameHost.StartHostingAsync"/> в тестах.</param>
    /// <param name="createClient">Подмена создания гостевого клиента в тестах; <c>null</c> — обычный <see cref="LanGameClient"/>.</param>
    internal NetworkLobbyViewModel(
        MainViewModel game,
        Random random,
        MultiplayerOptions? options,
        Func<LanGameHost, int, int, int, CancellationToken, Task<Result<RoomInfo>>>? startHostingAsync,
        Func<MultiplayerOptions, LanGameClient>? createClient = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(random);
        _game = game;
        _options = options ?? new MultiplayerOptions();
        _random = random;
        _startHostingAsync = startHostingAsync;
        _createClient = createClient;

        // Новое открытие лобби — новый зверь; дальше его можно сменить вручную.
        _selectedAvatarId = NetworkAvatars.All[_random.Next(NetworkAvatars.All.Count)].Id;

        _dispatch = SynchronizationContext.Current is { } context
            ? action => context.Post(static state => ((Action)state!)(), action)
            : null;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Лобби закрыто: игра началась или игрок вышел.</summary>
    public event EventHandler? Closed;

    /// <summary>Доступные аватары.</summary>
    public IReadOnlyList<AvatarChoice> Avatars => NetworkAvatars.All;

    /// <summary>Подсказка карточки «Создать комнату» из макета.</summary>
    public string CreateHintText => "Выбери зверя. Потом создай комнату или подключись к другу.";

    /// <summary>Подсказка карточки «Комнаты рядом» из макета.</summary>
    public string RoomsHintText => "Устройства в этой сети, где уже ждут соперника.";

    /// <summary>Пустое состояние списка комнат из макета.</summary>
    public string EmptyRoomsText => "Никого рядом? Создай комнату слева — её увидят в этой сети.";

    /// <summary>Подпись созданной комнаты над кодом «KEDR-42».</summary>
    public string HostRoomCaption => "Комната создана · код";

    /// <summary>Найденные комнаты.</summary>
    public IReadOnlyList<RoomCard> Rooms => _roomsView;

    /// <summary>Номер выбранного аватара.</summary>
    public int SelectedAvatarId
    {
        get => _selectedAvatarId;
        set
        {
            if (value < 0 || value >= NetworkAvatars.All.Count || value == _selectedAvatarId)
            {
                return;
            }

            _selectedAvatarId = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedAvatarName));
        }
    }

    /// <summary>Имя выбранного зверя для подписи «Твой зверь».</summary>
    public string SelectedAvatarName => NetworkAvatars.All[SelectedAvatarId].Name;

    /// <summary>Размер доски для новой комнаты: 9, 13 или 19.</summary>
    public int SelectedBoardSize
    {
        get => _selectedBoardSize;
        set
        {
            if (value is not (9 or 13 or 19) || value == _selectedBoardSize)
            {
                return;
            }

            _selectedBoardSize = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedBoardSizeText));
        }
    }

    /// <summary>Подпись выбранного размера доски, например «9×9».</summary>
    public string SelectedBoardSizeText => $"{SelectedBoardSize}×{SelectedBoardSize}";

    /// <summary>Хозяин создал комнату и ждёт гостя.</summary>
    public bool IsHosting => _hosting;

    /// <summary>Идёт подключение или ожидание ответа.</summary>
    public bool IsBusy => _busy;

    /// <summary>Показывать запрос гостя «Пустить / Не сейчас».</summary>
    public bool IsJoinRequestVisible => _joinRequestVisible;

    /// <summary>Текст состояния.</summary>
    public string StatusText => _status;

    /// <summary>Текст ошибки или <c>null</c>.</summary>
    public string? ErrorText => _error;

    /// <summary>Код созданной комнаты вида «KEDR-42».</summary>
    public string HostRoomText => _hostRoomText;

    /// <summary>Кто просится в комнату, например «Енот просится в комнату».</summary>
    public string GuestRequestText => _guestRequestText;

    /// <summary>Первая буква имени гостя для круглой метки в панели заявки.</summary>
    public string GuestAvatarText => _guestAvatarText;

    /// <summary>Адрес хозяина для ручного подключения; <c>null</c>, пока комната не создана.</summary>
    public string? HostAddress => _host?.Room?.HostAddress;

    /// <summary>TCP-порт хозяина для ручного подключения; 0, пока комната не создана.</summary>
    public int HostPort => _host?.Room?.TcpPort ?? 0;

    /// <summary>Код комнаты (идентификатор партии) для ручного подключения.</summary>
    public string? HostCode => _host?.Room?.GameId;

    /// <summary>Подпись ручного адреса своей комнаты для раскрываемого блока подключения.</summary>
    /// <remarks>
    /// Пока комната не создана, строка пустая. Текст собирается в модели, а не в виде:
    /// под взрослых оставлен только раскрываемый блок «Подключиться по адресу» по макету.
    /// </remarks>
    public string ManualHostText
    {
        get
        {
            var room = _host?.Room;
            if (room is null || string.IsNullOrWhiteSpace(room.GameId))
            {
                return string.Empty;
            }

            return $"Адрес для ручного подключения: {room.HostAddress}:{room.TcpPort}, код {room.GameId}";
        }
    }

    /// <summary>Розыгрыш цвета перед «Пустить»: кто играет чёрными, кто белыми.</summary>
    public string? ColorDrawText => _colorDrawText;

    /// <summary>Есть ли комнаты для подключения.</summary>
    public bool HasRooms => _roomsView.Count > 0;

    /// <summary>Начинает поиск комнат.</summary>
    /// <returns>Задача запуска.</returns>
    public Task ActivateAsync()
    {
        if (_watcher is not null || _hosting || _closed)
        {
            return Task.CompletedTask;
        }

        if (_game.IsNetworkGame)
        {
            SetError("Сначала выйди из текущей сетевой игры.");
            return Task.CompletedTask;
        }

        StartWatcher();
        return Task.CompletedTask;
    }

    /// <summary>Создаёт комнату и начинает ждать гостя.</summary>
    /// <returns>Задача создания.</returns>
    public async Task CreateRoomAsync()
    {
        if (_busy || _hosting || _closed)
        {
            return;
        }

        if (_game.IsNetworkGame)
        {
            SetError("Сначала выйди из текущей сетевой игры.");
            return;
        }

        _busy = true;
        SetError(null);
        SetStatus("Создаём комнату…");
        var lifetime = new CancellationTokenSource();
        _lifetime?.Dispose();
        _lifetime = lifetime;
        var token = lifetime.Token;
        var host = new LanGameHost(_options);
        var subscribed = false;
        var published = false;
        try
        {
            host.GuestJoinRequested += OnGuestJoinRequested;
            host.GuestJoinCancelled += OnGuestJoinCancelled;
            host.GuestConnected += OnGuestConnected;
            host.Failed += OnHostFailed;
            subscribed = true;
            var roomNumber = _random.Next(1, 1000);
            var startTask = _startHostingAsync is { } startHosting
                ? startHosting(host, SelectedAvatarId, roomNumber, SelectedBoardSize, token)
                : host.StartHostingAsync(SelectedAvatarId, roomNumber, SelectedBoardSize, token);
            var result = await startTask.ConfigureAwait(true);
            if (!result.IsSuccess)
            {
                AppLogMessages.NetworkRoomCreateFailed(Log, NetworkText.Sanitize(result.Error));
                SetError(NetworkErrorText.ForMessage(result.Error));
                StartWatcher();
                return;
            }

            if (_closed || token.IsCancellationRequested)
            {
                // Лобби закрыли, пока комната создавалась: локальный хозяин освобождается
                // в finally, наружу «комната-призрак» не публикуется (G1#3).
                return;
            }

            _host = host;
            _hosting = true;
            published = true;
            _hostRoomText = RoomCodeLabel(result.Value!.RoomNumber);
            SetError(null);
            SetStatus("Комната создана. Ждём друга…");
            OnPropertyChanged(nameof(IsHosting));
            OnPropertyChanged(nameof(HostRoomText));
            NotifyHostManualInfo();
        }
        catch (OperationCanceledException)
        {
            // Отмена — ожидаемый исход.
        }
        catch (Exception exception)
        {
            // Любая ошибка создания комнаты остаётся в лобби: игрок видит причину и может повторить.
            AppLogMessages.NetworkRoomCreateFailed(Log, NetworkText.Sanitize(exception.Message));
            SetError(NetworkErrorText.ForException(exception, "Не удалось создать комнату"));
        }
        finally
        {
            if (!published)
            {
                if (subscribed)
                {
                    host.GuestJoinRequested -= OnGuestJoinRequested;
                    host.GuestJoinCancelled -= OnGuestJoinCancelled;
                    host.GuestConnected -= OnGuestConnected;
                    host.Failed -= OnHostFailed;
                }

                await host.DisposeAsync().ConfigureAwait(true);
            }

            _busy = false;
            OnPropertyChanged(nameof(IsBusy));
        }
    }

    /// <summary>Пустить гостя и начать партию.</summary>
    /// <returns>Задача ответа.</returns>
    public async Task AcceptGuestAsync()
    {
        var host = _host;
        if (host is null || _busy || !_joinRequestVisible)
        {
            return;
        }

        _busy = true;
        _joinRequestVisible = false;
        OnPropertyChanged(nameof(IsJoinRequestVisible));
        SetError(null);
        SetStatus("Пустили гостя. Начинаем…");
        var komi = Komi.For(ToBoardSize(SelectedBoardSize)).Value;
        var result = await host.AcceptGuestAsync(_guestColor, komi, CancellationToken.None).ConfigureAwait(true);
        if (!result.IsSuccess)
        {
            SetError(NetworkErrorText.ForMessage(result.Error));
        }

        _busy = false;
        OnPropertyChanged(nameof(IsBusy));
    }

    /// <summary>Отклонить подключение гостя.</summary>
    /// <returns>Задача ответа.</returns>
    public async Task RejectGuestAsync()
    {
        var host = _host;
        if (host is null)
        {
            return;
        }

        _joinRequestVisible = false;
        OnPropertyChanged(nameof(IsJoinRequestVisible));
        SetError(null);
        SetStatus("Ждём другого гостя…");
        var result = await host.RejectGuestAsync("Хозяин не пустил в комнату.", CancellationToken.None).ConfigureAwait(true);
        if (!result.IsSuccess)
        {
            SetError(NetworkErrorText.ForMessage(result.Error));
        }
    }

    /// <summary>Отменить свою комнату, оставшись в лобби: можно выбрать комнату друга.</summary>
    /// <returns>Задача остановки комнаты.</returns>
    public async Task CancelHostRoomAsync()
    {
        var host = _host;
        if (host is null)
        {
            return;
        }

        _host = null;
        _hosting = false;
        _joinRequestVisible = false;
        OnPropertyChanged(nameof(IsHosting));
        OnPropertyChanged(nameof(IsJoinRequestVisible));
        NotifyHostManualInfo();
        SetError(null);
        SetStatus(_roomsView.Count > 0 ? "Комната отменена. Выбери комнату друга." : "Комната отменена. Можно создать новую.");

        host.GuestJoinRequested -= OnGuestJoinRequested;
        host.GuestJoinCancelled -= OnGuestJoinCancelled;
        host.GuestConnected -= OnGuestConnected;
        host.Failed -= OnHostFailed;
        await host.StopAsync().ConfigureAwait(true);
        await host.DisposeAsync().ConfigureAwait(true);
    }

    /// <summary>Подключиться к комнате.</summary>
    /// <param name="room">Карточка комнаты.</param>
    /// <returns>Задача подключения.</returns>
    public async Task JoinAsync(RoomCard room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (_busy || _closed)
        {
            return;
        }

        if (_game.IsNetworkGame)
        {
            SetError("Сначала выйди из текущей сетевой игры.");
            return;
        }

        if (_hosting)
        {
            await CancelHostRoomAsync().ConfigureAwait(true);
        }

        _busy = true;
        SetError(null);
        SetStatus($"Подключаемся к {room.Host.Name}…");
        await StopWatcherAsync().ConfigureAwait(true);
        var lifetime = new CancellationTokenSource();
        _lifetime?.Dispose();
        _lifetime = lifetime;
        var client = _createClient?.Invoke(_options) ?? new LanGameClient(_options);
        _client = client;
        var handedToGame = false;
        try
        {
            client.Failed += OnClientFailed;
            var result = await client.JoinAsync(room.Room, SelectedAvatarId, lifetime.Token).ConfigureAwait(true);
            if (!result.IsSuccess)
            {
                AppLogMessages.NetworkError(Log, "network.join", NetworkText.Sanitize(result.Error));
                SetError(NetworkErrorText.ForMessage(result.Error));
                StartWatcher();
                return;
            }

            var started = result.Value!;

            // Клиент переходит игре: подписка лобби снимается до передачи, иначе закрытая
            // модель лобби оставалась бы на живом клиенте и повторяла ошибки партии (W6).
            client.Failed -= OnClientFailed;
            var gameResult = _game.StartNetworkGuestWithColorDraw(client, started);
            if (!gameResult.IsSuccess)
            {
                SetError(NetworkErrorText.ForMessage(gameResult.Error));
                StartWatcher();
                return;
            }

            handedToGame = true;
            _client = null;
            Close();
        }
        catch (OperationCanceledException)
        {
            // Отмена — ожидаемый исход.
        }
        catch (Exception exception)
        {
            // Любая ошибка подключения остаётся в лобби: игрок видит причину и может выбрать другую комнату.
            AppLogMessages.NetworkError(Log, "network.join", NetworkText.Sanitize(exception.Message));
            SetError(NetworkErrorText.ForException(exception, "Не удалось подключиться"));
            StartWatcher();
        }
        finally
        {
            if (!handedToGame)
            {
                // Клиент не передан игре: отписываемся и освобождаем его при любом исходе,
                // включая отмену и исключение (W2).
                client.Failed -= OnClientFailed;
                if (ReferenceEquals(_client, client))
                {
                    _client = null;
                }

                await client.DisposeAsync().ConfigureAwait(true);
            }

            _busy = false;
            OnPropertyChanged(nameof(IsBusy));
        }
    }

    /// <summary>Подключиться вручную по адресу и коду комнаты — аварийный путь для взрослых.</summary>
    /// <param name="hostAddress">IPv4-адрес хозяина.</param>
    /// <param name="portText">TCP-порт хозяина строкой.</param>
    /// <param name="gameId">Код комнаты (идентификатор партии).</param>
    /// <returns>Задача подключения.</returns>
    public async Task JoinManualAsync(string hostAddress, string portText, string gameId)
    {
        if (!int.TryParse(portText, out var port) || port is < 1 or > 65535)
        {
            SetError("Порт — число от 1 до 65535.");
            return;
        }

        SetError(null);
        if (string.IsNullOrWhiteSpace(hostAddress) || string.IsNullOrWhiteSpace(gameId))
        {
            SetError("Нужны адрес и код комнаты.");
            return;
        }

        var room = CreateManualRoom(hostAddress, port, gameId);
        var card = new RoomCard(room, NetworkAvatars.All[SelectedAvatarId]);
        await JoinAsync(card).ConfigureAwait(true);
    }

    /// <summary>Собирает описание комнаты для ручного подключения.</summary>
    /// <param name="hostAddress">Адрес хозяина.</param>
    /// <param name="port">TCP-порт хозяина.</param>
    /// <param name="gameId">Код комнаты.</param>
    /// <returns>Описание комнаты с текущим временем лобби.</returns>
    /// <remarks>
    /// Internal — чтобы время комнаты проверялось без живого соединения. Ручное подключение
    /// идёт без отпечатка сертификата: он неизвестен, поэтому проверяется только форма сертификата
    /// (см. <see cref="RoomInfo.HostFingerprint"/>).
    /// </remarks>
    internal RoomInfo CreateManualRoom(string hostAddress, int port, string gameId) =>
        new(
            gameId.Trim(),
            SelectedAvatarId,
            roomNumber: 1,
            SelectedBoardSize,
            port,
            hostAddress.Trim(),
            _options.ProtocolVersion,
            _options.TimeProvider.GetUtcNow());

    /// <summary>Закрыть лобби и освободить сетевые ресурсы.</summary>
    /// <returns>Задача закрытия.</returns>
    public async Task CancelAsync()
    {
        if (_closed)
        {
            return;
        }

        await DisposeSessionsAsync().ConfigureAwait(true);
        Close();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await DisposeSessionsAsync().ConfigureAwait(true);
        _closed = true;
    }

    private async Task DisposeSessionsAsync()
    {
        _lifetime?.Cancel();
        _lifetime?.Dispose();
        _lifetime = null;
        await StopWatcherAsync().ConfigureAwait(true);

        var host = _host;
        _host = null;
        _hosting = false;
        if (host is not null)
        {
            host.GuestJoinRequested -= OnGuestJoinRequested;
            host.GuestJoinCancelled -= OnGuestJoinCancelled;
            host.GuestConnected -= OnGuestConnected;
            host.Failed -= OnHostFailed;
            await host.StopAsync().ConfigureAwait(true);
            await host.DisposeAsync().ConfigureAwait(true);
        }

        var client = _client;
        _client = null;
        if (client is not null)
        {
            client.Failed -= OnClientFailed;
            await client.LeaveAsync().ConfigureAwait(true);
            await client.DisposeAsync().ConfigureAwait(true);
        }
    }

    private void StartWatcher()
    {
        if (_watcher is not null || _closed)
        {
            return;
        }

        var started = RoomWatcher.Start(_options);
        if (!started.IsSuccess)
        {
            SetError(NetworkErrorText.ForMessage(started.Error));
            return;
        }

        _watcher = started.Value!;
        _watcher.RoomsChanged += OnRoomsChanged;
        RefreshRooms();
        SetStatus(_roomsView.Count > 0 ? "Выбери комнату друга." : "Пока никого нет.");
    }

    private async Task StopWatcherAsync()
    {
        var watcher = _watcher;
        _watcher = null;
        if (watcher is null)
        {
            return;
        }

        watcher.RoomsChanged -= OnRoomsChanged;
        await watcher.DisposeAsync().ConfigureAwait(true);
    }

    private void OnRoomsChanged(object? sender, EventArgs e) =>
        Dispatch(() =>
        {
            RefreshRooms();
            if (!_hosting)
            {
                // Пустой список объясняет строка под ним; повторять её же в статусе — дубль.
                SetStatus(_roomsView.Count > 0 ? "Выбери комнату друга." : "Пока никого нет.");
            }
        });

    private void RefreshRooms()
    {
        var watcher = _watcher;
        if (watcher is null)
        {
            return;
        }

        var rooms = new List<RoomCard>();
        var ownGameId = _host?.Room?.GameId;
        foreach (var room in watcher.Rooms)
        {
            // Свою комнату в списке не показываем: иначе ребёнок видит две одинаковые карточки
            // и может попытаться подключиться к самому себе.
            if (string.Equals(room.GameId, ownGameId, StringComparison.Ordinal))
            {
                continue;
            }

            var hostId = room.HostAvatarId >= 0 && room.HostAvatarId < NetworkAvatars.All.Count ? room.HostAvatarId : 0;
            var avatar = NetworkAvatars.All[hostId];
            rooms.Add(new RoomCard(room, avatar));
        }

        _rooms = rooms;
        _roomsView = rooms.AsReadOnly();
        OnPropertyChanged(nameof(Rooms));
        OnPropertyChanged(nameof(HasRooms));
    }

    /// <summary>Гость постучался в комнату: показывается панель «… просится в комнату».</summary>
    /// <param name="sender">Хозяин комнаты.</param>
    /// <param name="e">Номер зверя гостя и его адрес; адрес на экран не попадает.</param>
    /// <remarks>Internal — чтобы панель заявки проверялась без живого гостя.</remarks>
    internal void OnGuestJoinRequested(object? sender, GuestJoinRequestEventArgs e) =>
        Dispatch(() =>
        {
            _guestAvatarId = e.GuestAvatarId;

            // Цвета не назначаются при заявке: их разыграют нигири в начале партии (R-004).
            // Здесь временные значения — их заменит color_draw_done.
            _hostColor = StoneColor.Black;
            _guestColor = StoneColor.White;
            _colorDrawText = "Цвета разыграете в начале партии: нигири.";
            var guest = AvatarOf(e.GuestAvatarId);
            _guestRequestText = GuestRequestLabel(guest);
            _guestAvatarText = guest.Initial;
            _joinRequestVisible = true;
            SetError(null);
            SetStatus($"{_guestRequestText} Пустить?");
            OnPropertyChanged(nameof(IsJoinRequestVisible));
            OnPropertyChanged(nameof(GuestRequestText));
            OnPropertyChanged(nameof(GuestAvatarText));
            OnPropertyChanged(nameof(ColorDrawText));
        });

    /// <summary>Заявка гостя снята до решения хозяина: карточка «хочет играть» убирается.</summary>
    /// <param name="sender">Хозяин комнаты.</param>
    /// <param name="e">Признак события; не используется.</param>
    /// <remarks>Internal — чтобы поведение карточки проверялось без живого гостя.</remarks>
    internal void OnGuestJoinCancelled(object? sender, EventArgs e) =>
        Dispatch(() =>
        {
            if (!_hosting)
            {
                return;
            }

            // Гость закрыл соединение или не дождался решения: карточка «хочет играть» снимается,
            // иначе хозяин видел бы заявку, на которую уже некому ответить (R-007).
            _joinRequestVisible = false;
            _colorDrawText = null;
            _guestRequestText = string.Empty;
            _guestAvatarText = string.Empty;
            OnPropertyChanged(nameof(IsJoinRequestVisible));
            OnPropertyChanged(nameof(ColorDrawText));
            OnPropertyChanged(nameof(GuestRequestText));
            OnPropertyChanged(nameof(GuestAvatarText));
            SetError(null);
            SetStatus("Гость закрыл соединение. Ждём другого.");
        });

    private void OnGuestConnected(object? sender, EventArgs e) =>
        Dispatch(() => _ = RunAsync(StartHostGameAsync));

    private void OnHostFailed(object? sender, LanErrorEventArgs e) =>
        Dispatch(() =>
        {
            var code = NetworkText.Sanitize(e.Code);
            var message = NetworkText.Sanitize(e.Message);
            AppLogMessages.NetworkError(Log, code, message);
            SetError(NetworkErrorText.ForMessage(message, code));
        });

    private void OnClientFailed(object? sender, LanErrorEventArgs e) =>
        Dispatch(() =>
        {
            var code = NetworkText.Sanitize(e.Code);
            var message = NetworkText.Sanitize(e.Message);
            AppLogMessages.NetworkError(Log, code, message);
            SetError(NetworkErrorText.ForMessage(message, code));
        });

    private async Task StartHostGameAsync()
    {
        var host = _host;
        if (host is null || !_hosting || _closed)
        {
            return;
        }

        _busy = true;
        SetError(null);
        SetStatus("Гость подключён. Начинаем…");
        var komi = Komi.For(ToBoardSize(SelectedBoardSize)).Value;
        var result = _game.StartNetworkHostWithColorDraw(
            host,
            SelectedBoardSize,
            komi,
            _hostColor,
            _guestAvatarId);
        _busy = false;
        OnPropertyChanged(nameof(IsBusy));
        if (!result.IsSuccess)
        {
            SetError(NetworkErrorText.ForMessage(result.Error));
            return;
        }

        host.GuestJoinRequested -= OnGuestJoinRequested;
        host.GuestJoinCancelled -= OnGuestJoinCancelled;
        host.GuestConnected -= OnGuestConnected;
        host.Failed -= OnHostFailed;
        _host = null;
        _hosting = false;
        OnPropertyChanged(nameof(IsHosting));
        NotifyHostManualInfo();
        await StopWatcherAsync().ConfigureAwait(true);
        Close();

        // Розыгрыш цвета идёт уже на экране партии: лобби закрыто, оверлей розыгрыша виден.
        _ = BeginColorDrawSafelyAsync();
    }

    /// <summary>Запускает нигири и не даёт исключению уйти в никуда.</summary>
    /// <returns>Задача розыгрыша.</returns>
    private async Task BeginColorDrawSafelyAsync()
    {
        try
        {
            await _game.BeginColorDrawAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            AppLogMessages.NetworkError(Log, "network.color_draw", $"Розыгрыш цвета: {exception.Message}");
        }
    }

    private void Close()
    {
        if (_closed)
        {
            return;
        }

        var client = _client;
        if (client is not null)
        {
            client.Failed -= OnClientFailed;
        }

        _closed = true;
        Closed?.Invoke(this, EventArgs.Empty);
    }

    private void Dispatch(Action action)
    {
        var dispatch = _dispatch;
        if (dispatch is null)
        {
            action();
            return;
        }

        dispatch(action);
    }

    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            // Ошибка сети не должна ронять экран: покажем причину и останемся в лобби.
            AppLogMessages.NetworkError(Log, "network.lobby", NetworkText.Sanitize(exception.Message));
            SetError(NetworkErrorText.ForException(exception, "Сетевая ошибка"));
        }
    }

    private void NotifyHostManualInfo()
    {
        OnPropertyChanged(nameof(HostAddress));
        OnPropertyChanged(nameof(HostPort));
        OnPropertyChanged(nameof(HostCode));
        OnPropertyChanged(nameof(ManualHostText));
    }

    private void SetStatus(string text)
    {
        _status = text;
        OnPropertyChanged(nameof(StatusText));
    }

    private void SetError(string? error)
    {
        _error = error;
        OnPropertyChanged(nameof(ErrorText));
    }

    /// <summary>Текст розыгрыша цвета с явными ролями.</summary>
    /// <param name="hostColor">Цвет хозяина.</param>
    /// <param name="guestColor">Цвет гостя.</param>
    /// <returns>«Ты — чёрные · соперник — белые».</returns>
    /// <remarks>
    /// Имена-звери у обоих игроков могут совпасть: роли названы явно, чтобы «две Лисицы»
    /// не запутали ребёнка (R-010).
    /// </remarks>
    internal static string ColorDrawLabel(StoneColor hostColor, StoneColor guestColor) =>
        $"Ты — {ColorName(hostColor)} · соперник — {ColorName(guestColor)}";

    /// <summary>Подпись заявки гостя по макету: зверь и просьба в комнату.</summary>
    /// <param name="guest">Выбранный гостем зверь.</param>
    /// <returns>«Енот просится в комнату».</returns>
    internal static string GuestRequestLabel(AvatarChoice guest)
    {
        ArgumentNullException.ThrowIfNull(guest);

        return $"{guest.Name} просится в комнату";
    }

    /// <summary>Код комнаты для ребёнка по макету: «KEDR-42».</summary>
    /// <param name="roomNumber">Номер комнаты.</param>
    /// <returns>Код вида «KEDR-{номер}».</returns>
    internal static string RoomCodeLabel(int roomNumber) => $"KEDR-{roomNumber}";

    private static string ColorName(StoneColor color) =>
        color == StoneColor.Black ? "чёрные" : "белые";

    private static AvatarChoice AvatarOf(int id) => NetworkAvatars.All[id >= 0 && id < NetworkAvatars.All.Count ? id : 0];

    private static BoardSize ToBoardSize(int value) => value switch
    {
        13 => BoardSize.Size13,
        19 => BoardSize.Size19,
        _ => BoardSize.Size9
    };

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
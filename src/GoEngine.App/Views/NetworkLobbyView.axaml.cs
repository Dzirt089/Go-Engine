using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.ViewModels;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Views;

/// <summary>Экран сетевого лобби по макету network: шапка, две карточки, чипы-звери и заявка гостя.</summary>
/// <remarks>
/// <para>
/// Вид не принимает решений: выбор зверя, размер доски, создание и отмена комнаты, ответ гостю
/// и ручное подключение — вызовы <see cref="NetworkLobbyViewModel"/>. Код комнаты, статус
/// строки и подсказки приходят из модели, а не собираются в разметке.
/// </para>
/// <para>
/// Своих решений о навигации и теме вид не принимает: «←» и капли скина поднимают события
/// <see cref="BackRequested"/> и <see cref="ThemeRequested"/>, а закрывает лобби и применяет
/// оформление оболочка (<see cref="ShellView"/>). Раскладка переключается по ширине вида:
/// на рабочем столе две карточки стоят рядом, на телефоне — столбцом.
/// </para>
/// </remarks>
public sealed partial class NetworkLobbyView : UserControl
{
    /// <summary>Ширина, ниже которой экран переходит в телефонную раскладку.</summary>
    /// <remarks>Тот же порог, что у главного экрана, настройки партии и меню.</remarks>
    private const double CompactWidth = 600;

    /// <summary>Ширина двух карточек с зазором на столе: 460 + 24 + 460.</summary>
    private const double MaximumPageWidth = 944;

    /// <summary>Боковой отступ настольной страницы по макету.</summary>
    private const double DesktopPageMargin = 34;

    /// <summary>Боковой отступ телефонной страницы по макету.</summary>
    private const double CompactPageMargin = 14;

    private readonly NetworkLobbyViewModel _lobby;
    private readonly ILogger _log = AppLog.For<NetworkLobbyView>();
    private readonly Border? _topBar;
    private readonly TextBlock? _shellTitle;
    private readonly Grid? _body;
    private readonly Border? _createCard;
    private readonly Border? _roomsCard;
    private readonly TextBlock? _createTitle;
    private readonly TextBlock? _roomsTitle;
    private readonly WrapPanel? _avatarChipsPanel;
    private readonly List<(int Id, Button Chip)> _avatarChips = [];
    private readonly Border? _boardSizeSegments;
    private readonly Button? _size9Button;
    private readonly Button? _size13Button;
    private readonly Button? _size19Button;
    private readonly Button? _createButton;
    private readonly Border? _hostingPanel;
    private readonly TextBlock? _statusText;
    private readonly TextBlock? _errorText;
    private readonly ItemsControl? _roomsList;
    private readonly TextBlock? _emptyRoomsText;
    private readonly Border? _joinRequestPanel;
    private readonly TextBlock? _manualHostText;
    private readonly StackPanel? _manualPanel;
    private readonly TextBox? _manualAddressBox;
    private readonly TextBox? _manualPortBox;
    private readonly TextBox? _manualCodeBox;
    private readonly Button? _skinCedarButton;
    private readonly Button? _skinObsidianButton;

    /// <summary>Раскладка уже применена: до первого вызова размеров экрана ещё нет.</summary>
    private bool _layoutApplied;

    /// <summary>Экран в телефонной раскладке: карточки столбцом, заголовки компактные.</summary>
    private bool _compact;

    /// <summary>Создаёт экран лобби.</summary>
    /// <param name="lobby">Модель лобби.</param>
    public NetworkLobbyView(NetworkLobbyViewModel lobby)
    {
        ArgumentNullException.ThrowIfNull(lobby);
        _lobby = lobby;
        DataContext = lobby;

        AvaloniaXamlLoader.Load(this);

        _topBar = this.FindControl<Border>("NetworkTopBar");
        _shellTitle = this.FindControl<TextBlock>("NetworkShellTitle");
        _body = this.FindControl<Grid>("NetworkBody");
        _createCard = this.FindControl<Border>("CreateCard");
        _roomsCard = this.FindControl<Border>("RoomsCard");
        _createTitle = this.FindControl<TextBlock>("CreateTitleText");
        _roomsTitle = this.FindControl<TextBlock>("RoomsTitleText");
        _avatarChipsPanel = this.FindControl<WrapPanel>("AvatarChips");
        _boardSizeSegments = this.FindControl<Border>("BoardSizeSegments");
        _size9Button = this.FindControl<Button>("Size9Button");
        _size13Button = this.FindControl<Button>("Size13Button");
        _size19Button = this.FindControl<Button>("Size19Button");
        _createButton = this.FindControl<Button>("CreateButton");
        _hostingPanel = this.FindControl<Border>("HostingPanel");
        _statusText = this.FindControl<TextBlock>("StatusText");
        _errorText = this.FindControl<TextBlock>("ErrorText");
        _roomsList = this.FindControl<ItemsControl>("RoomsList");
        _emptyRoomsText = this.FindControl<TextBlock>("EmptyRoomsText");
        _joinRequestPanel = this.FindControl<Border>("JoinRequestPanel");
        _manualHostText = this.FindControl<TextBlock>("ManualHostText");
        _manualPanel = this.FindControl<StackPanel>("ManualPanel");
        _manualAddressBox = this.FindControl<TextBox>("ManualAddressBox");
        _manualPortBox = this.FindControl<TextBox>("ManualPortBox");
        _manualCodeBox = this.FindControl<TextBox>("ManualCodeBox");
        _skinCedarButton = this.FindControl<Button>("SkinCedarButton");
        _skinObsidianButton = this.FindControl<Button>("SkinObsidianButton");

        BuildAvatarChips();
        WireButton("NetworkBackButton", OnBackClick);
        WireButton("SkinCedarButton", OnCedarThemeClick);
        WireButton("SkinObsidianButton", OnObsidianThemeClick);
        WireButton("Size9Button", OnSize9Click);
        WireButton("Size13Button", OnSize13Click);
        WireButton("Size19Button", OnSize19Click);
        WireButton("CreateButton", OnCreateClick);
        WireButton("CancelHostButton", OnCancelHostClick);
        WireButton("AcceptGuestButton", OnAcceptGuestClick);
        WireButton("RejectGuestButton", OnRejectGuestClick);
        WireButton("ManualToggleButton", OnManualToggleClick);
        WireButton("ManualJoinButton", OnManualJoinClick);

        lobby.PropertyChanged += OnLobbyPropertyChanged;
        lobby.Closed += OnLobbyClosed;

        // До первого измерения размер неизвестен: оставляем настольную раскладку из разметки.
        ApplyLayout(0);
        Refresh();
    }

    /// <summary>Лобби закрыто: игра началась или игрок вышел.</summary>
    public event EventHandler? Closed;

    /// <summary>Игрок нажал «←» в шапке лобби: оболочка закрывает слой и освобождает сеть.</summary>
    public event EventHandler? BackRequested;

    /// <summary>Игрок выбрал скин в шапке: светлый кедр или тёмный обсидиан.</summary>
    /// <remarks>
    /// Событие, а не прямая смена темы: скин применяет и запоминает оболочка
    /// (<see cref="ShellView"/>), а вид только сообщает выбор.
    /// </remarks>
    public event EventHandler<ThemeChoice>? ThemeRequested;

    /// <summary>Экран в телефонной раскладке: карточки столбцом, заголовки компактные.</summary>
    public bool IsCompactLayout => _compact;

    /// <summary>Отмечает выбранный скин на переключателе в шапке.</summary>
    /// <param name="theme">Текущее оформление игрока: светлое, тёмное или системное.</param>
    /// <param name="actualTheme">
    /// Фактическая тема при системном режиме; <c>null</c> — взять текущую тему приложения
    /// (<see cref="Application.ActualThemeVariant"/>) или светлую, если приложения ещё нет.
    /// </param>
    public void SetTheme(ThemeChoice theme, ThemeVariant? actualTheme = null)
    {
        ArgumentNullException.ThrowIfNull(theme);

        var actual = actualTheme ?? Application.Current?.ActualThemeVariant;
        var dark = theme == ThemeChoice.Dark
            || (theme == ThemeChoice.System && actual == ThemeVariant.Dark);

        _skinCedarButton?.Classes.Set("active", !dark);
        _skinObsidianButton?.Classes.Set("active", dark);
    }

    /// <summary>Применяет раскладку по ширине экрана.</summary>
    /// <param name="width">Ширина вида; 0 — размер ещё не известен.</param>
    /// <remarks>
    /// На широком экране две карточки стоят рядом (не шире 460 каждая, зазор 24), на узком —
    /// столбцом с телефонными полями 14/12/14 и зазором 12. Заголовки, шапка и сегменты
    /// получают класс compact, как у главного экрана и настройки партии.
    /// </remarks>
    public void ApplyLayout(double width)
    {
        var compact = width > 0 && width < CompactWidth;
        var layoutChanged = !_layoutApplied || compact != _compact;

        _layoutApplied = true;
        _compact = compact;

        if (_body is not null)
        {
            _body.Margin = new Thickness(0, compact ? 12 : 26, 0, compact ? 14 : 26);
            _body.Width = width > 0
                ? compact
                    ? Math.Max(width - (2 * CompactPageMargin), 0)
                    : Math.Clamp(width - (2 * DesktopPageMargin), 0, MaximumPageWidth)
                : double.NaN;
            _body.MaxWidth = compact ? double.PositiveInfinity : MaximumPageWidth;
            _body.HorizontalAlignment = compact ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            _body.ColumnDefinitions = compact
                ? new ColumnDefinitions("*")
                : new ColumnDefinitions("*,*");
            _body.RowDefinitions = compact
                ? new RowDefinitions("Auto,Auto")
                : new RowDefinitions("Auto");
            _body.ColumnSpacing = compact ? 0 : 24;
            _body.RowSpacing = compact ? 12 : 0;

            if (_createCard is not null)
            {
                Grid.SetColumn(_createCard, 0);
                Grid.SetRow(_createCard, 0);
                _createCard.Padding = compact ? new Thickness(4, 6, 4, 4) : new Thickness(10, 14);
            }

            if (_roomsCard is not null)
            {
                Grid.SetColumn(_roomsCard, compact ? 0 : 1);
                Grid.SetRow(_roomsCard, compact ? 1 : 0);
                _roomsCard.Padding = compact ? new Thickness(4, 6, 4, 4) : new Thickness(10, 14);
            }
        }

        if (!layoutChanged)
        {
            return;
        }

        _topBar?.Classes.Set("compact", compact);
        _shellTitle?.Classes.Set("compact", compact);
        _createTitle?.Classes.Set("compact", compact);
        _roomsTitle?.Classes.Set("compact", compact);
        _boardSizeSegments?.Classes.Set("compact", compact);
    }

    /// <summary>Начинает поиск комнат.</summary>
    /// <returns>Задача запуска.</returns>
    public Task ActivateAsync()
    {
        Refresh();
        return _lobby.ActivateAsync();
    }

    /// <summary>Закрывает лобби и освобождает сетевые ресурсы.</summary>
    /// <returns>Задача закрытия.</returns>
    public Task CancelAsync() => _lobby.CancelAsync();

    /// <summary>Строит восемь чипов-зверей по списку модели: имена и порядок живут в одном месте.</summary>
    private void BuildAvatarChips()
    {
        if (_avatarChipsPanel is null)
        {
            return;
        }

        foreach (var avatar in _lobby.Avatars)
        {
            var chip = new Button { Tag = avatar.Id };
            chip.Classes.Add("app-chip");
            AutomationProperties.SetName(chip, avatar.Name);

            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 7
            };
            var dot = new Border();
            dot.Classes.Add("chip-dot");
            content.Children.Add(dot);
            content.Children.Add(new TextBlock
            {
                Text = avatar.Name,
                VerticalAlignment = VerticalAlignment.Center
            });

            chip.Content = content;
            chip.Click += OnAvatarChipClick;
            _avatarChips.Add((avatar.Id, chip));
            _avatarChipsPanel.Children.Add(chip);
        }
    }

    /// <summary>Игрок нажал «←»: оболочка решает, как закрыть лобби.</summary>
    /// <param name="sender">Кнопка «Назад».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnBackClick(object? sender, RoutedEventArgs e) =>
        BackRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Игрок выбрал светлый скин «Тёплый кедр».</summary>
    /// <param name="sender">Кнопка-капля кедра.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnCedarThemeClick(object? sender, RoutedEventArgs e) =>
        ThemeRequested?.Invoke(this, ThemeChoice.Light);

    /// <summary>Игрок выбрал тёмный скин «Обсидиан и нефрит».</summary>
    /// <param name="sender">Кнопка-капля обсидиана.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnObsidianThemeClick(object? sender, RoutedEventArgs e) =>
        ThemeRequested?.Invoke(this, ThemeChoice.Dark);

    /// <summary>Игрок нажал чип зверя: выбор уходит в модель.</summary>
    /// <param name="sender">Чип-кнопка.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnAvatarChipClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int id })
        {
            _lobby.SelectedAvatarId = id;
        }
    }

    /// <summary>Игрок выбрал размер доски 9×9.</summary>
    /// <param name="sender">Сегмент «9×9».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSize9Click(object? sender, RoutedEventArgs e) => _lobby.SelectedBoardSize = 9;

    /// <summary>Игрок выбрал размер доски 13×13.</summary>
    /// <param name="sender">Сегмент «13×13».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSize13Click(object? sender, RoutedEventArgs e) => _lobby.SelectedBoardSize = 13;

    /// <summary>Игрок выбрал размер доски 19×19.</summary>
    /// <param name="sender">Сегмент «19×19».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSize19Click(object? sender, RoutedEventArgs e) => _lobby.SelectedBoardSize = 19;

    /// <summary>Игрок нажал «Создать комнату».</summary>
    /// <param name="sender">Кнопка создания.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnCreateClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(_lobby.CreateRoomAsync, _log, "Создание комнаты");

    /// <summary>Игрок нажал «Отменить комнату».</summary>
    /// <param name="sender">Кнопка отмены.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnCancelHostClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(_lobby.CancelHostRoomAsync, _log, "Отмена комнаты");

    /// <summary>Игрок нажал «Пустить».</summary>
    /// <param name="sender">Кнопка согласия.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnAcceptGuestClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(_lobby.AcceptGuestAsync, _log, "Приём гостя");

    /// <summary>Игрок нажал «Не сейчас».</summary>
    /// <param name="sender">Кнопка отказа.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnRejectGuestClick(object? sender, RoutedEventArgs e) =>
        _ = ViewTasks.RunAsync(_lobby.RejectGuestAsync, _log, "Отказ гостю");

    /// <summary>Игрок раскрывает или скрывает поля ручного адреса.</summary>
    /// <param name="sender">Ссылка «Подключиться по адресу».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnManualToggleClick(object? sender, RoutedEventArgs e)
    {
        if (_manualPanel is not null)
        {
            _manualPanel.IsVisible = !_manualPanel.IsVisible;
        }
    }

    /// <summary>Игрок подключился вручную по адресу, порту и коду.</summary>
    /// <param name="sender">Кнопка «Подключиться».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnManualJoinClick(object? sender, RoutedEventArgs e)
    {
        var address = _manualAddressBox?.Text ?? string.Empty;
        var port = _manualPortBox?.Text ?? string.Empty;
        var code = _manualCodeBox?.Text ?? string.Empty;
        _ = ViewTasks.RunAsync(
            () => _lobby.JoinManualAsync(address, port, code),
            _log,
            "Ручное подключение к комнате");
    }

    /// <summary>Игрок нажал «Присоединиться» в строке комнаты.</summary>
    /// <param name="sender">Кнопка строки.</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnJoinRoomClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: RoomCard room })
        {
            _ = ViewTasks.RunAsync(() => _lobby.JoinAsync(room), _log, "Подключение к комнате");
        }
    }

    /// <summary>Модель лобби сообщила об изменении: экран перечитывает состояние.</summary>
    /// <param name="sender">Модель лобби.</param>
    /// <param name="e">Имя изменившегося свойства.</param>
    private void OnLobbyPropertyChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    /// <summary>Модель лобби закрылась: передаём событие оболочке.</summary>
    /// <param name="sender">Модель лобби.</param>
    /// <param name="e">Признак закрытия.</param>
    private void OnLobbyClosed(object? sender, EventArgs e) => Closed?.Invoke(this, EventArgs.Empty);

    /// <summary>Перечитывает состояние модели: видимость панелей, подписи и выбранные чипы.</summary>
    private void Refresh()
    {
        if (_statusText is not null)
        {
            // В режиме запроса гостя заголовок уже стоит в большой карточке с кнопками:
            // дублировать его строкой статуса над ней — лишний шум для ребёнка.
            _statusText.IsVisible = !_lobby.IsJoinRequestVisible;
            _statusText.Text = _lobby.StatusText;
        }

        if (_errorText is not null)
        {
            _errorText.Text = _lobby.ErrorText ?? string.Empty;
            _errorText.IsVisible = !string.IsNullOrWhiteSpace(_lobby.ErrorText);
        }

        if (_hostingPanel is not null)
        {
            _hostingPanel.IsVisible = _lobby.IsHosting;
        }

        if (_manualHostText is not null)
        {
            _manualHostText.IsVisible = _lobby.IsHosting && !string.IsNullOrWhiteSpace(_lobby.HostCode);
            _manualHostText.Text = _lobby.IsHosting
                ? $"Для взрослых: {_lobby.HostAddress}:{_lobby.HostPort}, код {_lobby.HostCode}"
                : string.Empty;
        }

        if (_joinRequestPanel is not null)
        {
            _joinRequestPanel.IsVisible = _lobby.IsJoinRequestVisible;
        }

        if (_roomsList is not null)
        {
            _roomsList.ItemsSource = _lobby.Rooms;
        }

        if (_emptyRoomsText is not null)
        {
            _emptyRoomsText.IsVisible = !_lobby.HasRooms && !_lobby.IsHosting;
        }

        var editable = !_lobby.IsBusy && !_lobby.IsHosting;

        if (_createButton is not null)
        {
            _createButton.IsVisible = !_lobby.IsHosting;
            _createButton.IsEnabled = editable;
        }

        if (_avatarChipsPanel is not null)
        {
            _avatarChipsPanel.IsEnabled = editable;
        }

        if (_boardSizeSegments is not null)
        {
            _boardSizeSegments.IsEnabled = editable;
        }

        UpdateAvatarSelection();
        UpdateBoardSizeSelection();
    }

    /// <summary>Отмечает выбранного зверя на чипах.</summary>
    private void UpdateAvatarSelection()
    {
        foreach (var (id, chip) in _avatarChips)
        {
            chip.Classes.Set("selected", id == _lobby.SelectedAvatarId);
        }
    }

    /// <summary>Отмечает выбранный размер доски на сегментах.</summary>
    private void UpdateBoardSizeSelection()
    {
        var selected = _lobby.SelectedBoardSize;
        _size9Button?.Classes.Set("selected", selected == 9);
        _size13Button?.Classes.Set("selected", selected == 13);
        _size19Button?.Classes.Set("selected", selected == 19);
    }

    /// <summary>Подписывает кнопку разметки на обработчик нажатия.</summary>
    /// <param name="name">Имя кнопки в разметке.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void WireButton(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click += handler;
        }
    }
}

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using GoEngine.App.Services.Logging;
using GoEngine.App.ViewModels;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Views;

/// <summary>Приглашение обновления: доступная версия, ход скачивания и установки.</summary>
/// <remarks>
/// <para>
/// Вид не знает ни про сеть, ни про платформу: он получает модель представления и показывает
/// готовые строки, проценты и кнопки, а те зовут её методы. Поэтому одна и та же карточка
/// работает и в настольном окне, и на телефоне, а установку выполняет платформенный установщик.
/// </para>
/// <para>
/// По макету update это модальная карточка с eyebrow «Обновление», заголовком, крестиком
/// закрытия, статусом, полосой и кнопками «Позже» / «Обновить сейчас». Отдельной «Отмены» нет:
/// пока идёт скачивание, крестик останавливает его, иначе убирает приглашение.
/// </para>
/// <para>
/// Разметка создаёт карточку конструктором без параметров — передать ей модель нечем, поэтому
/// модель подключает владелец вида методом <see cref="Attach"/>. Без подключения карточка молчит,
/// а её кнопки мертвы.
/// </para>
/// </remarks>
public sealed partial class UpdateBanner : UserControl
{
    /// <summary>Класс крупной кнопки для телефона: в настольной раскладке его нет.</summary>
    private const string TouchClass = "touch";

    /// <summary>Класс шторки снизу для карточки на телефоне.</summary>
    private const string BottomSheetClass = "bottom-sheet";

    /// <summary>Кнопки карточки: на телефоне всем им нужен размер пальца.</summary>
    private static readonly string[] ActionButtons = ["LaterButton", "UpdateNowButton", "CloseIconButton"];

    /// <summary>Подключённая модель; <c>null</c>, пока владелец вида не подключил карточку.</summary>
    private UpdateViewModel? _viewModel;

    /// <summary>Логгер карточки: сбой фоновой загрузки остаётся в логе.</summary>
    private readonly ILogger _log = AppLog.For<UpdateBanner>();

    /// <summary>Создаёт карточку без модели: так её создаёт разметка.</summary>
    public UpdateBanner() => AvaloniaXamlLoader.Load(this);

    /// <summary>Создаёт карточку, сразу подключённую к модели обновления.</summary>
    /// <param name="viewModel">Модель обновления.</param>
    public UpdateBanner(UpdateViewModel viewModel)
        : this() => Attach(viewModel);

    /// <summary>Раскладка мобильная: карточка становится шторкой снизу, кнопки — крупнее.</summary>
    /// <remarks>
    /// Класс и форму ставит оболочка при смене раскладки: карточка одна на обе раскладки,
    /// а размеры и положение у них разные (макет update: на телефоне шторка снизу и заголовок 20).
    /// </remarks>
    public bool IsTouch
    {
        get => this.FindControl<Border>("BannerCard")?.Classes.Contains(BottomSheetClass) == true;
        set
        {
            foreach (var name in ActionButtons)
            {
                if (this.FindControl<Button>(name) is { } button)
                {
                    button.Classes.Set(TouchClass, value);
                }
            }

            if (this.FindControl<Border>("BannerCard") is { } card)
            {
                card.Classes.Set(BottomSheetClass, value);
                card.HorizontalAlignment = value
                    ? Avalonia.Layout.HorizontalAlignment.Stretch
                    : Avalonia.Layout.HorizontalAlignment.Center;
                card.VerticalAlignment = value
                    ? Avalonia.Layout.VerticalAlignment.Bottom
                    : Avalonia.Layout.VerticalAlignment.Center;
                card.Margin = value ? new Thickness(0) : new Thickness(12);
            }

            if (this.FindControl<TextBlock>("HeadlineText") is { } headline)
            {
                // Макет update на телефоне: .modal-head h2 — 20 px вместо 22 на столе.
                headline.FontSize = value ? 20 : 22;
            }

            if (this.FindControl<Grid>("Actions") is { } actions)
            {
                // Макет update на телефоне: .modal-foot .btn { flex: 1 } — кнопки поровну.
                actions.ColumnDefinitions = value
                    ? new ColumnDefinitions("*,*")
                    : new ColumnDefinitions("Auto,Auto");
                actions.HorizontalAlignment = value
                    ? Avalonia.Layout.HorizontalAlignment.Stretch
                    : Avalonia.Layout.HorizontalAlignment.Right;
            }
        }
    }

    /// <summary>Подключает карточку к модели обновления.</summary>
    /// <param name="viewModel">Модель обновления; не <c>null</c>.</param>
    /// <remarks>
    /// Повторный вызов безопасен: прежняя подписка снимается, новая ставится ровно одна — иначе
    /// одно нажатие запускало бы две загрузки.
    /// </remarks>
    public void Attach(UpdateViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        Detach();

        _viewModel = viewModel;

        Wire("UpdateNowButton", OnUpdateNowClick);
        Wire("LaterButton", OnLaterClick);
        Wire("CloseIconButton", OnCloseClick);

        viewModel.PropertyChanged += OnViewModelPropertyChanged;

        Refresh();
    }

    /// <summary>Показывает карточку по текущему состоянию модели.</summary>
    /// <remarks>
    /// Карточка читает готовые свойства и ничего не решает сама: правила «что видно на этом этапе»
    /// живут в модели, поэтому их проверяют тестами. Полоса видна всегда, как в макете update:
    /// без хода она пустая, а проценты и неопределённость берутся у модели.
    /// </remarks>
    public void Refresh()
    {
        if (_viewModel is not { } viewModel)
        {
            return;
        }

        IsVisible = viewModel.IsBannerVisible;

        if (this.FindControl<TextBlock>("HeadlineText") is { } headline)
        {
            headline.Text = viewModel.Headline;
        }

        if (this.FindControl<TextBlock>("CurrentVersionText") is { } current)
        {
            current.Text = viewModel.CurrentVersionLine;
            current.IsVisible = viewModel.CurrentVersionLine.Length > 0;
        }

        if (this.FindControl<TextBlock>("StatusText") is { } status)
        {
            status.Text = viewModel.StatusLine;
            status.IsVisible = viewModel.HasStatus;
        }

        if (this.FindControl<ProgressBar>("ProgressBar") is { } bar)
        {
            // Установку по шагам не измерить: полоса идёт сама, а не показывает выдуманные проценты.
            bar.IsIndeterminate = viewModel.IsProgressIndeterminate;
            bar.Value = viewModel.Percent;
            bar.IsVisible = true;
        }

        Show("UpdateNowButton", viewModel.IsUpdateNowVisible);
        Show("LaterButton", viewModel.IsDismissVisible);

        // Крестик закрывает карточку или отменяет скачивание. Во время установки модель
        // не даёт ни отменить её, ни отложить приглашение — кнопка не должна быть видна
        // бездействующей.
        Show("CloseIconButton", viewModel.IsCancelVisible || viewModel.IsDismissVisible);

        if (this.FindControl<Button>("LaterButton") is { } later)
        {
            later.Content = viewModel.DismissLabel;
        }
    }

    /// <summary>Снимает подписки прежнего подключения.</summary>
    private void Detach()
    {
        if (_viewModel is { } previous)
        {
            previous.PropertyChanged -= OnViewModelPropertyChanged;
        }

        // Обработчики снимаются теми же методами, которыми ставились: лямбда не дала бы снять
        // подписку, и после повторного Attach одно нажатие запускало бы две загрузки.
        Unwire("UpdateNowButton", OnUpdateNowClick);
        Unwire("LaterButton", OnLaterClick);
        Unwire("CloseIconButton", OnCloseClick);

        _viewModel = null;
    }

    /// <summary>Обновляет карточку по любому изменению модели: что важно — решает она сама.</summary>
    /// <param name="sender">Модель представления.</param>
    /// <param name="e">Имя изменившегося свойства; не используется.</param>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    /// <summary>Скачивает и устанавливает обновление.</summary>
    /// <param name="sender">Кнопка «Обновить сейчас».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Обработчик не <c>async void</c> (<c>AGENTS.md</c>, п. 11): задача запускается отдельно,
    /// а ход дела виден на самой карточке.
    /// </remarks>
    private void OnUpdateNowClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not { } viewModel)
        {
            return;
        }

        _ = ViewTasks.RunAsync(
            async () =>
            {
                _ = await viewModel.DownloadAndInstallAsync().ConfigureAwait(true);
            },
            _log,
            "Загрузка обновления");
    }

    /// <summary>Убирает приглашение до следующего запуска.</summary>
    /// <param name="sender">Кнопка «Позже» или «Скрыть».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnLaterClick(object? sender, RoutedEventArgs e) => _viewModel?.Later();

    /// <summary>Закрывает карточку: во время скачивания останавливает его.</summary>
    /// <param name="sender">Крестик в шапке карточки.</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Отдельной кнопки «Отмена» по макету update нет, но возможность передумать во время
    /// скачивания сохраняется: крестик зовёт <see cref="UpdateViewModel.Cancel"/>, когда
    /// загрузка идёт, а иначе откладывает приглашение.
    /// </remarks>
    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not { } viewModel)
        {
            return;
        }

        if (viewModel.IsCancelVisible)
        {
            viewModel.Cancel();
        }
        else
        {
            viewModel.Later();
        }
    }

    /// <summary>Показывает или прячет кнопку.</summary>
    /// <param name="name">Имя кнопки в разметке.</param>
    /// <param name="visible">Показывать ли её.</param>
    private void Show(string name, bool visible)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.IsVisible = visible;
        }
    }

    /// <summary>Подписывает кнопку на обработчик нажатия.</summary>
    /// <param name="name">Имя кнопки в разметке.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void Wire(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click += handler;
        }
    }

    /// <summary>Снимает обработчик нажатия.</summary>
    /// <param name="name">Имя кнопки в разметке.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void Unwire(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click -= handler;
        }
    }
}

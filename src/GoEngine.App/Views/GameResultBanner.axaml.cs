using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using GoEngine.App.Services.Logging;
using GoEngine.App.ViewModels;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Views;

/// <summary>Баннер итога партии: карточка по центру экрана называет исход и предлагает новую партию.</summary>
/// <remarks>
/// <para>
/// Итог виден и в строке состояния, но её легко не заметить: на настольной версии она стоит
/// среди прочих строк панели, на телефоне — в свёрнутой шторке. Баннер выносит исход отдельно
/// и красит его по признаку «выиграл / проиграл / ничья»: цвет победителя игроку ничего не
/// говорит — ему важно, выиграл он сам или нет (жалоба 2026-09-30).
/// </para>
/// <para>
/// Карточка стоит оверлеем поверх вида, по центру экрана, и одна на обе раскладки: полосой сверху
/// она на телефоне оказывалась отдельной строкой сетки над доской и уезжала от взгляда
/// (жалоба пользователя 2026-10-02). Раскладка меняет только размер кнопок
/// (<see cref="IsTouch"/>). «Закрыть» прячет карточку, чтобы игрок посмотрел итоговую доску;
/// следующий завершённый итог показывает её снова.
/// </para>
/// <para>
/// После сетевой партии «Новая партия» невозможна, пока не вышел из сети: карточка показывает
/// «Выйти из сетевой игры» вместо неё. Нерабочая серая кнопка в самом заметном месте экрана
/// сбивала ребёнка (жалоба пользователя 2026-11-09).
/// </para>
/// <para>
/// Вид не знает про партию: он получает модель представления и показывает готовые строки.
/// Разметка создаёт баннер конструктором без параметров — передать ей модель нечем, поэтому
/// модель подключает владелец вида методом <see cref="Attach"/>. Без подключения баннер молчит,
/// а его кнопки мертвы: итог не доходил до экрана ни на настольной версии, ни на телефоне
/// (регрессия D-065 §6).
/// </para>
/// </remarks>
public sealed partial class GameResultBanner : UserControl
{
    /// <summary>Класс крупной кнопки для телефона: в настольной раскладке его нет.</summary>
    private const string TouchClass = "touch";

    /// <summary>Логгер баннера: непредвиденные ошибки его действий не теряются.</summary>
    private readonly ILogger _log = AppLog.For<GameResultBanner>();

    /// <summary>Кнопки карточки: на телефоне всем им нужен размер пальца.</summary>
    private static readonly string[] ActionButtons =
        ["ResumeButton", "NewGameButton", "LeaveNetworkButton", "ReviewButton", "CloseButton"];

    /// <summary>Карточка на телефоне стоит шторкой снизу: класс и координаты как у макета.</summary>
    private const string BottomSheetClass = "bottom-sheet";

    /// <summary>Подключённая модель представления; <c>null</c>, пока владелец вида не подключил баннер.</summary>
    private MainViewModel? _viewModel;

    /// <summary>Итог, при котором игрок закрыл карточку; <c>null</c> — карточка не закрыта.</summary>
    /// <remarks>
    /// <para>
    /// Итог партии — не сообщение, которое можно потерять: игрок обязан посмотреть заключительную
    /// позицию и разметку, а карточка закрывает их собой. Поэтому «Закрыть» прячет карточку,
    /// но не отменяет итог.
    /// </para>
    /// <para>
    /// Запоминается сам итог, а не признак «показана/скрыта»: карточка молчит, пока итог тот же,
    /// и возвращается, когда он сменился (игрок начал и завершил новую партию, загрузил партию
    /// с другим результатом). Сравнение по тексту устойчиво к перерисовке и смене раскладки —
    /// они итог не меняют и карточку не возвращают.
    /// </para>
    /// </remarks>
    private string? _dismissedOutcome;

    /// <summary>Игрок попросил открыть разбор партии из окна результата.</summary>
    /// <remarks>
    /// Вид партии не знает разделов приложения: событие поднимает окно результата, а открывает
    /// раздел разбора оболочка. Если разбор текущей партии недоступен, кнопка остаётся и событие
    /// всё равно поднимается — оболочка открывает общий раздел разбора.
    /// </remarks>
    public event EventHandler? ReviewRequested;

    /// <summary>Игрок нажал «Новая партия» в окне результата.</summary>
    /// <remarks>
    /// Баннер не запускает партию сам: новая партия начинается с экрана настройки ИИ, а переход
    /// между разделами и сброс экрана настройки к текущим настройкам — дело оболочки. Так «Новая
    /// партия» из итога ведёт туда же, куда карточка главного экрана.
    /// </remarks>
    public event EventHandler? NewGameRequested;

    /// <summary>Создаёт баннер без модели: так его создаёт XAML.</summary>
    /// <remarks>
    /// Модель приходит позже — через <see cref="Attach"/> или конструктор с параметром:
    /// у разметки нет способа передать аргумент.
    /// </remarks>
    public GameResultBanner() => AvaloniaXamlLoader.Load(this);

    /// <summary>Создаёт баннер, сразу подключённый к партии.</summary>
    /// <param name="viewModel">Модель представления партии: из неё берутся строки итога.</param>
    /// <remarks>
    /// Модель подписывается на изменения: баннер появляется и исчезает вместе с итогом партии,
    /// а не по отдельной команде вида. Иначе каждый путь (ход, отмена, новая партия, загрузка
    /// файла) должен был бы помнить о баннере.
    /// </remarks>
    public GameResultBanner(MainViewModel viewModel)
        : this()
    {
        Attach(viewModel);
    }

    /// <summary>Подключает баннер к модели представления партии.</summary>
    /// <param name="viewModel">Модель представления партии; не <c>null</c>.</param>
    /// <remarks>
    /// Экземпляры баннера создаёт разметка — конструктором без параметров, поэтому подписку
    /// делает владелец вида сразу после <c>FindControl</c>. Повторный вызов безопасен: прежняя
    /// подписка снимается, новая ставится ровно одна — раскладка и пересоздание вида могут
    /// позвать метод ещё раз, а лишний обработчик удваивал бы и перерисовку, и запуск новой
    /// партии по нажатию.
    /// </remarks>
    public void Attach(MainViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        Detach();

        _viewModel = viewModel;

        Wire("ResumeButton", OnResumeClick);
        Wire("NewGameButton", OnNewGameClick);
        Wire("LeaveNetworkButton", OnLeaveNetworkClick);
        Wire("ReviewButton", OnReviewClick);
        Wire("CloseButton", OnCloseClick);

        viewModel.StateChanged += OnViewModelStateChanged;

        Refresh();
    }

    /// <summary>Сколько раз баннер пересобирался (для проверок пакетного обновления).</summary>
    internal int RefreshCount { get; private set; }

    /// <summary>Раскладка мобильная: карточка становится шторкой снизу, кнопки — крупнее.</summary>
    /// <remarks>
    /// Класс и форму ставит вид партии при смене раскладки: баннер один на обе раскладки.
    /// На телефоне карточка — шторка снизу по макету result (верхние углы 26, отступы 18/16/22),
    /// на столе — карточка по центру 440. Размер цели нажатия остаётся 48 DIP в обеих раскладках.
    /// </remarks>
    public bool IsTouch
    {
        get => this.FindControl<Button>("NewGameButton")?.Classes.Contains(TouchClass) == true;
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
                card.Margin = value ? new Avalonia.Thickness(0) : new Avalonia.Thickness(12);
                card.Padding = value
                    ? new Avalonia.Thickness(16, 18, 16, 22)
                    : new Avalonia.Thickness(24, 26, 24, 22);
            }

            // Макет result на телефоне: заголовок 25 px вместо 30 на столе.
            if (this.FindControl<TextBlock>("ResultHeadline") is { } headline)
            {
                headline.FontSize = value ? 25 : 30;
            }
        }
    }

    /// <summary>Показывает текущий итог партии или прячет баннер, если партия идёт.</summary>
    /// <remarks>
    /// Карточка показывается по состоянию партии, а закрытая игроком молчит, пока итог тот же:
    /// решение игрока снимается сменой самого итога, а не перерисовкой карточки.
    /// </remarks>
    public void Refresh()
    {
        if (_viewModel is null)
        {
            return;
        }

        RefreshCount++;

        // Итог называется сразу, как только партия закончилась: шага подтверждения подсчёта нет.
        var show = GameStatusLines.ShowOutcome(_viewModel.HasOutcome);
        var headline = _viewModel.ResultHeadline;
        var scoreLine = _viewModel.ResultScoreLine;
        var detail = _viewModel.ResultDetail;
        var caption = _viewModel.ResultCaption;
        var unfinished = _viewModel.NeedsScoreConfirmation;

        // Итог сменился (новая партия, другой результат) — закрытие снимается. Пока итога нет,
        // заголовок пуст, и это тоже «другой итог»: начатая партия отменяет решение игрока.
        if (!string.Equals(OutcomeKey(headline, scoreLine, detail, caption), _dismissedOutcome, StringComparison.Ordinal))
        {
            _dismissedOutcome = null;
        }

        IsVisible = show && _dismissedOutcome is null;

        if (this.FindControl<TextBlock>("ResultHeadline") is { } headlineText)
        {
            headlineText.Text = headline;
        }

        if (this.FindControl<TextBlock>("ResultScoreLine") is { } scoreText)
        {
            scoreText.Text = scoreLine;
            scoreText.IsVisible = !unfinished;
        }

        // Недоигранная партия показывает пояснение «счёт не принят»: заголовка без причины
        // игроку мало (N2 отчёта QA 2026-10-17).
        if (this.FindControl<TextBlock>("ResultDetail") is { } detailText)
        {
            detailText.Text = detail;
            detailText.IsVisible = unfinished;
        }

        if (this.FindControl<TextBlock>("ResultCaption") is { } captionText)
        {
            captionText.Text = caption;
        }

        if (this.FindControl<Button>("ResumeButton") is { } resume)
        {
            resume.IsVisible = unfinished;
        }

        // Непринятый счёт нельзя спрятать: тогда партия осталась бы закрытой, а вернуться
        // к ней было бы нечем. «Закрыть» возвращается вместе с принятым итогом.
        if (this.FindControl<Button>("CloseButton") is { } close)
        {
            close.IsVisible = !unfinished;
        }

        // Разбор доступен для оконченной партии; на недоигранной он не предлагается рядом
        // с «Продолжить партию».
        if (this.FindControl<Button>("ReviewButton") is { } review)
        {
            review.IsVisible = !unfinished;
        }

        // В сетевой партии новая партия начинается только после выхода из сетевого режима.
        // Поэтому «Новая партия» там не показывается вовсе: нерабочая кнопка в карточке
        // итога сбивала ребёнка (жалоба пользователя 2026-11-09), а на её месте — выход.
        if (this.FindControl<Button>("NewGameButton") is { } newGame)
        {
            newGame.IsVisible = !_viewModel.IsNetworkGame;
            newGame.IsEnabled = !_viewModel.IsNetworkGame;
        }

        if (this.FindControl<Button>("LeaveNetworkButton") is { } leaveNetwork)
        {
            leaveNetwork.IsVisible = _viewModel.IsNetworkGame;
        }
    }

    /// <summary>Снимает подписки прежнего подключения: иначе повторный вызов удваивал бы обработчики.</summary>
    private void Detach()
    {
        if (_viewModel is { } previous)
        {
            previous.StateChanged -= OnViewModelStateChanged;
        }

        // Обработчики кнопок снимаются теми же методами, которыми ставились: лямбда не дала бы
        // снять подписку, и после повторного Attach одно нажатие начинало бы две партии.
        Unwire("ResumeButton", OnResumeClick);
        Unwire("NewGameButton", OnNewGameClick);
        Unwire("LeaveNetworkButton", OnLeaveNetworkClick);
        Unwire("ReviewButton", OnReviewClick);
        Unwire("CloseButton", OnCloseClick);

        _viewModel = null;
    }

    /// <summary>Обновляет баннер один раз после пакета изменений состояния партии.</summary>
    /// <param name="sender">Модель представления.</param>
    /// <param name="e">Признак события; не используется — баннер читает готовые строки.</param>
    /// <remarks>
    /// Раньше подписка была на каждое свойство модели и пересобирала карточку десятки раз
    /// за один ход. Итог меняется только вместе со состоянием партии, поэтому достаточно
    /// <see cref="MainViewModel.StateChanged"/>.
    /// </remarks>
    private void OnViewModelStateChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>Закрывает карточку, если её можно закрыть, и говорит, закрылась ли она.</summary>
    /// <returns><c>true</c> — карточка была видима и закрыта; <c>false</c> — закрывать нечего.</returns>
    /// <remarks>
    /// Карточка стоит на затемнении поверх доски, и разметку итога (мёртвые камни, территория)
    /// за ней не видно. Закрытие — не отказ от итога: запоминается, какой именно итог закрыт,
    /// и <see cref="Refresh"/> вернёт карточку, когда итог станет другим. Непринятый счёт
    /// не закрывается: кнопка «Закрыть» в этом состоянии скрыта, и «Назад»/Esc не прячет
    /// недоигранную партию (N2 отчёта QA 2026-10-17).
    /// </remarks>
    public bool TryDismiss()
    {
        if (!IsVisible || _viewModel?.NeedsScoreConfirmation == true)
        {
            return false;
        }

        _dismissedOutcome = _viewModel is { } viewModel
            ? OutcomeKey(
                viewModel.ResultHeadline,
                viewModel.ResultScoreLine,
                viewModel.ResultDetail,
                viewModel.ResultCaption)
            : null;

        IsVisible = false;

        return true;
    }

    /// <summary>Закрывает карточку: игрок смотрит итоговую доску.</summary>
    /// <param name="sender">Кнопка «Закрыть».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        _ = TryDismiss();
    }

    /// <summary>Открывает разбор партии: поднимает событие для оболочки.</summary>
    /// <param name="sender">Кнопка «Разбор партии».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnReviewClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        ReviewRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Ключ итога: заголовок, строка счёта, пояснение и подпись — то, что видит игрок.</summary>
    /// <param name="headline">Крупная строка итога.</param>
    /// <param name="scoreLine">Строка счёта.</param>
    /// <param name="detail">Пояснение недоигранной партии.</param>
    /// <param name="caption">Подпись системы подсчёта и коми.</param>
    /// <returns>Текст итога, по которому видно, тот же он или сменился.</returns>
    private static string OutcomeKey(string headline, string scoreLine, string detail, string caption) =>
        $"{headline}\n{scoreLine}\n{detail}\n{caption}";

    /// <summary>Подписывает кнопку карточки на обработчик нажатия.</summary>
    /// <param name="name">Имя кнопки в разметке.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void Wire(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click += handler;
        }
    }

    /// <summary>Снимает обработчик нажатия с кнопки карточки.</summary>
    /// <param name="name">Имя кнопки в разметке.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void Unwire(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click -= handler;
        }
    }

    /// <summary>Возвращает игрока к недоигранной партии: счёт ещё не принят.</summary>
    /// <param name="sender">Кнопка «Продолжить партию».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Кнопка есть только там, где итог закрытой партии не принят (<see cref="MainViewModel.NeedsScoreConfirmation"/>):
    /// на почти пустой доске счёт отдавал бы всю её одному цвету. Позиция и ходы не меняются —
    /// игрок просто продолжает с того же места (N2 отчёта QA 2026-10-17).
    /// </remarks>
    private void OnResumeClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        _viewModel?.ResumeFinishedGame();
        Refresh();
    }

    /// <summary>Сообщает оболочке о желании начать новую партию через настройку ИИ.</summary>
    /// <param name="sender">Кнопка «Новая партия».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// Баннер партию не запускает: «Новая партия» ведёт на экран настройки ИИ, а переход
    /// выполняет оболочка, подписанная на <see cref="NewGameRequested"/>. В сетевой партии
    /// кнопка скрыта, и проверка страхует от программного нажатия.
    /// </remarks>
    private void OnNewGameClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        if (_viewModel?.IsNetworkGame == true)
        {
            return;
        }

        NewGameRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Выходит из сетевой партии прямо из карточки итога.</summary>
    /// <param name="sender">Кнопка «Выйти из сетевой игры».</param>
    /// <param name="e">Событие нажатия.</param>
    /// <remarks>
    /// В сетевой партии новая партия невозможна, пока не вышел из сети: выход и есть
    /// осмысленное действие после итога. Доску и часы сбрасывает модель.
    /// </remarks>
    private void OnLeaveNetworkClick(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;

        if (_viewModel is not null)
        {
            _ = ViewTasks.RunAsync(_viewModel.LeaveNetworkGameAsync, _log, "Выход из сети из итога");
        }
    }
}

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты баннера итога партии: подключение к модели, события новой партии и разбора.</summary>
/// <remarks>
/// Регрессия D-065 §6: оба баннера создаёт разметка конструктором без параметров, поэтому модель
/// приходит только через <see cref="GameResultBanner.Attach"/>. Без подключения баннер не показывал
/// исход партии, а его кнопка ничего не делала. Позиция взята готовая — та же, что в
/// <c>EndgameScoreTests</c>: доказанно мёртвая белая группа в углу и два паса подряд.
/// </remarks>
public sealed class GameResultBannerTests
{
    /// <summary>Размер доски проверок.</summary>
    private static readonly BoardSize Size = BoardSize.Size9;

    [Fact]
    public void Без_Attach_Баннер_Не_Показывает_Итог()
    {
        // Так создаёт баннер разметка; вид зовёт Refresh, но модели у баннера нет.
        var banner = new GameResultBanner();

        banner.Refresh();

        Assert.False(banner.IsVisible);
    }

    [Fact]
    public void После_Attach_Баннер_Показывает_Итог_Завершённой_Партии()
    {
        var banner = new GameResultBanner();

        banner.Attach(FinishedModel());

        Assert.True(banner.IsVisible);
    }

    [Fact]
    public void Партия_Заканчивается_При_Подключённом_Баннере_И_Карточка_Появляется_Сама()
    {
        // Шага «Посчитать» больше нет: два паса завершают партию, и карточка показывается без
        // единого нажатия (жалоба пользователя 2026-10-02 «не хочу ещё куда-то тыкать»).
        var model = Create();
        var banner = new GameResultBanner();
        banner.Attach(model);

        _ = model.LoadGame(DeadCornerGame());

        Assert.True(banner.IsVisible);
    }

    [Fact]
    public void После_Attach_Заголовок_Баннера_Совпадает_С_Моделью()
    {
        var model = FinishedModel();
        var banner = new GameResultBanner();

        banner.Attach(model);

        Assert.Equal(model.ResultHeadline, ResultHeadline(banner));
        Assert.Equal("Победа чёрных", ResultHeadline(banner));
    }

    [Fact]
    public void После_Attach_Надзаголовок_Баннера_Партия_Завершена()
    {
        var banner = new GameResultBanner();

        banner.Attach(FinishedModel());

        Assert.Equal("ПАРТИЯ ЗАВЕРШЕНА", ResultEyebrow(banner));
    }

    [Fact]
    public void После_Attach_Строка_Счёта_Совпадает_С_Моделью()
    {
        var model = FinishedModel();
        var banner = new GameResultBanner();

        banner.Attach(model);

        Assert.Equal(model.ResultScoreLine, ResultScoreLine(banner));
        Assert.Matches(@"^Чёрные \d+ : \d+(,\d+)? Белые$", ResultScoreLine(banner));
    }

    [Fact]
    public void После_Attach_Подпись_Баннера_Совпадает_С_Моделью()
    {
        var model = FinishedModel();
        var banner = new GameResultBanner();

        banner.Attach(model);

        Assert.Equal(model.ResultCaption, ResultCaption(banner));
        Assert.Equal("Японская система · коми 5,5", ResultCaption(banner));
    }

    [Fact]
    public void Модель_Называет_Победу_Белых_При_Перевесе_Белых()
    {
        var model = Create();
        _ = model.LoadGame(DeadCornerGame(new Komi(10)));

        Assert.Equal("Победа белых", model.ResultHeadline);
    }

    [Fact]
    public void Модель_Называет_Ничью_При_Равном_Счёте()
    {
        // Тот же угол с коми 6 даёт ровно 6 : 6 — ничья.
        var model = Create();
        _ = model.LoadGame(DeadCornerGame(new Komi(6)));

        Assert.Equal("Ничья", model.ResultHeadline);
    }

    [Fact]
    public void Модель_При_Сдаче_Чёрных_Счёт_И_Итог_Называют_Победителя_Сдачи()
    {
        // На доске перевес у чёрных (6 : 5,5), но чёрные сдались: победитель — белые.
        // Строка счёта и «Итог» в подробностях не должны называть другую сторону.
        var model = Create();
        _ = model.LoadGame(ResignGame(StoneColor.Black));

        Assert.Equal("Победа белых", model.ResultHeadline);
        Assert.Equal("Белые победили · сдача", model.ResultScoreLine);
        Assert.DoesNotContain(":", model.ResultScoreLine, StringComparison.Ordinal);
        Assert.Equal("Победа белых", model.DetailsScoreRows[2].Value);
    }

    [Fact]
    public void Модель_При_Сдаче_Белых_Счёт_И_Итог_Называют_Победителя_Сдачи()
    {
        var model = Create();
        _ = model.LoadGame(ResignGame(StoneColor.White));

        Assert.Equal("Победа чёрных", model.ResultHeadline);
        Assert.Equal("Чёрные победили · сдача", model.ResultScoreLine);
        Assert.Equal("Победа чёрных", model.DetailsScoreRows[2].Value);
    }

    [Fact]
    public void Карточка_Результата_Не_Несёт_Инертных_Классов_Баннера()
    {
        // Макет result — модальная карточка без старой подложки app-banner: класс result-card
        // перекрывал тень AppShadowModal тенью AppShadowCard, а result-win/loss/draw после
        // удаления app-banner стали инертными. Тон итога остаётся в модели (ResultTone).
        var model = FinishedModel();
        var banner = new GameResultBanner();

        banner.Attach(model);

        var classes = Card(banner).Classes;

        Assert.Contains("app-modal-card", classes);
        Assert.DoesNotContain("result-card", classes);
        Assert.DoesNotContain("result-win", classes);
        Assert.DoesNotContain("result-loss", classes);
        Assert.DoesNotContain("result-draw", classes);
    }

    [Fact]
    public void Баннер_Оформлен_Модальной_Карточкой_Ширины_440()
    {
        var banner = new GameResultBanner();

        Assert.Contains("app-modal-card", Card(banner).Classes);
        Assert.Equal(440, Card(banner).MaxWidth);
    }

    [Fact]
    public void Баннер_Показывает_Кнопки_Новой_Партии_Разбора_И_Закрытия()
    {
        var banner = new GameResultBanner(FinishedModel());

        Assert.Equal("Новая партия", NewGameButton(banner).Content);
        Assert.Equal("Разбор партии", ReviewButton(banner).Content);
        Assert.Equal("Закрыть", CloseButton(banner).Content);
        Assert.Contains("app-primary", NewGameButton(banner).Classes);
        Assert.Contains("app-action", ReviewButton(banner).Classes);
        Assert.Contains("app-ghost", CloseButton(banner).Classes);
        Assert.True(NewGameButton(banner).IsVisible);
        Assert.True(ReviewButton(banner).IsVisible);
        Assert.True(CloseButton(banner).IsVisible);
    }

    [Fact]
    public void В_Обычном_Результате_Нет_Старых_Кнопок_Продолжить_И_Выйти_Из_Сети()
    {
        var banner = new GameResultBanner(FinishedModel());

        Assert.False(ResumeButton(banner).IsVisible);
        Assert.False(LeaveNetworkButton(banner).IsVisible);
    }

    [Fact]
    public void Кнопка_Разбора_Поднимает_Событие_ReviewRequested()
    {
        var model = FinishedModel();
        var banner = new GameResultBanner(model);
        var requested = 0;
        banner.ReviewRequested += (_, _) => requested++;
        var moves = model.MoveNumber;

        ReviewButton(banner).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(1, requested);
        Assert.Equal(moves, model.MoveNumber);
    }

    [Fact]
    public void Кнопка_Новой_Партии_Поднимает_Событие_И_Не_Меняет_Партию_Сама()
    {
        // «Новая партия» из итога ведёт на экран настройки ИИ: баннер только сообщает оболочке
        // о желании, а модель и партия остаются как были до старта с экрана настройки.
        var model = FinishedModel();
        var banner = new GameResultBanner(model);
        var requested = 0;
        banner.NewGameRequested += (_, _) => requested++;
        var moves = model.MoveNumber;

        ClickNewGame(banner);

        Assert.Equal(1, requested);
        Assert.Equal(moves, model.MoveNumber);
        Assert.True(banner.IsVisible);
    }

    [Fact]
    public async Task Новая_Партия_Прячет_Баннер()
    {
        var model = FinishedModel();
        var banner = new GameResultBanner();
        banner.Attach(model);
        Assert.True(banner.IsVisible);

        await model.StartNewGameAsync();

        Assert.False(banner.IsVisible);
    }

    [Fact]
    public void В_Сетевой_Партии_Баннер_Не_Показывает_Новую_Партию_А_Предлагает_Выход()
    {
        // Жалоба пользователя 2026-11-09: после сетевой партии в карточке итога стояла
        // серая «Новая партия». В сети она невозможна, пока не вышел, — вместо неё выход.
        var banner = new GameResultBanner(FinishedNetworkModel());

        Assert.True(banner.IsVisible);
        Assert.False(NewGameButton(banner).IsVisible);
        Assert.True(LeaveNetworkButton(banner).IsVisible);
    }

    [Fact]
    public void В_Обычной_Партии_Баннер_Показывает_Новую_Партию_А_Не_Выход_Из_Сети()
    {
        var banner = new GameResultBanner(FinishedModel());

        Assert.True(NewGameButton(banner).IsVisible);
        Assert.False(LeaveNetworkButton(banner).IsVisible);
    }

    [Fact]
    public void Выход_Из_Сети_С_Баннера_Возвращает_В_Обычный_Режим()
    {
        // Кнопка выхода должна работать, а не просто закрывать карточку: модель
        // выходит из сетевого режима, и баннер гаснет вместе с итогом.
        var model = FinishedNetworkModel();
        var banner = new GameResultBanner(model);

        ClickLeaveNetwork(banner);

        Assert.False(model.IsNetworkGame);
        Assert.False(banner.IsVisible);
    }

    [Fact]
    public void Повторный_Attach_Не_Удваивает_Обработчики()
    {
        // Одно нажатие = одно событие «Новая партия»: лишний обработчик кнопки поднял бы
        // событие дважды и открыл настройку ИИ поверх уже открытой.
        var model = FinishedModel();
        var banner = new GameResultBanner();
        banner.Attach(model);
        banner.Attach(model);

        var starts = 0;
        banner.NewGameRequested += (_, _) => starts++;

        ClickNewGame(banner);

        Assert.Equal(1, starts);
    }

    [Fact]
    public void TryDismiss_Закрывает_Принятый_Итог()
    {
        var model = FinishedModel();
        var banner = new GameResultBanner(model);

        Assert.True(banner.TryDismiss());
        Assert.False(banner.IsVisible);
    }

    [Fact]
    public void TryDismiss_Не_Закрывает_Недоигранную_Партию()
    {
        var banner = new GameResultBanner(UnfinishedModel());

        Assert.False(banner.TryDismiss());
        Assert.True(banner.IsVisible);
    }

    [Fact]
    public void Повторный_Attach_Показывает_Итог()
    {
        // Повторное подключение — не ошибка: раскладка и пересоздание вида могут позвать его снова.
        var model = FinishedModel();
        var banner = new GameResultBanner();

        banner.Attach(model);
        banner.Attach(model);

        Assert.True(banner.IsVisible);
    }

    [Fact]
    public void Кнопка_Баннера_Сначала_Настольного_Размера()
    {
        // Крупный размер — признак мобильной раскладки. Пока раскладка не выбрана, кнопка
        // настольная: класс touch ставит вид партии, а не разметка (UiStyles.Controls.axaml).
        var banner = new GameResultBanner();

        Assert.False(banner.IsTouch);
    }

    [Fact]
    public void Мобильная_Раскладка_Делает_Кнопку_Крупной()
    {
        var banner = new GameResultBanner();

        banner.IsTouch = true;

        Assert.True(banner.IsTouch);
    }

    [Fact]
    public void Возврат_К_Настольной_Раскладке_Убирает_Крупную_Кнопку()
    {
        var banner = new GameResultBanner();
        banner.IsTouch = true;

        banner.IsTouch = false;

        Assert.False(banner.IsTouch);
    }

    [Fact]
    public void Карточка_Стоит_По_Центру_Экрана()
    {
        // Жалоба пользователя 2026-10-02: блок с исходом стоял полосой сверху и уезжал от взгляда.
        var banner = new GameResultBanner();

        var card = Card(banner);

        Assert.Equal((HorizontalAlignment.Center, VerticalAlignment.Center), (card.HorizontalAlignment, card.VerticalAlignment));
    }

    [Fact]
    public void Мобильная_Раскладка_Делает_Карточку_Шторкой_Снизу()
    {
        var banner = new GameResultBanner();

        banner.IsTouch = true;

        var card = Card(banner);

        Assert.Contains("bottom-sheet", card.Classes);
        Assert.Equal(
            (HorizontalAlignment.Stretch, VerticalAlignment.Bottom),
            (card.HorizontalAlignment, card.VerticalAlignment));
    }

    [Fact]
    public void Мобильная_Раскладка_Уменьшает_Заголовок_Результата()
    {
        // Макет result на телефоне: .result-card h2 — 25 px вместо 30 на столе.
        var banner = new GameResultBanner();
        var headline = banner.FindControl<TextBlock>("ResultHeadline")!;

        banner.IsTouch = true;

        Assert.Equal(25, headline.FontSize);

        banner.IsTouch = false;

        Assert.Equal(30, headline.FontSize);
    }

    [Fact]
    public void Возврат_К_Настольной_Раскладке_Возвращает_Карточку_В_Центр()
    {
        var banner = new GameResultBanner();
        banner.IsTouch = true;

        banner.IsTouch = false;

        var card = Card(banner);

        Assert.DoesNotContain("bottom-sheet", card.Classes);
        Assert.Equal(
            (HorizontalAlignment.Center, VerticalAlignment.Center),
            (card.HorizontalAlignment, card.VerticalAlignment));
    }

    [Fact]
    public void Карточка_Ограничена_По_Ширине()
    {
        // Без ограничения карточка растянулась бы в строку через весь монитор.
        var banner = new GameResultBanner();

        Assert.Equal(440, Card(banner).MaxWidth);
    }

    [Fact]
    public void Затемнение_Растянуто_На_Весь_Вид()
    {
        var banner = new GameResultBanner();

        var overlay = Overlay(banner);

        Assert.Equal((HorizontalAlignment.Stretch, VerticalAlignment.Stretch), (overlay.HorizontalAlignment, overlay.VerticalAlignment));
    }

    [Fact]
    public void Затемнение_Взято_Из_Темы()
    {
        // Цвет затемнения задаёт класс темы: жёсткий чёрный в тёмной теме сливался бы с фоном.
        var banner = new GameResultBanner();

        Assert.Contains("app-overlay", Overlay(banner).Classes);
    }

    [Fact]
    public void Кнопка_Закрыть_Прячет_Карточку()
    {
        var model = FinishedModel();
        var banner = new GameResultBanner();
        banner.Attach(model);

        ClickClose(banner);

        Assert.False(banner.IsVisible);
    }

    [Fact]
    public void Закрытая_Карточка_Не_Возвращается_От_Постороннего_Изменения()
    {
        // Закрытие не должно сниматься от перерисовки: иначе карточка мигала бы поверх доски,
        // которую игрок как раз рассматривает. Переключатель разметки итог не меняет.
        var model = FinishedModel();
        var banner = new GameResultBanner();
        banner.Attach(model);
        ClickClose(banner);

        model.ShowTerritory = false;

        Assert.False(banner.IsVisible);
    }

    [Fact]
    public void Закрытая_Карточка_Не_Возвращается_При_Том_Же_Итоге()
    {
        // Правило с двух сторон: молчит, пока итог тот же. Повторная загрузка той же
        // завершённой позиции итог не меняет — и карточка не появляется.
        var model = FinishedModel();
        var banner = new GameResultBanner();
        banner.Attach(model);
        ClickClose(banner);

        _ = model.LoadGame(DeadCornerGame());

        Assert.False(banner.IsVisible);
    }

    [Fact]
    public void Закрытая_Карточка_Возвращается_При_Другом_Итоге()
    {
        // «Закрыть» гасит карточку, пока итог тот же, а не навсегда: другая партия с другим
        // результатом обязана показаться снова.
        var model = FinishedModel();
        var banner = new GameResultBanner();
        banner.Attach(model);
        ClickClose(banner);

        _ = model.LoadGame(DeadCornerGame(new Komi(0.5)));

        Assert.True(banner.IsVisible);
    }

    [Fact]
    public void Мобильная_Раскладка_Делает_Крупной_И_Кнопку_Закрыть()
    {
        var banner = new GameResultBanner();

        banner.IsTouch = true;

        Assert.Contains("touch", CloseButton(banner).Classes);
        Assert.Contains("touch", ReviewButton(banner).Classes);
    }

    [Fact]
    public void Строка_Счёта_Баннера_Показывает_Обе_Стороны_И_Коми()
    {
        // Макет result выносит счёт отдельной строкой: «Чёрные 36 : 35,5 Белые».
        var banner = new GameResultBanner(FinishedModel());

        var line = ResultScoreLine(banner);

        Assert.Contains("Чёрные", line, StringComparison.Ordinal);
        Assert.Contains(":", line, StringComparison.Ordinal);
        Assert.Contains(",", line, StringComparison.Ordinal);
        Assert.Contains("Белые", line, StringComparison.Ordinal);
        Assert.Equal(2, line.Split(':').Length);
    }

    [Fact]
    public void Баннер_Недоигранной_Партии_Предлагает_Продолжить()
    {
        // N2 отчёта QA 2026-10-17: счёт на почти пустой доске не принят. Карточка называет
        // это словами и даёт вернуться к той же партии; спрятать её нельзя.
        var banner = new GameResultBanner(UnfinishedModel());

        Assert.True(ResumeButton(banner).IsVisible);
        Assert.False(CloseButton(banner).IsVisible);
    }

    [Fact]
    public void Баннер_Недоигранной_Партии_Показывает_Пояснение_Непринятого_Счёта()
    {
        // Заголовок «Партия недоиграна» без пояснения оставлял игрока в догадках: карточка
        // показывает ResultDetail («счёт не принят») и прячет строку счёта по доске.
        var model = UnfinishedModel();
        var banner = new GameResultBanner(model);

        var detail = banner.FindControl<TextBlock>("ResultDetail")!;

        Assert.True(detail.IsVisible);
        Assert.Equal(model.ResultDetail, detail.Text);
        Assert.Contains("счёт не принят", detail.Text ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.False(banner.FindControl<TextBlock>("ResultScoreLine")!.IsVisible);
    }

    [Fact]
    public void Продолжение_С_Баннера_Возвращает_Партию_В_Игру()
    {
        var model = UnfinishedModel();
        var banner = new GameResultBanner(model);

        ResumeButton(banner).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal("Идёт", model.Status);
        Assert.False(banner.IsVisible);
    }

    /// <summary>Модель закрытой, но явно недоигранной партии: камня нет у чёрных.</summary>
    /// <returns>Модель с двумя пасами подряд после одного белого камня.</returns>
    private static MainViewModel UnfinishedModel()
    {
        var model = Create();
        _ = model.LoadGame(new SgfGame(
            Size,
            Komi.For9x9,
            [
                Move.Pass(StoneColor.Black),
                Move.Play(new Point(4, 4), StoneColor.White),
                Move.Pass(StoneColor.Black),
                Move.Pass(StoneColor.White)
            ],
            null));

        return model;
    }

    /// <summary>Кнопка «Продолжить партию» внутри карточки.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    /// <returns>Кнопка разметки.</returns>
    private static Button ResumeButton(GameResultBanner banner) =>
        banner.FindControl<Button>("ResumeButton")!;

    /// <summary>Кнопка «Разбор партии» внутри карточки.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    /// <returns>Кнопка разметки.</returns>
    private static Button ReviewButton(GameResultBanner banner) =>
        banner.FindControl<Button>("ReviewButton")!;

    /// <summary>Создаёт модель представления со случайным соперником: партия в тесте идёт быстро.</summary>
    /// <returns>Модель представления партии 9×9; построение — общее для тестов.</returns>
    private static MainViewModel Create() => TestViewModel.Create(null, DifficultyLevel.Kyu30, size: Size);

    /// <summary>Создаёт модель завершённой партии: баннеру есть что показывать.</summary>
    /// <returns>Модель, в которой партия закончилась двумя пасами.</returns>
    /// <remarks>
    /// Отдельного шага подтверждения подсчёта нет: два паса завершают партию, и итог называется
    /// сразу. Мёртвые группы при этом уже помечены перебором — их видно на доске.
    /// </remarks>
    private static MainViewModel FinishedModel()
    {
        var model = Create();
        _ = model.LoadGame(DeadCornerGame());

        return model;
    }

    /// <summary>Нажимает кнопку баннера «Новая партия» так же, как её нажимает игрок.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    private static void ClickNewGame(GameResultBanner banner) =>
        NewGameButton(banner).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Нажимает кнопку карточки «Закрыть» так же, как её нажимает игрок.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    private static void ClickClose(GameResultBanner banner) =>
        CloseButton(banner).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Кнопка «Закрыть» внутри карточки.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    /// <returns>Кнопка разметки; отсутствие кнопки — сломанная разметка, а не сценарий теста.</returns>
    private static Button CloseButton(GameResultBanner banner) =>
        banner.FindControl<Button>("CloseButton")!;

    /// <summary>Модель завершённой сетевой партии: гость чёрными, соперник сдался.</summary>
    /// <returns>Модель в сетевом режиме, в которой итог уже назван.</returns>
    /// <remarks>
    /// Сдачу присылает хозяин комнаты подтверждённым ходом: так же сетевой итог приходит
    /// и в жизни, а локальную партию заканчивает та же модель.
    /// </remarks>
    private static MainViewModel FinishedNetworkModel()
    {
        var model = Create();
        var client = StartNetworkGuest(model);

        client.RaiseMoveApplied(new GoEngine.Multiplayer.MoveAppliedEventArgs(
            1, Move.Play(new Point(4, 4), StoneColor.Black), autoPass: false, remainingMs: 90_000));
        client.RaiseMoveApplied(new GoEngine.Multiplayer.MoveAppliedEventArgs(
            2, Move.Resign(StoneColor.White), autoPass: false, remainingMs: 90_000));

        Assert.True(model.IsNetworkGame, "модель вышла из сети до проверки");
        Assert.True(model.HasOutcome, "сетевая партия не завершилась");

        return model;
    }

    /// <summary>Подключает модель к сетевому сопернику на стороне гостя.</summary>
    /// <param name="model">Модель представления партии.</param>
    /// <returns>Подставной клиент: через него приходят подтверждённые ходы хозяина.</returns>
    private static FakeNetworkClient StartNetworkGuest(MainViewModel model)
    {
        // События сети модель перекладывает в захваченный SynchronizationContext, а в тесте
        // цикла сообщений нет: без этого подтверждённые ходы оставались бы в очереди,
        // и партия не завершалась бы (как в MainViewModelNetworkTests.CreateModel).
        SynchronizationContext.SetSynchronizationContext(null);

        var client = new FakeNetworkClient();
        var started = model.StartNetworkGuest(
            client,
            new GoEngine.Multiplayer.GuestSessionStarted(
                "0123456789abcdef0123456789abcdef", 9, 5.5, StoneColor.Black, 1, 90_000));

        Assert.True(started.IsSuccess, started.Error);

        return client;
    }

    /// <summary>Нажимает кнопку карточки «Выйти из сетевой игры».</summary>
    private static void ClickLeaveNetwork(GameResultBanner banner) =>
        LeaveNetworkButton(banner).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Кнопка «Выйти из сетевой игры» внутри баннера.</summary>
    private static Button LeaveNetworkButton(GameResultBanner banner) =>
        banner.FindControl<Button>("LeaveNetworkButton")!;

    /// <summary>Затемнение под карточкой: слой, на котором стоит сообщение.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    /// <returns>Рамка затемнения.</returns>
    private static Border Overlay(GameResultBanner banner) =>
        banner.FindControl<Border>("Overlay")!;

    /// <summary>Кнопка «Новая партия» внутри баннера.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    /// <returns>Кнопка разметки; отсутствие кнопки — сломанная разметка, а не сценарий теста.</returns>
    private static Button NewGameButton(GameResultBanner banner) =>
        banner.FindControl<Button>("NewGameButton")!;

    /// <summary>Надзаголовок карточки результата.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    /// <returns>Текст надзаголовка.</returns>
    private static string ResultEyebrow(GameResultBanner banner) =>
        banner.FindControl<TextBlock>("ResultEyebrow")!.Text ?? string.Empty;

    /// <summary>Крупный заголовок баннера.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    /// <returns>Текст заголовка.</returns>
    private static string ResultHeadline(GameResultBanner banner) =>
        banner.FindControl<TextBlock>("ResultHeadline")!.Text ?? string.Empty;

    /// <summary>Строка счёта карточки результата.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    /// <returns>Текст строки счёта.</returns>
    private static string ResultScoreLine(GameResultBanner banner) =>
        banner.FindControl<TextBlock>("ResultScoreLine")!.Text ?? string.Empty;

    /// <summary>Подпись системы подсчёта и коми.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    /// <returns>Текст подписи.</returns>
    private static string ResultCaption(GameResultBanner banner) =>
        banner.FindControl<TextBlock>("ResultCaption")!.Text ?? string.Empty;

    /// <summary>Карточка баннера: по её классам видно тон итога.</summary>
    /// <param name="banner">Баннер с разметкой.</param>
    /// <returns>Рамка карточки.</returns>
    private static Border Card(GameResultBanner banner) =>
        banner.FindControl<Border>("BannerCard")!;

    /// <summary>Строит партию с перевесом чёрных по доске, завершённую сдачей.</summary>
    /// <param name="resigning">Цвет сдавшегося игрока.</param>
    /// <returns>Прочитанная партия для <see cref="MainViewModel.LoadGame"/>.</returns>
    /// <remarks>
    /// Позиция та же, что в <see cref="DeadCornerGame"/>, но без двух пасов и с ходом-сдачей:
    /// на доске у чёрных перевес 6 : 5,5, поэтому сдача чёрных — случай, где победитель по сдаче
    /// (белые) расходится со счётом доски.
    /// </remarks>
    private static SgfGame ResignGame(StoneColor resigning)
    {
        List<Move> moves =
        [
            Move.Play(new Point(2, 0), StoneColor.Black),
            Move.Play(new Point(0, 0), StoneColor.White),
            Move.Play(new Point(2, 1), StoneColor.Black),
            Move.Play(new Point(1, 0), StoneColor.White),
            Move.Play(new Point(0, 2), StoneColor.Black),
            Move.Play(new Point(8, 8), StoneColor.White),
            Move.Play(new Point(1, 2), StoneColor.Black),
            Move.Play(new Point(8, 7), StoneColor.White)
        ];

        // Сдаётся тот, чья очередь: после восьми ходов ходят чёрные.
        if (resigning == StoneColor.White)
        {
            moves.Add(Move.Play(new Point(4, 4), StoneColor.Black));
        }

        moves.Add(Move.Resign(resigning));
        return new SgfGame(Size, Komi.For9x9, moves, null);
    }

    /// <summary>Строит партию 9×9 с мёртвой белой группой в углу, завершённую двумя пасами.</summary>
    /// <param name="komi">Коми партии; <c>null</c> — обычное для 9×9 (5.5).</param>
    /// <returns>Прочитанная партия для <see cref="MainViewModel.LoadGame"/>.</returns>
    /// <remarks>
    /// Позиция: чёрные закрыли угол (2,0), (2,1), (0,2), (1,2), внутри остались два белых камня.
    /// Ход белых в любую из двух пустых точек угла проигрывает: чёрные отвечают и снимают группу.
    /// Коми — параметр: та же позиция с другим коми даёт другой перевес, а значит и другой итог.
    /// </remarks>
    private static SgfGame DeadCornerGame(Komi? komi = null) => new(
        Size,
        komi ?? Komi.For9x9,
        [
            Move.Play(new Point(2, 0), StoneColor.Black),
            Move.Play(new Point(0, 0), StoneColor.White),
            Move.Play(new Point(2, 1), StoneColor.Black),
            Move.Play(new Point(1, 0), StoneColor.White),
            Move.Play(new Point(0, 2), StoneColor.Black),
            Move.Play(new Point(8, 8), StoneColor.White),
            Move.Play(new Point(1, 2), StoneColor.Black),
            Move.Play(new Point(8, 7), StoneColor.White),
            Move.Pass(StoneColor.Black),
            Move.Pass(StoneColor.White)
        ],
        null);
}

using System.IO;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.App.Tests;

/// <summary>Тесты вида партии: один счёт на экране, ряд действий телефона и баннер итога.</summary>
/// <remarks>
/// <para>
/// Регрессии жалоб пользователя 2026-10-02. №2,а: блок с сообщением (итог партии, приглашение
/// обновления) стоял полосой сверху — теперь он оверлеем по центру экрана. №2,б: панель действий
/// телефона была «плавающей» карточкой по центру доски, заезжала за её нижний край и оставляла
/// пустую колонку, когда «Территория» была скрыта. №3: счёт показывался дважды — в свёрнутой шторке
/// и в «Подробностях».
/// </para>
/// <para>
/// Замечания 2026-10-03: крестики мёртвых групп и знаки территории — только по кнопке «Территория»
/// (доска чистая, числа посчитанного видны всегда), а действия партии («Начать партию», отмена,
/// файлы, настройки) переехали из ряда и меню «Ещё» в карточку «Меню» по центру экрана.
/// </para>
/// <para>
/// Проверки идут по разметке и логическому дереву: окно в этой среде не открывается
/// (<c>AGENTS.md</c>, п. 14), а сторона доски и ширина панели считаются чистыми функциями
/// <c>BoardLayoutRules</c> — их проверяет <c>MobileLayoutRulesTests</c>.
/// </para>
/// </remarks>
public sealed class BoardViewTests
{
    /// <summary>Колонки ряда действий телефона: три действия партии, по одному на колонку.</summary>
    private static readonly int[] ActionColumns = [0, 1, 2];

    /// <summary>Пункты меню партии: действия партии и файлы; настройки и «Закрыть» живут в шапке и подложке.</summary>
    private static readonly string[] MenuCaptions =
    [
        "Закончить партию", "Отменить партию", "Сохранить партию", "Загрузить партию"
    ];

    [Fact]
    public void В_Настольной_Панели_Счёт_Показан_Один_Раз()
    {
        var (view, model) = Create();
        Finish(model);
        var layout = view.FindControl<Grid>("Layout")!;

        Assert.Equal(1, CountTexts(layout, model.BlackScoreText));
        Assert.Equal(1, CountTexts(layout, model.WhiteScoreText));
    }

    [Fact]
    public void В_Телефонной_Раскладке_Предварительный_Счёт_Стоит_Только_В_Окне_Подробностей()
    {
        // Макет details: предварительный счёт с пленными и территорией — в окне подробностей,
        // а не в карточке статуса телефона.
        var (view, model) = Create();
        Finish(model);
        var details = view.FindControl<Border>("DetailsOverlay")!;
        var mobile = view.FindControl<Grid>("MobileLayout")!;

        Assert.Equal(1, CountTexts(details, "ПРЕДВАРИТЕЛЬНЫЙ СЧЁТ"));
        Assert.Equal(0, CountTexts(mobile, "ПРЕДВАРИТЕЛЬНЫЙ СЧЁТ"));
        Assert.Equal(0, CountTexts(mobile, model.BlackScoreText));
    }

    [Fact]
    public void Технический_Разбор_Счёта_Убран_Из_Подробностей()
    {
        // Новый макет details: вместо стены технических строк — предварительный счёт и поля партии.
        var (view, model) = Create();
        Finish(model);
        var details = view.FindControl<Border>("DetailsOverlay")!;

        Assert.Null(view.FindControl<TextBlock>("DesktopScoreJapaneseText"));
        Assert.Null(view.FindControl<TextBlock>("DesktopScoreChineseText"));
        Assert.Null(view.FindControl<TextBlock>("DesktopScoreDeadText"));
        Assert.Equal(0, CountTexts(details, model.ScoreJapanese));
        Assert.Equal(0, CountTexts(details, model.ScoreChinese));
        Assert.Equal(0, CountTexts(details, model.ScoreDeadGroups));
        Assert.Equal(1, CountTexts(details, "ПРЕДВАРИТЕЛЬНЫЙ СЧЁТ"));
    }

    [Fact]
    public void Окно_Подробностей_Одно_На_Обе_Раскладки()
    {
        // Старые копии — настольная панель и телефонная шторка-копия — удалены.
        var (view, _) = Create();

        Assert.Null(view.FindControl<StackPanel>("DesktopDetailsPanel"));
        Assert.Null(view.FindControl<ScrollViewer>("SheetDetails"));
        Assert.Single(view.GetLogicalDescendants().OfType<Border>(), border => border.Name == "DetailsDialog");
    }

    [Fact]
    public void Окно_Результата_Показывается_Вместо_Карточки_В_Подробностях()
    {
        // Итог живёт в отдельном окне результата по макету result, а не в старом блоке подробностей.
        var (view, model) = Create();
        Finish(model);

        Assert.Null(view.FindControl<Border>("DesktopResultCard"));
        Assert.True(view.FindControl<GameResultBanner>("ResultBanner")!.IsVisible);
        Assert.Contains(model.Outcome, view.FindControl<TextBlock>("TurnLineText")!.Text!, StringComparison.Ordinal);
    }

    [Fact]
    public void После_Конца_Партии_Карточка_Статуса_Показывает_Окончание()
    {
        // Дефект 2 QA 2026-10-17: после диалога итога шапка пустела, и результат было
        // не посмотреть. Теперь статус называет конец партии в строке хода и в карточке телефона.
        var (view, model) = Create();
        Finish(model);

        var line = view.FindControl<TextBlock>("TurnLineText")!.Text ?? string.Empty;

        Assert.Contains(GameStatusLines.FinishedMark, line, StringComparison.Ordinal);
        Assert.Contains(model.Outcome, line, StringComparison.Ordinal);

        var mobile = view.FindControl<TextBlock>("MobileStatusLine")!.Text ?? string.Empty;

        Assert.Equal(GameStatusLines.FinishedMark, mobile);
        Assert.DoesNotContain(model.Outcome, mobile, StringComparison.Ordinal);
        Assert.False(view.FindControl<Border>("ClockChip")!.IsVisible, "часы остались в карточке хода");
        Assert.Null(view.FindControl<Button>("MobilePauseButton"));

        // Итог одной фразой — во второй строке телефонной карточки.
        var summary = view.FindControl<TextBlock>("MobileStatusSecondLine")!.Text ?? string.Empty;

        Assert.Equal(
            GameStatusLines.FinalLine(true, model.NeedsScoreConfirmation, model.Outcome, model.Status),
            summary);
        Assert.Contains(model.Outcome, summary, StringComparison.Ordinal);
        Assert.DoesNotContain(GameStatusLines.FinishedMark, summary, StringComparison.Ordinal);
    }

    [Fact]
    public void В_Партии_С_ИИ_Показан_Тип_Партии()
    {
        var (view, _) = Create();

        Assert.Equal("ПАРТИЯ С ИИ", view.FindControl<TextBlock>("TurnEyebrowText")!.Text);
        Assert.Null(view.FindControl<Button>("NewGameButton"));
        Assert.Null(view.FindControl<TextBlock>("GameMetaText"));

        // Выбор доски и уровня живёт в меню окна «Партия», а не на панели: панель без дублей.
        Assert.Null(view.FindControl<Grid>("LevelPanel"));
    }

    [Fact]
    public void Настольная_Панель_Не_Дублирует_Меню_Партии()
    {
        // Жалоба владельца 2026-11-12: выбор доски и уровня, «Настройки…», «Сохранить»
        // и «Загрузить» стояли и на панели, и в меню окна «Партия». У действия должно быть
        // одно место: на настольной раскладке — меню окна, на телефоне — меню партии.
        var (view, _) = Create();

        foreach (var name in new[] { "SizePanel", "LevelPanel", "AiFilesRow", "SaveButton", "LoadButton" })
        {
            Assert.Null(view.FindControl<Control>(name));
        }

        // «Настройки» живут в верхней полосе, а не в панели партии.
        var panel = view.FindControl<Border>("Panel")!;
        Assert.DoesNotContain(view.FindControl<Button>("SettingsButton")!, panel.GetLogicalDescendants().OfType<Button>());

        // Остальные входы те же и не пострадали: меню партии и файлы в шторке телефона.
        var menu = MenuOverlay(view);

        Assert.NotNull(menu.FindControl<Button>("MenuSaveButton"));
        Assert.NotNull(menu.FindControl<Button>("MenuLoadButton"));
        Assert.Null(menu.FindControl<Button>("MenuSettingsButton"));
        Assert.Null(menu.FindControl<Button>("MenuCloseButton"));
        Assert.Null(menu.FindControl<Button>("MenuNewGameButton"));
        Assert.Null(view.FindControl<Button>("MobileSaveButton"));
        Assert.Null(view.FindControl<Button>("MobileLoadButton"));
    }

    [Fact]
    public void В_Партии_С_ИИ_Подробности_Не_Раскрываются_Принудительно()
    {
        var (view, model) = Create();

        Assert.False(view.IsDetailsShown);

        Click(view.FindControl<Button>("DetailsButton")!);
        Assert.True(view.IsDetailsShown);

        model.StartGame();
        Assert.True(view.IsDetailsShown);
    }

    [Fact]
    public void В_Сетевой_Партии_Скрыты_Элементы_ИИ_И_Показан_Соперник()
    {
        // Замечание пользователя 2026-11-09: в игре с другом не должно быть уровня,
        // нейросети и прочих элементов, которые принадлежат только партии с ИИ.
        var (view, model) = Create();
        var client = new FakeNetworkClient();
        var started = model.StartNetworkGuest(
            client,
            new GoEngine.Multiplayer.GuestSessionStarted(
                "0123456789abcdef0123456789abcdef", 9, 5.5, StoneColor.White, 1, 90_000));

        Assert.True(started.IsSuccess, started.Error);
        Assert.Equal("ПАРТИЯ С ДРУГОМ", view.FindControl<TextBlock>("TurnEyebrowText")!.Text);
        Assert.False(view.FindControl<TextBlock>("TurnColorsText")!.IsVisible);
        Assert.False(view.FindControl<TextBlock>("MobileColorsText")!.IsVisible);
        Assert.Null(view.FindControl<Button>("NewGameButton"));
        Assert.False(view.FindControl<Button>("UndoButton")!.IsVisible);
        Assert.False(view.FindControl<Button>("RedoButton")!.IsVisible);
        Assert.False(view.FindControl<Button>("MobileRedoButton")!.IsVisible);
        Assert.Equal(2, view.FindControl<Grid>("DesktopActionRow")!.ColumnDefinitions.Count);
        Assert.Null(view.FindControl<Button>("MobilePauseButton"));
        Assert.Null(view.FindControl<Control>("MobileFilesPanel"));
        Assert.Null(view.FindControl<TextBlock>("MobileStatsText"));
        Assert.Null(view.FindControl<TextBlock>("MobileLevelHintText"));
        Assert.Null(view.FindControl<TextBlock>("DesktopLevelHintText"));
        Assert.Equal(2, view.FindControl<Grid>("MobileActionRow")!.ColumnDefinitions.Count);
        Assert.Equal(1, Grid.GetColumn(view.FindControl<Control>("MobileTerritoryButton")!));

        var opponent = view.FindControl<TextBlock>("NetworkOpponentText")!;

        Assert.True(opponent.IsVisible);
        Assert.Contains("Соперник", opponent.Text, StringComparison.Ordinal);
        Assert.Contains("ты: белые", opponent.Text, StringComparison.Ordinal);

        // Соперник на телефоне назван один раз — в свёрнутой шторке; в подробностях
        // повторной строки нет (жалоба 2026-11-09: имя и цвета дублировались).
        Assert.Null(view.FindControl<TextBlock>("MobileNetworkOpponentText"));

        var mobileSummary = view.FindControl<TextBlock>("MobileOpponentSummary")!;

        Assert.True(mobileSummary.IsVisible);
        Assert.Contains("Ты: белые", mobileSummary.Text, StringComparison.Ordinal);
        Assert.Contains("(чёрные)", mobileSummary.Text, StringComparison.Ordinal);

        // «Подробности» в сети не пропадают: поля партии показывают соперника и цвет из сети,
        // а не уровень ИИ.
        Assert.True(view.FindControl<Button>("DetailsButton")!.IsVisible);
        Assert.Null(view.FindControl<TextBlock>("DesktopStatsText"));
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key == "Уровень соперника");
        Assert.Contains(model.DetailsFieldRows, row => row.Key == "Соперник");
    }

    [Fact]
    public void После_Закрытия_Карточки_Итог_Остаётся_В_Панели()
    {
        // Дефект 2 QA 2026-10-17: итог жил только в закрываемом диалоге. «Закрыть» прячет
        // карточку, но не итог: признак конца, победитель и счёт остаются в панели.
        var (view, model) = Create();
        Finish(model);

        var banner = view.FindControl<GameResultBanner>("ResultBanner")!;
        Click(banner.FindControl<Button>("CloseButton")!);

        Assert.False(banner.IsVisible, "карточка итога не закрылась");

        var status = view.FindControl<TextBlock>("TurnLineText")!.Text ?? string.Empty;

        Assert.Contains(GameStatusLines.FinishedMark, status, StringComparison.Ordinal);
        Assert.Contains(model.Outcome, status, StringComparison.Ordinal);
        Assert.Equal(model.BlackScoreText, view.FindControl<TextBlock>("BlackScoreText")!.Text);
        Assert.Equal(model.WhiteScoreText, view.FindControl<TextBlock>("WhiteScoreText")!.Text);

        // Итог и способ завершения остаются в окне «Подробности», но само окно после итога
        // не раскрывается: игрок видит доску и карточку результата.
        Assert.Null(view.FindControl<TextBlock>("DesktopStatusReasonText"));
        var details = view.FindControl<Border>("DetailsOverlay")!;
        var statusLine = view.FindControl<TextBlock>("DetailsStatusLine")!;

        Assert.False(details.IsVisible, "подробности раскрылись сами после итога");
        Assert.Contains(model.Outcome, statusLine.Text, StringComparison.Ordinal);
        Assert.Contains("Ход", statusLine.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Отмена_Партии_Спрашивает_Подтверждение()
    {
        // Дефект 1 QA 2026-10-17: «Отменить партию» обнуляла партию мгновенно, без вопроса.
        var (view, model) = Create();
        model.StartGame();

        var board = model.Board;

        view.ShowMenu();
        Click(view.FindControl<Button>("MenuAbortButton")!);

        Assert.True(view.IsAbortConfirmShown, "подтверждение не появилось");
        Assert.True(model.IsGameStarted, "партия отменена до ответа");
        Assert.Same(board, model.Board);
    }

    [Fact]
    public void Отказ_В_Подтверждении_Оставляет_Партию()
    {
        // «Отмена» в вопросе возвращает к партии, а не обнуляет её.
        var (view, model) = Create();
        model.StartGame();

        var board = model.Board;

        view.ShowMenu();
        Click(view.FindControl<Button>("MenuAbortButton")!);
        Click(view.FindControl<Button>("AbortCancelButton")!);

        Assert.False(view.IsAbortConfirmShown, "вопрос остался на экране");
        Assert.True(model.IsGameStarted, "партия отменена по отказу");
        Assert.Same(board, model.Board);
    }

    [Fact]
    public void Подтверждение_Отменяет_Партию()
    {
        // Единственный путь к отмене — вторая кнопка вопроса.
        var (view, model) = Create();
        model.StartGame();
        view.ShowMenu();
        Click(view.FindControl<Button>("MenuAbortButton")!);

        Click(view.FindControl<Button>("AbortConfirmButton")!);

        Assert.False(view.IsAbortConfirmShown, "вопрос не закрылся");
        Assert.False(model.IsGameStarted, "партия не отменена по подтверждению");
    }

    [Fact]
    public void Меню_Спрашивает_Подтверждение_Отмены()
    {
        // Меню партии — второй вход к отмене: вопрос тот же, партия до ответа не меняется.
        var (view, model) = Create();
        model.StartGame();

        var board = model.Board;

        view.ShowMenu();
        Click(view.FindControl<Button>("MenuAbortButton")!);

        Assert.True(view.IsAbortConfirmShown, "меню отменило партию без вопроса");
        Assert.False(MenuOverlay(view).IsVisible, "меню осталось поверх вопроса");
        Assert.Same(board, model.Board);
    }

    [Fact]
    public void Строка_Сообщения_Не_Входит_В_Нижнюю_Карточку()
    {
        // Дефект 4 QA 2026-10-17: строка статуса стояла в нижней карточке, её появление
        // росло карточку и двигало доску на 29 px. Сообщение — оверлей в месте доски.
        var (view, _) = Create();
        var status = view.FindControl<Border>("MobileStatusCard")!;
        var hint = view.FindControl<TextBlock>("MobileHint")!;
        var boardRow = view.FindControl<Panel>("MobileBoardRow")!;

        Assert.DoesNotContain(hint, status.GetLogicalDescendants().OfType<TextBlock>());
        Assert.Contains(hint, boardRow.GetLogicalDescendants().OfType<TextBlock>());
    }

    [Fact]
    public void Плашка_Сообщения_Не_Ловит_Нажатия()
    {
        // Плашка висит над доской: если бы она ловила нажатия, часть доски стала бы мёртвой.
        var (view, _) = Create();

        Assert.False(view.FindControl<Border>("MobileHintPill")!.IsHitTestVisible);
    }

    [Fact]
    public void Сообщение_Показывается_Плашкой_Над_Доской()
    {
        var (view, _) = Create();

        view.ShowHint("Партия сохранена: game.sgf");

        Assert.True(view.FindControl<Border>("MobileHintPill")!.IsVisible, "плашка не показалась");
        Assert.Equal("Партия сохранена: game.sgf", view.FindControl<TextBlock>("MobileHint")!.Text);
    }

    [Fact]
    public void Подсказки_Партии_Объявляются_Диктору()
    {
        // F10: отказы AI, сохранения и SGF показываются через ShowHint; без LiveSetting
        // экранный диктор о них молчит.
        var (view, _) = Create();
        var hint = view.FindControl<TextBlock>("Hint")!;
        var mobileHint = view.FindControl<TextBlock>("MobileHint")!;

        view.ShowHint("Не удалось сохранить партию");

        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(hint));
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(mobileHint));
        Assert.True(hint.IsVisible, "настольная подсказка не показалась");
        Assert.True(mobileHint.IsVisible, "мобильная подсказка не показалась");
    }

    [Fact]
    public void Подсказка_Паузы_Называет_Действительную_Кнопку()
    {
        // Дефект 5 QA 2026-10-17: подсказка звала нажать «Продолжить», а кнопка — «Дальше».
        var (view, model) = Create();
        model.StartGame();
        model.PauseGame();

        var label = view.FindControl<TextBlock>("MenuPauseText")!;

        Assert.Equal("Дальше", label.Text);
        Assert.Contains($"«{label.Text}»", BoardView.PausedHint, StringComparison.Ordinal);
        Assert.DoesNotContain("Продолжить", BoardView.PausedHint, StringComparison.Ordinal);
    }

    [Fact]
    public void После_Итога_Новая_Партия_Есть_Только_В_Карточке_Итога()
    {
        // «Новая партия» после итога — одно место: карточка результата. Скрытые дубли
        // в меню и панели убраны, чтобы не было второй кнопки с тем же действием.
        var (view, model) = Create();
        Finish(model);

        Assert.Null(view.FindControl<Button>("MenuNewGameButton"));
        Assert.Null(view.FindControl<Button>("NewGameButton"));
        var banner = view.FindControl<GameResultBanner>("ResultBanner")!;
        Assert.True(banner.IsVisible);
        Assert.True(banner.FindControl<Button>("NewGameButton")!.IsVisible);
    }

    [Fact]
    public void Пленные_Показаны_Только_В_Окне_Подробностей()
    {
        // Жалоба 2026-10-02 №3: одна и та же величина стояла и на главном экране, и в подробностях.
        // Пленные и территория — в блоке предварительного счёта окна подробностей.
        var (view, model) = Create();
        Finish(model);

        var details = view.FindControl<Border>("DetailsOverlay")!;
        var mobile = view.FindControl<Grid>("MobileLayout")!;
        var scores = model.DetailsScoreRows;
        var texts = details.GetLogicalDescendants().OfType<TextBlock>()
            .Select(block => block.Text ?? string.Empty)
            .ToList();

        Assert.Null(view.FindControl<TextBlock>("DesktopPrisonersText"));
        Assert.Contains(scores, row => row.Key.Contains("пленных", StringComparison.Ordinal));
        Assert.All(scores, row =>
        {
            Assert.Contains(row.Key, texts);
            Assert.Contains(row.Value, texts);
        });
        Assert.Equal(0, CountTexts(mobile, "ПРЕДВАРИТЕЛЬНЫЙ СЧЁТ"));
    }

    [Fact]
    public void Счёт_Убран_Из_Подробностей_Шторки()
    {
        var (view, _) = Create();

        Assert.Null(view.FindControl<TextBlock>("MobileScoreText"));
    }

    [Fact]
    public void Счёт_Убран_Из_Строки_Над_Подробностями_Панели()
    {
        var (view, _) = Create();

        Assert.Null(view.FindControl<TextBlock>("DesktopScoreDetailText"));
    }

    [Fact]
    public void Панель_Согласования_Убрана_Из_Панели_Партии()
    {
        var (view, _) = Create();

        Assert.Null(view.FindControl<Border>("DesktopCountingPanel"));
    }

    [Fact]
    public void Полоса_Согласования_Убрана_С_Доски_Телефона()
    {
        var (view, _) = Create();

        Assert.Null(view.FindControl<Border>("MobileCountingBar"));
    }

    [Fact]
    public void Панель_Согласования_Убрана_Из_Подробностей_Шторки()
    {
        var (view, _) = Create();

        Assert.Null(view.FindControl<Border>("SheetCountingPanel"));
    }

    [Fact]
    public void Кнопки_Посчитать_Больше_Нет()
    {
        // Игрок не подтверждает подсчёт кнопкой: оценка приходит сама (жалоба 2026-10-02).
        var (view, _) = Create();

        Assert.Empty(Buttons(view, "Посчитать"));
    }

    [Fact]
    public void После_Конца_Партии_Приглашения_Проверить_Пометки_Нет()
    {
        // Шага согласования больше нет: после двух пасов на экране только итог, а не просьба
        // подтвердить пометки (жалоба пользователя 2026-10-02 «не хочу ещё куда-то тыкать»).
        var (view, model) = Create();
        Finish(model);

        Assert.Equal(0, CountTexts(view, "Проверьте пометки"));
    }

    [Fact]
    public void После_Конца_Партии_Строки_Согласования_Нет()
    {
        var (view, model) = Create();
        Finish(model);

        Assert.Equal(0, CountTexts(view, "Согласование подсчёта"));
    }

    [Fact]
    public void Разметка_Территории_Выключена_По_Умолчанию_На_Телефоне()
    {
        // Доска чистая до нажатия: крестики и знаки территории игрок просит сам (D-071).
        var (view, _) = Create();

        Assert.False(view.FindControl<ToggleButton>("MobileTerritoryButton")!.IsChecked);
    }

    [Fact]
    public void Разметка_Территории_Выключена_По_Умолчанию_В_Панели_Партии()
    {
        var (view, _) = Create();

        Assert.False(view.FindControl<ToggleButton>("TerritoryButton")!.IsChecked);
    }

    [Fact]
    public void Старые_Технические_Строки_Счёта_Убраны()
    {
        // Новый макет details убрал стену технических строк: остались поля партии и
        // предварительный счёт с пленными и территорией.
        var (view, _) = Create();

        Assert.Null(view.FindControl<TextBlock>("DesktopBreakdownText"));
        Assert.Null(view.FindControl<TextBlock>("DesktopTermsHint"));
        Assert.Null(view.FindControl<TextBlock>("DesktopLevelHintText"));
        Assert.Null(view.FindControl<TextBlock>("DesktopPrisonersText"));
        Assert.Null(view.FindControl<TextBlock>("DesktopStatusReasonText"));
        Assert.Null(view.FindControl<StackPanel>("DesktopDetailsPanel"));
    }

    [Fact]
    public void Территория_Не_Показана_Пока_Разметка_Выключена()
    {
        var (view, _) = Create();

        Assert.Null(view.FindControl<BoardControl>("Board")!.Territory);
    }

    [Fact]
    public void Крестики_Мёртвых_Групп_Не_Рисуются_Пока_Разметка_Выключена()
    {
        // Оценку перебор даёт и без разметки, но крестики — часть картинки: пока игрок не нажал
        // «Территорию», доска остаётся чистой (замечание пользователя 2026-10-03).
        var (view, model) = Create();
        Finish(model);

        Assert.Null(view.FindControl<BoardControl>("Board")!.DeadPoints);
    }

    [Fact]
    public void Крестики_Мёртвых_Групп_Видны_При_Включённой_Разметке()
    {
        var (view, model) = Create();
        Finish(model);

        model.ShowTerritory = true;

        Assert.NotEmpty(view.FindControl<BoardControl>("Board")!.DeadPoints!);
    }

    [Fact]
    public void Переключатель_Включает_Разметку_Территории()
    {
        var (view, model) = Create();

        model.ShowTerritory = true;

        Assert.NotNull(view.FindControl<BoardControl>("Board")!.Territory);
    }

    [Fact]
    public void Кнопки_Новая_Партия_В_Мобильном_Ряду_Больше_Нет()
    {
        // Действия переехали в меню: ряд стал короче и ровнее (замечание 2026-10-03).
        var (view, _) = Create();

        Assert.Null(view.FindControl<Button>("MobileNewGameButton"));
    }

    [Fact]
    public void Кнопки_Ещё_В_Мобильном_Ряду_Больше_Нет()
    {
        var (view, _) = Create();

        Assert.Null(view.FindControl<Button>("MobileMoreButton"));
    }

    [Fact]
    public void Меню_Скрыто_При_Запуске()
    {
        var (view, _) = Create();

        Assert.False(MenuOverlay(view).IsVisible);
    }

    [Fact]
    public void Меню_Открывается()
    {
        var (view, _) = Create();

        view.ShowMenu();

        Assert.True(MenuOverlay(view).IsVisible);
    }

    [Fact]
    public void Меню_Закрывается()
    {
        var (view, _) = Create();
        view.ShowMenu();

        view.CloseMenu();

        Assert.False(MenuOverlay(view).IsVisible);
    }

    [Fact]
    public void Меню_Стоит_Шторкой_Внизу_Экрана()
    {
        // Карточка по центру заменена шторкой снизу: она ближе к большому пальцу и не закрывает
        // доску целиком (замечание пользователя 2026-10-06).
        var (view, _) = Create();

        var sheet = view.FindControl<Border>("MenuCard")!;

        Assert.Equal(
            (HorizontalAlignment.Stretch, VerticalAlignment.Bottom),
            (sheet.HorizontalAlignment, sheet.VerticalAlignment));
    }

    [Fact]
    public void Меню_Стоит_На_Затемнении()
    {
        var (view, _) = Create();

        Assert.Contains("app-backdrop", view.FindControl<Button>("MenuBackdrop")!.Classes);
    }

    [Fact]
    public void Меню_Закрывается_Нажатием_По_Затемнению()
    {
        var (view, _) = Create();
        view.ShowMenu();

        Click(view.FindControl<Button>("MenuBackdrop")!);

        Assert.False(MenuOverlay(view).IsVisible);
    }

    [Fact]
    public void Меню_Содержит_Пункты_Партии()
    {
        var (view, _) = Create();

        Assert.Equal(
            MenuCaptions,
            ButtonsIn(MenuOverlay(view))
                .Select(LabelOf)
                .Where(caption => MenuCaptions.Contains(caption))
                .ToArray());
    }

    [Fact]
    public void Кнопка_Меню_Открывает_Меню_Партии()
    {
        var (view, _) = Create();

        Click(view.FindControl<Button>("GameMenuButton")!);

        Assert.True(MenuOverlay(view).IsVisible);
    }

    [Fact]
    public void Кнопка_Меню_Закрывает_Меню_Повторным_Нажатием()
    {
        var (view, _) = Create();
        view.ShowMenu();

        Click(view.FindControl<Button>("GameMenuButton")!);

        Assert.False(MenuOverlay(view).IsVisible);
    }

    [Fact]
    public void Шапка_Телефона_Не_Перегружена()
    {
        // Одна пара кнопок «Подробности» и «Настройки» на обе раскладки: мобильных дублей нет.
        var (view, _) = Create();

        Assert.NotNull(view.FindControl<Button>("DetailsButton"));
        Assert.NotNull(view.FindControl<Button>("SettingsButton"));
        Assert.Null(view.FindControl<Button>("MobileDetailsButton"));
        Assert.Null(view.FindControl<Button>("MobileSettingsButton"));
        Assert.Equal("Подробности", AutomationProperties.GetName(view.FindControl<Button>("DetailsButton")!));
        Assert.Equal("Настройки", AutomationProperties.GetName(view.FindControl<Button>("SettingsButton")!));
        Assert.Equal("Меню партии", AutomationProperties.GetName(view.FindControl<Button>("GameMenuButton")!));
        Assert.NotNull(view.FindControl<Button>("BackToHomeButton"));
        Assert.Null(view.FindControl<Button>("MobilePauseButton"));
        Assert.NotNull(view.FindControl<TextBlock>("TurnPillText"));
        Assert.NotNull(view.FindControl<TextBlock>("MobileStatusLine"));
    }

    [Fact]
    public void Меню_Не_Открывает_Настройки_И_Не_Дублирует_Их()
    {
        // Настройки открываются только шестерёнкой в шапке: строки «Настройка партии»
        // и «Закрыть» в шторке больше нет.
        var (view, _) = Create();
        view.ShowMenu();

        Assert.Null(view.FindControl<Button>("MenuSettingsButton"));
        Assert.Null(view.FindControl<Button>("MenuCloseButton"));
        Assert.Null(view.FindControl<Button>("MenuNewGameButton"));
        Assert.True(MenuOverlay(view).IsVisible);
        Assert.False(view.IsSettingsShown);
    }

    [Fact]
    public void Экран_Настроек_Называется_Настройками()
    {
        var (view, _) = Create();

        Assert.Equal("Настройки", view.FindControl<TextBlock>("SettingsTitle")!.Text);
    }

    [Fact]
    public void Вид_Партии_Отдаёт_Вид_Настроек()
    {
        var (view, _) = Create();

        Assert.Same(SettingsArea(view), view.Settings);
    }

    [Fact]
    public void Окно_Настроек_Ограничено_Шириной_Макета()
    {
        var (view, _) = Create();

        Assert.Equal(440, view.FindControl<Border>("SettingsDialog")!.MaxWidth);
    }

    [Fact]
    public void Меню_Закрывается_Перед_Действием()
    {
        // Нажали «Закончить партию» в меню — шторка уходит, игрок видит вопрос поверх партии.
        var (view, model) = Create();
        model.StartGame();
        view.ShowMenu();

        Click(view.FindControl<Button>("MenuFinishButton")!);

        Assert.False(MenuOverlay(view).IsVisible);
        Assert.True(view.IsFinishConfirmShown);
    }

    [Fact]
    public void В_Меню_Нет_Удалённых_Строк()
    {
        // «Настройка партии», «Закрыть» и скрытые дубли «Новой партии» убраны; остались
        // действия партии и файлы, а закрытие идёт подложкой, свайпом и системной «Назад».
        var (view, _) = Create();
        var menu = MenuOverlay(view);

        foreach (var name in new[]
        {
            "MenuNewGameButton", "MenuSettingsButton", "MenuCloseButton",
            "MobilePostGameRow", "MobilePostGameNewGameButton", "MobilePostGameLeaveButton"
        })
        {
            Assert.Null(view.FindControl<Control>(name));
        }

        Assert.NotNull(menu.FindControl<Button>("MenuBackdrop"));
        Assert.NotNull(menu.FindControl<Button>("MenuFinishButton"));
        Assert.NotNull(menu.FindControl<Button>("MenuAbortButton"));
        Assert.NotNull(menu.FindControl<Button>("MenuSaveButton"));
        Assert.NotNull(menu.FindControl<Button>("MenuLoadButton"));
        Assert.NotNull(menu.FindControl<Button>("MenuLeaveNetworkButton"));
        Assert.NotNull(menu.FindControl<Button>("MenuResignNetworkButton"));
    }

    [Fact]
    public void Меню_Повторным_Нажатием_Закрывается()
    {
        var (view, _) = Create();
        view.ShowMenu();

        view.ToggleMenu();

        Assert.False(MenuOverlay(view).IsVisible);
    }

    [Fact]
    public void Экран_Настроек_Растянут_На_Весь_Вид()
    {
        // Полноценный экран, а не карточка по центру: ни ограничений ширины, ни скруглений.
        var (view, _) = Create();
        var card = view.FindControl<Border>("SettingsCard")!;

        Assert.Equal(
            (double.PositiveInfinity, double.PositiveInfinity, default(Avalonia.CornerRadius)),
            (card.MaxWidth, card.MaxHeight, card.CornerRadius));
    }

    [Fact]
    public void Экран_Настроек_Закрывается_Кнопкой_Сохранить()
    {
        // Регрессия 2026-10-03: у экрана настроек не было кнопок — игрок не мог ни применить
        // выбор, ни отказаться от него.
        var (view, _) = Create();

        Assert.Equal("Сохранить", SettingsButton(view, "SaveButton").Content);
    }

    [Fact]
    public void Экран_Настроек_Закрывается_Кнопкой_Отмена()
    {
        var (view, _) = Create();

        Assert.Equal("Отмена", SettingsButton(view, "CancelButton").Content);
    }

    [Fact]
    public void Сохранение_Настроек_Не_Перезапускает_Партию()
    {
        // В настройках партии нет полей ИИ: «Сохранить» меняет только звук и материал доски,
        // поэтому партия и доска остаются как были.
        var (view, model) = Create();
        var board = model.Board;
        var settings = model.Settings;
        view.ShowSettingsModal();
        Click(SettingsArea(view).FindControl<Button>("MaterialCedarButton")!);

        Click(SettingsButton(view, "SaveButton"));

        Assert.Same(board, model.Board);
        Assert.False(view.IsSettingsShown);
        Assert.Equal(settings.ToDifficultyLevel(), model.Settings.ToDifficultyLevel());
    }

    [Fact]
    public void Экран_Настроек_Не_Использует_Вкладки()
    {
        var (view, _) = Create();

        Assert.Null(SettingsArea(view).FindControl<TabControl>("SettingsTabs"));
        Assert.DoesNotContain(SettingsArea(view).GetLogicalDescendants().OfType<TabControl>(), _ => true);
    }

    [Fact]
    public void Отмена_Настроек_Возвращает_Звук_И_Материал_По_Снимку()
    {
        // Звук действует сразу, материал выбирается в виде: «Отмена» возвращает оба к снимку
        // на входе и не трогает партию.
        var (view, model) = Create();
        var board = model.Board;
        var previous = StoneSoundPlayer.SoundEnabled;

        try
        {
            view.ShowSettingsModal();
            SettingsArea(view).FindControl<ToggleButton>("SoundBox")!.IsChecked = !previous;
            Click(SettingsArea(view).FindControl<Button>("MaterialObsidianButton")!);

            Click(SettingsButton(view, "CancelButton"));

            Assert.False(view.IsSettingsShown);
            Assert.Equal(previous, StoneSoundPlayer.SoundEnabled);
            Assert.Same(board, model.Board);

            view.ShowSettingsModal();
            var chosen = SettingsArea(view).Collect();

            Assert.Equal(model.Settings.ToBoardMaterial(), chosen.ToBoardMaterial());
        }
        finally
        {
            StoneSoundPlayer.SoundEnabled = previous;
        }
    }

    [Fact]
    public void Сохранение_Из_Раздела_Партию_Не_Начинает()
    {
        // Размер доски, цвет и коми не менялись: партия продолжается, меняется только выбор
        // (жалоба 2026-10-03 «не синхронизирован уровень AI»).
        var (view, model) = Create();
        var board = model.Board;

        view.ShowSettings();
        Click(SettingsButton(view, "SaveButton"));

        Assert.Same(board, model.Board);
    }

    [Fact]
    public void Отмена_Из_Раздела_Партию_Не_Начинает()
    {
        var (view, model) = Create();
        var board = model.Board;

        view.ShowSettings();
        Click(SettingsButton(view, "CancelButton"));

        Assert.Same(board, model.Board);
    }

    [Fact]
    public void Настройки_Открываются_С_Настройками_Партии()
    {
        // Диалог обязан показывать то, чем играет партия: раньше он открывался со своей копией
        // настроек и показывал «25 кю», когда панель играла «10 кю» (регрессия 2026-10-03).
        var (view, model) = Create();
        model.ApplySettings(AppSettings.From(
            BoardSize.Size13, DifficultyLevel.Kyu20, StoneColor.White, Komi.For13x13, ScoringRule.Japanese));

        view.ShowSettings();

        Assert.Equal(BoardSize.Size13.Value, SettingsArea(view).Collect().BoardSize);
    }

    [Fact]
    public void В_Настройках_Партии_Нет_Полей_Настройки_ИИ_И_Темы()
    {
        // Поля ИИ и выбор темы в настройках партии — дубли экранов настройки ИИ и общего меню.
        var (view, _) = Create();
        view.ShowSettingsModal();
        var settings = SettingsArea(view);

        foreach (var name in new[]
        {
            "SizeBox", "LevelBox", "ColorBox", "KomiBox",
            "ThemeSegments", "ThemeCaption", "ScoringSegments"
        })
        {
            Assert.Null(settings.FindControl<Control>(name));
        }

        Assert.NotNull(settings.FindControl<ToggleButton>("SoundBox"));
        Assert.NotNull(settings.FindControl<Border>("MaterialSegments"));
    }

    [Fact]
    public void Отмена_Возвращает_Звук_По_Снимку()
    {
        // Звук действует сразу, пока экран открыт: «Отмена» обязана вернуть прежнее
        // (жалоба 2026-10-03 «не хватает кнопки отмена»).
        var (view, _) = Create();
        var previous = StoneSoundPlayer.SoundEnabled;

        try
        {
            view.ShowSettings();
            SettingsArea(view).FindControl<ToggleButton>("SoundBox")!.IsChecked = !previous;

            Click(SettingsButton(view, "CancelButton"));

            Assert.Equal(previous, StoneSoundPlayer.SoundEnabled);
        }
        finally
        {
            StoneSoundPlayer.SoundEnabled = previous;
        }
    }

    [Fact]
    public void Сохранение_Настроек_Применяет_Материал_Доски()
    {
        var (view, model) = Create();
        var board = model.Board;
        view.ShowSettingsModal();
        Click(SettingsArea(view).FindControl<Button>("MaterialCedarButton")!);

        Click(SettingsButton(view, "SaveButton"));

        Assert.False(view.IsSettingsShown);
        Assert.Same(board, model.Board);
        Assert.Equal(BoardMaterial.Cedar, model.Settings.ToBoardMaterial());
    }

    [Fact]
    public void В_Настройках_Партии_Система_Подсчёта_Не_Дублируется()
    {
        // Система подсчёта выбирается на экране настройки ИИ; в настройках партии её нет.
        var (view, model) = Create();
        var rule = model.ScoringRule;
        view.ShowSettingsModal();

        Assert.Null(SettingsArea(view).FindControl<Border>("ScoringSegments"));
        Assert.Equal(rule, model.ScoringRule);
    }

    [Fact]
    public void Ряд_Действий_Телефона_Делится_На_Три_Колонки()
    {
        var (view, _) = Create();

        Assert.Equal(3, ActionRow(view).ColumnDefinitions.Count);
    }

    [Fact]
    public void Колонки_Ряда_Действий_Телефона_Одинаковой_Ширины()
    {
        var (view, _) = Create();

        Assert.True(ActionRow(view).ColumnDefinitions.All(column => column.Width.IsStar));
    }

    [Fact]
    public void Ряд_Действий_Телефона_Заполнен_Целиком()
    {
        // Пустой колонки быть не должно: раньше «Территория» пряталась по признаку доступности,
        // и ряд выглядел сломанным (жалоба 2026-10-02).
        var (view, _) = Create();

        Assert.Equal(
            ActionColumns,
            ActionRow(view).Children.Select(Grid.GetColumn).OrderBy(column => column).ToArray());
    }

    [Fact]
    public async Task После_Отмены_Кнопки_Вернуть_Видны_И_Активны()
    {
        var (view, model) = Create();
        Assert.True(model.PlayMove(new Point(4, 4)));
        var redo = view.FindControl<Button>("RedoButton")!;
        var mobileRedo = view.FindControl<Button>("MobileRedoButton")!;

        Assert.False(redo.IsVisible);
        Assert.False(mobileRedo.IsVisible);

        Click(view.FindControl<Button>("UndoButton")!);

        await WaitUntilAsync(() => model.CanRedo && redo.IsVisible && mobileRedo.IsVisible).ConfigureAwait(true);

        Assert.True(redo.IsVisible, "настольная «Вернуть» не показана после отмены");
        Assert.True(redo.IsEnabled, "настольная «Вернуть» выключена после отмены");
        Assert.True(mobileRedo.IsVisible, "телефонная «Вернуть» не показана после отмены");
        Assert.True(mobileRedo.IsEnabled, "телефонная «Вернуть» выключена после отмены");
        Assert.Equal(BoardView.UndoHint, view.FindControl<TextBlock>("Hint")!.Text);
    }

    [Fact]
    public async Task Кнопка_Вернуть_Возвращает_Оба_Хода_И_Скрывается()
    {
        var (view, model) = Create();
        Assert.True(model.PlayMove(new Point(4, 4)));
        var before = Fingerprint(model);
        var moveNumber = model.MoveNumber;
        var redo = view.FindControl<Button>("RedoButton")!;
        var mobileRedo = view.FindControl<Button>("MobileRedoButton")!;

        Click(view.FindControl<Button>("UndoButton")!);

        await WaitUntilAsync(() => model.CanRedo && redo.IsVisible && mobileRedo.IsVisible).ConfigureAwait(true);
        Assert.NotEqual(before, Fingerprint(model));

        Click(redo);

        await WaitUntilAsync(() => !model.CanRedo && !redo.IsVisible && !mobileRedo.IsVisible).ConfigureAwait(true);

        Assert.Equal(before, Fingerprint(model));
        Assert.Equal(moveNumber, model.MoveNumber);
        Assert.False(redo.IsVisible, "настольная «Вернуть» осталась после возврата");
        Assert.False(mobileRedo.IsVisible, "телефонная «Вернуть» осталась после возврата");
        Assert.Equal(BoardView.RedoHint, view.FindControl<TextBlock>("Hint")!.Text);
    }

    [Fact]
    public void Подсказки_Отмены_И_Возврата_Называют_Реальные_Кнопки()
    {
        var (view, _) = Create();
        var undo = view.FindControl<Button>("UndoButton")!;
        var redo = view.FindControl<Button>("RedoButton")!;
        var mobileUndo = view.FindControl<Button>("MobileUndoButton")!;
        var mobileRedo = view.FindControl<Button>("MobileRedoButton")!;

        Assert.Equal("Отмена", undo.Content);
        Assert.Equal("Отмена", mobileUndo.Content);
        Assert.Equal("Вернуть", redo.Content);
        Assert.Equal("Вернуть", mobileRedo.Content);
        Assert.Contains($"«{redo.Content}»", BoardView.UndoHint, StringComparison.Ordinal);
        Assert.Contains($"«{undo.Content}»", BoardView.RedoHint, StringComparison.Ordinal);
        Assert.Contains("возвращ", BoardView.RedoHint, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task После_Новой_Партии_Кнопки_Вернуть_Скрыты()
    {
        var (view, model) = Create();
        Assert.True(model.PlayMove(new Point(4, 4)));
        var redo = view.FindControl<Button>("RedoButton")!;
        var mobileRedo = view.FindControl<Button>("MobileRedoButton")!;

        Click(view.FindControl<Button>("UndoButton")!);
        await WaitUntilAsync(() => model.CanRedo && redo.IsVisible).ConfigureAwait(true);

        model.StartNewGame();

        Assert.False(model.CanRedo);
        Assert.False(redo.IsVisible);
        Assert.False(mobileRedo.IsVisible);
    }

    [Fact]
    public async Task После_Загрузки_SGF_Кнопки_Вернуть_Скрыты()
    {
        var (view, model) = Create();
        Assert.True(model.PlayMove(new Point(4, 4)));
        var redo = view.FindControl<Button>("RedoButton")!;
        var mobileRedo = view.FindControl<Button>("MobileRedoButton")!;

        Click(view.FindControl<Button>("UndoButton")!);
        await WaitUntilAsync(() => model.CanRedo && redo.IsVisible).ConfigureAwait(true);

        var loaded = model.LoadGame(new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [
                Move.Play(new Point(4, 4), StoneColor.Black),
                Move.Play(new Point(5, 5), StoneColor.White)
            ],
            null));

        Assert.True(loaded.IsSuccess, loaded.Error);
        Assert.False(model.CanRedo);
        Assert.False(redo.IsVisible);
        Assert.False(mobileRedo.IsVisible);
    }

    [Fact]
    public async Task После_Итога_Кнопки_Вернуть_Скрыты_Даже_Если_Возврат_Был_Возможен()
    {
        var (view, model) = Create();
        Assert.True(model.PlayMove(new Point(4, 4)));
        var redo = view.FindControl<Button>("RedoButton")!;
        var mobileRedo = view.FindControl<Button>("MobileRedoButton")!;

        Click(view.FindControl<Button>("UndoButton")!);
        await WaitUntilAsync(() => model.CanRedo && redo.IsVisible).ConfigureAwait(true);

        Assert.True(model.FinishGame());

        Assert.True(model.HasOutcome);
        Assert.False(redo.IsVisible);
        Assert.False(mobileRedo.IsVisible);
    }

    [Fact]
    public void После_Конца_Партии_На_Телефоне_Скрыты_Кнопки_Хода()
    {
        // Жалоба пользователя 2026-11-09: после итога на телефоне оставались две серые
        // кнопки «Пас» и «Территория». После финала ряд хода убирается целиком.
        var (view, model) = Create();
        Finish(model);

        Assert.False(view.FindControl<Button>("MobilePassButton")!.IsVisible);
        Assert.False(view.FindControl<ToggleButton>("MobileTerritoryButton")!.IsVisible);
        Assert.False(view.FindControl<Grid>("MobileActionRow")!.IsVisible);
    }

    [Fact]
    public void После_Конца_Партии_На_Панели_Скрыты_Кнопки_Хода()
    {
        var (view, model) = Create();
        Finish(model);

        Assert.False(view.FindControl<Button>("PassButton")!.IsVisible);
        Assert.False(view.FindControl<ToggleButton>("TerritoryButton")!.IsVisible);
        Assert.False(view.FindControl<Button>("UndoButton")!.IsVisible);
        Assert.False(view.FindControl<Button>("RedoButton")!.IsVisible);
        Assert.False(view.FindControl<Button>("MobileRedoButton")!.IsVisible);
    }

    [Fact]
    public void После_Итога_Действия_Даёт_Одна_Карточка_Итога()
    {
        // После итога ряд хода и мобильные дубли кнопок убраны: «Новая партия» и выход
        // из сети — в одной карточке результата, второй пары кнопок в партии нет.
        var (view, model) = Create();
        Finish(model);
        var banner = view.FindControl<GameResultBanner>("ResultBanner")!;

        Assert.Null(view.FindControl<Grid>("MobilePostGameRow"));
        Assert.Null(view.FindControl<Button>("MobilePostGameNewGameButton"));
        Assert.Null(view.FindControl<Button>("MobilePostGameLeaveButton"));
        Assert.Null(view.FindControl<Button>("NewGameButton"));
        Assert.False(view.FindControl<Grid>("MobileActionRow")!.IsVisible);
        Assert.True(banner.IsVisible);
        Assert.True(banner.FindControl<Button>("NewGameButton")!.IsVisible);
    }

    [Fact]
    public void После_Итога_В_Сетевой_Партии_Телефон_Предлагает_Выйти_Из_Сети()
    {
        // В сети новую партию начать нельзя, пока не вышел: осмысленное действие — выход
        // в карточке итога.
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.Black);
        FinishNetworkGameByResign(client);
        var banner = view.FindControl<GameResultBanner>("ResultBanner")!;

        Assert.True(model.HasOutcome);
        Assert.Null(view.FindControl<Grid>("MobilePostGameRow"));
        Assert.Null(view.FindControl<Button>("MobilePostGameLeaveButton"));
        Assert.Null(view.FindControl<Button>("MobilePostGameNewGameButton"));
        Assert.False(view.FindControl<Grid>("MobileActionRow")!.IsVisible);
        Assert.True(banner.FindControl<Button>("LeaveNetworkButton")!.IsVisible);
        Assert.False(banner.FindControl<Button>("NewGameButton")!.IsVisible);
    }

    [Fact]
    public void После_Итога_Территория_Доступна_В_Подробностях()
    {
        // Разметка территории после итога не пропала: она переехала из ряда действий
        // в «Подробности», чтобы на главном экране не оставалось мёртвой кнопки.
        var (view, model) = Create();
        Finish(model);

        var territory = view.FindControl<ToggleButton>("DetailsTerritoryToggle")!;

        Assert.True(territory.IsVisible);
        Assert.Contains("app-switch", territory.Classes);
        Assert.Contains(territory, view.FindControl<Border>("DetailsOverlay")!.GetLogicalDescendants().OfType<ToggleButton>());
        Assert.Null(view.FindControl<ToggleButton>("MobileDetailsTerritoryButton"));
        Assert.Null(view.FindControl<ToggleButton>("DesktopDetailsTerritoryButton"));
    }

    [Fact]
    public void После_Итога_Статус_И_Счёт_Не_Дублируются_На_Телефоне()
    {
        // Жалоба пользователя 2026-11-09: на телефоне почти одновременно стояли
        // «Партия с другом · Партия окончена», «Завершена сдачей» и счёт. Осталось:
        // короткое «Партия окончена» в шапке и одна фраза итога со счётом в шторке.
        var (view, model) = Create();
        Finish(model);

        var layout = view.FindControl<Grid>("MobileLayout")!;
        var card = view.FindControl<Border>("MobileStatusCard")!;

        Assert.Equal(0, CountTexts(layout, "Завершена"));
        Assert.Equal(0, CountTexts(layout, "Партия с другом · Партия окончена"));
        Assert.Equal(GameStatusLines.FinishedMark, view.FindControl<TextBlock>("MobileStatusLine")!.Text);
        Assert.Equal(1, CountTexts(card, model.Outcome));
    }

    [Fact]
    public void После_Итога_Строка_Статуса_Короткая_И_Без_Переносов()
    {
        var (view, model) = Create();
        Finish(model);

        var scoreLine = view.FindControl<TextBlock>("MobileStatusSecondLine")!;

        Assert.True(scoreLine.IsVisible);
        Assert.Equal(
            GameStatusLines.FinalLine(true, model.NeedsScoreConfirmation, model.Outcome, model.Status),
            scoreLine.Text);
        Assert.DoesNotContain("\n", scoreLine.Text ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void После_Итога_Соперник_Назван_Один_Раз_На_Телефоне()
    {
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.Black);
        FinishNetworkGameByResign(client);

        var layout = view.FindControl<Grid>("MobileLayout")!;
        var visible = layout.GetLogicalDescendants().OfType<TextBlock>()
            .Where(block => block.IsVisible
                && block.Text?.Contains("Соперник", StringComparison.Ordinal) == true)
            .ToList();

        Assert.Single(visible);
        Assert.Same(view.FindControl<TextBlock>("MobileOpponentSummary"), visible[0]);
    }

    [Fact]
    public void Сдача_Соперника_Даёт_Короткий_Итог_О_Победе()
    {
        // Исходный случай со скриншота: сетевая партия закончена сдачей. Ребёнок должен
        // увидеть «Победили чёрные · сдача», а не три строки протокола подряд.
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.Black);
        FinishNetworkGameByResign(client);

        Assert.Equal("Победили чёрные · сдача", view.FindControl<TextBlock>("MobileStatusSecondLine")!.Text);
        Assert.Contains(
            GameStatusLines.FinishedMark,
            view.FindControl<TextBlock>("TurnLineText")!.Text ?? string.Empty,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Итог_Называет_Способ_Завершения_Из_Состояния_Партии()
    {
        // Страховка от расхождения: слова состояния собирает модель представления,
        // а короткий способ завершения — чистая функция. Тест сверяет их на живой партии.
        var (view, model) = Create();
        Finish(model);

        Assert.Equal("два паса", GameStatusLines.FinishReason(model.Status));
        Assert.Contains(
            "· два паса",
            view.FindControl<TextBlock>("MobileStatusSecondLine")!.Text ?? string.Empty,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Толкование_Терминов_Ушло_Из_Подробностей()
    {
        // Новый макет details заменяет старую подсказку терминов примечанием к предварительному
        // счёту: «Счёт предварительный — уточняется после отметки территории».
        var (view, _) = Create();

        Assert.Null(view.FindControl<TextBlock>("DesktopTermsHint"));
        Assert.Null(view.FindControl<TextBlock>("MobileTermsHint"));
        Assert.Equal(0, CountTexts(view, "Пленные — камни"));
        Assert.Equal(
            1,
            CountTexts(
                view.FindControl<Border>("DetailsOverlay")!,
                "Счёт предварительный — уточняется после отметки территории."));
    }

    [Fact]
    public void Панель_Действий_Растянута_По_Ширине_Вида()
    {
        var (view, _) = Create();

        Assert.Equal(HorizontalAlignment.Stretch, ActionBar(view).HorizontalAlignment);
    }

    [Fact]
    public void Отступы_Панели_Действий_Симметричны()
    {
        var (view, _) = Create();
        var margin = ActionBar(view).Margin;

        Assert.Equal(margin.Left, margin.Right);
    }

    [Fact]
    public void Между_Доской_И_Карточкой_Статуса_Есть_Зазор()
    {
        var (view, _) = Create();

        Assert.True(view.FindControl<Border>("MobileStatusCard")!.Margin.Top > 0);
    }

    [Fact]
    public void Строки_Итога_Над_Доской_Больше_Нет()
    {
        var (view, _) = Create();

        Assert.Null(view.FindControl<Border>("MobileResultHost"));
    }

    [Fact]
    public void Баннер_Итога_Один_На_Обе_Раскладки()
    {
        var (view, _) = Create();

        Assert.Single(view.GetLogicalDescendants().OfType<GameResultBanner>());
    }

    [Fact]
    public void Баннер_Итога_Лежит_Поверх_Доски()
    {
        // Оверлей обязан стоять в разметке после раскладок: иначе карточка ушла бы под доску.
        var (view, _) = Create();
        var root = view.FindControl<Panel>("Root")!;
        var banner = view.FindControl<GameResultBanner>("ResultBanner")!;

        Assert.True(root.Children.IndexOf(banner) > root.Children.IndexOf(view.FindControl<Grid>("MobileLayout")!));
    }

    [Fact]
    public void Меню_Предлагает_Закончить_Партию()
    {
        // Блокер B1 отчёта QA 2026-10-17: в меню партии не было способа её закончить, и игрок
        // не мог увидеть счёт. Строка доступна, пока партия идёт.
        var (view, model) = Create();
        model.StartGame();
        view.ShowMenu();

        var item = ButtonsIn(MenuOverlay(view))
            .FirstOrDefault(button => string.Equals(LabelOf(button), "Закончить партию", StringComparison.Ordinal));

        Assert.NotNull(item);
        Assert.True(item!.IsEnabled);
    }

    [Fact]
    public void Меню_Закончить_Партию_Спрашивает_Подтверждение()
    {
        // Одно неосторожное нажатие не должно завершать партию — вопрос тот же, что у отмены.
        var (view, model) = Create();
        model.StartGame();
        var board = model.Board;
        view.ShowMenu();

        Click(view.FindControl<Button>("MenuFinishButton")!);

        Assert.True(view.IsFinishConfirmShown, "подтверждение не появилось");
        Assert.False(MenuOverlay(view).IsVisible, "меню осталось поверх вопроса");
        Assert.False(model.HasOutcome, "партия завершена до ответа");
        Assert.Same(board, model.Board);
    }

    [Fact]
    public void Отказ_Заканчивать_Партию_Оставляет_Её_Идущей()
    {
        var (view, model) = Create();
        model.StartGame();
        Click(view.FindControl<Button>("MenuFinishButton")!);

        Click(view.FindControl<Button>("FinishCancelButton")!);

        Assert.False(view.IsFinishConfirmShown, "вопрос остался на экране");
        Assert.False(model.HasOutcome, "партия завершена по отказу");
        Assert.True(model.IsGameStarted);
    }

    [Fact]
    public async Task Подтверждение_Завершает_Партию_И_Показывает_Итог()
    {
        // После «Закончить партию» счёт посчитан, итог виден в панели и в баннере, а не только
        // в закрываемом диалоге (блокер B1 отчёта QA 2026-10-17).
        var (view, model) = Create();
        model.StartGame();
        Assert.True(model.PlayMove(new Point(4, 4)));
        Click(view.FindControl<Button>("MenuFinishButton")!);

        Click(view.FindControl<Button>("FinishConfirmButton")!);

        Assert.False(view.IsFinishConfirmShown, "вопрос не закрылся");
        var banner = view.FindControl<GameResultBanner>("ResultBanner")!;
        var turnLine = view.FindControl<TextBlock>("TurnLineText")!;

        // Строка хода обновляется в RefreshSummary по StateChanged — это после рассылки
        // свойств, где становится виден баннер. Ждём всю пачку целиком, иначе на быстром
        // коммите условие модели выполняется раньше, чем вид обновил строку хода.
        await WaitUntilAsync(
            () => model.Status == "Завершена по согласию сторон"
                && banner.IsVisible
                && turnLine.Text?.Contains(GameStatusLines.FinishedMark, StringComparison.Ordinal) == true).ConfigureAwait(true);

        Assert.True(model.HasOutcome);
        Assert.Equal("Завершена по согласию сторон", model.Status);
        Assert.Contains(GameStatusLines.FinishedMark, turnLine.Text, StringComparison.Ordinal);
        Assert.True(banner.IsVisible, "итог не показан");
    }

    [Fact]
    public void Переключатель_Территории_Доступен_До_Первого_Хода()
    {
        // Находка QA L7: кнопка «Территория» была серой и не объясняла почему. Предпросмотр
        // безопасен в любой момент — на пустой доске все точки просто нейтральны.
        var (view, _) = Create();

        Assert.True(view.FindControl<ToggleButton>("TerritoryButton")!.IsEnabled);
        Assert.True(view.FindControl<ToggleButton>("MobileTerritoryButton")!.IsEnabled);
    }

    [Fact]
    public void Примечание_Подробностей_Объясняет_Предварительный_Счёт()
    {
        var (view, _) = Create();
        var note = view.FindControl<TextBlock>("DetailsNote")!;

        Assert.Equal("Счёт предварительный — уточняется после отметки территории.", note.Text);
        Assert.Contains(
            note,
            view.FindControl<Border>("DetailsOverlay")!.GetLogicalDescendants().OfType<TextBlock>());
    }

    [Fact]
    public void Подсказка_Паса_Называет_Способ_Закончить_Партию()
    {
        // Находки QA L5 и B1: пас проходил молча, а конца партии не было. Сообщение называет
        // и сам пас, и строку меню, которая подводит итог.
        Assert.Contains("пропустили", BoardView.PassHint, StringComparison.Ordinal);
        Assert.Contains("Закончить партию", BoardView.PassHint, StringComparison.Ordinal);
    }

    [Fact]
    public void В_Сетевой_Партии_Часы_ИИ_Не_Показаны()
    {
        // R-010: в сетевой партии единственный таймер — ход; часы партии ИИ только путали.
        var (view, model) = Create();
        _ = StartNetworkGuest(model, StoneColor.White);

        Assert.False(view.FindControl<Border>("ClockChip")!.IsVisible);
        Assert.Equal(
            $"Ход {model.MoveNumber} · {model.ToMove}",
            view.FindControl<TextBlock>("MobileStatusLine")!.Text);
    }

    [Fact]
    public void Сетевое_Сообщение_О_Передаче_Хода_Видно()
    {
        var (view, model) = Create();
        _ = StartNetworkGuest(model, StoneColor.Black);

        var pill = view.FindControl<Border>("NetworkNoticePill")!;
        var text = view.FindControl<TextBlock>("NetworkNoticeText")!;

        Assert.True(pill.IsVisible);
        Assert.Contains("Твой ход", text.Text ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Сообщение_Об_Авто_Пасе_Видно_В_Плашке()
    {
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.White);

        client.RaiseMoveApplied(new GoEngine.Multiplayer.MoveAppliedEventArgs(
            1, Move.Pass(StoneColor.Black), autoPass: true, remainingMs: 90_000));

        var pill = view.FindControl<Border>("NetworkNoticePill")!;
        var text = view.FindControl<TextBlock>("NetworkNoticeText")!;

        Assert.True(pill.IsVisible);
        Assert.Contains("Время вышло", text.Text ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Обрыв_Показывает_Баннер_С_Отсчётом()
    {
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.Black);

        client.RaiseDisconnected();

        var overlay = view.FindControl<Border>("NetworkStateOverlay")!;

        Assert.True(overlay.IsVisible);
        Assert.Equal("Соперник потерял связь", view.FindControl<TextBlock>("NetworkStateTitle")!.Text);
        Assert.Contains("Ждём возвращения", view.FindControl<TextBlock>("NetworkStateText")!.Text ?? string.Empty, StringComparison.Ordinal);
        Assert.True(view.FindControl<Button>("NetworkStateWaitButton")!.IsVisible);
    }

    [Fact]
    public void Терминальный_Обрыв_Показывает_Выход_В_Меню()
    {
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.Black);

        client.RaiseFailed(new GoEngine.Multiplayer.LanErrorEventArgs(
            GoEngine.Multiplayer.LanErrorCodes.ReconnectTimeout,
            "Не удалось вернуться в партию за отведённое время."));

        var overlay = view.FindControl<Border>("NetworkStateOverlay")!;
        var leave = view.FindControl<Button>("NetworkStateLeaveButton")!;

        Assert.True(overlay.IsVisible);
        Assert.Equal("Партия прервана", view.FindControl<TextBlock>("NetworkStateTitle")!.Text);
        Assert.Equal("В меню", leave.Content);
        Assert.False(view.FindControl<Button>("NetworkStateWaitButton")!.IsVisible);
    }

    [Fact]
    public void Выход_Из_Терминального_Обрыва_Возвращает_На_Главную()
    {
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.Black);
        client.RaiseFailed(new GoEngine.Multiplayer.LanErrorEventArgs(
            GoEngine.Multiplayer.LanErrorCodes.Stalled,
            "Соперник не вернулся в игру."));
        var requested = false;
        view.NetworkReturnHomeRequested += (_, _) => requested = true;

        Click(view.FindControl<Button>("NetworkStateLeaveButton")!);

        Assert.False(model.IsNetworkGame);
        Assert.True(requested);
    }

    [Fact]
    public void Терминальный_Обрыв_Не_Перекрывает_Итог_Партии()
    {
        // B1 ревью P4: после обычного итога поздний выход соперника не показывает терминал.
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.White);
        client.RaiseMoveApplied(new GoEngine.Multiplayer.MoveAppliedEventArgs(
            1, Move.Pass(StoneColor.Black), autoPass: false, remainingMs: 90_000));
        client.RaiseMoveApplied(new GoEngine.Multiplayer.MoveAppliedEventArgs(
            2, Move.Pass(StoneColor.White), autoPass: false, remainingMs: 90_000));
        Assert.True(model.HasOutcome);

        client.RaiseFailed(new GoEngine.Multiplayer.LanErrorEventArgs(
            GoEngine.Multiplayer.LanErrorCodes.HostLeft,
            "Хозяин вышел из игры."));

        Assert.False(view.FindControl<Border>("NetworkStateOverlay")!.IsVisible);
        Assert.True(model.HasOutcome);
    }

    [Fact]
    public void Последние_Секунды_Подсвечивают_Плашку_В_Строке_Доски()
    {
        // M2+M3 ревью P4: последние 10 с — мягкое акцентирование, плашка в строке доски,
        // а не поверх нижней шторки.
        var time = new FakeTimeProvider();
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed), time: time);
        var view = new BoardView(settings, model);
        var client = StartNetworkGuest(model, StoneColor.White);
        client.RaiseMoveApplied(new GoEngine.Multiplayer.MoveAppliedEventArgs(
            1, Move.Play(new Point(2, 2), StoneColor.Black), autoPass: false, remainingMs: 90_000));

        time.Advance(TimeSpan.FromSeconds(80));
        model.TickClock();

        var pill = view.FindControl<Border>("MobileNetworkNoticePill")!;
        var row = view.FindControl<Panel>("MobileBoardRow")!;

        Assert.True(pill.IsVisible);
        Assert.Contains("network-urgent", pill.Classes);
        Assert.Contains(pill, row.Children);
    }

    [Fact]
    public void Розыгрыш_Цвета_Показывает_Вопрос_Гостю()
    {
        // R-004: гость видит крупные кнопки «Чёт/Нечет», пока хозяин прячет камни.
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.White);
        var random = new Random(3);
        var nonce = GoEngine.Multiplayer.ColorDraw.CreateNonce(random);
        var commitment = GoEngine.Multiplayer.ColorDraw.Commitment(7, nonce);

        client.RaiseColorDrawOffer(commitment, 15_000);

        Assert.True(view.FindControl<Border>("ColorDrawOverlay")!.IsVisible);
        Assert.True(view.FindControl<Grid>("ColorDrawGuessRow")!.IsVisible);
        Assert.False(view.FindControl<Grid>("ColorDrawChoiceRow")!.IsVisible);
        Assert.Equal("Чёт", view.FindControl<Button>("ColorDrawEvenButton")!.Content);
        Assert.Equal("Нечет", view.FindControl<Button>("ColorDrawOddButton")!.Content);
    }

    [Fact]
    public async Task Розыгрыш_Цвета_Показывает_Выбор_Победителю()
    {
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.White);
        var random = new Random(4);
        var nonce = GoEngine.Multiplayer.ColorDraw.CreateNonce(random);
        var commitment = GoEngine.Multiplayer.ColorDraw.Commitment(7, nonce);
        client.RaiseColorDrawOffer(commitment, 15_000);

        // Гость сам проверяет победителя по своему ответу (F1): 7 — нечет, отвечаем «нечет».
        await model.GuessColorDrawAsync(odd: true);
        client.RaiseColorDrawReveal(7, nonce, winnerIsGuest: true);

        Assert.True(view.FindControl<Grid>("ColorDrawChoiceRow")!.IsVisible);
        Assert.False(view.FindControl<Grid>("ColorDrawGuessRow")!.IsVisible);
        Assert.Contains("Чёрные", view.FindControl<Button>("ColorDrawBlackButton")!.Content?.ToString() ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Розыгрыш_Цвета_Скрывается_После_Итоговых_Цветов()
    {
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.White);
        var random = new Random(6);
        var nonce = GoEngine.Multiplayer.ColorDraw.CreateNonce(random);
        var commitment = GoEngine.Multiplayer.ColorDraw.Commitment(7, nonce);
        client.RaiseColorDrawOffer(commitment, 15_000);
        client.RaiseColorDrawReveal(7, nonce, winnerIsGuest: true);

        client.RaiseColorDrawDone(StoneColor.Black, StoneColor.White);

        Assert.False(view.FindControl<Border>("ColorDrawOverlay")!.IsVisible);
        Assert.Equal("белые", model.NetworkPlayerColorText);
    }

    [Fact]
    public void Шапка_Партии_Содержит_Кнопки_Подробностей_И_Настроек()
    {
        var (view, _) = Create();
        var details = view.FindControl<Button>("DetailsButton")!;
        var settings = view.FindControl<Button>("SettingsButton")!;

        Assert.Equal("Подробности", AutomationProperties.GetName(details));
        Assert.Equal("Настройки", AutomationProperties.GetName(settings));
        Assert.Contains("app-icon-btn", details.Classes);
        Assert.Contains("app-icon-btn", settings.Classes);
        Assert.True(details.IsVisible);
        Assert.True(settings.IsVisible);
    }

    [Fact]
    public void Кнопка_Подробностей_Открывает_Окно_И_Не_Сбрасывает_Партию()
    {
        var (view, model) = Create();
        var board = model.Board;
        var button = view.FindControl<Button>("DetailsButton")!;

        Click(button);

        Assert.True(view.IsDetailsShown);
        Assert.NotNull(view.FindControl<Border>("DetailsDialog"));
        Assert.Equal("Подробности партии", view.FindControl<TextBlock>("DetailsTitle")!.Text);
        Assert.Same(board, model.Board);
    }

    [Fact]
    public void У_Подробностей_Одна_Кнопка_Закрытия()
    {
        // Нижняя кнопка «Закрыть» дублировала крестик в заголовке: остался один способ закрыть
        // окно кнопкой — крестик.
        var (view, _) = Create();
        view.ShowDetails();

        Assert.Null(view.FindControl<Button>("DetailsCloseButton"));
        Click(view.FindControl<Button>("DetailsCloseIconButton")!);

        Assert.False(view.IsDetailsShown);
        Assert.False(view.FindControl<Border>("DetailsOverlay")!.IsVisible);
    }

    [Fact]
    public void Примечание_Подробностей_Одно()
    {
        var (view, _) = Create();

        Assert.Equal(
            1,
            CountTexts(
                view.FindControl<Border>("DetailsOverlay")!,
                "Счёт предварительный — уточняется после отметки территории."));
    }

    [Fact]
    public void Крестик_Подробностей_Закрывает_Окно()
    {
        var (view, _) = Create();
        view.ShowDetails();

        Click(view.FindControl<Button>("DetailsCloseIconButton")!);

        Assert.False(view.IsDetailsShown);
    }

    [Fact]
    public void Подробности_Показывают_Статус_И_Синхронизируют_Территорию()
    {
        var (view, model) = Create();
        Finish(model);
        view.ShowDetails();

        var territory = view.FindControl<ToggleButton>("DetailsTerritoryToggle")!;
        Assert.True(territory.IsVisible);
        Assert.False(territory.IsChecked);

        model.ShowTerritory = true;

        Assert.True(territory.IsChecked);
        Assert.True(view.FindControl<ToggleButton>("TerritoryButton")!.IsChecked);

        var status = view.FindControl<TextBlock>("DetailsStatusLine")!.Text ?? string.Empty;

        Assert.Equal(model.DetailsStatusLine, status);
        Assert.StartsWith("Партия окончена", status, StringComparison.Ordinal);
        Assert.Contains(model.Outcome, status, StringComparison.Ordinal);
    }

    [Fact]
    public void Окно_Подробностей_Оформлено_Модальной_Карточкой_Ширины_460()
    {
        var (view, _) = Create();

        var dialog = view.FindControl<Border>("DetailsDialog")!;

        Assert.Contains("app-modal-card", dialog.Classes);
        Assert.Equal(460, dialog.MaxWidth);
        Assert.Equal("Подробности партии", view.FindControl<TextBlock>("DetailsTitle")!.Text);
        Assert.Equal("ПАРТИЯ С ИИ", view.FindControl<TextBlock>("DetailsEyebrow")!.Text);
        Assert.NotNull(view.FindControl<Button>("DetailsCloseIconButton"));
        Assert.Null(view.FindControl<Button>("DetailsCloseButton"));
    }

    [Fact]
    public void В_Партии_С_ИИ_Видны_Цвета_Сторон()
    {
        var (view, model) = Create();

        var turnColors = view.FindControl<TextBlock>("TurnColorsText")!;
        var mobileColors = view.FindControl<TextBlock>("MobileColorsText")!;

        Assert.True(turnColors.IsVisible);
        Assert.Equal("Вы — Чёрные · ИИ — Белые", turnColors.Text);
        Assert.Equal(model.SidesColorFullText, turnColors.Text);
        Assert.True(mobileColors.IsVisible);
        Assert.Equal(model.SidesColorFullText, mobileColors.Text);
        Assert.Equal("Вы: Ч · ИИ: Б", model.SidesColorShortText);
        Assert.Contains(model.SidesColorShortText, model.TopMetaText, StringComparison.Ordinal);
    }

    [Fact]
    public void Подробности_Показывают_Строку_Статуса_И_Поля_Партии()
    {
        var (view, model) = Create();
        model.StartGame();
        view.ShowDetails();

        var status = view.FindControl<TextBlock>("DetailsStatusLine")!.Text ?? string.Empty;
        var rows = view.FindControl<StackPanel>("DetailsRows")!;
        var texts = rows.GetLogicalDescendants().OfType<TextBlock>()
            .Select(block => block.Text ?? string.Empty)
            .ToList();

        Assert.Equal(model.DetailsStatusLine, status);
        Assert.Contains("Партия идёт · Ход", status, StringComparison.Ordinal);
        Assert.Contains("Чёрные ходят", status, StringComparison.Ordinal);
        Assert.Equal(10, model.DetailsFieldRows.Count);
        Assert.Equal(
            [
                "Ход", "Коми", "Размер доски", "Уровень соперника", "Мой цвет", "Цвет ИИ", "Система подсчёта",
                "Оценка позиции", "Лучший ход", "Цена вашего хода"
            ],
            model.DetailsFieldRows.Select(row => row.Key).ToArray());
        Assert.All(model.DetailsFieldRows, row =>
        {
            Assert.Contains(row.Key, texts);
            Assert.Contains(row.Value, texts);
        });
    }

    [Fact]
    public void Подробности_Показывают_Предварительный_Счёт_И_Примечание()
    {
        var (view, model) = Create();
        Finish(model);
        view.ShowDetails();

        var overlay = view.FindControl<Border>("DetailsOverlay")!;
        var scoreTitle = view.FindControl<TextBlock>("DetailsScoreTitle")!;
        var scoreRows = view.FindControl<StackPanel>("DetailsScoreRows")!;
        var texts = scoreRows.GetLogicalDescendants().OfType<TextBlock>()
            .Select(block => block.Text ?? string.Empty)
            .ToList();

        Assert.Equal("ПРЕДВАРИТЕЛЬНЫЙ СЧЁТ", scoreTitle.Text);
        Assert.Contains("app-eyebrow", scoreTitle.Classes);
        Assert.Equal(3, model.DetailsScoreRows.Count);
        Assert.Equal("Итог", model.DetailsScoreRows[2].Key);
        Assert.All(model.DetailsScoreRows, row =>
        {
            Assert.Contains(row.Key, texts);
            Assert.Contains(row.Value, texts);
        });
        Assert.Contains(
            overlay.GetLogicalDescendants().OfType<TextBlock>(),
            block => block.Text == "Счёт предварительный — уточняется после отметки территории.");
    }

    [Fact]
    public void Переключатель_Территории_В_Подробностях_Доступен_Во_Время_Партии()
    {
        var (view, model) = Create();
        var territory = view.FindControl<ToggleButton>("DetailsTerritoryToggle")!;

        Assert.Contains("app-switch", territory.Classes);
        Assert.True(territory.IsVisible);
        Assert.True(territory.IsEnabled);
        Assert.False(territory.IsChecked);

        model.ShowTerritory = true;

        Assert.True(territory.IsChecked);
    }

    [Fact]
    public void Модель_Собирает_Строки_Окна_Подробностей()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        Assert.Equal("Партия идёт · Ход 0 · Чёрные ходят", model.DetailsStatusLine);
        // До старта партии строк оценки, лучшего хода и цены хода нет: они относятся только
        // к идущей партии с ИИ (замечание ревью задачи A).
        Assert.Equal(
            [
                new KeyValuePair<string, string>("Ход", "0"),
                new KeyValuePair<string, string>("Коми", "5,5"),
                new KeyValuePair<string, string>("Размер доски", "9×9"),
                new KeyValuePair<string, string>("Уровень соперника", "20 кю"),
                new KeyValuePair<string, string>("Мой цвет", "Чёрные"),
                new KeyValuePair<string, string>("Цвет ИИ", "Белые"),
                new KeyValuePair<string, string>("Система подсчёта", "Японская")
            ],
            model.DetailsFieldRows.ToArray());

        model.StartGame();

        Assert.Equal(
            [
                new KeyValuePair<string, string>("Ход", "0"),
                new KeyValuePair<string, string>("Коми", "5,5"),
                new KeyValuePair<string, string>("Размер доски", "9×9"),
                new KeyValuePair<string, string>("Уровень соперника", "20 кю"),
                new KeyValuePair<string, string>("Мой цвет", "Чёрные"),
                new KeyValuePair<string, string>("Цвет ИИ", "Белые"),
                new KeyValuePair<string, string>("Система подсчёта", "Японская"),
                new KeyValuePair<string, string>("Оценка позиции", "Оценка недоступна"),
                new KeyValuePair<string, string>("Лучший ход", "Недоступно"),
                new KeyValuePair<string, string>("Цена вашего хода", "Недоступно")
            ],
            model.DetailsFieldRows.ToArray());

        Finish(model);

        Assert.StartsWith("Партия окончена · Ход", model.DetailsStatusLine, StringComparison.Ordinal);
        Assert.Contains(model.Outcome, model.DetailsStatusLine, StringComparison.Ordinal);
        Assert.Equal("Победа чёрных", model.ResultHeadline);
        Assert.Equal("Японская система · коми 5,5", model.ResultCaption);
        Assert.Equal(7, model.DetailsFieldRows.Count);
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key is "Оценка позиции" or "Лучший ход" or "Цена вашего хода");
        Assert.Equal(3, model.DetailsScoreRows.Count);
        Assert.Equal("Итог", model.DetailsScoreRows[2].Key);
        Assert.StartsWith("Чёрные +", model.DetailsScoreRows[2].Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task После_Окончания_Партии_Строки_Оценки_И_Подсказка_Скрыты()
    {
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        var previousModels = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = "models";

        try
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
            using var model = new MainViewModel(
                settings,
                new Random(TestViewModel.Seed),
                new HintEvaluator(),
                new HashSet<int> { 9 });
            var view = new BoardView(settings, model);
            model.StartGame();

            var evaluation = model.ActiveGameEvaluationTask;
            Assert.NotNull(evaluation);
            await evaluation!.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.True(model.HintAvailable, "подсказка недоступна в идущей партии с ИИ");
            model.ToggleHint();
            Assert.True(model.IsHintShown, "подсказка не показана до окончания партии");
            Assert.NotNull(model.HintPoint);

            view.ShowDetails();
            var rows = view.FindControl<StackPanel>("DetailsRows")!;
            var during = rows.GetLogicalDescendants().OfType<TextBlock>()
                .Select(block => block.Text ?? string.Empty)
                .ToList();
            Assert.Contains("Оценка позиции", during);

            Finish(model);

            Assert.False(model.IsHintShown, "подсказка осталась после окончания партии");
            Assert.Null(model.HintPoint);
            Assert.Equal(string.Empty, model.HintText);
            Assert.False(model.HintAvailable);

            view.ShowDetails();
            var after = rows.GetLogicalDescendants().OfType<TextBlock>()
                .Select(block => block.Text ?? string.Empty)
                .ToList();
            Assert.DoesNotContain("Оценка позиции", after);
            Assert.DoesNotContain("Лучший ход", after);
            Assert.DoesNotContain("Цена вашего хода", after);
        }
        finally
        {
            global::GoEngine.App.App.ModelsDirectory = previousModels;
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }

    [Fact]
    public void Китайская_Система_Меняет_Подпись_И_Строку_Счёта_Итога()
    {
        var settings = AppSettings.From(
            BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9, ScoringRule.Chinese);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        _ = model.LoadGame(DeadCornerGame());

        Assert.Equal("Китайская система · коми 5,5", model.ResultCaption);
        Assert.Equal("Китайская", model.DetailsFieldRows.Single(row => row.Key == "Система подсчёта").Value);
        Assert.StartsWith("Чёрные ", model.ResultScoreLine, StringComparison.Ordinal);
        Assert.Contains(",", model.ResultScoreLine, StringComparison.Ordinal);
        Assert.EndsWith(" Белые", model.ResultScoreLine, StringComparison.Ordinal);
    }

    [Fact]
    public void Кнопка_Настроек_Открывает_Модальное_Окно()
    {
        var (view, model) = Create();
        var board = model.Board;

        Click(view.FindControl<Button>("SettingsButton")!);

        Assert.True(view.IsSettingsShown);
        Assert.NotNull(view.FindControl<Border>("SettingsDialog"));
        Assert.Equal("Настройки", view.FindControl<TextBlock>("SettingsTitle")!.Text);
        Assert.Same(board, model.Board);
    }

    [Fact]
    public void Окно_Настроек_Оформлено_Модальной_Карточкой_Ширины_440()
    {
        var (view, _) = Create();
        view.ShowSettingsModal();

        var dialog = view.FindControl<Border>("SettingsDialog")!;

        Assert.Contains("app-modal-card", dialog.Classes);
        Assert.Equal(440, dialog.MaxWidth);
        Assert.Equal("Настройки", view.FindControl<TextBlock>("SettingsTitle")!.Text);
        Assert.Equal("ПАРТИЯ С ИИ", view.FindControl<TextBlock>("SettingsEyebrow")!.Text);
        Assert.Null(view.FindControl<Button>("SettingsCloseButton"));
        Assert.Same(SettingsArea(view), view.Settings);
        Assert.Equal("Отмена", SettingsButton(view, "CancelButton").Content);
        Assert.Equal("Сохранить", SettingsButton(view, "SaveButton").Content);
    }

    [Fact]
    public void Подтверждение_Отмены_Оформлено_Модальной_Карточкой()
    {
        var (view, model) = Create();
        model.StartGame();
        view.ShowAbortConfirm();

        var dialog = view.FindControl<Border>("AbortDialog")!;
        var title = view.FindControl<TextBlock>("AbortTitle")!;
        var text = view.FindControl<TextBlock>("AbortText")!;
        var stay = view.FindControl<Button>("AbortCancelButton")!;
        var abort = view.FindControl<Button>("AbortConfirmButton")!;

        Assert.Contains("app-modal-card", dialog.Classes);
        Assert.Equal(400, dialog.MaxWidth);
        Assert.Equal("Отменить партию?", title.Text);
        Assert.Equal("Текущая партия будет потеряна.", text.Text);
        Assert.Equal("Продолжить", stay.Content);
        Assert.Contains("app-primary", stay.Classes);
        Assert.Equal("Отменить партию", abort.Content);
        Assert.Contains("app-action", abort.Classes);
        Assert.Contains("danger", abort.Classes);
    }

    [Fact]
    public void Подтверждение_Конца_Партии_Оформлено_Модальной_Карточкой()
    {
        var (view, model) = Create();
        model.StartGame();
        view.ShowFinishConfirm();

        var dialog = view.FindControl<Border>("FinishDialog")!;
        var stay = view.FindControl<Button>("FinishCancelButton")!;
        var finish = view.FindControl<Button>("FinishConfirmButton")!;

        Assert.Contains("app-modal-card", dialog.Classes);
        Assert.Equal(400, dialog.MaxWidth);
        Assert.Equal("Продолжить", stay.Content);
        Assert.Contains("app-primary", stay.Classes);
        Assert.Equal("Закончить партию", finish.Content);
        Assert.Contains("app-action", finish.Classes);
    }

    [Fact]
    public void На_Телефоне_Окна_Подробностей_Настроек_И_Подтверждений_Становятся_Шторками()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var view = new BoardView(settings, model);
        view.Measure(new Avalonia.Size(380, 780));
        view.Arrange(new Avalonia.Rect(0, 0, 380, 780));
        if (view.Content is Control content)
        {
            content.Measure(new Avalonia.Size(380, 780));
            content.Arrange(new Avalonia.Rect(0, 0, 380, 780));
        }

        foreach (var name in new[]
        {
            "DetailsDialog", "SettingsDialog", "AbortDialog", "FinishDialog",
            "ColorDrawDialog", "NetworkStateDialog"
        })
        {
            var dialog = view.FindControl<Border>(name)!;

            Assert.Contains("bottom-sheet", dialog.Classes);
            Assert.Equal(VerticalAlignment.Bottom, dialog.VerticalAlignment);
            Assert.Equal(HorizontalAlignment.Stretch, dialog.HorizontalAlignment);
        }
    }

    [Fact]
    public void Окна_Розыгрыша_Цвета_И_Состояния_Сети_Оформлены_Модальными_Карточками()
    {
        // Это тоже окна партии: вместо старого app-banner/app-overlay-card ширины 420 —
        // общие модальные карточки 400, как у подтверждений, с тенью модального окна.
        var (view, _) = Create();

        foreach (var name in new[] { "ColorDrawDialog", "NetworkStateDialog" })
        {
            var dialog = view.FindControl<Border>(name)!;

            Assert.Contains("app-modal-card", dialog.Classes);
            Assert.Equal(400, dialog.MaxWidth);
            Assert.DoesNotContain("app-banner", dialog.Classes);
            Assert.DoesNotContain("app-overlay-card", dialog.Classes);
        }
    }

    [Fact]
    public void Разбор_Партии_Из_Итога_Открывает_Раздел_Разборов()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var shell = ShellViewModel.Create(settings, new Random(TestViewModel.Seed), new UpdateViewModel(null));
        var shellView = new ShellView(shell);
        shell.ShowGame();
        var board = shellView.GameArea!;
        _ = shell.Game.LoadGame(DeadCornerGame());
        var banner = board.FindControl<GameResultBanner>("ResultBanner")!;

        Click(banner.FindControl<Button>("ReviewButton")!);

        Assert.True(shell.IsLessonSection);
        Assert.True(shell.IsReviewsStudy);
    }

    [Fact]
    public void Новая_Партия_Из_Итога_Открывает_Настройку_ИИ()
    {
        // «Новая партия» из партии и итога ведёт на экран настройки ИИ, а не перезапускает
        // партию со старыми настройками молча.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var shell = ShellViewModel.Create(settings, new Random(TestViewModel.Seed), new UpdateViewModel(null));
        var shellView = new ShellView(shell);
        shell.ShowGame();
        var board = shellView.GameArea!;
        _ = shell.Game.LoadGame(DeadCornerGame());
        var banner = board.FindControl<GameResultBanner>("ResultBanner")!;
        var moves = shell.Game.MoveNumber;

        Click(banner.FindControl<Button>("NewGameButton")!);

        Assert.True(shell.IsAiSetupSection);
        Assert.True(shellView.AiSetupArea!.IsVisible);
        Assert.Equal(shell.Game.Settings.ToBoardSize(), shellView.AiSetupArea.ViewModel.BoardSize);
        Assert.Equal(moves, shell.Game.MoveNumber);
    }

    [Fact]
    public void TryHandleBack_Закрывает_Окна_По_Порядку()
    {
        // Системная «Назад» и Esc закрывают верхний слой партии по одному: подробности,
        // настройки, отмена, конец, шторка меню. Когда закрывать нечего — false.
        var (view, model) = Create();
        model.StartGame();
        view.ShowDetails();
        view.ShowSettingsModal();
        view.ShowAbortConfirm();
        view.ShowFinishConfirm();
        view.ShowMenu();

        Assert.True(view.TryHandleBack());
        Assert.False(view.IsDetailsShown);
        Assert.True(view.IsSettingsShown);

        Assert.True(view.TryHandleBack());
        Assert.False(view.IsSettingsShown);
        Assert.True(view.IsAbortConfirmShown);

        Assert.True(view.TryHandleBack());
        Assert.False(view.IsAbortConfirmShown);
        Assert.True(view.IsFinishConfirmShown);

        Assert.True(view.TryHandleBack());
        Assert.False(view.IsFinishConfirmShown);
        Assert.True(view.IsMenuShown);

        Assert.True(view.TryHandleBack());
        Assert.False(view.IsMenuShown);
        Assert.False(view.TryHandleBack());
    }

    [Fact]
    public void TryHandleBack_Закрывает_Карточку_Принятого_Итога()
    {
        var (view, model) = Create();
        Finish(model);
        var banner = view.FindControl<GameResultBanner>("ResultBanner")!;

        Assert.True(view.TryHandleBack());
        Assert.False(banner.IsVisible);
    }

    [Fact]
    public void TryHandleBack_Не_Прячет_Недоигранную_Карточку_Итога()
    {
        // Непринятый счёт не закрывается ни кнопкой, ни «Назад»: партию нужно доиграть.
        var (view, model) = Create();
        _ = model.LoadGame(new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [
                Move.Pass(StoneColor.Black),
                Move.Play(new Point(4, 4), StoneColor.White),
                Move.Pass(StoneColor.Black),
                Move.Pass(StoneColor.White)
            ],
            null));
        var banner = view.FindControl<GameResultBanner>("ResultBanner")!;

        Assert.True(banner.IsVisible);
        Assert.False(view.TryHandleBack());
        Assert.True(banner.IsVisible);
    }

    [Fact]
    public void TryHandleBack_Не_Закрывает_Сетевой_Баннер()
    {
        // Сетевое состояние — не окно выбора: «Назад» его не закрывает, иначе игрок
        // остался бы на терминальном экране без действия.
        var (view, model) = Create();
        var client = StartNetworkGuest(model, StoneColor.Black);
        client.RaiseFailed(new GoEngine.Multiplayer.LanErrorEventArgs(
            GoEngine.Multiplayer.LanErrorCodes.Stalled,
            "Соперник не вернулся в игру."));

        Assert.True(view.FindControl<Border>("NetworkStateOverlay")!.IsVisible);
        Assert.False(view.TryHandleBack());
        Assert.True(view.FindControl<Border>("NetworkStateOverlay")!.IsVisible);
    }

    [Fact]
    public void Отмена_Настроек_Из_Шапки_Не_Сбрасывает_Партию()
    {
        var (view, model) = Create();
        var board = model.Board;
        Click(view.FindControl<Button>("SettingsButton")!);
        Click(SettingsArea(view).FindControl<Button>("MaterialObsidianButton")!);

        Click(SettingsButton(view, "CancelButton"));

        Assert.False(view.IsSettingsShown);
        Assert.Same(board, model.Board);
        Assert.NotEqual(BoardMaterial.Obsidian, model.Settings.ToBoardMaterial());
    }

    [Fact]
    public void Сохранение_Настроек_Из_Шапки_Применяет_Материал_Доски()
    {
        var (view, model) = Create();
        var board = model.Board;
        Click(view.FindControl<Button>("SettingsButton")!);
        Click(SettingsArea(view).FindControl<Button>("MaterialCedarButton")!);
        var chosen = SettingsArea(view).Collect();

        Click(SettingsButton(view, "SaveButton"));

        Assert.False(view.IsSettingsShown);
        Assert.Same(board, model.Board);
        Assert.Equal(chosen.ToBoardMaterial(), model.Settings.ToBoardMaterial());
    }

    [Fact]
    public void Кнопки_Шапки_Открывают_Окна()
    {
        var (view, model) = Create();

        Click(view.FindControl<Button>("DetailsButton")!);
        Assert.True(view.IsDetailsShown);
        Click(view.FindControl<Button>("DetailsCloseIconButton")!);
        Assert.False(view.IsDetailsShown);

        Click(view.FindControl<Button>("SettingsButton")!);
        Assert.True(view.IsSettingsShown);
        Click(SettingsButton(view, "CancelButton"));
        Assert.False(view.IsSettingsShown);
        Assert.Null(view.FindControl<Button>("MobileDetailsButton"));
        Assert.Null(view.FindControl<Button>("MobileSettingsButton"));
        Assert.False(model.IsGameStarted);
    }

    [Fact]
    public void В_Настройках_Партии_Нет_Выбора_Темы()
    {
        // Оформление выбирается только в общем меню: сегменты темы из окна настроек убраны.
        var (view, _) = CreateWithShell(ThemeChoice.Light);
        view.ShowSettingsModal();
        var settings = SettingsArea(view);

        Assert.Null(settings.FindControl<Border>("ThemeSegments"));
        Assert.Null(settings.FindControl<TextBlock>("ThemeCaption"));
        Assert.Null(settings.FindControl<Button>("ThemeDarkButton"));
    }

    [Fact]
    public void Сохранение_Настроек_Не_Меняет_Тему_Оболочки()
    {
        var (view, shell) = CreateWithShell(ThemeChoice.Light);
        view.ShowSettingsModal();
        Click(SettingsButton(view, "SaveButton"));

        Assert.True(shell.IsLightTheme);
        Assert.False(view.IsSettingsShown);
    }

    [Fact]
    public void Верхняя_Полоса_Показывает_Ход_И_Кнопки()
    {
        var (view, model) = Create();
        var pill = view.FindControl<Border>("TurnPill")!;
        var menuButton = view.FindControl<Button>("GameMenuButton")!;

        Assert.Equal($"Ход {model.MoveNumber} · {model.ToMove}", view.FindControl<TextBlock>("TurnPillText")!.Text);
        Assert.Equal(model.TurnPillText, view.FindControl<TextBlock>("TurnPillText")!.Text);
        Assert.NotNull(pill);
        Assert.Null(view.FindControl<Button>("TurnPillButton"));
        Assert.IsNotType<Button>(pill.Parent);
        Assert.True(menuButton.IsVisible, "кнопка меню должна быть видна и на столе");
        Assert.Equal("Меню партии", AutomationProperties.GetName(menuButton));
        Assert.Equal("Меню партии: действия, файлы, пауза и отмена", ToolTip.GetTip(menuButton));
        Assert.Equal(PlacementMode.BottomEdgeAlignedRight, ToolTip.GetPlacement(menuButton));
        Assert.Contains("app-icon-btn", menuButton.Classes);
        Assert.NotNull(view.FindControl<Button>("BackToHomeButton"));
        Assert.Equal("Подробности", AutomationProperties.GetName(view.FindControl<Button>("DetailsButton")!));
        Assert.Equal("Настройки", AutomationProperties.GetName(view.FindControl<Button>("SettingsButton")!));
        Assert.Contains("app-icon-btn", view.FindControl<Button>("DetailsButton")!.Classes);
        Assert.Contains("app-icon-btn", view.FindControl<Button>("SettingsButton")!.Classes);
        Assert.NotNull(view.FindControl<Border>("GameTopBar"));
    }

    [Fact]
    public void Панель_Партии_Из_Карточек_С_Тремя_Действиями()
    {
        var (view, model) = Create();

        foreach (var name in new[] { "TurnCard", "ScoreCard", "ActionsCard" })
        {
            Assert.Contains("app-card", view.FindControl<Border>(name)!.Classes);
        }

        var actions = view.FindControl<Grid>("DesktopActionRow")!;

        Assert.Equal(3, actions.ColumnDefinitions.Count);
        Assert.Equal(3, actions.Children.OfType<Control>().Count(child => child is Button or ToggleButton));
        Assert.Equal("Пас", view.FindControl<Button>("PassButton")!.Content);
        Assert.Equal("Отмена", view.FindControl<Button>("UndoButton")!.Content);
        Assert.Equal("Территория", view.FindControl<ToggleButton>("TerritoryButton")!.Content);
        Assert.Contains("app-primary", view.FindControl<Button>("PassButton")!.Classes);
        Assert.Contains("app-action", view.FindControl<Button>("UndoButton")!.Classes);

        var redo = view.FindControl<Button>("RedoButton")!;
        var mobileRedo = view.FindControl<Button>("MobileRedoButton")!;

        Assert.Equal("Вернуть", redo.Content);
        Assert.Equal("Вернуть", mobileRedo.Content);
        Assert.Contains("app-action", redo.Classes);
        Assert.Contains("game-action", redo.Classes);
        Assert.Contains("app-action", mobileRedo.Classes);
        Assert.Equal("Вернуть ход", AutomationProperties.GetName(redo));
        Assert.Equal("Вернуть ход", AutomationProperties.GetName(mobileRedo));
        Assert.False(redo.IsVisible);
        Assert.False(mobileRedo.IsVisible);

        Assert.Equal("ПАРТИЯ С ИИ", view.FindControl<TextBlock>("TurnEyebrowText")!.Text);
        Assert.Equal(model.TurnNumberText, view.FindControl<TextBlock>("TurnNumberText")!.Text);
        Assert.StartsWith("● ", view.FindControl<TextBlock>("TurnLineText")!.Text, StringComparison.Ordinal);
        Assert.Contains(model.ToMove, view.FindControl<TextBlock>("TurnLineText")!.Text, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(view.FindControl<TextBlock>("ClockChipText")!.Text));
        Assert.Contains("app-chip", view.FindControl<Border>("ClockChip")!.Classes);

        // Параметры партии показывает один чип в шапке; дубль под карточками убран.
        Assert.Null(view.FindControl<TextBlock>("GameMetaText"));
        Assert.Equal(model.TopMetaText, view.FindControl<TextBlock>("TopMetaText")!.Text);
    }

    [Fact]
    public void Карточка_Счёта_Показывает_Пленных_И_Территорию()
    {
        var (view, model) = Create();

        Assert.Equal(model.BlackScoreText, view.FindControl<TextBlock>("BlackScoreText")!.Text);
        Assert.Equal(model.WhiteScoreText, view.FindControl<TextBlock>("WhiteScoreText")!.Text);
        Assert.Contains("Чёрные —", model.BlackScoreText, StringComparison.Ordinal);
        Assert.Contains("Белые —", model.WhiteScoreText, StringComparison.Ordinal);
        Assert.Contains("0 пленных", model.BlackScoreText, StringComparison.Ordinal);
        Assert.Contains("0 территорий", model.BlackScoreText, StringComparison.Ordinal);

        var blackRow = view.FindControl<Border>("BlackScoreRow")!;
        var whiteRow = view.FindControl<Border>("WhiteScoreRow")!;

        Assert.True(model.IsBlackTurnActive);
        Assert.Contains("active", blackRow.Classes);
        Assert.DoesNotContain("active", whiteRow.Classes);
    }

    [Fact]
    public void Телефонная_Карточка_Статуса_С_Двумя_Строками()
    {
        var (view, model) = Create();

        Assert.NotNull(view.FindControl<Border>("MobileStatusCard"));
        Assert.Equal(model.MobileStatusLine, view.FindControl<TextBlock>("MobileStatusLine")!.Text);
        Assert.Equal(model.MobileStatusSecondLine, view.FindControl<TextBlock>("MobileStatusSecondLine")!.Text);
        Assert.StartsWith($"Ход {model.MoveNumber} · {model.ToMove}", model.MobileStatusLine, StringComparison.Ordinal);
        Assert.Contains("Коми 5,5", model.MobileStatusSecondLine, StringComparison.Ordinal);
        Assert.Contains("9×9", model.MobileStatusSecondLine, StringComparison.Ordinal);
        Assert.Null(view.FindControl<Border>("Sheet"));
        Assert.Null(view.FindControl<Border>("MobileStatus"));
        Assert.Equal(3, view.FindControl<Grid>("MobileActionRow")!.ColumnDefinitions.Count);
        Assert.Null(view.FindControl<Button>("MobileDetailsButton"));
        Assert.Null(view.FindControl<Button>("MobileSettingsButton"));
        Assert.Equal("Подробности", AutomationProperties.GetName(view.FindControl<Button>("DetailsButton")!));
        Assert.Equal("Настройки", AutomationProperties.GetName(view.FindControl<Button>("SettingsButton")!));
    }

    [Fact]
    public void Старый_Ряд_Из_Четырёх_Кнопок_И_Старая_Строка_Счёта_Удалены()
    {
        var (view, _) = Create();

        Assert.Null(view.FindControl<TextBlock>("DesktopScoreText"));
        Assert.Null(view.FindControl<TextBlock>("DesktopClockText"));
        Assert.Null(view.FindControl<Grid>("DesktopHeaderRow"));
        Assert.Null(view.FindControl<ToggleButton>("DesktopDetailsButton"));
        Assert.Null(view.FindControl<Button>("DesktopSettingsButton"));
        Assert.Null(view.FindControl<Button>("TurnPillButton"));
        Assert.Null(view.FindControl<TextBlock>("MobileTurnText"));
        Assert.Null(view.FindControl<TextBlock>("MobileClockText"));
    }

    [Fact]
    public void Кнопка_Назад_Поднимает_Событие_Выхода_На_Главную()
    {
        var (view, _) = Create();
        var requested = false;
        view.HomeRequested += (_, _) => requested = true;

        Click(view.FindControl<Button>("BackToHomeButton")!);

        Assert.True(requested, "выход к главному не запрошен");
    }

    [Fact]
    public void Мобильная_Раскладка_Компактная_Шапка_И_Карточка_Статуса()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var view = new BoardView(settings, model);

        view.Measure(new Avalonia.Size(380, 780));
        view.Arrange(new Avalonia.Rect(0, 0, 380, 780));
        if (view.Content is Control content)
        {
            content.Measure(new Avalonia.Size(380, 780));
            content.Arrange(new Avalonia.Rect(0, 0, 380, 780));
        }

        Assert.Contains("compact", view.FindControl<Border>("GameTopBar")!.Classes);
        Assert.True(view.FindControl<Button>("DetailsButton")!.IsVisible);
        Assert.True(view.FindControl<Button>("SettingsButton")!.IsVisible);
        Assert.Null(view.FindControl<Button>("MobileDetailsButton"));
        Assert.Null(view.FindControl<Button>("MobileSettingsButton"));
        Assert.True(view.FindControl<Button>("GameMenuButton")!.IsVisible);
        Assert.Equal(
            "Меню партии",
            AutomationProperties.GetName(view.FindControl<Button>("GameMenuButton")!));
        Assert.True(view.FindControl<Grid>("MobileLayout")!.IsVisible);
        Assert.False(view.FindControl<Grid>("Layout")!.IsVisible);
        Assert.True(view.FindControl<Border>("MobileStatusCard")!.IsVisible);
    }

    [Fact]
    public void Оболочка_Возвращает_На_Главную_По_Кнопке_Назад()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var shell = ShellViewModel.Create(settings, new Random(TestViewModel.Seed), new UpdateViewModel(null));
        var shellView = new ShellView(shell);
        shell.ShowGame();

        Click(shellView.GameArea!.FindControl<Button>("BackToHomeButton")!);

        Assert.True(shell.IsHomeSection);
    }

    [Fact]
    public void Модель_Собирает_Строки_Карточек_Партии()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        Assert.Equal("Ход 0 · Чёрные", model.TurnPillText);
        Assert.Equal("Ход 0", model.TurnNumberText);
        Assert.Equal("● Чёрные ходят", model.TurnLineText);
        Assert.Equal("ПАРТИЯ С ИИ", model.TurnEyebrowText);
        Assert.Equal("Чёрные — 0 пленных · 0 территорий", model.BlackScoreText);
        Assert.Equal("Белые — 0 пленных · 0 территорий", model.WhiteScoreText);
        Assert.Equal("9×9 · коми 5,5 · японская система", model.GameMetaText);
        Assert.Equal($"Ход 0 · Чёрные · {model.ClockShortDisplay}", model.MobileStatusLine);
        Assert.StartsWith("Коми 5,5 · 9×9 · ", model.MobileStatusSecondLine, StringComparison.Ordinal);
        Assert.True(model.IsBlackTurnActive);
        Assert.False(model.IsWhiteTurnActive);
        Assert.Equal("Ход 0", model.TurnHeadline);
    }

    [Fact]
    public void Пилюля_Хода_Сжимается_В_Звёздной_Колонке_Шапки()
    {
        var (view, _) = Create();
        var host = view.FindControl<Grid>("TurnPillHost")!;
        var text = view.FindControl<TextBlock>("TurnPillText")!;
        var directory = Path.GetDirectoryName(typeof(BoardViewTests).Assembly.Location)!;
        var markup = File.ReadAllText(Path.Combine(directory, "Views", "BoardView.axaml"));
        var header = Regex.Match(
            markup,
            "x:Name=\"GameTopBar\"[\\s\\S]*?<Grid\\s+ColumnDefinitions=\"(?<columns>[^\"]+)\"",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.Equal(0, host.MinWidth);
        Assert.Equal(HorizontalAlignment.Left, host.HorizontalAlignment);
        Assert.Equal(Avalonia.Media.TextTrimming.CharacterEllipsis, text.TextTrimming);
        Assert.Equal(Avalonia.Media.TextWrapping.NoWrap, text.TextWrapping);
        Assert.True(header.Success, "в шапке партии не найдена сетка колонок");
        Assert.Equal("Auto,*,Auto,Auto,Auto,Auto", header.Groups["columns"].Value);
    }

    [Fact]
    public void Кнопка_Меню_Подсвечивается_Пока_Меню_Открыто()
    {
        // Регрессия задачи 5: у открытого меню партии видна акцентная кнопка, а не только шторка.
        var (view, _) = Create();
        var button = view.FindControl<Button>("GameMenuButton")!;

        Assert.DoesNotContain("open", button.Classes);

        view.ShowMenu();

        Assert.Contains("open", button.Classes);

        view.CloseMenu();

        Assert.DoesNotContain("open", button.Classes);

        view.ToggleMenu();

        Assert.Contains("open", button.Classes);

        view.ToggleMenu();

        Assert.DoesNotContain("open", button.Classes);
    }

    [Fact]
    public void Пилюля_Хода_Не_Кнопка_И_Старой_Накладки_Нет_В_Разметке()
    {
        // Регрессия задачи 5: прозрачная кнопка поверх пилюли делала информацию похожей на кнопку.
        var directory = Path.GetDirectoryName(typeof(BoardViewTests).Assembly.Location)!;
        var markup = File.ReadAllText(Path.Combine(directory, "Views", "BoardView.axaml"));
        var (view, _) = Create();
        var pill = view.FindControl<Border>("TurnPill")!;
        var host = view.FindControl<Grid>("TurnPillHost")!;

        Assert.DoesNotContain("turn-pill-hit", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("MobileMenuButton", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("TurnPillButton", markup, StringComparison.Ordinal);
        Assert.True(pill.IsVisible, "пилюля хода должна быть видна");
        Assert.Empty(host.GetLogicalDescendants().OfType<Button>());
        Assert.Null(pill.Cursor);
        Assert.Contains("x:Name=\"GameMenuButton\"", markup, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name=\"Меню партии\"", markup, StringComparison.Ordinal);
        Assert.Contains("Classes=\"app-icon-btn\"", markup, StringComparison.Ordinal);

        // Регрессия UI/UX задачи 5: подсказка кнопки справа раскрывается под кнопкой с выравниванием
        // по правому краю, иначе длинный текст обрезался правой границей окна.
        Assert.Contains("ToolTip.Placement=\"BottomEdgeAlignedRight\"", markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Диалог_Настроек_Берёт_Поля_Шторки_Из_Стиля_Без_Локального_Нуля()
    {
        var (view, _) = Create();
        var dialog = view.FindControl<Border>("SettingsDialog")!;

        Assert.Contains("settings-dialog", dialog.Classes);

        var directory = Path.GetDirectoryName(typeof(BoardViewTests).Assembly.Location)!;
        var markup = File.ReadAllText(Path.Combine(directory, "Views", "BoardView.axaml"));
        var element = Regex.Match(
            markup,
            "<Border\\s+x:Name=\"SettingsDialog\"[^>]*>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.True(element.Success, "в BoardView.axaml нет SettingsDialog");
        Assert.DoesNotContain("Padding=\"0\"", element.Value, StringComparison.Ordinal);

        var sheet = Regex.Match(
            markup,
            "<Style\\s+Selector=\"Border\\.settings-dialog\\.bottom-sheet\"\\s*>(?<body>.*?)</Style>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));
        Assert.True(sheet.Success, "нет правила полей шторки настроек");
        Assert.Contains("Property=\"Padding\" Value=\"16,18,16,22\"", sheet.Groups["body"].Value, StringComparison.Ordinal);
    }

    /// <summary>Создаёт вид партии 9×9 вместе с его моделью представления.</summary>
    /// <returns>Вид и модель, которой он показывает партию.</returns>
    /// <remarks>
    /// Модель передаётся виду готовая: тесты доводят партию до конца через ту же модель,
    /// а вид обязан показать это без отдельной команды.
    /// </remarks>
    private static (BoardView View, MainViewModel Model) Create()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        return (new BoardView(settings, model), model);
    }

    /// <summary>Создаёт вид партии с оболочкой: она хранит тему для проверки её отсутствия в настройках.</summary>
    /// <param name="theme">Тема оболочки на входе.</param>
    /// <returns>Вид и модель оболочки.</returns>
    private static (BoardView View, ShellViewModel Shell) CreateWithShell(ThemeChoice theme)
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var shell = ShellViewModel.Create(
            settings,
            new Random(TestViewModel.Seed),
            new UpdateViewModel(null),
            theme: theme);
        var view = new BoardView(settings, shell.Game);

        return (view, shell);
    }

    /// <summary>Доводит партию до итога: два паса завершают её, подтверждать нечего.</summary>
    /// <param name="model">Модель представления партии.</param>
    private static void Finish(MainViewModel model) => _ = model.LoadGame(DeadCornerGame());

    /// <summary>Подключает партию к сетевому сопернику на стороне гостя.</summary>
    /// <param name="model">Модель представления партии.</param>
    /// <param name="playerColor">Цвет гостя в сетевой партии.</param>
    /// <returns>Подставной клиент: через него приходят подтверждённые ходы хозяина.</returns>
    private static FakeNetworkClient StartNetworkGuest(MainViewModel model, StoneColor playerColor)
    {
        // События сети модель перекладывает в захваченный SynchronizationContext. В тесте
        // цикла сообщений нет: без этого подтверждённые ходы оставались бы в очереди,
        // и партия не завершалась бы (как в MainViewModelNetworkTests.CreateModel).
        SynchronizationContext.SetSynchronizationContext(null);

        var client = new FakeNetworkClient();
        var started = model.StartNetworkGuest(
            client,
            new GoEngine.Multiplayer.GuestSessionStarted(
                "0123456789abcdef0123456789abcdef", 9, 5.5, playerColor, 1, 90_000));

        Assert.True(started.IsSuccess, started.Error);

        return client;
    }

    /// <summary>Завершает сетевую партию сдачей соперника: чёрные сыграли, белые сдались.</summary>
    /// <param name="client">Подставной клиент, подключённый к партии.</param>
    private static void FinishNetworkGameByResign(FakeNetworkClient client)
    {
        client.RaiseMoveApplied(new GoEngine.Multiplayer.MoveAppliedEventArgs(
            1, Move.Play(new Point(4, 4), StoneColor.Black), autoPass: false, remainingMs: 90_000));
        client.RaiseMoveApplied(new GoEngine.Multiplayer.MoveAppliedEventArgs(
            2, Move.Resign(StoneColor.White), autoPass: false, remainingMs: 90_000));
    }

    /// <summary>Считает строки разметки, в которых встречается текст.</summary>
    /// <param name="root">Корень части разметки: раскладка или шторка.</param>
    /// <param name="text">Текст, который ищется в строках.</param>
    /// <returns>Число строк, где текст встречается.</returns>
    /// <remarks>
    /// Сравнение по вхождению, а не по равенству: строка счёта обрамляется словами
    /// («Счёт: …», «Предварительный счёт: …»), и точное равенство пропустило бы дубль.
    /// </remarks>
    private static int CountTexts(ILogical root, string text) =>
        root.GetLogicalDescendants()
            .OfType<TextBlock>()
            .Count(block => block.Text?.Contains(text, StringComparison.Ordinal) == true);

    /// <summary>Вид настроек внутри вида партии.</summary>
    /// <param name="view">Вид партии.</param>
    /// <returns>Вид настроек; его отсутствие — сломанная разметка, а не сценарий теста.</returns>
    private static SettingsView SettingsArea(BoardView view) => view.FindControl<SettingsView>("SettingsArea")!;

    /// <summary>Кнопка низа экрана настроек: «Сохранить» или «Отмена».</summary>
    /// <param name="view">Вид партии.</param>
    /// <param name="name">Имя кнопки в разметке вида настроек.</param>
    /// <returns>Кнопка разметки.</returns>
    private static Button SettingsButton(BoardView view, string name) =>
        SettingsArea(view).FindControl<Button>(name)!;

    /// <summary>Карточка меню партии: слой затемнения.</summary>
    /// <param name="view">Вид партии.</param>
    /// <returns>Рамка меню.</returns>
    private static Border MenuOverlay(BoardView view) => view.FindControl<Border>("MenuOverlay")!;

    /// <summary>Все кнопки части разметки.</summary>
    /// <param name="root">Корень разметки.</param>
    /// <returns>Кнопки в порядке обхода дерева.</returns>
    /// <summary>Подпись строки: текст внутри кнопки, а не её содержимое.</summary>
    /// <param name="button">Строка меню.</param>
    /// <returns>Текст подписи или пустая строка, если подписи нет.</returns>
    /// <remarks>
    /// Строки меню несут значок и подпись, поэтому содержимое кнопки — не строка, а разметка.
    /// </remarks>
    private static string LabelOf(Button button) => button
        .GetLogicalDescendants()
        .OfType<TextBlock>()
        .Select(text => text.Text ?? string.Empty)
        .FirstOrDefault(string.Empty);

    private static IReadOnlyList<Button> ButtonsIn(ILogical root) =>
        [.. root.GetLogicalDescendants().OfType<Button>()];

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Ждёт выполнения условия после асинхронного обработчика вида.</summary>
    /// <param name="condition">Проверяемое условие.</param>
    /// <returns>Задача ожидания; не дождавшись, завершается без исключения ради понятной проверки.</returns>
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10).ConfigureAwait(true);
        }
    }

    /// <summary>Кнопки разметки с такой подписью.</summary>
    /// <param name="root">Корень разметки: вид целиком или его часть.</param>
    /// <param name="caption">Подпись кнопки.</param>
    /// <returns>Кнопки, у которых подпись совпала.</returns>
    private static IReadOnlyList<Button> Buttons(ILogical root, string caption) =>
        [.. root.GetLogicalDescendants()
            .OfType<Button>()
            .Where(button => string.Equals(button.Content as string, caption, StringComparison.Ordinal))];

    /// <summary>Слепок состояния партии: позиция, ходы, очередь, статус и счёт.</summary>
    /// <param name="model">Модель представления.</param>
    /// <returns>Строка, по которой сравниваются состояния до отмены и после возврата.</returns>
    private static string Fingerprint(MainViewModel model) =>
        string.Join('|', model.Board, model.MoveNumber, model.ToMove, model.Status, model.Score, model.Captures);

    /// <summary>Ряд действий телефона.</summary>
    /// <param name="view">Вид партии.</param>
    /// <returns>Сетка ряда; отсутствие сетки — сломанная разметка, а не сценарий теста.</returns>
    private static Grid ActionRow(BoardView view) => view.FindControl<Grid>("MobileActionRow")!;

    /// <summary>Панель действий телефона.</summary>
    /// <param name="view">Вид партии.</param>
    /// <returns>Рамка панели.</returns>
    private static Border ActionBar(BoardView view) => view.FindControl<Border>("MobileActionBar")!;

    /// <summary>Строит партию 9×9 с мёртвой белой группой в углу, завершённую двумя пасами.</summary>
    /// <returns>Прочитанная партия для <see cref="MainViewModel.LoadGame"/>.</returns>
    /// <remarks>
    /// Та же позиция, что в <c>GameResultBannerTests</c>: один сценарий конца партии на все тесты
    /// вида. Позиция: чёрные закрыли угол (2,0), (2,1), (0,2), (1,2), внутри остались два белых камня.
    /// </remarks>
    private static SgfGame DeadCornerGame() => new(
        BoardSize.Size9,
        Komi.For9x9,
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

    /// <summary>Оценщик для теста подсказки: лучший ход E5, вероятность 50%.</summary>
    private sealed class HintEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = toMove;
            _ = komi;
            _ = moves;
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[40] = 1.0;

            return new PositionEvaluation(policy, 0.5, area);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }
}

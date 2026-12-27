using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoPoint = GoEngine.Core.Point;

namespace GoEngine.App.Tests;

/// <summary>Тесты экрана настройки партии с ИИ и перехода к нему с главного экрана.</summary>
/// <remarks>
/// Вид без окна: проверяются подписи, наличие контролов выбора, предпросмотр доски и его
/// раскладка, реакция кликов на модель и навигация оболочки — карточка «Партия с ИИ» ведёт
/// на экран настройки, «Назад» возвращает на главный, «Начать партию» применяет выбор
/// и открывает доску.
/// </remarks>
public sealed class AiSetupViewTests
{
    /// <summary>Ширина телефона из живой приёмки.</summary>
    private const double PhoneWidth = 360;

    /// <summary>Высота телефона из живой приёмки.</summary>
    private const double PhoneHeight = 780;

    /// <summary>Ширина настольного окна по умолчанию (<c>MainWindow</c>).</summary>
    private const double WindowWidth = 920;

    /// <summary>Высота настольного окна по умолчанию (<c>MainWindow</c>).</summary>
    private const double WindowHeight = 720;

    [Fact]
    public void Экран_Показывает_Один_Заголовок_В_Шапке()
    {
        var view = CreateView();

        Assert.Equal("Партия с ИИ", view.FindControl<TextBlock>("AiSetupTitle")!.Text);
        Assert.Null(view.FindControl<TextBlock>("EyebrowText"));
        Assert.Null(view.FindControl<TextBlock>("TitleText"));
        Assert.Equal(
            1,
            view.GetLogicalDescendants().OfType<TextBlock>().Count(text => text.Text == "Партия с ИИ"));
    }

    [Fact]
    public void Шапка_Показывает_Кнопку_Назад_И_Заголовок()
    {
        var view = CreateView();

        Assert.NotNull(view.FindControl<Border>("AiSetupHeader"));
        Assert.NotNull(view.FindControl<Button>("AiSetupBackButton"));
        Assert.Equal("Партия с ИИ", view.FindControl<TextBlock>("AiSetupTitle")!.Text);
        Assert.Equal("Назад", AutomationProperties.GetName(view.FindControl<Button>("AiSetupBackButton")!));
    }

    [Fact]
    public void Кнопка_Назад_В_Шапке_Поднимает_Событие()
    {
        var view = CreateView();
        var raised = 0;
        view.BackRequested += (_, _) => raised++;

        Click(view.FindControl<Button>("AiSetupBackButton")!);

        Assert.Equal(1, raised);
    }

    [Fact]
    public void В_Шапке_Настройки_Нет_Кнопок_Скина()
    {
        var view = CreateView();

        Assert.Null(view.FindControl<Button>("SkinCedarButton"));
        Assert.Null(view.FindControl<Button>("SkinObsidianButton"));
        Assert.DoesNotContain(
            view.GetLogicalDescendants().OfType<Button>(),
            button => button.Classes.Contains("skin-swatch"));
    }

    [Fact]
    public void Светлая_Тема_Красит_Предпросмотр_Кедром()
    {
        var view = CreateView();

        view.SetTheme(ThemeChoice.Light);

        Assert.Equal(BoardMaterial.Cedar, view.FindControl<BoardControl>("PreviewBoard")!.Material);
    }

    [Fact]
    public void Тёмная_Тема_Красит_Предпросмотр_Обсидианом()
    {
        var view = CreateView();

        view.SetTheme(ThemeChoice.Dark);

        Assert.Equal(BoardMaterial.Obsidian, view.FindControl<BoardControl>("PreviewBoard")!.Material);
    }

    [Fact]
    public void Системная_Тёмная_Тема_Красит_Предпросмотр_Обсидианом()
    {
        var view = CreateView();

        view.SetTheme(ThemeChoice.System, ThemeVariant.Dark);

        Assert.Equal(BoardMaterial.Obsidian, view.FindControl<BoardControl>("PreviewBoard")!.Material);
    }

    [Fact]
    public void На_Экране_Есть_Все_Контролы_Выбора()
    {
        var view = CreateView();

        Assert.Equal("9×9", view.FindControl<Button>("Size9Button")!.Content);
        Assert.Equal("13×13", view.FindControl<Button>("Size13Button")!.Content);
        Assert.Equal("19×19", view.FindControl<Button>("Size19Button")!.Content);
        var wheel = view.FindControl<WheelPicker>("LevelWheel");
        Assert.NotNull(wheel);
        Assert.Equal(10, wheel!.Items!.Count);
        Assert.Equal("10 кю", wheel.Items[4]);
        Assert.Equal("5 кю", wheel.Items[6]);
        Assert.Equal("5 дан", wheel.Items[9]);
        Assert.Equal("Уровень соперника: 10 кю", AutomationProperties.GetName(wheel));
        Assert.Null(view.FindControl<Button>("Level10Button"));
        Assert.Null(view.FindControl<Button>("Level5Button"));
        Assert.Null(view.FindControl<Button>("Level1Button"));
        Assert.Null(view.FindControl<Button>("LevelDan1Button"));
        Assert.Null(view.FindControl<Border>("LevelSegments"));
        Assert.Equal("Чёрные", ButtonText(view.FindControl<Button>("BlackColorButton")!));
        Assert.Equal("Белые", ButtonText(view.FindControl<Button>("WhiteColorButton")!));
        Assert.Equal("Случайно", ButtonText(view.FindControl<Button>("RandomColorButton")!));
        Assert.NotNull(view.FindControl<Button>("KomiDecreaseButton"));
        Assert.NotNull(view.FindControl<Button>("KomiIncreaseButton"));
        Assert.Equal("Японская", view.FindControl<Button>("JapaneseButton")!.Content);
        Assert.Equal("Китайская", view.FindControl<Button>("ChineseButton")!.Content);
    }

    [Fact]
    public void Кнопки_Цвета_Показывают_Круглые_Образцы_Камней()
    {
        var view = CreateView();

        Assert.NotNull(view.FindControl<Border>("BlackStoneSample"));
        Assert.NotNull(view.FindControl<Border>("WhiteStoneSample"));
        Assert.Contains("AppBlackStoneBrush", Markup, StringComparison.Ordinal);
        Assert.Contains("AppBlackStoneOutlineBrush", Markup, StringComparison.Ordinal);
        Assert.Contains("AppBlackStoneHighlightBrush", Markup, StringComparison.Ordinal);
        Assert.Contains("AppWhiteStoneBrush", Markup, StringComparison.Ordinal);
        Assert.Contains("AppWhiteStoneOutlineBrush", Markup, StringComparison.Ordinal);
        Assert.Contains("AppWhiteStoneHighlightBrush", Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Предпросмотр_Показывает_Демонстрационную_Позицию()
    {
        var view = Layout(WindowWidth);
        var board = view.FindControl<BoardControl>("PreviewBoard")!.Board!;

        Assert.Equal(StoneColor.Black, board.At(new GoPoint(2, 2)));
        Assert.Equal(StoneColor.White, board.At(new GoPoint(3, 2)));
        Assert.NotEmpty(board.OccupiedPoints(StoneColor.Black));
        Assert.NotEmpty(board.OccupiedPoints(StoneColor.White));
    }

    [Fact]
    public void На_Экране_Одна_Кнопка_Назад_И_Кнопка_Начать_Партию()
    {
        var view = CreateView();

        Assert.Equal("Начать партию", view.FindControl<Button>("StartButton")!.Content);
        Assert.NotNull(view.FindControl<Button>("AiSetupBackButton"));
        Assert.Null(view.FindControl<Button>("BackButton"));
        Assert.Equal(
            1,
            view.GetLogicalDescendants().OfType<Button>()
                .Count(button => AutomationProperties.GetName(button) == "Назад"));
    }

    [Fact]
    public void Нет_Дублирующих_Подписей_Выбранных_Значений()
    {
        var view = CreateView();

        Assert.Null(view.FindControl<TextBlock>("SizeValueText"));
        Assert.Null(view.FindControl<TextBlock>("LevelValueText"));
        Assert.Null(view.FindControl<TextBlock>("ColorValueText"));
        Assert.Null(view.FindControl<TextBlock>("KomiValueLabel"));
        Assert.Null(view.FindControl<TextBlock>("ScoringValueText"));
        Assert.Equal("5,5", view.FindControl<TextBlock>("KomiValueText")!.Text);
    }

    [Fact]
    public void Выбранные_Значения_Показывают_Сегменты_И_Степпер()
    {
        var view = CreateView();

        Click(view.FindControl<Button>("Size13Button")!);
        view.ViewModel.SelectedLevelIndex = 7;
        Click(view.FindControl<Button>("WhiteColorButton")!);
        Click(view.FindControl<Button>("ChineseButton")!);
        Click(view.FindControl<Button>("KomiIncreaseButton")!);
        Dispatcher.UIThread.RunJobs();

        var wheel = view.FindControl<WheelPicker>("LevelWheel")!;
        Assert.Contains("selected", view.FindControl<Button>("Size13Button")!.Classes);
        Assert.DoesNotContain("selected", view.FindControl<Button>("Size9Button")!.Classes);
        Assert.Equal(7, wheel.SelectedIndex);
        Assert.Equal("1 кю", SelectedWheelText(wheel));
        Assert.Contains("selected", view.FindControl<Button>("WhiteColorButton")!.Classes);
        Assert.Contains("selected", view.FindControl<Button>("ChineseButton")!.Classes);
        Assert.Equal("6,0", view.FindControl<TextBlock>("KomiValueText")!.Text);
    }

    [Fact]
    public void Клик_По_Размеру_Меняет_Модель()
    {
        var view = CreateView();

        Click(view.FindControl<Button>("Size13Button")!);

        Assert.Equal(BoardSize.Size13, view.ViewModel.BoardSize);
    }

    [Fact]
    public void Выбор_В_Колесе_Меняет_Модель()
    {
        var view = CreateView();
        var wheel = view.FindControl<WheelPicker>("LevelWheel")!;

        wheel.SelectedIndex = 6;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(DifficultyLevel.Kyu5, view.ViewModel.Level);
        Assert.Equal("5 кю", view.ViewModel.LevelLabel);
    }

    [Fact]
    public void Выбор_В_Колесе_Показывает_Подсказку_Уровня()
    {
        var view = CreateView();
        var wheel = view.FindControl<WheelPicker>("LevelWheel")!;

        wheel.SelectedIndex = 6;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Ровный соперник для практики", view.FindControl<TextBlock>("LevelHintText")!.Text);
    }

    [Fact]
    public void Выбор_Последнего_Уровня_Сохраняет_Ранг_5_Дан()
    {
        var view = CreateView();
        AppSettings? chosen = null;
        view.StartRequested += (_, settings) => chosen = settings;
        var wheel = view.FindControl<WheelPicker>("LevelWheel")!;

        wheel.SelectedIndex = 9;
        Dispatcher.UIThread.RunJobs();
        Click(view.FindControl<Button>("StartButton")!);

        Assert.NotNull(chosen);
        Assert.Equal(-5, chosen!.AiRankKyu);
        Assert.Equal("5 дан", view.ViewModel.LevelLabel);
    }

    [Fact]
    public void Без_Модели_Колесо_Показывает_Доступные_Уровни_И_Подсказку_Об_Ограничении()
    {
        var view = new AiSetupView(new AiSetupViewModel(
            Settings(),
            new Random(TestViewModel.Seed),
            _ => false));
        var wheel = view.FindControl<WheelPicker>("LevelWheel")!;
        var hint = view.FindControl<TextBlock>("LevelAvailabilityHintText")!;

        Assert.Equal(LevelChooser.Available(BoardSize.Size9, false), view.ViewModel.AvailableLevels);
        Assert.Equal(7, wheel.Items!.Count);
        Assert.True(hint.IsVisible);
        Assert.Contains("кю 30–8", hint.Text);
    }

    [Fact]
    public void Клик_По_Цвету_Меняет_Модель()
    {
        var view = CreateView();

        Click(view.FindControl<Button>("WhiteColorButton")!);

        Assert.Equal(StoneColor.White, view.ViewModel.PlayerColor);
    }

    [Fact]
    public void Клик_По_Случайному_Цвету_Выбирает_Случайный()
    {
        var view = CreateView();

        Click(view.FindControl<Button>("RandomColorButton")!);

        Assert.Equal(PlayerColorOption.Random, view.ViewModel.PlayerColorChoice);
    }

    [Fact]
    public void Кнопки_Коми_Меняют_Значение_С_Шагом_Пол_Пункта()
    {
        var view = CreateView();

        Click(view.FindControl<Button>("KomiIncreaseButton")!);
        var afterIncrease = view.ViewModel.Komi;
        Click(view.FindControl<Button>("KomiDecreaseButton")!);

        Assert.Equal(6.0, afterIncrease);
        Assert.Equal(5.5, view.ViewModel.Komi);
    }

    [Fact]
    public void Клик_По_Системе_Подсчёта_Меняет_Модель()
    {
        var view = CreateView();

        Click(view.FindControl<Button>("ChineseButton")!);

        Assert.Equal(ScoringRule.Chinese, view.ViewModel.ScoringRule);
    }

    [Fact]
    public void Начать_Партию_Передаёт_Выбранные_Настройки()
    {
        var view = CreateView();
        AppSettings? chosen = null;
        view.StartRequested += (_, settings) => chosen = settings;
        view.ViewModel.BoardSize = BoardSize.Size19;
        view.ViewModel.Level = DifficultyLevel.Kyu1;
        view.ViewModel.PlayerColor = StoneColor.White;
        view.ViewModel.Komi = 6.5;
        view.ViewModel.ScoringRule = ScoringRule.Chinese;

        Click(view.FindControl<Button>("StartButton")!);

        Assert.NotNull(chosen);
        Assert.Equal(19, chosen!.BoardSize);
        Assert.Equal(1, chosen.AiRankKyu);
        Assert.Equal(nameof(StoneColor.White), chosen.PlayerColor);
        Assert.Equal(6.5, chosen.Komi);
        Assert.Equal(nameof(ScoringRule.Chinese), chosen.ScoringRule);
    }

    [Fact]
    public void Сброс_Заполняет_Экран_Текущими_Настройками()
    {
        var view = CreateView();
        var next = AppSettings.From(
            BoardSize.Size13,
            DifficultyLevel.Dan1,
            StoneColor.White,
            new Komi(6.5),
            ScoringRule.Chinese);

        view.Reset(next);

        Assert.Equal(BoardSize.Size13, view.ViewModel.BoardSize);
        Assert.Equal(DifficultyLevel.Dan1, view.ViewModel.Level);
        Assert.Equal(StoneColor.White, view.ViewModel.PlayerColor);
        Assert.Equal(6.5, view.ViewModel.Komi);
        Assert.Equal(ScoringRule.Chinese, view.ViewModel.ScoringRule);
        Assert.Equal(BoardSize.Size13, view.FindControl<BoardControl>("PreviewBoard")!.Board!.Size);
    }

    [Fact]
    public void На_Рабочем_Столе_Показывается_Предпросмотр_С_Подписью()
    {
        var view = Layout(WindowWidth);
        var host = view.FindControl<StackPanel>("PreviewHost")!;
        var board = view.FindControl<BoardControl>("PreviewBoard")!;

        Assert.True(host.IsVisible);
        Assert.Equal("Предпросмотр · 9×9", view.FindControl<TextBlock>("PreviewCaption")!.Text);
        Assert.Equal(BoardSize.Size9, board.Board!.Size);
        Assert.Equal(BoardMaterial.Cedar, board.Material);
    }

    [Fact]
    public void На_Рабочем_Столе_Две_Колонки()
    {
        var view = Layout(WindowWidth);
        var body = view.FindControl<Grid>("SetupBody")!;

        Assert.False(view.IsCompactLayout);
        Assert.Equal(2, body.ColumnDefinitions.Count);
        Assert.Equal(1, Grid.GetColumn(view.FindControl<Border>("SetupCard")!));
    }

    [Fact]
    public void На_Телефоне_Предпросмотр_Скрыт_И_Одна_Колонка()
    {
        var view = Layout(PhoneWidth);
        var body = view.FindControl<Grid>("SetupBody")!;

        Assert.True(view.IsCompactLayout);
        Assert.False(view.FindControl<StackPanel>("PreviewHost")!.IsVisible);
        Assert.Single(body.ColumnDefinitions);
        Assert.Equal(0, Grid.GetColumn(view.FindControl<Border>("SetupCard")!));
    }

    [Fact]
    public void На_Телефоне_Шапка_И_Сегменты_Компактные()
    {
        var view = Layout(PhoneWidth);

        Assert.Contains("compact", view.FindControl<Border>("AiSetupHeader")!.Classes);
        Assert.NotNull(view.FindControl<TextBlock>("AiSetupTitle"));
        Assert.Contains("compact", view.FindControl<Border>("SizeSegments")!.Classes);
    }

    [Fact]
    public void На_Рабочем_Столе_Компактных_Классов_Нет()
    {
        var view = Layout(WindowWidth);

        Assert.DoesNotContain("compact", view.FindControl<Border>("AiSetupHeader")!.Classes);
        Assert.NotNull(view.FindControl<TextBlock>("AiSetupTitle"));
        Assert.DoesNotContain("compact", view.FindControl<Border>("SizeSegments")!.Classes);
    }

    [Fact]
    public void Смена_Размера_Обновляет_Подпись_И_Доску_Предпросмотра()
    {
        var view = Layout(WindowWidth);

        Click(view.FindControl<Button>("Size13Button")!);
        var board = view.FindControl<BoardControl>("PreviewBoard")!.Board!;

        Assert.Equal("Предпросмотр · 13×13", view.FindControl<TextBlock>("PreviewCaption")!.Text);
        Assert.Equal(BoardSize.Size13, board.Size);
        Assert.Equal(StoneColor.Black, board.At(new GoPoint(3, 3)));
        Assert.Equal(StoneColor.White, board.At(new GoPoint(5, 3)));
    }

    [Fact]
    public void При_Неизвестной_Ширине_Остаётся_Настольная_Раскладка()
    {
        var view = CreateView();

        Assert.False(view.IsCompactLayout);
        Assert.Equal(2, view.FindControl<Grid>("SetupBody")!.ColumnDefinitions.Count);
        Assert.True(view.FindControl<StackPanel>("PreviewHost")!.IsVisible);
    }

    [Fact]
    public void Карточка_Партии_С_ИИ_Открывает_Экран_Настройки()
    {
        var (view, shell) = Start();

        Click(view.HomeArea!.FindControl<Button>("AiCard")!);

        Assert.True(shell.IsAiSetupSection);
        Assert.True(view.AiSetupArea!.IsVisible);
        Assert.False(view.HomeArea!.IsVisible);
        Assert.False(view.GameArea!.IsVisible);
    }

    [Fact]
    public void Назад_С_Экрана_Настройки_Возвращает_На_Главный()
    {
        var (view, shell) = Start();
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);

        Click(view.AiSetupArea!.FindControl<Button>("AiSetupBackButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.True(view.HomeArea!.IsVisible);
        Assert.False(view.AiSetupArea!.IsVisible);
    }

    [Fact]
    public void Кнопка_Назад_В_Шапке_Возвращает_На_Главный()
    {
        var (view, shell) = Start();
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);

        Click(view.AiSetupArea!.FindControl<Button>("AiSetupBackButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.True(view.HomeArea!.IsVisible);
    }

    [Fact]
    public void Экран_Настройки_Открывается_Карточкой_Главной_А_Назад_Возвращает_На_Главную()
    {
        var (view, shell) = Start();
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);

        Assert.True(shell.IsAiSetupSection);
        Assert.True(view.AiSetupArea!.IsVisible);

        Click(view.AiSetupArea.FindControl<Button>("AiSetupBackButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.True(view.HomeArea!.IsVisible);
        Assert.False(view.AiSetupArea.IsVisible);
    }

    [Fact]
    public void Системная_Назад_С_Экрана_Настройки_Возвращает_На_Главную()
    {
        var (view, shell) = Start();
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);
        Assert.True(shell.IsAiSetupSection);

        var handled = view.HandleBack();

        Assert.True(handled);
        Assert.True(shell.IsHomeSection);
        Assert.True(view.HomeArea!.IsVisible);
        Assert.False(view.AiSetupArea!.IsVisible);
    }

    [Fact]
    public async Task Начать_Партию_Применяет_Настройки_И_Открывает_Доску()
    {
        var (view, shell) = Start();
        AppSettings? saved = null;
        view.SaveSettings = settings =>
        {
            saved = settings;
            return Result.Ok();
        };
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);
        view.AiSetupArea!.ViewModel.BoardSize = BoardSize.Size13;
        view.AiSetupArea.ViewModel.Komi = 6.5;
        view.AiSetupArea.ViewModel.ScoringRule = ScoringRule.Chinese;

        Click(view.AiSetupArea.FindControl<Button>("StartButton")!);
        await view.AiSetupStartTask;
        Dispatcher.UIThread.RunJobs();

        Assert.True(shell.IsGameSection);
        Assert.True(view.GameArea!.IsVisible);
        Assert.False(view.AiSetupArea.IsVisible);
        Assert.Equal(13, shell.Game.Settings.BoardSize);
        Assert.Equal(6.5, shell.Game.Settings.Komi);
        Assert.Equal(nameof(ScoringRule.Chinese), shell.Game.Settings.ScoringRule);
        Assert.NotNull(saved);
        Assert.Equal(13, saved!.BoardSize);
    }

    [Fact]
    public async Task Старт_Применяет_Настройки_И_Сохраняет_Их_До_Показа_Доски()
    {
        var (view, shell) = Start();
        var savedCount = 0;
        view.SaveSettings = _ =>
        {
            savedCount++;
            return Result.Ok();
        };
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);
        view.AiSetupArea!.ViewModel.BoardSize = BoardSize.Size13;

        Click(view.AiSetupArea.FindControl<Button>("StartButton")!);
        await view.AiSetupStartTask;

        Assert.False(shell.IsGameSection, "доска показана до завершения применения настроек");
        Assert.False(view.GameArea!.IsVisible);
        Assert.Equal(13, shell.Game.Settings.BoardSize);
        Assert.Equal(BoardSize.Size13, shell.Game.Board.Size);
        Assert.Equal(1, savedCount);

        Dispatcher.UIThread.RunJobs();

        Assert.True(shell.IsGameSection);
        Assert.True(view.GameArea.IsVisible);
    }

    [Fact]
    public async Task Назад_Во_Время_Применения_Настроек_Не_Сохраняет_Их_И_Не_Открывает_Доску()
    {
        var (view, shell) = Start();
        var savedCount = 0;
        view.SaveSettings = _ =>
        {
            savedCount++;
            return Result.Ok();
        };
        var applyStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseApply = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        view.ApplySettings = _ =>
        {
            applyStarted.TrySetResult();
            return releaseApply.Task;
        };
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);
        Click(view.AiSetupArea!.FindControl<Button>("StartButton")!);
        await applyStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(view.HandleBack());
        Assert.True(shell.IsHomeSection);

        releaseApply.TrySetResult();
        await view.AiSetupStartTask.WaitAsync(TimeSpan.FromSeconds(5));
        Dispatcher.UIThread.RunJobs();

        Assert.False(shell.IsGameSection);
        Assert.False(view.GameArea!.IsVisible);
        Assert.Equal(0, savedCount);
    }

    [Fact]
    public async Task Повторное_Нажатие_Начать_Партию_Не_Запускает_Второй_Старт()
    {
        var (view, shell) = Start();
        var savedCount = 0;
        view.SaveSettings = _ =>
        {
            savedCount++;
            return Result.Ok();
        };
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);
        var start = view.AiSetupArea!.FindControl<Button>("StartButton")!;

        Click(start);
        Click(start);
        await view.AiSetupStartTask;

        Assert.Equal(1, savedCount);
        Assert.False(shell.IsGameSection);

        Dispatcher.UIThread.RunJobs();

        Assert.True(shell.IsGameSection);
    }

    [Fact]
    public async Task Повторный_Вход_Показывает_Применённые_Настройки()
    {
        var (view, shell) = Start();
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);
        var setup = view.AiSetupArea!;
        setup.ViewModel.BoardSize = BoardSize.Size13;
        setup.ViewModel.Level = DifficultyLevel.Kyu8;
        setup.ViewModel.Komi = 6.5;
        setup.ViewModel.ScoringRule = ScoringRule.Chinese;

        Click(setup.FindControl<Button>("StartButton")!);
        await view.AiSetupStartTask;
        Dispatcher.UIThread.RunJobs();
        Assert.True(shell.IsGameSection);

        shell.ShowHome();
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);

        Assert.Equal(BoardSize.Size13, setup.ViewModel.BoardSize);
        Assert.Equal(DifficultyLevel.Kyu8, setup.ViewModel.Level);
        Assert.Equal(6.5, setup.ViewModel.Komi);
        Assert.Equal(ScoringRule.Chinese, setup.ViewModel.ScoringRule);
        Assert.Equal("Предпросмотр · 13×13", setup.FindControl<TextBlock>("PreviewCaption")!.Text);
    }

    [Fact]
    public async Task Случайный_Цвет_С_Экрана_Сохраняется_Выбором_И_Разыгрывается_При_Старте()
    {
        var seed = TestViewModel.Seed;
        var expected = new Random(seed).Next(2) == 0 ? StoneColor.Black : StoneColor.White;
        var (view, shell) = Start();
        AppSettings? saved = null;
        view.SaveSettings = settings =>
        {
            saved = settings;
            return Result.Ok();
        };
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);
        var setup = view.AiSetupArea!;
        Click(setup.FindControl<Button>("RandomColorButton")!);

        Click(setup.FindControl<Button>("StartButton")!);
        await view.AiSetupStartTask;
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(saved);
        Assert.True(saved!.IsRandomPlayerColor);
        Assert.Equal(AppSettings.RandomPlayerColor, saved.PlayerColor);
        Assert.True(shell.Game.IsGameStarted);
        Assert.Equal(StoneColorLabels.Label(expected), shell.Game.PlayerColor);
        Assert.True(shell.Game.Settings.IsRandomPlayerColor);
    }

    [Fact]
    public void Разметка_Экрана_Без_Дублей_Заголовка_Значений_И_Кнопки_Назад()
    {
        var markup = Markup;

        Assert.Contains("x:Name=\"AiSetupBackButton\"", markup, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"AiSetupTitle\"", markup, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"StartButton\"", markup, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"KomiValueText\"", markup, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"LevelWheel\"", markup, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"LevelHintText\"", markup, StringComparison.Ordinal);
        foreach (var removed in new[]
        {
            "x:Name=\"BackButton\"",
            "x:Name=\"TitleText\"",
            "x:Name=\"EyebrowText\"",
            "x:Name=\"SizeValueText\"",
            "x:Name=\"LevelValueText\"",
            "x:Name=\"ColorValueText\"",
            "x:Name=\"KomiValueLabel\"",
            "x:Name=\"ScoringValueText\"",
            "x:Name=\"LevelSegments\"",
            "x:Name=\"Level10Button\"",
            "x:Name=\"Level5Button\"",
            "x:Name=\"Level1Button\"",
            "x:Name=\"LevelDan1Button\""
        })
        {
            Assert.DoesNotContain(removed, markup, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Разметка_Содержит_Одно_Колесо_И_Не_Дублирует_Строки_Уровней()
    {
        var markup = Markup;

        Assert.Equal(1, markup.Split("controls:WheelPicker", StringSplitOptions.None).Length - 1);
        Assert.Contains("Items=\"{Binding LevelItems}\"", markup, StringComparison.Ordinal);
        Assert.Contains("SelectedIndex=\"{Binding SelectedLevelIndex, Mode=TwoWay}\"", markup, StringComparison.Ordinal);
        foreach (var label in new[] { "30 кю", "10 кю", "5 кю", "1 кю", "1 дан", "5 дан" })
        {
            Assert.DoesNotContain($"Content=\"{label}\"", markup, StringComparison.Ordinal);
            Assert.DoesNotContain($"Text=\"{label}\"", markup, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Смена_Темы_Оболочки_Красит_Предпросмотр_Настройки()
    {
        // Выбор темы живёт только в общем меню: экран настройки лишь следует за оболочкой,
        // перекрашивая предпросмотр доски материалом выбранного скина.
        var (view, shell) = Start();
        view.SaveTheme = _ => Result.Ok();
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);
        var setup = view.AiSetupArea!;
        Assert.Null(setup.FindControl<Button>("SkinObsidianButton"));

        shell.SelectTheme(ThemeChoice.Dark);

        Assert.True(shell.IsDarkTheme);
        Assert.Equal(BoardMaterial.Obsidian, setup.FindControl<BoardControl>("PreviewBoard")!.Material);
    }

    /// <summary>Создаёт экран настройки с моделью на настройках по умолчанию.</summary>
    /// <returns>Вид экрана настройки партии.</returns>
    private static AiSetupView CreateView() =>
        new(new AiSetupViewModel(Settings(), new Random(TestViewModel.Seed), _ => true));

    /// <summary>Текст центральной выбранной строки колеса уровня.</summary>
    /// <param name="wheel">Колесо уровня.</param>
    /// <returns>Подпись выбранной строки.</returns>
    private static string SelectedWheelText(WheelPicker wheel)
    {
        var selected = wheel.GetVisualDescendants()
            .OfType<Border>()
            .Single(row => row.Classes.Contains("wheel-row") && row.Classes.Contains("selected"));

        return selected.GetVisualDescendants().OfType<TextBlock>().Single().Text ?? string.Empty;
    }

    /// <summary>Собирает экран и раскладывает его в заданную ширину.</summary>
    /// <param name="width">Ширина экрана.</param>
    /// <returns>Разложенный вид.</returns>
    /// <remarks>
    /// Окно в тестах не открывается: раскладка выбирается по ширине вида, поэтому размер
    /// задаётся измерением и укладкой вручную — так же, как это делает окно.
    /// </remarks>
    private static AiSetupView Layout(double width)
    {
        var height = width < 600 ? PhoneHeight : WindowHeight;
        var view = CreateView();

        view.ApplyLayout(width);
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));

        return view;
    }

    /// <summary>Собирает оболочку для проверок навигации без окна.</summary>
    /// <returns>Вид оболочки и её модель.</returns>
    private static (ShellView View, ShellViewModel Shell) Start()
    {
        var settings = Settings();
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));
        var view = new ShellView(shell);
        view.SaveSettings = _ => Result.Ok();

        return (view, shell);
    }

    /// <summary>Настройки партии для проверок: 9×9, 10 кю, чёрные, коми 5.5, японская система.</summary>
    /// <returns>Настройки партии.</returns>
    private static AppSettings Settings() =>
        AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu10, StoneColor.Black, Komi.For9x9);

    /// <summary>Видимая подпись кнопки: строка содержимого или текст вложенных надписей.</summary>
    /// <param name="button">Кнопка разметки.</param>
    /// <returns>Текст подписи.</returns>
    private static string ButtonText(Button button) =>
        button.Content as string
        ?? string.Join(" ", button.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text));

    /// <summary>Разметка экрана из каталога тестов — тот же файл, что уезжает в приложение.</summary>
    private static string Markup
    {
        get
        {
            var directory = Path.GetDirectoryName(typeof(AiSetupViewTests).Assembly.Location)!;

            return File.ReadAllText(Path.Combine(directory, "Views", "AiSetupView.axaml"));
        }
    }

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}

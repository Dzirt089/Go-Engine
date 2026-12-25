using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Styling;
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
    public void Экран_Показывает_Надзаголовок_И_Заголовок_Карточки()
    {
        var view = CreateView();

        Assert.Equal("НАСТРОЙКА ПАРТИИ", view.FindControl<TextBlock>("EyebrowText")!.Text);
        Assert.Equal("Партия с ИИ", view.FindControl<TextBlock>("TitleText")!.Text);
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

    [Theory]
    [InlineData("SkinCedarButton", "Тёплый кедр")]
    [InlineData("SkinObsidianButton", "Обсидиан и нефрит")]
    public void Кнопка_Скина_Озвучена_Для_Экранного_Диктора(string buttonName, string expectedName)
    {
        var view = CreateView();
        var button = view.FindControl<Button>(buttonName);

        Assert.NotNull(button);
        Assert.Equal(expectedName, AutomationProperties.GetName(button!));
    }

    [Fact]
    public void Клик_По_Кедру_Просит_Светлую_Тему()
    {
        var view = CreateView();
        ThemeChoice? reported = null;
        view.ThemeRequested += (_, choice) => reported = choice;

        Click(view.FindControl<Button>("SkinCedarButton")!);

        Assert.Equal(ThemeChoice.Light, reported);
    }

    [Fact]
    public void Клик_По_Обсидиану_Просит_Тёмную_Тему()
    {
        var view = CreateView();
        ThemeChoice? reported = null;
        view.ThemeRequested += (_, choice) => reported = choice;

        Click(view.FindControl<Button>("SkinObsidianButton")!);

        Assert.Equal(ThemeChoice.Dark, reported);
    }

    [Fact]
    public void Светлая_Тема_Отмечает_Кедр_И_Красит_Предпросмотр_Кедром()
    {
        var view = CreateView();

        view.SetTheme(ThemeChoice.Light);

        Assert.Contains("active", view.FindControl<Button>("SkinCedarButton")!.Classes);
        Assert.DoesNotContain("active", view.FindControl<Button>("SkinObsidianButton")!.Classes);
        Assert.Equal(BoardMaterial.Cedar, view.FindControl<BoardControl>("PreviewBoard")!.Material);
    }

    [Fact]
    public void Тёмная_Тема_Отмечает_Обсидиан_И_Красит_Предпросмотр_Обсидианом()
    {
        var view = CreateView();

        view.SetTheme(ThemeChoice.Dark);

        Assert.DoesNotContain("active", view.FindControl<Button>("SkinCedarButton")!.Classes);
        Assert.Contains("active", view.FindControl<Button>("SkinObsidianButton")!.Classes);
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
        Assert.Equal("10 кю", view.FindControl<Button>("Level10Button")!.Content);
        Assert.Equal("5 кю", view.FindControl<Button>("Level5Button")!.Content);
        Assert.Equal("1 кю", view.FindControl<Button>("Level1Button")!.Content);
        Assert.Equal("1 дан", view.FindControl<Button>("LevelDan1Button")!.Content);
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
    public void На_Экране_Есть_Кнопки_Назад_И_Начать_Партию()
    {
        var view = CreateView();

        Assert.Equal("Назад", view.FindControl<Button>("BackButton")!.Content);
        Assert.Equal("Начать партию", view.FindControl<Button>("StartButton")!.Content);
    }

    [Fact]
    public void Клик_По_Размеру_Меняет_Модель()
    {
        var view = CreateView();

        Click(view.FindControl<Button>("Size13Button")!);

        Assert.Equal(BoardSize.Size13, view.ViewModel.BoardSize);
    }

    [Fact]
    public void Клик_По_Уровню_Меняет_Модель()
    {
        var view = CreateView();

        Click(view.FindControl<Button>("Level5Button")!);

        Assert.Equal(DifficultyLevel.Kyu5, view.ViewModel.Level);
    }

    [Fact]
    public void Клик_По_Уровню_Показывает_Его_Подсказку()
    {
        var view = CreateView();

        Click(view.FindControl<Button>("Level5Button")!);

        Assert.Equal("Ровный соперник для практики", view.FindControl<TextBlock>("LevelHintText")!.Text);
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
    public void Назад_Поднимает_Событие()
    {
        var view = CreateView();
        var raised = 0;
        view.BackRequested += (_, _) => raised++;

        Click(view.FindControl<Button>("BackButton")!);

        Assert.Equal(1, raised);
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
    public void На_Телефоне_Шапка_Заголовок_И_Сегменты_Компактные()
    {
        var view = Layout(PhoneWidth);

        Assert.Contains("compact", view.FindControl<Border>("AiSetupHeader")!.Classes);
        Assert.Contains("compact", view.FindControl<TextBlock>("TitleText")!.Classes);
        Assert.Contains("compact", view.FindControl<Border>("SizeSegments")!.Classes);
    }

    [Fact]
    public void На_Рабочем_Столе_Компактных_Классов_Нет()
    {
        var view = Layout(WindowWidth);

        Assert.DoesNotContain("compact", view.FindControl<Border>("AiSetupHeader")!.Classes);
        Assert.DoesNotContain("compact", view.FindControl<TextBlock>("TitleText")!.Classes);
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

        Click(view.AiSetupArea!.FindControl<Button>("BackButton")!);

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
    public void Начать_Партию_Применяет_Настройки_И_Открывает_Доску()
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
    public void Случайный_Цвет_С_Экрана_Применяется_К_Партии()
    {
        var seed = TestViewModel.Seed;
        var expected = new Random(seed).Next(2) == 0 ? StoneColor.Black : StoneColor.White;
        var (view, _) = Start();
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

        Assert.NotNull(saved);
        Assert.Equal(expected.Name, saved!.PlayerColor);
    }

    [Fact]
    public void Кнопка_Обсидиана_На_Экране_Настройки_Меняет_Тему_И_Красит_Предпросмотр()
    {
        var (view, shell) = Start();
        view.SaveTheme = _ => Result.Ok();
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);
        var setup = view.AiSetupArea!;

        Click(setup.FindControl<Button>("SkinObsidianButton")!);

        Assert.True(shell.IsDarkTheme);
        Assert.Contains("active", setup.FindControl<Button>("SkinObsidianButton")!.Classes);
        Assert.Equal(BoardMaterial.Obsidian, setup.FindControl<BoardControl>("PreviewBoard")!.Material);
    }

    [Fact]
    public void Кнопка_Кедра_На_Экране_Настройки_Возвращает_Светлую_Тему()
    {
        var (view, shell) = Start();
        view.SaveTheme = _ => Result.Ok();
        shell.SelectTheme(ThemeChoice.Dark);
        Click(view.HomeArea!.FindControl<Button>("AiCard")!);
        var setup = view.AiSetupArea!;

        Click(setup.FindControl<Button>("SkinCedarButton")!);

        Assert.True(shell.IsLightTheme);
        Assert.Equal(BoardMaterial.Cedar, setup.FindControl<BoardControl>("PreviewBoard")!.Material);
    }

    /// <summary>Создаёт экран настройки с моделью на настройках по умолчанию.</summary>
    /// <returns>Вид экрана настройки партии.</returns>
    private static AiSetupView CreateView() =>
        new(new AiSetupViewModel(Settings(), new Random(TestViewModel.Seed)));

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

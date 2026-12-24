using Avalonia.Controls;
using Avalonia.Interactivity;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты экрана настройки партии с ИИ и перехода к нему с главного экрана.</summary>
/// <remarks>
/// Вид без окна: проверяются подписи, наличие контролов выбора, реакция кликов на модель
/// и навигация оболочки — карточка «Партия с ИИ» ведёт на экран настройки, «Назад» возвращает
/// на главный, «Начать партию» применяет выбор и открывает доску.
/// </remarks>
public sealed class AiSetupViewTests
{
    [Fact]
    public void Экран_Показывает_Заголовок_И_Подпись()
    {
        var view = CreateView();

        Assert.Equal("Настройка партии", view.FindControl<TextBlock>("EyebrowText")!.Text);
        Assert.Equal("Партия с ИИ", view.FindControl<TextBlock>("TitleText")!.Text);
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
        Assert.Equal("Чёрные", view.FindControl<Button>("BlackButton")!.Content);
        Assert.Equal("Белые", view.FindControl<Button>("WhiteButton")!.Content);
        Assert.NotNull(view.FindControl<Button>("KomiDecreaseButton"));
        Assert.NotNull(view.FindControl<Button>("KomiIncreaseButton"));
        Assert.Equal("Японская", view.FindControl<Button>("JapaneseButton")!.Content);
        Assert.Equal("Китайская", view.FindControl<Button>("ChineseButton")!.Content);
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
    public void Клик_По_Цвету_Меняет_Модель()
    {
        var view = CreateView();

        Click(view.FindControl<Button>("WhiteButton")!);

        Assert.Equal(StoneColor.White, view.ViewModel.PlayerColor);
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
    }

    [Fact]
    public void Карточка_Партии_С_ИИ_Открывает_Экран_Настройки()
    {
        var (view, shell) = Start();

        Click(view.HomeArea!.FindControl<Button>("GameCard")!);

        Assert.True(shell.IsAiSetupSection);
        Assert.True(view.AiSetupArea!.IsVisible);
        Assert.False(view.HomeArea!.IsVisible);
        Assert.False(view.GameArea!.IsVisible);
    }

    [Fact]
    public void Назад_С_Экрана_Настройки_Возвращает_На_Главный()
    {
        var (view, shell) = Start();
        Click(view.HomeArea!.FindControl<Button>("GameCard")!);

        Click(view.AiSetupArea!.FindControl<Button>("BackButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.True(view.HomeArea!.IsVisible);
        Assert.False(view.AiSetupArea!.IsVisible);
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
        Click(view.HomeArea!.FindControl<Button>("GameCard")!);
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

    /// <summary>Создаёт экран настройки с моделью на настройках по умолчанию.</summary>
    /// <returns>Вид экрана настройки партии.</returns>
    private static AiSetupView CreateView() => new(new AiSetupViewModel(Settings()));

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

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}

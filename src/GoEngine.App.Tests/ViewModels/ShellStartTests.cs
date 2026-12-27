using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Skia;
using Avalonia.Threading;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoEngine.Multiplayer;

namespace GoEngine.App.Tests;

/// <summary>Тесты стартового состояния приложения и переходов между экранами оболочки.</summary>
/// <remarks>
/// <para>
/// Регрессия 2026-11-09: приложение запускалось прямо в партию, и ребёнок не понимал, что уже
/// играет с ИИ; «Партия с другом» была спрятана в меню. Теперь оболочка открывается на главном
/// экране — выборе режима крупными карточками (BadukPop, Go Quest и OGS делают так же), партия
/// сама не начинается, а часы стоят на нуле.
/// </para>
/// <para>
/// Экранов три: главный, партия с ИИ и обучение; задачи — третий подраздел обучения, а не
/// отдельный раздел. «Партия с другом» — сетевое лобби поверх содержимого.
/// </para>
/// <para>
/// Вид собирается без окна: библиотека <c>Avalonia.Headless</c> в проект не добавлена и новых
/// пакетов проект не заводит, а графическое окно в этой среде одно на машину (<c>AGENTS.md</c>,
/// п. 14). Раскладка выбирается по размеру вида, поэтому вид измеряется и укладывается вручную —
/// так же, как это делает окно. Проверяются состояние вида и разметки, а не пиксели.
/// </para>
/// </remarks>
public sealed class ShellStartTests
{
    /// <summary>Размер телефона: узкая раскладка из живой приёмки.</summary>
    private const double PhoneWidth = 380;
    private const double PhoneHeight = 780;

    /// <summary>Размер настольного окна: ширина окна партии по умолчанию (<c>MainWindow</c>).</summary>
    private const double WindowWidth = 920;
    private const double WindowHeight = 720;

    /// <summary>Готовит платформу Skia один раз на всю тестовую сборку, до первого теста.</summary>
    /// <remarks>
    /// <para>
    /// Значки карточек и навигации — фигуры <c>Path</c>: их геометрия создаётся платформенным
    /// рендерером, и без него оболочка не собирается вовсе («Unable to locate
    /// IPlatformRenderInterface»). Skia уже подключена к приложению (<c>Avalonia.Skia</c>),
    /// поэтому новых пакетов не нужно, а окно и пиксели проверке по-прежнему не требуются:
    /// <c>Avalonia.Headless</c> в проект не добавляется.
    /// </para>
    /// <para>
    /// Инициализация вынесена в <see cref="ModuleInitializerAttribute"/>, а не в тело теста:
    /// xUnit гоняет классы параллельно, и инициализация «по первому обращению» попадала в момент,
    /// когда другой класс грузил свою разметку, — прогон становился плавающим (нашёл ui:
    /// <c>BoardViewTests</c> падал NRE после загрузки вида, повторный прогон был зелёным).
    /// Так к первому тесту платформа уже готова и гонки нет.
    /// </para>
    /// </remarks>
    [ModuleInitializer]
    internal static void InitializeSkia() => SkiaPlatform.Initialize();

    // --- Главный экран ---------------------------------------------------------------

    [Fact]
    public void На_Телефоне_При_Запуске_Показан_Главный_Экран()
    {
        var (view, shell) = Start();
        OnPhone(view);

        Assert.True(shell.IsHomeSection);
        Assert.True(view.HomeArea!.IsVisible);
        Assert.False(view.GameArea!.IsVisible);
    }

    [Fact]
    public void В_Настольном_Окне_При_Запуске_Показан_Главный_Экран()
    {
        var (view, shell) = Start();
        InWindow(view);

        Assert.True(shell.IsHomeSection);
        Assert.True(view.HomeArea!.IsVisible);
    }

    [Fact]
    public void В_Настольном_Окне_Нет_Дублирующих_Полос_Навигации()
    {
        // Навигация — только карточками главного экрана и стрелками «Назад»: верхняя строка
        // режимов и нижняя навигация удалены, а не просто скрыты.
        var (view, _) = Start();
        InWindow(view);

        Assert.Null(view.FindControl<Border>("DesktopBar"));
        Assert.Null(view.FindControl<Border>("MobileNav"));
        Assert.Null(view.FindControl<ToggleButton>("GameModeButton"));
        Assert.Null(view.FindControl<ToggleButton>("NetworkModeButton"));
        Assert.Null(view.FindControl<ToggleButton>("LessonModeButton"));
        Assert.Null(view.FindControl<Button>("NavGameButton"));
        Assert.Null(view.FindControl<Button>("NavNetworkButton"));
        Assert.Null(view.FindControl<Button>("NavLessonButton"));
        Assert.Null(view.FindControl<Button>("NavMenuButton"));
    }

    [Fact]
    public async Task На_Доске_Нет_Дублирующей_Навигации()
    {
        var (view, _) = Start();
        InWindow(view);

        Click(view.HomeArea!.FindControl<Button>("AiCard")!);
        await StartGameAsync(view);

        Assert.True(view.GameArea!.IsVisible);
        Assert.Null(view.FindControl<Border>("DesktopBar"));
        Assert.Null(view.FindControl<Border>("MobileNav"));
    }

    [Fact]
    public void В_Обучении_Шапка_Обучения_Видна_Без_Переключателя_Скина()
    {
        var (view, _) = Start();
        InWindow(view);

        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Assert.Null(view.FindControl<Border>("DesktopBar"));
        Assert.True(view.FindControl<Border>("StudyHeader")!.IsVisible);
        Assert.True(view.FindControl<Button>("StudyBackButton")!.IsVisible);
        Assert.True(view.FindControl<Button>("GlossaryButton")!.IsVisible);
        Assert.Equal("Словарь терминов", view.FindControl<Button>("GlossaryButton")!.Content);
        Assert.Null(view.FindControl<Button>("StudyThemeCedarButton"));
        Assert.Null(view.FindControl<Button>("StudyThemeObsidianButton"));
    }

    [Fact]
    public void Возврат_На_Главную_Стрелкой_Скрывает_Шапку_Обучения()
    {
        var (view, shell) = Start();
        InWindow(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Click(view.FindControl<Button>("StudyBackButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.False(view.FindControl<Border>("StudyHeader")!.IsVisible);
        Assert.True(view.HomeArea!.IsVisible);
    }

    [Fact]
    public void На_Телефоне_Нет_Нижней_Навигации()
    {
        var (view, _) = Start();
        OnPhone(view);

        Assert.Null(view.FindControl<Border>("DesktopBar"));
        Assert.Null(view.FindControl<Border>("MobileNav"));
        Assert.Null(view.FindControl<Button>("NavGameButton"));
        Assert.Null(view.FindControl<Button>("NavNetworkButton"));
        Assert.Null(view.FindControl<Button>("NavLessonButton"));
        Assert.Null(view.FindControl<Button>("NavMenuButton"));
    }

    [Fact]
    public void Главный_Экран_Показывает_Четыре_Карточки()
    {
        // Единственный хаб: «Партия с ИИ», «Партия с другом», «Обучение» и «Меню».
        var (view, _) = Start();
        OnPhone(view);

        Assert.NotNull(view.HomeArea!.FindControl<Button>("AiCard"));
        Assert.NotNull(view.HomeArea!.FindControl<Button>("NetworkCard"));
        Assert.NotNull(view.HomeArea!.FindControl<Button>("LessonCard"));
        Assert.NotNull(view.HomeArea!.FindControl<Button>("MenuCard"));
        Assert.Null(view.HomeArea!.FindControl<Button>("ProblemCard"));
        Assert.Null(view.HomeArea!.FindControl<Button>("SkinCedarButton"));
        Assert.Null(view.HomeArea!.FindControl<Button>("SkinObsidianButton"));
    }

    [Fact]
    public void Главный_Экран_Не_Начинает_Партию()
    {
        // Партия стартует только первым ходом игрока после явного выбора режима.
        var (view, shell) = Start();
        OnPhone(view);

        Assert.False(shell.Game.IsGameStarted);
        Assert.Equal("00:00", shell.Game.ClockDisplay);
        Assert.True(shell.Game.IsFirstMove);
    }

    [Fact]
    public void На_Телефоне_Карточки_В_Один_Столбец()
    {
        var (view, _) = Start();
        OnPhone(view);

        Assert.True(view.HomeArea!.IsCompactLayout);
        Assert.Equal(PhoneWidth - 40, view.HomeArea.FindControl<StackPanel>("HomeContent")!.Width);
    }

    [Fact]
    public void В_Настольном_Окне_Карточки_В_Два_Столбца()
    {
        var (view, _) = Start();
        InWindow(view);

        Assert.False(view.HomeArea!.IsCompactLayout);
        Assert.Equal(640, view.HomeArea.FindControl<StackPanel>("HomeContent")!.Width);
    }

    [Fact]
    public async Task Карточка_Партии_С_ИИ_Открывает_Экран_Настройки_И_Доску()
    {
        var (view, shell) = Start();
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("AiCard")!);

        Assert.True(shell.IsAiSetupSection);
        Assert.True(view.AiSetupArea!.IsVisible);
        Assert.False(view.HomeArea!.IsVisible);
        Assert.False(view.GameArea!.IsVisible);

        await StartGameAsync(view);

        Assert.True(shell.IsGameSection);
        Assert.True(view.GameArea!.IsVisible);
        Assert.False(view.AiSetupArea.IsVisible);
    }

    [Fact]
    public void Карточка_Партии_С_ИИ_Не_Начинает_Партию()
    {
        var (view, shell) = Start();
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("AiCard")!);

        Assert.False(shell.Game.IsGameStarted);
        Assert.Equal("00:00", shell.Game.ClockDisplay);
    }

    [Fact]
    public void Переход_В_Партию_Не_Открывает_Шторку_Меню()
    {
        // Главный экран заменил стартовую шторку меню партии: действия партии — за кнопкой «Меню партии».
        var (view, _) = Start();
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("AiCard")!);

        Assert.False(MenuOverlay(view).IsVisible);
    }

    [Fact]
    public void Карточка_Обучения_Открывает_Обучение()
    {
        var (view, shell) = Start();
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Assert.True(shell.IsLessonSection);
        Assert.True(view.LessonArea!.IsVisible);
        Assert.True(view.FindControl<Border>("StudyHeader")!.IsVisible);
    }

    [Fact]
    public void Карточка_Партии_С_Другом_Поднимает_Событие()
    {
        // Сетевое лобби поднимает сама оболочка: у карточки проверяется событие, без сети.
        var home = new HomeView();
        var requested = false;
        home.NetworkRequested += (_, _) => requested = true;

        Click(home.FindControl<Button>("NetworkCard")!);

        Assert.True(requested);
    }

    [Fact]
    public void Строка_Меню_На_Главном_Экране_Открывает_Общее_Меню()
    {
        var (view, shell) = Start();
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("MenuCard")!);

        Assert.True(shell.IsMenuSection);
        Assert.True(view.MenuArea!.IsVisible);
    }

    [Fact]
    public void Выбор_Темы_В_Меню_Меняет_Тему_Оболочки_И_Сохраняется()
    {
        var (view, shell) = Start();
        var saved = 0;
        view.SaveTheme = _ =>
        {
            saved++;
            return Result.Ok();
        };
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("MenuCard")!);
        Click(view.MenuArea!.FindControl<Button>("ThemeObsidianButton")!);

        Assert.True(shell.IsDarkTheme);
        Assert.Equal(1, saved);
        Assert.Null(view.HomeArea!.FindControl<Button>("SkinObsidianButton"));
        Assert.Null(view.MenuArea!.FindControl<Button>("SkinObsidianButton"));

        Click(view.MenuArea!.FindControl<Button>("ThemeCedarButton")!);

        Assert.True(shell.IsLightTheme);
        Assert.Equal(2, saved);
    }

    // --- Навигация -------------------------------------------------------------------

    [Fact]
    public async Task Карточка_Партии_С_ИИ_Открывает_Настройку_И_Доску()
    {
        var (view, shell) = Start();
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("AiCard")!);

        Assert.True(shell.IsAiSetupSection);
        await StartGameAsync(view);

        Assert.True(shell.IsGameSection);
        Assert.True(view.GameArea!.IsVisible);
    }

    [Fact]
    public void Карточка_Обучения_Открывает_Раздел_Уроков()
    {
        var (view, shell) = Start();
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Assert.True(shell.IsLessonSection);
    }

    [Fact]
    public void Раздел_Обучения_Показывает_Урок_А_Не_Партию()
    {
        var (view, _) = Start();
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Assert.False(view.GameArea!.IsVisible);
        Assert.True(view.LessonArea!.IsVisible);
    }

    [Fact]
    public void Карточка_Меню_Открывает_Раздел_Общего_Меню()
    {
        var (view, shell) = Start();
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("MenuCard")!);

        Assert.True(shell.IsMenuSection);
        Assert.True(view.MenuArea!.IsVisible);
    }

    [Fact]
    public void Стрелка_Назад_В_Меню_Возвращает_На_Главную()
    {
        var (view, shell) = Start();
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("MenuCard")!);
        Click(view.MenuArea!.FindControl<Button>("MenuBackButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.False(shell.IsMenuSection);
        Assert.True(view.HomeArea!.IsVisible);
    }

    // --- Обучение: три подраздела ----------------------------------------------------

    [Fact]
    public void В_Обучении_Сначала_Открыты_Уроки()
    {
        var (view, shell) = Start();
        OnPhone(view);

        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Assert.True(shell.IsLessonSection);
        Assert.True(shell.IsLessonsStudy);
        Assert.True(view.LessonArea!.IsVisible);
        Assert.False(view.ReviewArea!.IsVisible);
        Assert.False(view.ProblemArea!.IsVisible);
        Assert.True(view.FindControl<Border>("StudyHeader")!.IsVisible);
        Assert.Contains("selected", view.FindControl<Button>("LessonsTab")!.Classes);
        Assert.Equal("выбрано", AutomationProperties.GetItemStatus(view.FindControl<Button>("LessonsTab")!));
        Assert.DoesNotContain("selected", view.FindControl<Button>("ReviewsTab")!.Classes);
        Assert.Equal("не выбрано", AutomationProperties.GetItemStatus(view.FindControl<Button>("ReviewsTab")!));
    }

    [Fact]
    public void Переключатель_Обучения_Открывает_Партии()
    {
        // Практика после уроков: разбор партий живёт в том же разделе «Обучение»
        // (замечание пользователя 2026-10-09).
        var (view, shell) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Click(view.FindControl<Button>("ReviewsTab")!);

        Assert.True(shell.IsReviewsStudy);
        Assert.False(view.LessonArea!.IsVisible);
        Assert.True(view.ReviewArea!.IsVisible);
        Assert.Contains("selected", view.FindControl<Button>("ReviewsTab")!.Classes);
        Assert.DoesNotContain("selected", view.FindControl<Button>("LessonsTab")!.Classes);
    }

    [Fact]
    public void Переключатель_Обучения_Открывает_Задачи()
    {
        // Задачи — третий подраздел обучения, после уроков и партий (уточнение 2026-11-09).
        var (view, shell) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Click(view.FindControl<Button>("ProblemsTab")!);

        Assert.True(shell.IsProblemsStudy);
        Assert.True(view.ProblemArea!.IsVisible);
        Assert.False(view.LessonArea!.IsVisible);
        Assert.False(view.ReviewArea!.IsVisible);
        Assert.Contains("selected", view.FindControl<Button>("ProblemsTab")!.Classes);
    }

    [Fact]
    public void Переключатель_Обучения_Возвращает_Уроки()
    {
        var (view, shell) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);
        Click(view.FindControl<Button>("ReviewsTab")!);

        Click(view.FindControl<Button>("LessonsTab")!);

        Assert.True(shell.IsLessonsStudy);
        Assert.True(view.LessonArea!.IsVisible);
        Assert.False(view.ReviewArea!.IsVisible);
    }

    [Fact]
    public void Переключатель_Обучения_Скрыт_В_Других_Разделах()
    {
        var (view, _) = Start();
        OnPhone(view);

        Assert.False(view.FindControl<Border>("StudyHeader")!.IsVisible);
        Assert.False(view.ReviewArea!.IsVisible);
        Assert.False(view.ProblemArea!.IsVisible);
    }

    [Fact]
    public void Вкладки_Обучения_На_Телефоне_Растянуты_На_Всю_Ширину()
    {
        var (view, _) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);
        OnPhone(view);

        var tabs = view.FindControl<Border>("StudyTabs")!;
        var grid = tabs.Child as Grid;

        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, tabs.HorizontalAlignment);
        Assert.NotNull(grid);
        Assert.Equal(3, grid!.ColumnDefinitions.Count);
        Assert.All(grid.ColumnDefinitions, column => Assert.Equal(Avalonia.Controls.GridUnitType.Star, column.Width.GridUnitType));
        Assert.All(grid.Children.OfType<Button>(), button => Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, button.HorizontalAlignment));
    }

    [Fact]
    public void Вкладки_Обучения_На_Столе_Компактные_И_По_Центру()
    {
        var (view, _) = Start();
        InWindow(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);
        InWindow(view);

        var tabs = view.FindControl<Border>("StudyTabs")!;
        var grid = tabs.Child as Grid;

        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Center, tabs.HorizontalAlignment);
        Assert.NotNull(grid);
        Assert.Equal(3, grid!.ColumnDefinitions.Count);
        Assert.All(grid.ColumnDefinitions, column => Assert.Equal(Avalonia.Controls.GridUnitType.Auto, column.Width.GridUnitType));
    }

    [Fact]
    public void Кнопка_Назад_В_Шапке_Обучения_Возвращает_На_Главную()
    {
        var (view, shell) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Click(view.FindControl<Button>("StudyBackButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.True(view.HomeArea!.IsVisible);
        Assert.False(view.FindControl<Border>("StudyHeader")!.IsVisible);
    }

    [Fact]
    public void Кнопка_Словаря_Видна_В_Шапке_Обучения_На_Всех_Вкладках()
    {
        // Задача 2: словарь терминов вернулся в обучение и виден на всех трёх подразделах.
        var (view, shell) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);
        OnPhone(view);

        var glossary = view.FindControl<Button>("GlossaryButton")!;
        Assert.Equal("Словарь терминов", glossary.Content);

        foreach (var tab in new[] { "LessonsTab", "ReviewsTab", "ProblemsTab" })
        {
            Click(view.FindControl<Button>(tab)!);
            OnPhone(view);

            Assert.True(shell.IsLessonSection, $"{tab}: обучение закрылось");
            Assert.True(glossary.IsVisible, $"{tab}: кнопка словаря не видна");
            Assert.Contains("app-action", glossary.Classes);
        }
    }

    [Fact]
    public void Кнопка_Словаря_Открывает_Словарь_И_Назад_Возвращает_В_Обучение()
    {
        var (view, shell) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);
        Click(view.FindControl<Button>("ReviewsTab")!);
        OnPhone(view);

        Click(view.FindControl<Button>("GlossaryButton")!);

        Assert.True(view.IsGlossaryShown);

        Click(view.FindControl<Button>("GlossaryBackButton")!);

        Assert.False(view.IsGlossaryShown);
        Assert.True(shell.IsLessonSection);
        Assert.True(shell.IsReviewsStudy);
        Assert.True(view.ReviewArea!.IsVisible);
    }

    [Fact]
    public void Словарь_Терминов_Закрывается_Кнопкой_Назад()
    {
        var (view, _) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);
        Click(view.FindControl<Button>("GlossaryButton")!);

        Click(view.FindControl<Button>("GlossaryBackButton")!);

        Assert.False(view.IsGlossaryShown);
    }

    [Fact]
    public void Назад_Закрывает_Словарь_Терминов()
    {
        var (view, shell) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);
        Click(view.FindControl<Button>("GlossaryButton")!);

        view.HandleBack();

        Assert.False(view.IsGlossaryShown);
        Assert.True(shell.IsLessonSection);
    }

    [Fact]
    public void Словарь_Убирает_Содержимое_Раздела_Из_Кадра()
    {
        // Пока открыт полный экран, содержимое под ним не рисуется: на экране 120 Гц лишняя
        // работа видна как рывки прокрутки словаря (замечание пользователя 2026-10-07).
        var (view, _) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Click(view.FindControl<Button>("GlossaryButton")!);

        Assert.False(view.FindControl<Panel>("ModeContent")!.IsVisible);
    }

    [Fact]
    public void Закрытие_Словаря_Возвращает_Содержимое_В_Кадр()
    {
        var (view, _) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);
        Click(view.FindControl<Button>("GlossaryButton")!);

        Click(view.FindControl<Button>("GlossaryBackButton")!);

        Assert.True(view.FindControl<Panel>("ModeContent")!.IsVisible);
    }

    [Fact]
    public void Словарь_Терминов_Содержит_Термины()
    {
        var (view, _) = Start();
        OnPhone(view);

        Assert.NotEmpty(view.FindControl<GlossaryView>("GlossaryArea")!.ViewModel.Terms);
    }

    [Fact]
    public void Разбор_Партии_Прячется_Под_Полным_Экраном_Словаря()
    {
        var (view, _) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);
        Click(view.FindControl<Button>("ReviewsTab")!);
        Click(view.FindControl<Button>("GlossaryButton")!);

        Assert.True(view.IsGlossaryShown);
        Assert.False(view.FindControl<Panel>("ModeContent")!.IsVisible);
    }

    // --- Общее меню и «О программе» --------------------------------------------------

    [Fact]
    public void Экран_О_Программе_Скрыт_При_Запуске()
    {
        var (view, _) = Start();
        OnPhone(view);

        Assert.False(view.IsAboutShown);
    }

    [Fact]
    public void Экран_О_Программе_Открывается_Из_Общего_Меню()
    {
        var (view, _) = Start();
        OnPhone(view);

        Click(view.MenuArea!.FindControl<Button>("AboutRow")!);

        Assert.True(view.IsAboutShown);
    }

    [Fact]
    public void Экран_О_Программе_Закрывается_Кнопкой_Назад()
    {
        var (view, _) = Start();
        OnPhone(view);
        Click(view.MenuArea!.FindControl<Button>("AboutRow")!);

        view.HandleBack();

        Assert.False(view.IsAboutShown);
    }

    [Fact]
    public void Экран_О_Программе_Перекрывает_Содержимое_И_Рисуется_Поверх_Слоёв()
    {
        // Оверлей обязан перекрывать содержимое и приглашение обновления: порядок детей Grid
        // задаёт порядок отрисовки, а содержимое под ним не рисуется.
        var (view, _) = Start();
        OnPhone(view);
        var overlay = view.FindControl<Border>("AboutOverlay")!;
        var content = view.FindControl<Panel>("ModeContent")!;
        var root = Assert.IsType<Grid>(overlay.Parent);

        Assert.True(content.IsVisible);
        Click(view.MenuArea!.FindControl<Button>("AboutRow")!);

        Assert.True(view.IsAboutShown);
        Assert.False(content.IsVisible);
        Assert.True(
            root.Children.IndexOf(overlay) > root.Children.IndexOf(content),
            "AboutOverlay должен быть объявлен после содержимого и рисоваться поверх него");
        Assert.Null(view.FindControl<Border>("MobileNav"));

        view.HideAbout();
        Assert.True(content.IsVisible);
    }

    [Fact]
    public void Словарь_Открывается_Вложенным_Экраном_Без_Нижней_Навигации()
    {
        var (view, _) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);
        Click(view.FindControl<Button>("GlossaryButton")!);

        Assert.True(view.IsGlossaryShown);
        Assert.Null(view.FindControl<Border>("MobileNav"));
        Click(view.FindControl<Button>("GlossaryBackButton")!);
        Assert.False(view.IsGlossaryShown);
    }

    [Fact]
    public void Словарь_Терминов_Открывается_Из_Обучения()
    {
        var (view, _) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Click(view.FindControl<Button>("GlossaryButton")!);

        Assert.True(view.IsGlossaryShown);
    }

    [Fact]
    public void В_Общем_Меню_Нет_Строки_Словаря()
    {
        var (view, _) = Start();

        Assert.Null(view.MenuArea!.FindControl<Button>("GlossaryRow"));
    }

    [Fact]
    public void Закрытие_Меню_Открытого_С_Главной_Остаётся_На_Выборе_Режима()
    {
        // Меню — не режим: после его закрытия игрок остаётся там, где был (D-075).
        var (view, shell) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("MenuCard")!);

        view.HandleBack();

        Assert.True(shell.IsHomeSection);
        Assert.False(shell.IsMenuSection);
        Assert.True(view.HomeArea!.IsVisible);
    }

    [Fact]
    public void Кнопка_Назад_В_Меню_Всегда_Ведёт_На_Главную_Из_Партии()
    {
        // «←» в шапке меню — явный путь на главную, а не возврат в предыдущий раздел.
        var (view, shell) = Start();
        OnPhone(view);
        shell.ShowGame();
        shell.ShowMenu();

        Click(view.MenuArea!.FindControl<Button>("MenuBackButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.False(shell.IsMenuSection);
        Assert.False(shell.IsGameSection);
    }

    [Fact]
    public void Кнопка_Назад_В_Меню_Всегда_Ведёт_На_Главную_Из_Обучения()
    {
        var (view, shell) = Start();
        OnPhone(view);
        shell.ShowLessons();
        shell.ShowMenu();

        Click(view.MenuArea!.FindControl<Button>("MenuBackButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.False(shell.IsMenuSection);
        Assert.False(shell.IsLessonSection);
    }

    [Fact]
    public void Системная_Назад_Из_Общего_Меню_Возвращает_На_Главную()
    {
        // Меню открывается карточкой главного экрана: закрытие меню возвращает к карточкам.
        var (view, shell) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("MenuCard")!);

        view.HandleBack();

        Assert.True(shell.IsHomeSection);
        Assert.False(shell.IsMenuSection);
        Assert.True(view.HomeArea!.IsVisible);
    }

    [Fact]
    public void Ошибка_Сохранения_Темы_Показывается_В_Меню()
    {
        // G1#2: выбор темы применялся, а отказ записи файла терялся молча — после перезапуска
        // игрок не понимал, почему тема снова прежняя.
        var (view, shell) = Start();
        OnPhone(view);
        view.SaveTheme = _ => Result.Fail("Не удалось сохранить оформление: нет доступа к файлу");

        shell.SelectTheme(ThemeChoice.Dark);

        var error = view.MenuArea!.FindControl<TextBlock>("ThemeErrorText");
        Assert.NotNull(error);
        Assert.True(error!.IsVisible, "ошибка сохранения темы не показана");
        Assert.Contains("Не удалось сохранить оформление", error.Text ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Подтверждение_Выхода_Скрыто_При_Запуске()
    {
        var (view, _) = Start();
        OnPhone(view);

        Assert.False(view.IsExitConfirmShown);
    }

    [Fact]
    public void Выход_Из_Меню_Спрашивает_Подтверждение()
    {
        // Выход закрывает программу: случайное нажатие не должно уносить несохранённую партию.
        var (view, _) = Start();
        OnPhone(view);

        Click(view.MenuArea!.FindControl<Button>("ExitRow")!);

        Assert.True(view.IsExitConfirmShown);
    }

    [Fact]
    public void Подтверждение_Выхода_Отменяется()
    {
        var (view, _) = Start();
        OnPhone(view);
        Click(view.MenuArea!.FindControl<Button>("ExitRow")!);

        Click(view.FindControl<Button>("ExitCancelButton")!);

        Assert.False(view.IsExitConfirmShown);
    }

    [Fact]
    public void Подтверждение_Выхода_Оформлено_Модальной_Карточкой()
    {
        // Макет confirm: карточка 400, «Продолжить»-стиль основной кнопки и опасная без заливки.
        var (view, _) = Start();
        OnPhone(view);
        Click(view.MenuArea!.FindControl<Button>("ExitRow")!);

        var dialog = view.FindControl<Border>("ExitDialog")!;
        var title = view.FindControl<TextBlock>("ExitTitle")!;
        var text = view.FindControl<TextBlock>("ExitText")!;
        var stay = view.FindControl<Button>("ExitCancelButton")!;
        var exit = view.FindControl<Button>("ExitConfirmButton")!;

        Assert.Contains("app-modal-card", dialog.Classes);
        Assert.Equal(400, dialog.MaxWidth);
        Assert.DoesNotContain("app-banner", dialog.Classes);
        Assert.DoesNotContain("app-overlay-card", dialog.Classes);
        Assert.Equal("Выйти из игры?", title.Text);
        Assert.Equal("Несохранённая партия будет потеряна.", text.Text);
        Assert.Equal("Остаться", stay.Content);
        Assert.Contains("app-primary", stay.Classes);
        Assert.Equal("Выйти", exit.Content);
        Assert.Contains("danger", exit.Classes);
    }

    [Fact]
    public void Подтверждение_Выхода_Из_Сети_Оформлено_Модальной_Карточкой()
    {
        var (view, shell) = Start();
        OnPhone(view);
        _ = StartNetworkGame(shell);
        shell.ShowGame();
        view.HandleBack();

        var dialog = view.FindControl<Border>("NetworkLeaveDialog")!;
        var title = view.FindControl<TextBlock>("NetworkLeaveTitle")!;
        var text = view.FindControl<TextBlock>("NetworkLeaveText")!;
        var stay = view.FindControl<Button>("NetworkLeaveCancelButton")!;
        var exit = view.FindControl<Button>("NetworkLeaveConfirmButton")!;

        Assert.Contains("app-modal-card", dialog.Classes);
        Assert.Equal(400, dialog.MaxWidth);
        Assert.Equal("Выйти из сетевой игры?", title.Text);
        Assert.Equal("Друг увидит, что вы вышли, и партия прервётся.", text.Text);
        Assert.Equal("Остаться", stay.Content);
        Assert.Contains("app-primary", stay.Classes);
        Assert.Equal("Выйти", exit.Content);
        Assert.Contains("danger", exit.Classes);
    }

    [Fact]
    public void На_Телефоне_Подтверждения_Выхода_Становятся_Шторками()
    {
        var (view, _) = Start();
        OnPhone(view);
        view.ShowExitConfirm();
        view.ShowNetworkLeaveConfirm();

        foreach (var name in new[] { "ExitDialog", "NetworkLeaveDialog" })
        {
            var dialog = view.FindControl<Border>(name)!;

            Assert.Contains("bottom-sheet", dialog.Classes);
            Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, dialog.HorizontalAlignment);
            Assert.Equal(Avalonia.Layout.VerticalAlignment.Bottom, dialog.VerticalAlignment);
        }
    }

    [Fact]
    public void На_Столе_Подтверждения_Выхода_Остаются_Карточками_По_Центру()
    {
        var (view, _) = Start();
        InWindow(view);
        view.ShowExitConfirm();
        view.ShowNetworkLeaveConfirm();

        foreach (var name in new[] { "ExitDialog", "NetworkLeaveDialog" })
        {
            var dialog = view.FindControl<Border>(name)!;

            Assert.DoesNotContain("bottom-sheet", dialog.Classes);
            Assert.Equal(Avalonia.Layout.HorizontalAlignment.Center, dialog.HorizontalAlignment);
            Assert.Equal(Avalonia.Layout.VerticalAlignment.Center, dialog.VerticalAlignment);
        }
    }

    [Fact]
    public void Назад_Закрывает_Подтверждение_Выхода()
    {
        var (view, _) = Start();
        OnPhone(view);
        Click(view.MenuArea!.FindControl<Button>("ExitRow")!);

        view.HandleBack();

        Assert.False(view.IsExitConfirmShown);
    }

    // --- Системная кнопка «Назад» ----------------------------------------------------

    [Fact]
    public void Назад_Закрывает_Подтверждение_Отмены_Партии()
    {
        // Дефект 1 QA 2026-10-17: отмена партии спрашивает подтверждение, как и выход.
        // Системная «Назад» закрывает вопрос и оставляет партию, а не приложение.
        var (view, shell) = Start();
        OnPhone(view);
        shell.Game.StartGame();
        view.GameArea!.ShowAbortConfirm();

        view.HandleBack();

        Assert.False(view.GameArea!.IsAbortConfirmShown);
        Assert.True(shell.Game.IsGameStarted, "партия отменена по кнопке «Назад»");
    }

    [Fact]
    public void Назад_Закрывает_Подтверждение_Конца_Партии()
    {
        // «Назад» закрывает вопрос, а не заканчивает партию: так же, как у подтверждения отмены.
        var (view, shell) = Start();
        OnPhone(view);
        shell.Game.StartGame();
        view.GameArea!.ShowFinishConfirm();

        view.HandleBack();

        Assert.False(view.GameArea!.IsFinishConfirmShown);
        Assert.True(shell.Game.CanFinishGame, "партия закончена по кнопке «Назад»");
    }

    [Fact]
    public void Назад_Закрывает_Шторку_Меню_Партии()
    {
        var (view, _) = Start();
        OnPhone(view);
        view.GameArea!.ShowMenu();

        view.HandleBack();

        Assert.False(MenuOverlay(view).IsVisible);
    }

    [Fact]
    public void Назад_Закрывает_Подробности_Партии()
    {
        // Системная «Назад» закрывает окно подробностей, а не уводит из партии на главную.
        var (view, shell) = Start();
        OnPhone(view);
        shell.ShowGame();
        view.GameArea!.ShowDetails();

        var handled = view.HandleBack();

        Assert.True(handled);
        Assert.False(view.GameArea!.IsDetailsShown);
        Assert.True(shell.IsGameSection);
    }

    [Fact]
    public void Назад_Закрывает_Окно_Настроек_Партии()
    {
        // То же для окна настроек: «Назад» отменяет настройки и оставляет игрока в партии.
        var (view, shell) = Start();
        OnPhone(view);
        shell.ShowGame();
        view.GameArea!.ShowSettingsModal();

        var handled = view.HandleBack();

        Assert.True(handled);
        Assert.False(view.GameArea!.IsSettingsShown);
        Assert.True(shell.IsGameSection);
    }

    [Fact]
    public void Назад_Возвращает_Из_Общего_Меню_В_Текущий_Раздел()
    {
        // «Меню» режим не меняет: закрыв его, игрок возвращается на главный экран.
        var (view, shell) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("MenuCard")!);

        view.HandleBack();

        Assert.True(shell.IsHomeSection);
    }

    [Fact]
    public void Назад_На_Главной_Показывает_Подтверждение_Выхода()
    {
        // На главной закрывать нечего, но и молча выходить нельзя: случайное нажатие
        // не должно закрывать программу (R-002).
        var (view, _) = Start();
        OnPhone(view);

        var handled = view.HandleBack();

        Assert.True(handled);
        Assert.True(view.IsExitConfirmShown);
    }

    [Fact]
    public void Назад_Из_Партии_Возвращает_На_Главную()
    {
        // Раньше системная «Назад» из раздела закрывала приложение: игрок терял партию,
        // а следующий запуск мог упасть на пересоздании активности (R-001/R-002).
        var (view, shell) = Start();
        OnPhone(view);
        shell.ShowGame();
        view.GameArea!.CloseMenu();

        var handled = view.HandleBack();

        Assert.True(handled);
        Assert.True(shell.IsHomeSection);
    }

    [Fact]
    public void Назад_Из_Обучения_Возвращает_На_Главную()
    {
        var (view, shell) = Start();
        OnPhone(view);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        var handled = view.HandleBack();

        Assert.True(handled);
        Assert.True(shell.IsHomeSection);
    }

    [Fact]
    public void Назад_Не_Открывает_Подтверждение_Выхода_Из_Сети_Без_Сети()
    {
        // Подтверждение сети — только для сетевой партии: в партии с ИИ его быть не должно.
        var (view, shell) = Start();
        OnPhone(view);
        shell.ShowGame();
        view.GameArea!.CloseMenu();

        view.HandleBack();

        Assert.False(view.IsNetworkLeaveConfirmShown);
    }

    [Fact]
    public void Назад_В_Сетевой_Партии_Показывает_Подтверждение_Выхода()
    {
        // Выход из сети обрывает партию у друга, поэтому «Назад» спрашивает, а не выходит.
        var (view, shell) = Start();
        OnPhone(view);
        _ = StartNetworkGame(shell);
        shell.ShowGame();

        var handled = view.HandleBack();

        Assert.True(handled);
        Assert.True(view.IsNetworkLeaveConfirmShown);
        Assert.True(shell.Game.IsNetworkGame);
    }

    [Fact]
    public void Назад_В_Сетевой_Партии_Остаться_Оставляет_Партию()
    {
        var (view, shell) = Start();
        OnPhone(view);
        _ = StartNetworkGame(shell);
        shell.ShowGame();
        view.HandleBack();

        Click(view.FindControl<Button>("NetworkLeaveCancelButton")!);

        Assert.False(view.IsNetworkLeaveConfirmShown);
        Assert.True(shell.Game.IsNetworkGame);
    }

    [Fact]
    public void Назад_Закрывает_Подтверждение_Выхода_Из_Сети()
    {
        var (view, shell) = Start();
        OnPhone(view);
        _ = StartNetworkGame(shell);
        shell.ShowGame();
        view.HandleBack();

        view.HandleBack();

        Assert.False(view.IsNetworkLeaveConfirmShown);
        Assert.True(shell.Game.IsNetworkGame);
    }

    [Fact]
    public async Task Выход_Из_Сетевой_Партии_Отключает_Сеть_И_Возвращает_На_Главную()
    {
        var (view, shell) = Start();
        OnPhone(view);
        var client = StartNetworkGame(shell);
        shell.ShowGame();
        view.HandleBack();

        await view.LeaveNetworkAndReturnHomeAsync();

        Assert.False(shell.Game.IsNetworkGame);
        Assert.True(shell.IsHomeSection);
        Assert.True(client.Left);
        Assert.False(view.IsNetworkLeaveConfirmShown);
    }

    [Fact]
    public void Уход_На_Главную_Снимает_Флаг_Экран_Не_Гаснет()
    {
        // Держать экран обязан только экран партии: на главной телефон снова гаснет по таймауту.
        var (view, shell) = Start();
        OnPhone(view);
        shell.ShowGame();
        global::GoEngine.App.App.KeepScreenOn = true;

        view.HandleBack();

        Assert.False(global::GoEngine.App.App.KeepScreenOn);
    }

    [Fact]
    public void Назад_Закрывает_Сетевое_Лобби()
    {
        var (view, _) = Start();
        OnPhone(view);
        view.ShowNetworkLobby();
        Assert.True(view.FindControl<Border>("NetworkOverlay")!.IsVisible);

        var handled = view.HandleBack();

        Assert.True(handled);
        Assert.False(view.FindControl<Border>("NetworkOverlay")!.IsVisible);
    }

    [Fact]
    public async Task Кнопка_Назад_В_Сетевом_Лобби_Скрывает_Оверлей_Сразу()
    {
        var (view, _) = Start();
        OnPhone(view);
        view.ShowNetworkLobby();
        Assert.True(view.FindControl<Border>("NetworkOverlay")!.IsVisible);

        Click(view.NetworkArea!.FindControl<Button>("NetworkBackButton")!);

        Assert.False(view.FindControl<Border>("NetworkOverlay")!.IsVisible);
        await view.NetworkCloseTask.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void На_Телефоне_Сетевое_Лобби_В_Колонку_И_С_Компактной_Шапкой()
    {
        var (view, _) = Start();
        OnPhone(view);

        view.ShowNetworkLobby();

        Assert.True(view.NetworkArea!.IsCompactLayout);
        Assert.Contains("compact", view.NetworkArea.FindControl<Border>("NetworkTopBar")!.Classes);
    }

    [Fact]
    public void В_Сетевом_Лобби_Нет_Переключателя_Скина()
    {
        var (view, _) = Start();
        OnPhone(view);
        view.ShowNetworkLobby();
        var lobby = view.NetworkArea!;

        Assert.Null(lobby.FindControl<Button>("SkinObsidianButton"));
        Assert.Null(lobby.FindControl<Button>("SkinCedarButton"));
    }

    [Fact]
    public async Task Повторное_Открытие_Лобби_После_Назад_Не_Закрывается_Прежним_Закрытием()
    {
        var (view, _) = Start();
        OnPhone(view);
        view.ShowNetworkLobby();
        view.HandleBack();
        var previousClose = view.NetworkCloseTask;

        view.ShowNetworkLobby();

        await previousClose.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(view.FindControl<Border>("NetworkOverlay")!.IsVisible);
        view.HandleBack();
        await view.NetworkCloseTask.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Смена_Раздела_После_Назад_Не_Перекрывается_Закрытием_Лобби()
    {
        var (view, shell) = Start();
        OnPhone(view);
        view.ShowNetworkLobby();
        Assert.True(shell.IsHomeSection);
        view.HandleBack();

        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);

        Assert.True(shell.IsLessonSection);
        await view.NetworkCloseTask.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(view.FindControl<Border>("NetworkOverlay")!.IsVisible);
        Assert.True(shell.IsLessonSection);
    }

    [Fact]
    public void Назад_Из_Обучения_Во_Время_Сетевой_Партии_Возвращает_На_Главную()
    {
        // Сеть идёт в фоне, но игрок сейчас в обучении: «Назад» — шаг вверх по иерархии,
        // а не вопрос о выходе из партии (F2 ревью P1).
        var (view, shell) = Start();
        OnPhone(view);
        _ = StartNetworkGame(shell);
        Click(view.HomeArea!.FindControl<Button>("LessonCard")!);
        Assert.True(shell.IsLessonSection);
        Assert.True(shell.Game.IsNetworkGame);

        var handled = view.HandleBack();

        Assert.True(handled);
        Assert.True(shell.IsHomeSection);
        Assert.True(shell.Game.IsNetworkGame);
        Assert.False(view.IsNetworkLeaveConfirmShown);
    }

    [Fact]
    public void Назад_На_Главной_Во_Время_Сетевой_Партии_Спрашивает_Выход_Из_Приложения()
    {
        // На главной шаг иерархии уже сделан: «Назад» — вопрос о выходе из приложения,
        // а не о выходе из сети (F2 ревью P1).
        var (view, shell) = Start();
        OnPhone(view);
        _ = StartNetworkGame(shell);
        Assert.True(shell.IsHomeSection);
        Assert.True(shell.Game.IsNetworkGame);

        var handled = view.HandleBack();

        Assert.True(handled);
        Assert.True(view.IsExitConfirmShown);
        Assert.False(view.IsNetworkLeaveConfirmShown);
    }

    [Fact]
    public async Task Оверлей_Выхода_Из_Сети_Скрывается_Когда_Партия_Закончилась()
    {
        // Партию можно завершить не через оверлей (сдача, меню партии): подтверждение
        // не должно висеть поверх экрана (F4 ревью P1).
        var (view, shell) = Start();
        OnPhone(view);
        _ = StartNetworkGame(shell);
        shell.ShowGame();
        view.HandleBack();
        Assert.True(view.IsNetworkLeaveConfirmShown);

        await shell.Game.LeaveNetworkGameAsync();

        Assert.False(view.IsNetworkLeaveConfirmShown);
    }

    [Fact]
    public void Партия_Сохраняется_После_Возврата_На_Главную()
    {
        // R-001: уход из раздела и «Назад» не пересоздают модель партии — она живёт,
        // пока живо приложение.
        var (view, shell) = Start();
        OnPhone(view);
        shell.ShowGame();
        view.GameArea!.CloseMenu();
        shell.Game.StartGame();
        var model = shell.Game;
        var moves = shell.Game.MoveNumber;

        view.HandleBack();

        // Задача 10: идущая партия сначала спрашивает подтверждение выхода.
        Assert.True(view.IsGameExitConfirmShown);
        Assert.True(shell.IsGameSection);
        Click(view.FindControl<Button>("GameExitConfirmButton")!);

        Assert.True(shell.IsHomeSection);
        Assert.Same(model, shell.Game);
        Assert.True(shell.Game.IsGameStarted);
        Assert.Equal(moves, shell.Game.MoveNumber);

        shell.ShowGame();

        Assert.True(shell.IsGameSection);
        Assert.True(shell.Game.IsGameStarted);
    }

    [Fact]
    public void Выйти_Из_Игры_Вызывает_Запрос_Выхода()
    {
        // Подтверждение выхода не только показывается, но и действительно закрывает
        // программу — через платформенный шов App.ExitRequested (R-002).
        var (view, _) = Start();
        OnPhone(view);
        var requested = false;
        var previous = global::GoEngine.App.App.ExitRequested;
        global::GoEngine.App.App.ExitRequested = () => requested = true;

        try
        {
            view.HandleBack();
            Assert.True(view.IsExitConfirmShown);

            Click(view.FindControl<Button>("ExitConfirmButton")!);

            Assert.True(requested);
        }
        finally
        {
            global::GoEngine.App.App.ExitRequested = previous;
        }
    }

    // --- Меню партии ----------------------------------------------------------------

    [Fact]
    public void Закрытие_Меню_Прячет_Карточку()
    {
        var (view, _) = Start();
        OnPhone(view);

        view.GameArea!.ShowMenu();
        view.GameArea!.CloseMenu();

        Assert.False(MenuOverlay(view).IsVisible);
    }

    [Fact]
    public void Закрытие_Меню_Оставляет_Партию_На_Экране()
    {
        var (view, shell) = Start();
        OnPhone(view);
        shell.ShowGame();

        view.GameArea!.ShowMenu();
        view.GameArea!.CloseMenu();

        Assert.True(shell.IsGameSection);
    }

    [Fact]
    public void Закрытие_Меню_Не_Начинает_Партию()
    {
        // За карточкой — готовая, но не начатая партия: закрытие меню не делает ни хода,
        // ни экрана настроек, игрок видит пустую доску и ждёт его хода.
        var (view, shell) = Start();
        OnPhone(view);
        shell.ShowGame();

        view.GameArea!.ShowMenu();
        view.GameArea!.CloseMenu();

        Assert.True(shell.Game.IsFirstMove);
    }

    [Fact]
    public void На_Пустой_Доске_Переключатель_Территории_Выключен()
    {
        var (view, _) = Start();
        OnPhone(view);

        Assert.False(MobileTerritory(view).IsChecked);
    }

    [Fact]
    public void На_Пустой_Доске_Переключатель_Территории_Доступен_Для_Предпросмотра()
    {
        var (view, _) = Start();
        OnPhone(view);

        // Предпросмотр территории доступен всегда (D-115, находка QA-новичка 2026-10-17).
        Assert.True(MobileTerritory(view).IsEnabled);
    }

    [Fact]
    public void На_Пустой_Доске_Разметка_Территории_Выключена_В_Модели()
    {
        var (_, shell) = Start();

        Assert.False(shell.Game.ShowTerritory);
    }

    /// <summary>Собирает оболочку так же, как её собирают головы, — но с детерминированной партией.</summary>
    /// <returns>Вид оболочки и её модель.</returns>
    /// <remarks>
    /// Вид получает ту же модель партии, что и оболочка, — так же устроено окно
    /// (<c>MainWindow</c>): иначе тест проверял бы не тот вид, который видит игрок. Настройки
    /// и зерно фиксированы (<c>AGENTS.md</c>, п. 6 и 9). Размер вида задаёт тест: до измерения
    /// раскладка неизвестна.
    /// </remarks>
    private static (ShellView View, ShellViewModel Shell) Start()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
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

    /// <summary>Начинает сетевую партию гостем: сеть подменена, реального соединения нет.</summary>
    /// <param name="shell">Модель оболочки.</param>
    /// <returns>Подставной клиент: по нему проверяется, что выход закрыл соединение.</returns>
    private static FakeNetworkClient StartNetworkGame(ShellViewModel shell)
    {
        var client = new FakeNetworkClient();
        var started = shell.Game.StartNetworkGuest(
            client,
            new GuestSessionStarted("0123456789abcdef0123456789abcdef", 9, 5.5, StoneColor.White, 1, 90_000));

        Assert.True(started.IsSuccess, started.Error);

        return client;
    }

    /// <summary>Ставит оболочку в размер телефона: узкая раскладка.</summary>
    /// <param name="view">Вид оболочки.</param>
    private static void OnPhone(ShellView view) => Place(view, PhoneWidth, PhoneHeight);

    /// <summary>Ставит оболочку в размер настольного окна: широкая раскладка.</summary>
    /// <param name="view">Вид оболочки.</param>
    private static void InWindow(ShellView view) => Place(view, WindowWidth, WindowHeight);

    /// <summary>Измеряет и укладывает вид в заданный размер — как это делает окно.</summary>
    /// <param name="view">Вид оболочки.</param>
    /// <param name="width">Ширина вида.</param>
    /// <param name="height">Высота вида.</param>
    /// <remarks>
    /// Окно в тестах не открывается (<c>AGENTS.md</c>, п. 14), а раскладка выбирается по размеру
    /// вида (<see cref="BoardLayoutRules.DecideLayout"/>), поэтому размер задаётся укладкой вручную.
    /// </remarks>
    private static void Place(ShellView view, double width, double height)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
    }

    /// <summary>Карточка меню партии: слой затемнения с действиями партии.</summary>
    /// <param name="view">Вид оболочки.</param>
    /// <returns>Рамка меню.</returns>
    private static Border MenuOverlay(ShellView view) =>
        view.GameArea!.FindControl<Border>("MenuOverlay")!;

    /// <summary>Переключатель «Территория» мобильного ряда действий.</summary>
    /// <param name="view">Вид оболочки.</param>
    /// <returns>Переключатель.</returns>
    private static ToggleButton MobileTerritory(ShellView view) =>
        view.GameArea!.FindControl<ToggleButton>("MobileTerritoryButton")!;

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Нажимает «Начать партию» и доводит переход на доску до конца.</summary>
    /// <param name="view">Вид оболочки.</param>
    /// <remarks>
    /// Старт асинхронный: сначала применяются и сохраняются настройки, затем переход на доску
    /// публикуется в UI-диспетчер. Проверка без окна ждёт задачу и прокручивает его очередь.
    /// </remarks>
    private static async Task StartGameAsync(ShellView view)
    {
        Click(view.AiSetupArea!.FindControl<Button>("StartButton")!);
        await view.AiSetupStartTask;
        Dispatcher.UIThread.RunJobs();
    }
}

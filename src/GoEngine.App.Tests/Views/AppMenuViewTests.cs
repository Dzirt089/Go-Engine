using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using ShapePath = Avalonia.Controls.Shapes.Path;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты общего меню приложения по макету menu: карточка, оформление, справка, словарь и выход.</summary>
/// <remarks>
/// <para>
/// Меню — карточка по центру с заголовком «Меню», сегментом «Оформление» из трёх вариантов,
/// строками-пунктами «О программе», «Словарь терминов» и «Выход» и подвалом с версией и
/// подписью об офлайн-игре. Старые секции «Экран» и «Партия с другом» удалены вместе со своими
/// строками: выбор экрана живёт на главном экране и в навигации, а меню — про приложение.
/// </para>
/// <para>
/// «О программе», словарь и подтверждение выхода перекрывают оболочку целиком, поэтому вид
/// только сообщает о нажатии событием, а показывает их <see cref="ShellView"/>.
/// </para>
/// </remarks>
public sealed class AppMenuViewTests
{
    [Fact]
    public void Меню_Показывает_Карточку_С_Заголовком()
    {
        var (view, _) = Create();

        var card = view.FindControl<Border>("MenuCard")!;
        var title = view.FindControl<TextBlock>("TitleText")!;

        Assert.Contains("app-card", card.Classes);
        Assert.Equal(560, card.MaxWidth);
        Assert.Equal(HorizontalAlignment.Center, card.HorizontalAlignment);
        Assert.Equal("Меню", title.Text);
        Assert.Contains("app-title", title.Classes);
    }

    [Fact]
    public void На_Телефоне_Карточка_На_Всю_Ширину_И_Заголовок_Компактный()
    {
        var (view, _) = Create();

        view.ApplyLayout(390);

        Assert.True(view.IsCompactLayout);
        Assert.Equal(HorizontalAlignment.Stretch, view.FindControl<Border>("MenuCard")!.HorizontalAlignment);
        Assert.Contains("compact", view.FindControl<TextBlock>("TitleText")!.Classes);
        Assert.Contains("compact", view.FindControl<Border>("ThemeSegments")!.Classes);
    }

    [Fact]
    public void На_Рабочем_Столе_Карточка_По_Центру_И_Заголовок_Не_Компактный()
    {
        var (view, _) = Create();

        view.ApplyLayout(1280);

        Assert.False(view.IsCompactLayout);
        Assert.Equal(HorizontalAlignment.Center, view.FindControl<Border>("MenuCard")!.HorizontalAlignment);
        Assert.DoesNotContain("compact", view.FindControl<TextBlock>("TitleText")!.Classes);
        Assert.DoesNotContain("compact", view.FindControl<Border>("ThemeSegments")!.Classes);
    }

    [Fact]
    public void Меню_Показывает_Три_Сегмента_Оформления()
    {
        var (view, _) = Create();

        var segments = view.FindControl<Border>("ThemeSegments")!;
        var auto = view.FindControl<Button>("ThemeAutoButton")!;
        var cedar = view.FindControl<Button>("ThemeCedarButton")!;
        var obsidian = view.FindControl<Button>("ThemeObsidianButton")!;

        Assert.Contains("app-segmented", segments.Classes);
        Assert.Equal("Авто", auto.Content);
        Assert.Equal("Тёплый кедр", cedar.Content);
        Assert.Equal("Обсидиан и нефрит", obsidian.Content);
        Assert.All(new[] { auto, cedar, obsidian }, button => Assert.Contains("app-seg-btn", button.Classes));
    }

    [Fact]
    public void Меню_Показывает_Подпись_Про_Авто()
    {
        var (view, _) = Create();

        Assert.Contains(
            "Авто: светлая тема — кедр, тёмная — обсидиан.",
            AllTexts(view));
    }

    [Fact]
    public void Клик_Авто_Выбирает_Системное_Оформление()
    {
        var (view, shell) = Create();
        shell.SelectTheme(ThemeChoice.Dark);
        ThemeChoice? selected = null;
        shell.ThemeChanged += (_, choice) => selected = choice;

        Click(view.FindControl<Button>("ThemeAutoButton")!);

        Assert.Equal(ThemeChoice.System, selected);
    }

    [Fact]
    public void Клик_Кедр_Выбирает_Светлое_Оформление()
    {
        var (view, shell) = Create();
        ThemeChoice? selected = null;
        shell.ThemeChanged += (_, choice) => selected = choice;

        Click(view.FindControl<Button>("ThemeCedarButton")!);

        Assert.Equal(ThemeChoice.Light, selected);
    }

    [Fact]
    public void Клик_Обсидиан_Выбирает_Тёмное_Оформление()
    {
        var (view, shell) = Create();
        ThemeChoice? selected = null;
        shell.ThemeChanged += (_, choice) => selected = choice;

        Click(view.FindControl<Button>("ThemeObsidianButton")!);

        Assert.Equal(ThemeChoice.Dark, selected);
    }

    [Fact]
    public void Пометка_Стоит_У_Текущего_Оформления()
    {
        var (view, shell) = Create();

        shell.SelectTheme(ThemeChoice.Dark);

        Assert.Contains("selected", view.FindControl<Button>("ThemeObsidianButton")!.Classes);
        Assert.DoesNotContain("selected", view.FindControl<Button>("ThemeCedarButton")!.Classes);
        Assert.DoesNotContain("selected", view.FindControl<Button>("ThemeAutoButton")!.Classes);
    }

    [Fact]
    public void Пометка_Переходит_На_Светлое_Оформление()
    {
        var (view, shell) = Create();

        shell.SelectTheme(ThemeChoice.Light);

        Assert.Contains("selected", view.FindControl<Button>("ThemeCedarButton")!.Classes);
        Assert.DoesNotContain("selected", view.FindControl<Button>("ThemeObsidianButton")!.Classes);
        Assert.DoesNotContain("selected", view.FindControl<Button>("ThemeAutoButton")!.Classes);
    }

    [Fact]
    public void Меню_Показывает_Строки_Пунктов()
    {
        var (view, _) = Create();

        var about = view.FindControl<Button>("AboutRow")!;
        var glossary = view.FindControl<Button>("GlossaryRow")!;
        var exit = view.FindControl<Button>("ExitRow")!;

        Assert.Equal("О программе", ButtonText(about));
        Assert.Equal("Словарь терминов", ButtonText(glossary));
        Assert.Equal("Выход", ButtonText(exit));
        Assert.All(new[] { about, glossary, exit }, button => Assert.Contains("app-menu-row", button.Classes));
    }

    [Fact]
    public void Строки_О_Программе_И_Словаря_Идут_С_Шевроном()
    {
        var (view, _) = Create();

        Assert.Single(view.FindControl<Button>("AboutRow")!.GetLogicalDescendants().OfType<ShapePath>());
        Assert.Single(view.FindControl<Button>("GlossaryRow")!.GetLogicalDescendants().OfType<ShapePath>());
    }

    [Fact]
    public void Строка_О_Программе_Сообщает_О_Запросе()
    {
        var (view, _) = Create();
        var requested = false;
        view.AboutRequested += (_, _) => requested = true;

        Click(view.FindControl<Button>("AboutRow")!);

        Assert.True(requested);
    }

    [Fact]
    public void Строка_Словарь_Терминов_Поднимает_Событие()
    {
        var (view, _) = Create();
        var requested = false;
        view.GlossaryRequested += (_, _) => requested = true;

        Click(view.FindControl<Button>("GlossaryRow")!);

        Assert.True(requested);
    }

    [Fact]
    public void Строка_Выход_Сообщает_О_Запросе()
    {
        var (view, _) = Create();
        var requested = false;
        view.ExitRequested += (_, _) => requested = true;

        Click(view.FindControl<Button>("ExitRow")!);

        Assert.True(requested);
    }

    [Fact]
    public void Выход_Стоит_Опасной_Подписью()
    {
        // Выход закрывает программу: его нельзя спутать с соседними строками.
        var (view, _) = Create();

        Assert.Contains("danger", view.FindControl<Button>("ExitRow")!.Classes);
    }

    [Fact]
    public void Меню_Не_Показывает_Старых_Секций_И_Строк()
    {
        var (view, _) = Create();
        var labels = AllTexts(view);

        Assert.DoesNotContain("Экран", labels);
        Assert.DoesNotContain("Партия с другом", labels);
        Assert.Null(view.FindControl<Button>("HomeRow"));
        Assert.Null(view.FindControl<Button>("GameModeRow"));
        Assert.Null(view.FindControl<Button>("LessonModeRow"));
        Assert.Null(view.FindControl<Button>("NetworkRow"));
        Assert.Null(view.FindControl<Button>("ThemeSystemRow"));
        Assert.Null(view.FindControl<Button>("ThemeLightRow"));
        Assert.Null(view.FindControl<Button>("ThemeDarkRow"));
    }

    [Fact]
    public void Меню_Не_Показывает_Настроек_Партии()
    {
        // Настройки принадлежат партии: их место — в разделе «Партия», а не в общем меню.
        var (view, _) = Create();

        Assert.DoesNotContain(
            Labels(view),
            label => label.StartsWith("Настрой", StringComparison.Ordinal));
    }

    [Fact]
    public void Внизу_Меню_Показана_Версия_И_Офлайн()
    {
        var (view, _) = Create();

        Assert.StartsWith(
            "Go Engine ",
            view.FindControl<TextBlock>("VersionText")!.Text ?? string.Empty,
            StringComparison.Ordinal);
        Assert.Contains("офлайн", view.FindControl<TextBlock>("OfflineText")!.Text ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Версия_В_Меню_И_В_О_Программе_Совпадает()
    {
        // Регрессия QA 2026-10-17: «О программе» показывало 0.2.1, а меню — 0.2.100. Число версии
        // одно на приложение, поэтому обе строки обязаны называть один и тот же номер.
        var (view, _) = Create();
        var about = new AboutView().FindControl<TextBlock>("VersionText")!.Text ?? string.Empty;
        var menu = view.FindControl<TextBlock>("VersionText")!.Text ?? string.Empty;

        Assert.Equal($"Go Engine {about["Версия: ".Length..]}", menu);
    }

    /// <summary>Собирает вид общего меню с моделью оболочки на пустой партии.</summary>
    /// <returns>Вид меню и его модель.</returns>
    private static (AppMenuView View, ShellViewModel Shell) Create()
    {
        var settings = AppSettings.From(BoardSize.Size9, GoEngine.AI.DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));

        return (new AppMenuView(shell), shell);
    }

    /// <summary>Собирает подписи всех строк-кнопок меню.</summary>
    /// <param name="view">Вид меню.</param>
    /// <returns>Подписи строк.</returns>
    private static string[] Labels(AppMenuView view) => view
        .GetLogicalDescendants()
        .OfType<Button>()
        .Select(ButtonText)
        .ToArray();

    /// <summary>Собирает весь видимый текст меню.</summary>
    /// <param name="view">Вид меню.</param>
    /// <returns>Тексты подписей и пунктов.</returns>
    private static string[] AllTexts(AppMenuView view) => view
        .GetLogicalDescendants()
        .OfType<TextBlock>()
        .Select(text => text.Text ?? string.Empty)
        .ToArray();

    /// <summary>Читает подпись кнопки: содержимое-строку или текст её визуального дерева.</summary>
    /// <param name="button">Кнопка меню.</param>
    /// <returns>Подпись кнопки.</returns>
    private static string ButtonText(Button button) =>
        button.Content as string
        ?? string.Join(" ", button.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text));

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}

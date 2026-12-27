using System.IO;
using System.Text.RegularExpressions;
using Avalonia.Automation;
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

/// <summary>Тесты общего меню приложения по макету menu: шапка, карточка, оформление, справка и выход.</summary>
/// <remarks>
/// <para>
/// Меню — верхняя полоса с возвратом на главную и заголовком «Меню», ниже карточка по центру
/// с заголовком «Меню», единственным сегментом «Оформление» из трёх вариантов, строками-пунктами
/// «О программе» и «Выход» и подвалом с версией и подписью об офлайн-игре. Словарь терминов
/// переехал в шапку обучения (задача 2).
/// Переключателя скина в шапке нет: сегмент в карточке — единственное место выбора оформления.
/// Старые секции «Экран» и «Партия с другом» удалены вместе со своими строками: выбор экрана
/// живёт на главном экране, а меню — про приложение.
/// </para>
/// <para>
/// «О программе» и подтверждение выхода перекрывают оболочку целиком, поэтому вид
/// только сообщает о нажатии событием, а показывает их <see cref="ShellView"/>.
/// </para>
/// </remarks>
public sealed class AppMenuViewTests
{
    /// <summary>Ожидаемый единственный набор кнопок выбора темы в меню.</summary>
    private static readonly string[] ThemeButtonNames =
        ["ThemeAutoButton", "ThemeCedarButton", "ThemeObsidianButton"];

    [Fact]
    public void Меню_Показывает_Верхнюю_Полосу_С_Возвратом_И_Заголовком_Без_Скина()
    {
        var (view, _) = Create();

        var bar = view.FindControl<Border>("MenuTopBar")!;
        var back = view.FindControl<Button>("MenuBackButton")!;
        var title = view.FindControl<TextBlock>("MenuShellTitle")!;

        Assert.Contains("menu-topbar", bar.Classes);
        Assert.Equal("Назад", AutomationProperties.GetName(back));
        Assert.Contains("app-icon-btn", back.Classes);
        Assert.Equal("Меню", title.Text);
        Assert.Contains("menu-shell-title", title.Classes);
        Assert.Null(view.FindControl<Button>("SkinCedarButton"));
        Assert.Null(view.FindControl<Button>("SkinObsidianButton"));
    }

    [Fact]
    public void В_Меню_Ровно_Один_Набор_Кнопок_Темы()
    {
        var (view, _) = Create();
        var buttons = view.GetLogicalDescendants().OfType<Button>().ToArray();
        var themeButtons = buttons
            .Where(button => button.Name?.StartsWith("Theme", StringComparison.Ordinal) == true)
            .Select(button => button.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ThemeButtonNames, themeButtons);
        Assert.DoesNotContain(buttons, button => button.Name?.Contains("Skin", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(buttons, button => button.Classes.Contains("skin-swatch"));
    }

    [Fact]
    public void Кнопка_Назад_В_Шапке_Сообщает_О_Возврате_На_Главную()
    {
        var (view, _) = Create();
        var requested = false;
        view.HomeRequested += (_, _) => requested = true;

        Click(view.FindControl<Button>("MenuBackButton")!);

        Assert.True(requested);
    }
    [Fact]
    public void Меню_Показывает_Карточку_С_Заголовком()
    {
        var (view, _) = Create();

        var card = view.FindControl<Border>("MenuCard")!;
        var title = view.FindControl<TextBlock>("TitleText")!;

        Assert.Contains("app-card", card.Classes);
        Assert.Equal(560, card.MaxWidth);
        Assert.Equal(HorizontalAlignment.Center, card.HorizontalAlignment);
        Assert.Equal(VerticalAlignment.Center, card.VerticalAlignment);
        Assert.Equal("Меню", title.Text);
        Assert.Contains("app-title", title.Classes);
    }

    [Fact]
    public void Строки_Меню_Имеют_Нормальный_Горизонтальный_Отступ()
    {
        var directory = Path.GetDirectoryName(typeof(AppMenuViewTests).Assembly.Location)!;
        var markup = File.ReadAllText(Path.Combine(directory, "Views", "AppMenuView.axaml"));
        var match = Regex.Match(
            markup,
            "<Style\\s+Selector=\"Button\\.app-menu-row\\.menu-item\"\\s*>(?<body>.*?)</Style>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.True(match.Success, "в меню нет стиля строки-пункта");
        Assert.Contains("Property=\"Padding\" Value=\"14,0\"", match.Groups["body"].Value, StringComparison.Ordinal);
        Assert.DoesNotContain("Value=\"2,0\"", match.Groups["body"].Value, StringComparison.Ordinal);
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
        Assert.Contains("compact", view.FindControl<Border>("MenuTopBar")!.Classes);
        Assert.Contains("compact", view.FindControl<TextBlock>("MenuShellTitle")!.Classes);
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
        Assert.DoesNotContain("compact", view.FindControl<Border>("MenuTopBar")!.Classes);
        Assert.DoesNotContain("compact", view.FindControl<TextBlock>("MenuShellTitle")!.Classes);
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
        Assert.Equal("Авто", ButtonText(auto));
        Assert.Equal("Тёплый кедр", ButtonText(cedar));
        Assert.Equal("Обсидиан и нефрит", ButtonText(obsidian));
        Assert.All(new[] { auto, cedar, obsidian }, button => Assert.Contains("app-seg-btn", button.Classes));
    }

    [Fact]
    public void На_Телефоне_Сегмент_Обсидиан_Короче_А_Имя_Остаётся_Полным()
    {
        var (view, _) = Create();

        view.ApplyLayout(390);

        var obsidian = view.FindControl<Button>("ThemeObsidianButton")!;
        Assert.Equal("Обсидиан", ButtonText(obsidian));
        Assert.Equal("Обсидиан и нефрит", AutomationProperties.GetName(obsidian));

        view.ApplyLayout(1280);

        Assert.Equal("Обсидиан и нефрит", ButtonText(obsidian));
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
        var exit = view.FindControl<Button>("ExitRow")!;

        Assert.Equal("О программе", ButtonText(about));
        Assert.Equal("Выход", ButtonText(exit));
        Assert.All(new[] { about, exit }, button => Assert.Contains("app-menu-row", button.Classes));
    }

    [Fact]
    public void Строка_О_Программе_Идёт_С_Шевроном()
    {
        var (view, _) = Create();

        Assert.Single(view.FindControl<Button>("AboutRow")!.GetLogicalDescendants().OfType<ShapePath>());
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
    public void Строка_Статистики_Есть_Перед_Выходом_И_Сообщает_О_Запросе()
    {
        var (view, _) = Create();
        var stats = view.FindControl<Button>("StatsRow");
        var exit = view.FindControl<Button>("ExitRow");

        Assert.NotNull(stats);
        Assert.Equal("Статистика", ButtonText(stats!));
        Assert.Contains("app-menu-row", stats!.Classes);
        Assert.Single(stats.GetLogicalDescendants().OfType<ShapePath>());
        var card = Assert.IsType<StackPanel>(view.FindControl<Border>("MenuCard")!.Child);
        Assert.True(card.Children.IndexOf(stats) < card.Children.IndexOf(exit!));

        var requested = false;
        view.StatsRequested += (_, _) => requested = true;
        Click(stats);

        Assert.True(requested);
    }

    [Fact]
    public void Меню_Не_Показывает_Строку_Словаря()
    {
        // Задача 2: словарь терминов вернулся в «Обучение» и убран из общего меню.
        var (view, _) = Create();

        Assert.Null(view.FindControl<Button>("GlossaryRow"));
        Assert.DoesNotContain("Словарь терминов", AllTexts(view));
        Assert.DoesNotContain("Словарь терминов", Labels(view));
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
            $"{AppIdentity.Name} ",
            view.FindControl<TextBlock>("VersionText")!.Text ?? string.Empty,
            StringComparison.Ordinal);
        Assert.Equal("офлайн-игра го", view.FindControl<TextBlock>("OfflineText")!.Text);
    }

    [Fact]
    public void Подвал_Меню_Отделяет_Версию_От_Подписи_Зазором()
    {
        // Находка UI/UX 2026-12-26: длинная строка версии занимала всю *-колонку и слипалась
        // с «офлайн-игра го». Зазор задаёт ColumnSpacing, а перенос не даёт обрезать версию.
        var directory = Path.GetDirectoryName(typeof(AppMenuViewTests).Assembly.Location)!;
        var markup = File.ReadAllText(Path.Combine(directory, "Views", "AppMenuView.axaml"));
        var versionStart = markup.IndexOf("x:Name=\"VersionText\"", StringComparison.Ordinal);

        Assert.True(versionStart > 0, "в AppMenuView.axaml нет VersionText");
        var gridStart = markup.LastIndexOf("<Grid", versionStart, StringComparison.Ordinal);
        var gridEnd = markup.IndexOf('>', gridStart);
        var gridTag = markup[gridStart..(gridEnd + 1)];

        Assert.Contains("ColumnSpacing=\"12\"", gridTag, StringComparison.Ordinal);
        Assert.Contains("TextWrapping=\"Wrap\"", markup[versionStart..], StringComparison.Ordinal);
    }

    [Fact]
    public void Версия_В_Меню_И_В_О_Программе_Совпадает()
    {
        // Регрессия QA 2026-10-17: «О программе» показывало 0.2.1, а меню — 0.2.100. Число версии
        // одно на приложение, поэтому заголовок «О программе» и подпись меню называют один номер.
        var (view, _) = Create();
        var about = new AboutView().FindControl<TextBlock>("AboutTitle")!.Text ?? string.Empty;
        var menu = view.FindControl<TextBlock>("VersionText")!.Text ?? string.Empty;

        Assert.Equal(about, menu);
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

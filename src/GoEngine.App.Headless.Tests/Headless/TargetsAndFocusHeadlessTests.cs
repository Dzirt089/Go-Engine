using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Цели 48 DIP, зазоры 8 DIP, видимый фокус и отсутствие обязательного перетаскивания.</summary>
/// <remarks>
/// D3 и D4, T-086: проверяются фактические размеры и зазоры в дереве вида со стилями,
/// видимый фокус с клавиатуры и озвучка выбранного элемента. Окно не открывается: платформа
/// <c>Avalonia.Headless</c> поднимает приложение стенда в памяти.
/// </remarks>
public sealed class TargetsAndFocusHeadlessTests
{
    /// <summary>Переключатель и сегменты настроек, у которых проверяется высота цели.</summary>
    private static readonly string[] SettingsControlNames =
    [
        "SoundBox",
        "MaterialAutoButton", "MaterialCedarButton", "MaterialObsidianButton"
    ];

    /// <summary>Кнопки удалённой навигации: их не должно быть в дереве оболочки.</summary>
    private static readonly string[] RemovedNavigationNames =
        ["NavGameButton", "NavNetworkButton", "NavLessonButton", "NavMenuButton"];

    /// <summary>Кнопки единственного сегмента оформления в общем меню.</summary>
    private static readonly string[] ThemeButtonNames =
        ["ThemeAutoButton", "ThemeCedarButton", "ThemeObsidianButton"];

    /// <summary>Карточки главного экрана.</summary>
    private static readonly string[] HomeCardNames = ["AiCard", "NetworkCard", "LessonCard", "MenuCard"];

    /// <summary>Кнопки верхней полосы партии слева направо.</summary>
    private static readonly string[] TopBarButtons =
        ["BackToHomeButton", "TurnPill", "DetailsButton", "SettingsButton", "GameMenuButton"];

    /// <summary>Карточки компактной панели партии.</summary>
    private static readonly string[] GamePanelCards = ["TurnCard", "ScoreCard", "ActionsCard"];

    /// <summary>Кнопки действий партии в панели: основной ряд и вторая строка «Вернуть».</summary>
    private static readonly string[] GameActionButtons = ["PassButton", "UndoButton", "TerritoryButton", "RedoButton"];

    /// <summary>Элементы шапки задачи слева направо.</summary>
    private static readonly string[] ProblemHeaderControls = ["ProblemBox"];

    /// <summary>Элементы шапки урока слева направо.</summary>
    private static readonly string[] LessonHeaderControls = ["LessonBox"];

    /// <summary>Элементы шапки разбора слева направо.</summary>
    private static readonly string[] ReviewHeaderControls = ["GameBox"];

    /// <summary>Вкладки подразделов обучения.</summary>
    private static readonly string[] StudyTabNames = ["LessonsTab", "ReviewsTab", "ProblemsTab"];

    [Fact]
    public void Кнопка_Показывает_Фокус_Рамкой_Два()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new SettingsView(AppSettings.Default);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var button = view.FindControl<Button>("SaveButton")!;
                var face = Face(button);

                Assert.Equal(0d, face.BorderThickness.Left);

                button.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                Assert.True(button.IsFocused, "кнопка не получила фокус");
                Assert.Equal(2d, face.BorderThickness.Left);
                Assert.NotEqual(FaceBackground(face), FaceBorder(face));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Фокус_Акцентной_Кнопки_Контрастен_Фону_В_Обеих_Темах(string themeName)
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var application = Application.Current!;
            var previousTheme = application.RequestedThemeVariant;
            application.RequestedThemeVariant = themeName == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            HeadlessScreen.Pump();

            try
            {
                var view = new SettingsView(AppSettings.Default);
                var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

                try
                {
                    var button = view.FindControl<Button>("SaveButton")!;
                    var face = Face(button);

                    button.Focus(NavigationMethod.Tab);
                    HeadlessScreen.Pump();

                    Assert.True(button.IsFocused, "акцентная кнопка не получила фокус");
                    Assert.Equal(2d, face.BorderThickness.Left);

                    var background = FaceBackground(face);
                    var border = FaceBorder(face);

                    Assert.NotEqual(background, border);
                    Assert.True(
                        ContrastRatio(background, border) >= 3,
                        $"{themeName}: контраст рамки фокуса {ContrastRatio(background, border):F2} меньше 3");
                }
                finally
                {
                    window.Close();
                }
            }
            finally
            {
                application.RequestedThemeVariant = previousTheme;
            }
        });
    }

    [Fact]
    public void Переключатель_Показывает_Фокус_Рамкой_Два()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var toggle = view.FindControl<ToggleButton>("TerritoryButton")!;
                var face = Face(toggle);

                Assert.Equal(1d, face.BorderThickness.Left);

                toggle.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                Assert.True(toggle.IsFocused, "переключатель не получил фокус");
                Assert.Equal(2d, face.BorderThickness.Left);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Поле_Выбора_Показывает_Фокус_Рамкой_Два()
    {
        // В настройках партии полей выбора больше нет; проверка держится на общем поле
        // выбора задачи, чтобы стиль фокуса поля оставался под контролем.
        var view = new ProblemView();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var box = view.FindControl<ComboBox>("ProblemBox")!;
                var highlight = box.GetVisualDescendants()
                    .OfType<Border>()
                    .First(border => border.Name == "HighlightBackground");

                Assert.False(highlight.IsVisible);

                box.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                Assert.True(box.IsFocused, "поле выбора не получило фокус");
                Assert.True(highlight.IsVisible, "рамка фокуса поля не показана");
                Assert.Equal(2d, highlight.BorderThickness.Left);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Переключатель_Звука_Показывает_Фокус_Рамкой_Два()
    {
        var view = new SettingsView(AppSettings.Default);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var toggle = view.FindControl<ToggleButton>("SoundBox")!;
                var face = Face(toggle);

                Assert.Equal(0d, face.BorderThickness.Left);

                toggle.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                Assert.True(toggle.IsFocused, "переключатель звука не получил фокус");
                Assert.Equal(2d, face.BorderThickness.Left);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Сегмент_Показывает_Фокус_Рамкой_Два()
    {
        var view = new SettingsView(AppSettings.Default);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var segment = view.FindControl<Button>("MaterialObsidianButton")!;
                var face = Face(segment);

                Assert.Equal(0d, face.BorderThickness.Left);

                segment.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                Assert.True(segment.IsFocused, "сегмент настроек не получил фокус");
                Assert.Equal(2d, face.BorderThickness.Left);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Выбранный_Сегмент_Меню_Озвучен_Словом()
    {
        var (_, shell) = CreateShell();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new AppMenuView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var auto = view.FindControl<Button>("ThemeAutoButton")!;
                var dark = view.FindControl<Button>("ThemeObsidianButton")!;

                Assert.Equal("выбрано", AutomationProperties.GetItemStatus(auto));
                Assert.Equal("не выбрано", AutomationProperties.GetItemStatus(dark));

                shell.SelectTheme(ThemeChoice.Dark);
                HeadlessScreen.Pump();

                Assert.Equal("не выбрано", AutomationProperties.GetItemStatus(auto));
                Assert.Equal("выбрано", AutomationProperties.GetItemStatus(dark));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Меню_На_Телефоне_Подпись_Обсидиана_Помещается_В_Сегмент()
    {
        var (_, shell) = CreateShell();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new AppMenuView(shell);
            view.ApplyLayout(HeadlessScreen.PhoneWidth);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var button = view.FindControl<Button>("ThemeObsidianButton")!;
                var label = view.FindControl<TextBlock>("ThemeObsidianLabel")!;

                Assert.Equal("Обсидиан", label.Text);
                Assert.True(button.Bounds.Width > 0, "сегмент не измерен");
                Assert.True(label.Bounds.Width > 0, "подпись сегмента не измерена");
                Assert.True(
                    label.Bounds.Width <= button.Bounds.Width - 20,
                    $"подпись «{label.Text}» ({label.Bounds.Width:0.#}) не помещается в сегмент ({button.Bounds.Width:0.#})");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Меню_На_Телефоне_Шапка_Компактная_И_С_Кнопкой_Назад()
    {
        var (_, shell) = CreateShell();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new AppMenuView(shell);
            view.ApplyLayout(HeadlessScreen.PhoneWidth);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var bar = view.FindControl<Border>("MenuTopBar")!;
                var back = view.FindControl<Button>("MenuBackButton")!;

                Assert.Equal(58, bar.Bounds.Height);
                Assert.True(back.Bounds.Width >= 48 && back.Bounds.Height >= 48, "цель «Назад» меньше 48");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void В_Оболочке_Нет_Дублирующей_Навигации()
    {
        var (_, shell) = CreateShell();
        shell.ShowGame();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                Assert.Null(view.FindControl<Border>("DesktopBar"));
                Assert.Null(view.FindControl<Border>("MobileNav"));
                Assert.Null(view.FindControl<ToggleButton>("GameModeButton"));
                Assert.Null(view.FindControl<ToggleButton>("NetworkModeButton"));
                Assert.Null(view.FindControl<ToggleButton>("LessonModeButton"));
                foreach (var name in RemovedNavigationNames)
                {
                    Assert.Null(view.FindControl<Button>(name));
                }

                // Единственный хаб — четыре карточки главного экрана.
                var homeCards = HomeCardNames
                    .Select(name => view.HomeArea!.FindControl<Button>(name))
                    .ToArray();
                Assert.All(homeCards, card => Assert.NotNull(card));

                // У выбора оформления остался один набор сегментов — в общем меню.
                Assert.Equal("выбрано", AutomationProperties.GetItemStatus(
                    view.MenuArea!.FindControl<Button>("ThemeAutoButton")!));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData(380, 780)]
    [InlineData(920, 720)]
    public void Меню_Партии_Открывается_Кнопкой_И_Закрывается_Подложкой(double width, double height)
    {
        // Регрессия задачи 5: меню открывает отдельная кнопка «Меню партии» на обеих раскладках,
        // а пилюля хода остаётся информационной и ничего не открывает.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, width, height);

            try
            {
                var menuButton = view.FindControl<Button>("GameMenuButton")!;
                var normalBackground = FaceBackground(Face(menuButton));

                Assert.True(menuButton.IsVisible, "кнопка «Меню партии» скрыта");
                Assert.False(view.IsMenuShown);
                Assert.DoesNotContain("open", menuButton.Classes);

                HeadlessScreen.Click(window, menuButton);

                Assert.True(view.IsMenuShown, "меню не открылось одним нажатием");
                Assert.Contains("open", menuButton.Classes);
                Assert.NotEqual(normalBackground, FaceBackground(Face(menuButton)));

                // Затемнение лежит под шторкой: верхний левый угол свободен от карточки меню,
                // поэтому нажатие попадает именно в подложку, как у игрока на экране.
                HeadlessScreen.ClickAt(window, view.FindControl<Button>("MenuBackdrop")!, new Avalonia.Point(10, 10));

                Assert.False(view.IsMenuShown, "меню не закрылось одним нажатием");
                Assert.DoesNotContain("open", menuButton.Classes);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Кнопка_Меню_На_380_Не_Перекрывает_Пилюлю_И_Другие_Кнопки()
    {
        // Регрессия задачи 5: на узком экране четвёртая круглая кнопка шапки помещается
        // целиком и не наезжает на пилюлю хода, «Назад», «Подробности» и «Настройки».
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var menu = view.FindControl<Button>("GameMenuButton")!;
                var back = view.FindControl<Button>("BackToHomeButton")!;
                var details = view.FindControl<Button>("DetailsButton")!;
                var settingsButton = view.FindControl<Button>("SettingsButton")!;
                var pill = view.FindControl<Border>("TurnPill")!;
                var pillText = view.FindControl<TextBlock>("TurnPillText")!;

                var menuRect = RectInView(view, menu);
                var screen = new Rect(0, 0, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

                Assert.Contains("app-icon-btn", menu.Classes);
                Assert.Equal(48, menu.Bounds.Width, 1);
                Assert.Equal(48, menu.Bounds.Height, 1);
                Assert.True(screen.Contains(menuRect), $"кнопка «Меню партии» вышла за экран: {menuRect}");

                foreach (var (name, control) in new (string Name, Control Control)[]
                {
                    ("Назад", back), ("Пилюля хода", pill), ("Подробности", details), ("Настройки", settingsButton)
                })
                {
                    var rect = RectInView(view, control);
                    Assert.False(
                        menuRect.Intersects(rect),
                        $"кнопка «Меню партии» ({menuRect}) перекрывает «{name}» ({rect})");
                }

                var pillRight = pill.TranslatePoint(new Avalonia.Point(pill.Bounds.Width, 0), view)!.Value.X;
                var detailsLeft = details.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value.X;

                Assert.True(pillRight <= detailsLeft + 0.5, $"пилюля ({pillRight:F1}) налезает на кнопки ({detailsLeft:F1})");
                Assert.Equal("Ход 0 · Чёрные", pillText.Text);
                Assert.True(pillText.Bounds.Width >= 60, $"текст пилюли сжат до {pillText.Bounds.Width:F1}");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Пилюля_Хода_На_360_Помещается_Целиком()
    {
        // Регрессия финального QA 2026-12-27: на 360 dp текст «Ход 0 · Чёрные» обрезался
        // многоточием («Ход 0 · Ч…»). Компактная шапка отдаёт пилюле 136 DIP, тексту — 108 DIP:
        // на Windows-шрифте строка просит 84 DIP, на широких headless-шрифтах Linux (CI ubuntu)
        // — 98 DIP (запас 10 DIP). Утверждение ниже строгое и не зависит от платформы.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, 360, 780);

            try
            {
                var pill = view.FindControl<Border>("TurnPill")!;
                var pillText = view.FindControl<TextBlock>("TurnPillText")!;
                var details = view.FindControl<Button>("DetailsButton")!;

                Assert.Equal("Ход 0 · Чёрные", pillText.Text);

                var probe = new TextBlock
                {
                    Text = pillText.Text,
                    FontFamily = pillText.FontFamily,
                    FontSize = pillText.FontSize,
                    FontWeight = pillText.FontWeight
                };
                probe.Measure(Avalonia.Size.Infinity);

                Assert.True(
                    pillText.Bounds.Width + 0.5 >= probe.DesiredSize.Width,
                    $"текст пилюли обрезан на 360: ширина {pillText.Bounds.Width:F1}, нужно {probe.DesiredSize.Width:F1}");

                var pillRight = pill.TranslatePoint(new Avalonia.Point(pill.Bounds.Width, 0), view)!.Value.X;
                var detailsLeft = details.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value.X;

                Assert.True(pillRight <= detailsLeft + 0.5, $"пилюля ({pillRight:F1}) налезает на кнопки ({detailsLeft:F1})");
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Границы элемента в координатах вида.</summary>
    /// <param name="view">Корень вида.</param>
    /// <param name="control">Элемент внутри вида.</param>
    /// <returns>Прямоугольник в координатах вида.</returns>
    private static Rect RectInView(Control view, Control control)
    {
        var origin = control.TranslatePoint(new Avalonia.Point(0, 0), view)
            ?? throw new InvalidOperationException($"Элемент {control.Name} не попал в дерево вида.");

        return new Rect(origin, control.Bounds.Size);
    }

    [Fact]
    public void Подробности_Открываются_Окном_Одним_Нажатием()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var overlay = view.FindControl<Border>("DetailsOverlay")!;

                Assert.False(overlay.IsVisible, "подробности раскрыты до нажатия");

                HeadlessScreen.Click(window, view.FindControl<Button>("DetailsButton")!);

                Assert.True(view.IsDetailsShown, "подробности не открылись одним нажатием");
                Assert.True(overlay.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Телефонный_Ряд_Действий_Цели_48_И_Зазор_8()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var row = view.FindControl<Grid>("MobileActionRow")!;
                var buttons = row.Children
                    .OfType<Control>()
                    .Where(control => control is Button or ToggleButton)
                    .OrderBy(control => control.Bounds.Left)
                    .ToArray();

                Assert.Equal(3, buttons.Length);
                Assert.All(
                    buttons,
                    button => Assert.True(
                        button.Bounds.Height >= 48,
                        $"{button.Name}: высота {button.Bounds.Height:F0} меньше 48"));

                for (var index = 1; index < buttons.Length; index++)
                {
                    var gap = buttons[index].Bounds.Left - buttons[index - 1].Bounds.Right;
                    Assert.True(
                        gap >= 8 - 0.5,
                        $"{buttons[index - 1].Name} — {buttons[index].Name}: зазор {gap:F1} меньше 8");
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Настольный_Ряд_Действий_Цели_48_И_Зазор_8()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var row = view.FindControl<Grid>("DesktopActionRow")!;
                var buttons = row.Children
                    .OfType<Control>()
                    .Where(control => control is Button or ToggleButton && control.IsVisible)
                    .OrderBy(control => control.Bounds.Left)
                    .ToArray();

                Assert.Equal(3, buttons.Length);
                Assert.All(
                    buttons,
                    button => Assert.True(
                        button.Bounds.Height >= 48,
                        $"{button.Name}: высота {button.Bounds.Height:F0} меньше 48"));

                for (var index = 1; index < buttons.Length; index++)
                {
                    var gap = buttons[index].Bounds.Left - buttons[index - 1].Bounds.Right;
                    Assert.True(
                        gap >= 8 - 0.5,
                        $"{buttons[index - 1].Name} — {buttons[index].Name}: зазор {gap:F1} меньше 8");
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Настольная_Кнопка_Вернуть_Цель_48_Зазор_8_И_Возвращает_Ходы()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                Assert.True(model.PlayMove(new GoEngine.Core.Point(4, 4)));
                await HeadlessScreen.WaitAsync(
                    () => model.CanUndo && !model.IsThinking,
                    "ход игрока и ответ соперника не завершились");
                HeadlessScreen.Pump();

                var before = Snapshot(model);
                var undo = view.FindControl<Button>("UndoButton")!;
                var redo = view.FindControl<Button>("RedoButton")!;
                var row = view.FindControl<Grid>("DesktopActionRow")!;

                Assert.Equal("Вернуть", redo.Content);
                Assert.False(redo.IsVisible, "«Вернуть» видна до отмены");

                HeadlessScreen.Click(window, undo);
                await HeadlessScreen.WaitAsync(
                    () => model.CanRedo && redo.IsVisible,
                    "«Вернуть» не показалась после отмены");
                HeadlessScreen.Pump();

                Assert.True(redo.IsEnabled, "«Вернуть» выключена после отмены");
                Assert.True(redo.Bounds.Height >= 48, $"высота {redo.Bounds.Height:F0} меньше 48");

                var rowTop = row.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value.Y;
                var redoTop = redo.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value.Y;
                var gap = redoTop - rowTop - row.Bounds.Height;

                Assert.True(gap >= 8 - 0.5, $"зазор до основного ряда {gap:F1} меньше 8");

                HeadlessScreen.Click(window, redo);
                await HeadlessScreen.WaitAsync(
                    () => !model.CanRedo && !redo.IsVisible,
                    "«Вернуть» не скрылась после возврата");
                HeadlessScreen.Pump();

                Assert.Equal(before, Snapshot(model));
                Assert.Equal("2", model.MoveNumber);
                Assert.True(model.CanUndo);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Телефонная_Кнопка_Вернуть_Цель_48_Зазор_8_И_Доска_Не_Двигается()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var host = view.FindControl<Border>("MobileBoardHost")!;
                var row = view.FindControl<Grid>("MobileActionRow")!;
                var undo = view.FindControl<Button>("MobileUndoButton")!;
                var redo = view.FindControl<Button>("MobileRedoButton")!;
                var beforeWidth = host.Bounds.Width;
                var beforeHeight = host.Bounds.Height;

                Assert.Equal("Вернуть", redo.Content);
                Assert.False(redo.IsVisible, "телефонная «Вернуть» видна до отмены");
                Assert.Equal(3, row.ColumnDefinitions.Count);
                Assert.Equal(3, row.Children.OfType<Control>().Count(control => control is Button or ToggleButton));

                Assert.True(model.PlayMove(new GoEngine.Core.Point(4, 4)));
                await HeadlessScreen.WaitAsync(
                    () => model.CanUndo && !model.IsThinking,
                    "ход игрока и ответ соперника не завершились");
                HeadlessScreen.Pump();

                var afterMoveWidth = host.Bounds.Width;
                var afterMoveHeight = host.Bounds.Height;

                HeadlessScreen.Click(window, undo);
                await HeadlessScreen.WaitAsync(
                    () => model.CanRedo && redo.IsVisible,
                    "телефонная «Вернуть» не показалась после отмены");
                HeadlessScreen.Pump();

                Assert.True(redo.IsEnabled, "телефонная «Вернуть» выключена после отмены");
                Assert.True(redo.Bounds.Height >= 48, $"высота {redo.Bounds.Height:F0} меньше 48");

                var rowTop = row.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value.Y;
                var redoTop = redo.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value.Y;
                var gap = redoTop - rowTop - row.Bounds.Height;

                Assert.True(gap >= 8 - 0.5, $"зазор до основного ряда {gap:F1} меньше 8");
                Assert.InRange(Math.Abs(host.Bounds.Width - afterMoveWidth), 0, 0.5);
                Assert.InRange(Math.Abs(host.Bounds.Height - afterMoveHeight), 0, 0.5);
                Assert.InRange(Math.Abs(host.Bounds.Width - beforeWidth), 0, 0.5);
                Assert.InRange(Math.Abs(host.Bounds.Height - beforeHeight), 0, 0.5);

                HeadlessScreen.Click(window, redo);
                await HeadlessScreen.WaitAsync(
                    () => !model.CanRedo && !redo.IsVisible,
                    "телефонная «Вернуть» не скрылась после возврата");
                HeadlessScreen.Pump();

                Assert.InRange(Math.Abs(host.Bounds.Width - afterMoveWidth), 0, 0.5);
                Assert.InRange(Math.Abs(host.Bounds.Height - afterMoveHeight), 0, 0.5);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Чипы_Формы_Цели_48_И_Зазор_8()
    {
        var model = ShapeScenarios.ProblemWithSeveralShapes();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ProblemView(model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var chips = ShapeChipStrip.Chips(view);

                Assert.NotEmpty(chips);
                Assert.All(
                    chips,
                    chip =>
                    {
                        Assert.True(chip.Bounds.Height >= 48, $"чип {chip.Content}: высота {chip.Bounds.Height:F0}");
                        Assert.True(chip.Margin.Right >= 8, $"чип {chip.Content}: правый зазор {chip.Margin.Right}");
                        Assert.True(chip.Margin.Bottom >= 8, $"чип {chip.Content}: нижний зазор {chip.Margin.Bottom}");
                    });
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Настройка_ИИ_Одна_Кнопка_Назад_Цель_48_И_Фокус_Виден()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var view = new AiSetupView(new AiSetupViewModel(settings, new Random(TestViewModel.Seed)));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var back = view.FindControl<Button>("AiSetupBackButton")!;
                var start = view.FindControl<Button>("StartButton")!;
                var levelWheel = view.FindControl<GoEngine.App.Controls.WheelPicker>("LevelWheel")!;

                Assert.True(levelWheel.Bounds.Height >= 240, "колесо уровня ниже пяти строк по 48");
                Assert.Equal("Уровень соперника: 30 кю", AutomationProperties.GetName(levelWheel));
                Assert.Null(view.FindControl<Button>("BackButton"));
                Assert.Null(view.FindControl<TextBlock>("TitleText"));
                Assert.Null(view.FindControl<TextBlock>("EyebrowText"));
                Assert.Equal(
                    1,
                    view.GetLogicalDescendants().OfType<Button>()
                        .Count(button => AutomationProperties.GetName(button) == "Назад"));
                Assert.True(back.Bounds.Width >= 48 && back.Bounds.Height >= 48, "цель «Назад» меньше 48");
                Assert.True(start.Bounds.Height >= 48, "цель «Начать партию» меньше 48");

                back.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                Assert.True(back.IsFocused, "кнопка «Назад» не получила фокус");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Заголовки_Секций_Настроек_Мелкие_Прописные_С_Трекингом()
    {
        // Макетный .section-label: 11 px, прописные, letter-spacing .1em (1.1 DIP).
        var view = new SettingsView(AppSettings.Default);
        var headings = new[] { "MaterialSectionLabel" };

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                foreach (var name in headings)
                {
                    var heading = view.FindControl<TextBlock>(name)!;
                    var text = heading.Text ?? string.Empty;

                    Assert.Equal(11d, heading.FontSize);
                    Assert.InRange(heading.LetterSpacing, 1.09, 1.11);
                    Assert.Equal(text.ToUpperInvariant(), text);
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Поля_И_Переключатели_Настроек_Имеют_Цель_48()
    {
        var view = new SettingsView(AppSettings.Default);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                foreach (var name in SettingsControlNames)
                {
                    var control = view.FindControl<Control>(name)!;

                    Assert.True(
                        control.Bounds.Height >= 48,
                        $"{name}: высота {control.Bounds.Height:F0} меньше 48");
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Кнопки_Темы_В_Меню_Цели_48()
    {
        var (_, shell) = CreateShell();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new AppMenuView(shell);
            view.ApplyLayout(HeadlessScreen.PhoneWidth);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                foreach (var name in ThemeButtonNames)
                {
                    var button = view.FindControl<Button>(name)!;

                    Assert.True(
                        button.Bounds.Height >= 48,
                        $"{name}: высота {button.Bounds.Height:F0} меньше 48");
                }

                Assert.Null(view.FindControl<Button>("SkinCedarButton"));
                Assert.Null(view.FindControl<Button>("SkinObsidianButton"));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Карточки_Главного_Экрана_Не_Меньше_48()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new HomeView();
            view.ApplyLayout(HeadlessScreen.PhoneWidth);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                foreach (var name in HomeCardNames)
                {
                    var card = view.FindControl<Button>(name)!;

                    Assert.True(
                        card.Bounds.Height >= 48,
                        $"{name}: высота {card.Bounds.Height:F0} меньше 48");
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Зазоры_В_Шапках_Задачи_Урока_И_Разбора_Не_Меньше_8()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            AssertHeaderGap(new ProblemView(new ProblemViewModel()), ProblemHeaderControls);
            AssertHeaderGap(new LessonView(new LessonViewModel()), LessonHeaderControls);
            AssertHeaderGap(new ReviewView(new ReviewViewModel()), ReviewHeaderControls);
        });
    }

    [Fact]
    public void Карточки_Панели_Партии_Помещают_Подписи_Действий()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        Assert.True(model.PlayMove(new GoEngine.Core.Point(4, 4)));
        Assert.True(model.Undo());

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, 1440, 900);

            try
            {
                var panel = view.FindControl<Border>("Panel")!;

                Assert.InRange(panel.Bounds.Width, 300, 320);

                foreach (var name in GamePanelCards)
                {
                    var card = view.FindControl<Border>(name)!;

                    Assert.True(
                        card.Bounds.Width >= 300,
                        $"{name}: ширина {card.Bounds.Width:F0} меньше 300");
                }

                foreach (var name in GameActionButtons)
                {
                    var button = view.FindControl<Control>(name)!;
                    var text = button.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();

                    Assert.NotNull(text);
                    Assert.True(button.Bounds.Width >= 84, $"{name}: ширина {button.Bounds.Width:F0} меньше 84");
                    Assert.True(
                        text!.Bounds.Width <= button.Bounds.Width - 2,
                        $"{name}: подпись {text.Bounds.Width:F0} не помещается в {button.Bounds.Width:F0}");
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Зазор_В_Верхней_Полосе_Партии_Не_Меньше_8()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var topBar = view.FindControl<Border>("GameTopBar")!;
                var buttons = TopBarButtons
                    .Select(name => view.FindControl<Control>(name)!)
                    .Select(button => new
                    {
                        Button = button,
                        Left = button.TranslatePoint(new Avalonia.Point(0, 0), topBar)!.Value.X,
                        Right = button.TranslatePoint(new Avalonia.Point(button.Bounds.Width, 0), topBar)!.Value.X
                    })
                    .OrderBy(item => item.Left)
                    .ToArray();

                for (var index = 1; index < buttons.Length; index++)
                {
                    var gap = buttons[index].Left - buttons[index - 1].Right;

                    Assert.True(
                        gap >= 8 - 0.5,
                        $"{buttons[index - 1].Button.Name} — {buttons[index].Button.Name}: зазор {gap:F1} меньше 8");
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Зазор_Между_Кнопками_Настроек_Не_Меньше_8()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new SettingsView(AppSettings.Default);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var cancel = view.FindControl<Button>("CancelButton")!;
                var save = view.FindControl<Button>("SaveButton")!;
                var gap = save.Bounds.Left - cancel.Bounds.Right;

                Assert.True(gap >= 8 - 0.5, $"кнопки настроек: зазор {gap:F1} меньше 8");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Кнопки_Настроек_На_Телефоне_Равной_Ширины_И_Заполняют_Колонки()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new SettingsView(AppSettings.Default);
            view.ApplyLayout(380);
            var window = HeadlessScreen.Show(view, 380, 780);

            try
            {
                var footer = view.FindControl<Grid>("FooterButtons")!;
                var cancel = view.FindControl<Button>("CancelButton")!;
                var save = view.FindControl<Button>("SaveButton")!;

                Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, cancel.HorizontalAlignment);
                Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, save.HorizontalAlignment);
                Assert.Equal(Avalonia.Layout.HorizontalAlignment.Center, cancel.HorizontalContentAlignment);
                Assert.Equal(Avalonia.Layout.HorizontalAlignment.Center, save.HorizontalContentAlignment);
                Assert.Equal(cancel.Bounds.Width, save.Bounds.Width, 1);
                Assert.Equal(8d, save.Bounds.Left - cancel.Bounds.Right, 1);
                Assert.Equal(footer.Bounds.Width, cancel.Bounds.Width + save.Bounds.Width + 8, 2);
                AssertCentered(cancel);
                AssertCentered(save);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Сегменты_Меню_Растянуты_И_Центрированы()
    {
        var (_, shell) = CreateShell();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new AppMenuView(shell);
            view.ApplyLayout(HeadlessScreen.PhoneWidth);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var border = view.FindControl<Border>("ThemeSegments")!;
                var grid = Assert.IsType<Grid>(border.Child);
                var buttons = ThemeButtonNames
                    .Select(name => view.FindControl<Button>(name)!)
                    .ToArray();
                var columnWidth = (grid.Bounds.Width - (grid.ColumnSpacing * 2)) / 3;

                Assert.All(
                    buttons,
                    button =>
                    {
                        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, button.HorizontalAlignment);
                        Assert.InRange(button.Bounds.Width, columnWidth - 2, columnWidth + 2);
                        AssertCentered(button);
                    });
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Вкладки_Обучения_На_Телефоне_Растянуты_И_Центрированы()
    {
        var (_, shell) = CreateShell();
        shell.ShowStudy(StudyPart.Lessons);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var grid = view.FindControl<Grid>("StudyTabsGrid")!;
                var buttons = StudyTabNames
                    .Select(name => view.FindControl<Button>(name)!)
                    .ToArray();
                var columnWidth = (grid.Bounds.Width - (grid.ColumnSpacing * 2)) / 3;

                Assert.All(
                    buttons,
                    button =>
                    {
                        Assert.True(button.IsVisible, $"{button.Name} не видна");
                        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, button.HorizontalAlignment);
                        Assert.InRange(button.Bounds.Width, columnWidth - 2, columnWidth + 2);
                        AssertCentered(button);
                    });
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Проверяет, что центр подписи совпадает с центром кнопки.</summary>
    /// <param name="button">Кнопка с текстовой подписью.</param>
    private static void AssertCentered(Button button)
    {
        var text = button.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();

        Assert.NotNull(text);
        var center = text!.TranslatePoint(new Avalonia.Point(text.Bounds.Width / 2, text.Bounds.Height / 2), button);

        Assert.NotNull(center);
        Assert.InRange(center!.Value.X, (button.Bounds.Width / 2) - 2, (button.Bounds.Width / 2) + 2);
        Assert.InRange(center.Value.Y, (button.Bounds.Height / 2) - 2, (button.Bounds.Height / 2) + 2);
    }

    /// <summary>Проверяет зазор 8 между соседними элементами шапки панели.</summary>
    /// <param name="view">Вид раздела.</param>
    /// <param name="controls">Имена элементов слева направо.</param>
    private static void AssertHeaderGap(UserControl view, string[] controls)
    {
        var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

        try
        {
            var elements = controls
                .Select(name => view.FindControl<Control>(name)!)
                .OrderBy(control => control.Bounds.Left)
                .ToArray();

            Assert.Equal(controls.Length, elements.Length);

            for (var index = 1; index < elements.Length; index++)
            {
                var gap = elements[index].Bounds.Left - elements[index - 1].Bounds.Right;

                Assert.True(
                    gap >= 8 - 0.5,
                    $"{view.GetType().Name}: {elements[index - 1].Name} — {elements[index].Name}: зазор {gap:F1} меньше 8");
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Цвет фона части шаблона кнопки.</summary>
    /// <param name="face">ContentPresenter шаблона.</param>
    /// <returns>Цвет фона.</returns>
    private static Color FaceBackground(ContentPresenter face) => ColorOf(face.Background, "фон");

    /// <summary>Цвет рамки части шаблона кнопки.</summary>
    /// <param name="face">ContentPresenter шаблона.</param>
    /// <returns>Цвет рамки.</returns>
    private static Color FaceBorder(ContentPresenter face) => ColorOf(face.BorderBrush, "рамка");

    /// <summary>Цвет сплошной кисти с понятной ошибкой, если кисть не сплошная.</summary>
    /// <param name="brush">Кисть.</param>
    /// <param name="what">Что это за кисть.</param>
    /// <returns>Цвет.</returns>
    private static Color ColorOf(IBrush? brush, string what)
    {
        Assert.True(brush is ISolidColorBrush, $"{what}: кисть не задана или не сплошная");

        return ((ISolidColorBrush)brush!).Color;
    }

    /// <summary>Контраст двух цветов по WCAG 2.x.</summary>
    /// <param name="first">Первый цвет.</param>
    /// <param name="second">Второй цвет.</param>
    /// <returns>Отношение контраста от 1 до 21.</returns>
    private static double ContrastRatio(Color first, Color second)
    {
        var firstLuminance = Luminance(first);
        var secondLuminance = Luminance(second);
        var lighter = Math.Max(firstLuminance, secondLuminance);
        var darker = Math.Min(firstLuminance, secondLuminance);

        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>Относительная яркость цвета по WCAG 2.x.</summary>
    /// <param name="color">Цвет.</param>
    /// <returns>Яркость от 0 до 1.</returns>
    private static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            var part = value / 255.0;

            return part <= 0.03928 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }

    /// <summary>Часть шаблона кнопки, на которой нарисованы фон и рамка.</summary>
    /// <typeparam name="T">Тип кнопки.</typeparam>
    /// <param name="button">Кнопка или переключатель.</param>
    /// <returns>ContentPresenter шаблона.</returns>
    private static ContentPresenter Face<T>(T button)
        where T : Button
    {
        var face = button.GetVisualDescendants()
            .OfType<ContentPresenter>()
            .FirstOrDefault(presenter => presenter.Name == "PART_ContentPresenter");

        Assert.NotNull(face);

        return face!;
    }

    /// <summary>Слепок состояния партии: позиция, ходы, очередь, статус и счёт.</summary>
    /// <param name="model">Модель представления.</param>
    /// <returns>Строка, по которой сравниваются состояния до отмены и после возврата.</returns>
    private static string Snapshot(MainViewModel model) =>
        string.Join('|', model.Board, model.MoveNumber, model.ToMove, model.Status, model.Score, model.Captures);

    /// <summary>Собирает модель оболочки для проверок.</summary>
    /// <returns>Настройки и модель оболочки.</returns>
    private static (AppSettings Settings, ShellViewModel Shell) CreateShell()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));

        return (settings, shell);
    }
}

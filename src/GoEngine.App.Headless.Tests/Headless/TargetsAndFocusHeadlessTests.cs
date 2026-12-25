using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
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
    /// <summary>Поля и сегменты настроек, у которых проверяется высота цели.</summary>
    private static readonly string[] SettingsControlNames =
    [
        "SizeBox", "LevelBox", "ColorBox", "KomiBox", "SoundBox",
        "ThemeSystemButton", "ThemeLightButton", "ThemeDarkButton",
        "ScoringJapaneseButton", "ScoringChineseButton",
        "MaterialAutoButton", "MaterialCedarButton", "MaterialObsidianButton"
    ];

    /// <summary>Кнопки нижней навигации телефона.</summary>
    private static readonly string[] NavigationButtonNames =
        ["NavGameButton", "NavNetworkButton", "NavLessonButton", "NavMenuButton"];

    /// <summary>Карточки главного экрана.</summary>
    private static readonly string[] HomeCardNames = ["AiCard", "NetworkCard", "LessonCard", "MenuCard"];

    /// <summary>Кнопки верхней полосы партии слева направо.</summary>
    private static readonly string[] TopBarButtons =
        ["BackToHomeButton", "TurnPill", "DetailsButton", "SettingsButton"];

    /// <summary>Карточки компактной панели партии.</summary>
    private static readonly string[] GamePanelCards = ["TurnCard", "ScoreCard", "ActionsCard"];

    /// <summary>Кнопки действий партии в панели.</summary>
    private static readonly string[] GameActionButtons = ["PassButton", "UndoButton", "TerritoryButton"];

    /// <summary>Элементы шапки задачи слева направо.</summary>
    private static readonly string[] ProblemHeaderControls = ["PreviousButton", "ProblemBox", "NextButton"];

    /// <summary>Элементы шапки урока слева направо.</summary>
    private static readonly string[] LessonHeaderControls =
        ["PreviousLessonButton", "LessonBox", "NextLessonButton", "GlossaryButton"];

    /// <summary>Элементы шапки разбора слева направо.</summary>
    private static readonly string[] ReviewHeaderControls =
        ["PreviousGameButton", "GameBox", "NextGameButton", "GlossaryButton"];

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
        var (_, shell) = CreateShell();
        shell.ShowGame();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var toggle = view.FindControl<ToggleButton>("GameModeButton")!;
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
        var view = new SettingsView(AppSettings.Default);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var box = view.FindControl<ComboBox>("SizeBox")!;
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
                var segment = view.FindControl<Button>("ThemeDarkButton")!;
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
    public void Выбранный_Раздел_Навигации_Озвучен_Словом()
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
                var game = view.FindControl<Button>("NavGameButton")!;
                var lesson = view.FindControl<Button>("NavLessonButton")!;

                Assert.Equal("выбрано", AutomationProperties.GetItemStatus(game));
                Assert.Equal("не выбрано", AutomationProperties.GetItemStatus(lesson));

                shell.ShowLessons();
                HeadlessScreen.Pump();

                Assert.Equal("не выбрано", AutomationProperties.GetItemStatus(game));
                Assert.Equal("выбрано", AutomationProperties.GetItemStatus(lesson));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Выбранный_Сетевой_Раздел_Навигации_Озвучен_Словом()
    {
        var (_, shell) = CreateShell();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var network = view.FindControl<Button>("NavNetworkButton")!;

                Assert.Equal("не выбрано", AutomationProperties.GetItemStatus(network));

                shell.SetNetworkSection(true);
                HeadlessScreen.Pump();

                Assert.Equal("выбрано", AutomationProperties.GetItemStatus(network));

                shell.SetNetworkSection(false);
                HeadlessScreen.Pump();

                Assert.Equal("не выбрано", AutomationProperties.GetItemStatus(network));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData("Партия", "NavGameButton")]
    [InlineData("Обучение", "NavLessonButton")]
    public void Сетевой_Слой_Оставляет_Один_Выбранный_Раздел(string section, string expectedButton)
    {
        var (_, shell) = CreateShell();

        if (section == "Партия")
        {
            shell.ShowGame();
        }
        else
        {
            shell.ShowLessons();
        }

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var buttons = NavigationButtonNames
                    .Select(name => view.FindControl<Button>(name)!)
                    .ToArray();

                Assert.Equal(expectedButton, Assert.Single(Selected(buttons)).Name);

                shell.SetNetworkSection(true);
                HeadlessScreen.Pump();

                Assert.Equal("NavNetworkButton", Assert.Single(Selected(buttons)).Name);
                Assert.Equal("NavNetworkButton", Assert.Single(Active(buttons)).Name);

                shell.SetNetworkSection(false);
                HeadlessScreen.Pump();

                Assert.Equal(expectedButton, Assert.Single(Selected(buttons)).Name);
                Assert.Equal(expectedButton, Assert.Single(Active(buttons)).Name);
            }
            finally
            {
                window.Close();
            }

            static Button[] Selected(Button[] navButtons) => navButtons
                .Where(button => AutomationProperties.GetItemStatus(button) == "выбрано")
                .ToArray();

            static Button[] Active(Button[] navButtons) => navButtons
                .Where(button => button.Classes.Contains("active"))
                .ToArray();
        });
    }

    [Fact]
    public void Меню_Партии_Открывается_И_Закрывается_Одним_Нажатием()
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
                HeadlessScreen.Click(window, view.FindControl<Button>("MobileMenuButton")!);

                Assert.True(view.IsMenuShown, "меню не открылось одним нажатием");

                // Затемнение лежит под шторкой: верхний левый угол свободен от карточки меню,
                // поэтому нажатие попадает именно в подложку, как у игрока на телефоне.
                HeadlessScreen.ClickAt(window, view.FindControl<Button>("MenuBackdrop")!, new Avalonia.Point(10, 10));

                Assert.False(view.IsMenuShown, "меню не закрылось одним нажатием");
            }
            finally
            {
                window.Close();
            }
        });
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

                HeadlessScreen.Click(window, view.FindControl<Button>("MobileDetailsButton")!);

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
    public void Заголовки_Секций_Настроек_Мелкие_Прописные_С_Трекингом()
    {
        // Макетный .section-label: 11 px, прописные, letter-spacing .1em (1.1 DIP).
        var view = new SettingsView(AppSettings.Default);
        var headings = new[]
        {
            "ThemeSectionLabel", "GameSectionLabel", "ScoringSectionLabel", "MaterialSectionLabel"
        };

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
    public void Нижняя_Навигация_Цели_48_И_Зазор_8()
    {
        var (_, shell) = CreateShell();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var buttons = NavigationButtonNames
                    .Select(name => view.FindControl<Button>(name)!)
                    .OrderBy(button => button.Bounds.Left)
                    .ToArray();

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

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoEngine.Multiplayer;
using Point = Avalonia.Point;

namespace GoEngine.App.Headless.Tests;

/// <summary>Форма кнопок, сегментов и шторок со стилями в headless-платформе.</summary>
/// <remarks>
/// Регрессия редизайна раунда 2: круглая кнопка при наведении и нажатии становилась квадратной,
/// сегменты не занимали колонку, а локальный Padding шторки настроек перебивал поля макета.
/// Проверяется фактический <c>ContentPresenter</c> шаблона: радиус лица обязан совпадать с ролью
/// и не меняться в состояниях, а кнопки на телефоне — растягиваться и центрировать подпись.
/// </remarks>
public sealed class ButtonShapeHeadlessTests
{
    /// <summary>Кнопки материала доски в настройках.</summary>
    private static readonly string[] MaterialButtonNames =
        ["MaterialAutoButton", "MaterialCedarButton", "MaterialObsidianButton"];

    /// <summary>Кнопки размера доски в настройке ИИ.</summary>
    private static readonly string[] SizeButtonNames =
        ["Size9Button", "Size13Button", "Size19Button"];

    /// <summary>Иконочные кнопки разбора партии.</summary>
    private static readonly string[] ReviewIconButtonNames =
        ["HintButton", "ResetButton"];

    /// <summary>Кнопки размера доски в сетевом лобби.</summary>
    private static readonly string[] LobbySizeButtonNames =
        ["Size9Button", "Size13Button", "Size19Button"];

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Роли_Кнопок_Сохраняют_Радиус_Лица_В_Состояниях(string themeName)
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
                foreach (var (width, height) in new[] { (920d, 720d), (380d, 780d) })
                {
                    AssertRoleShapes(width, height);
                }
            }
            finally
            {
                application.RequestedThemeVariant = previousTheme;
            }
        });
    }

    [Fact]
    public void Компактные_Сегменты_Концентрические_И_Сохраняют_Радиус_В_Выборе()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var first = MakeButton("app-seg-btn compact", "Девять");
            var second = MakeButton("app-seg-btn compact", "Тринадцать");
            Grid.SetColumn(second, 1);
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
            grid.Children.Add(first);
            grid.Children.Add(second);
            var container = new Border { Child = grid };
            container.Classes.Add("app-segmented");
            container.Classes.Add("compact");

            var window = HeadlessScreen.Show(container, 360, 200);

            try
            {
                Assert.Equal(new CornerRadius(12), container.CornerRadius);
                Assert.Equal(new Thickness(3), container.Padding);
                Assert.Equal(9, first.CornerRadius.TopLeft);
                Assert.Equal(9, Face(first).CornerRadius.TopLeft);

                first.Classes.Set("selected", true);
                HeadlessScreen.Pump();

                Assert.Equal(9, first.CornerRadius.TopLeft);
                Assert.Equal(9, Face(first).CornerRadius.TopLeft);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Сегменты_Настроек_Занимают_Колонку_И_Центрированы()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new SettingsView(AppSettings.Default);
            view.ApplyLayout(360);
            var window = HeadlessScreen.Show(view, 360, 780);

            try
            {
                var border = view.FindControl<Border>("MaterialSegments")!;
                var grid = Assert.IsType<Grid>(border.Child);
                var buttons = MaterialButtonNames
                    .Select(name => view.FindControl<Button>(name)!)
                    .ToArray();

                Assert.All(
                    buttons,
                    button =>
                    {
                        Assert.Equal(HorizontalAlignment.Stretch, button.HorizontalAlignment);
                        Assert.Equal(HorizontalAlignment.Center, button.HorizontalContentAlignment);
                        AssertSegmentFillsColumn(button, grid, 3, grid.ColumnSpacing);
                        AssertCentered(button);
                        Assert.Equal(9, Face(button).CornerRadius.TopLeft);
                    });
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Сегменты_Настройки_ИИ_Занимают_Колонку_И_Центрированы()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
            var view = new AiSetupView(new AiSetupViewModel(settings, new Random(TestViewModel.Seed)));
            var window = HeadlessScreen.Show(view, 380, 780);

            try
            {
                var border = view.FindControl<Border>("SizeSegments")!;
                var grid = Assert.IsType<Grid>(border.Child);
                var buttons = SizeButtonNames
                    .Select(name => view.FindControl<Button>(name)!)
                    .ToArray();

                Assert.All(
                    buttons,
                    button =>
                    {
                        Assert.Equal(HorizontalAlignment.Stretch, button.HorizontalAlignment);
                        AssertSegmentFillsColumn(button, grid, 3, grid.ColumnSpacing);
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
    public void Сегменты_Лобби_Занимают_Колонку_И_Центрированы()
    {
        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
            using var game = new MainViewModel(settings, new Random(TestViewModel.Seed));
            await using var lobby = new NetworkLobbyViewModel(
                game,
                new Random(TestViewModel.Seed),
                new MultiplayerOptions { DiscoveryPort = 0, PreferredTcpPort = 0 });
            var view = new NetworkLobbyView(lobby);
            view.ApplyLayout(380);
            var window = HeadlessScreen.Show(view, 380, 780);

            try
            {
                var border = view.FindControl<Border>("BoardSizeSegments")!;
                var grid = Assert.IsType<Grid>(border.Child);
                var buttons = LobbySizeButtonNames
                    .Select(name => view.FindControl<Button>(name)!)
                    .ToArray();

                Assert.All(
                    buttons,
                    button =>
                    {
                        Assert.Equal(HorizontalAlignment.Stretch, button.HorizontalAlignment);
                        AssertSegmentFillsColumn(button, grid, 3, grid.ColumnSpacing);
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
    public void Приглашение_На_Телефоне_Растягивает_Кнопки_И_Центрирует_Подписи()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var banner = new UpdateBanner { IsVisible = true };
            banner.IsTouch = true;
            var later = banner.FindControl<Button>("LaterButton")!;
            var update = banner.FindControl<Button>("UpdateNowButton")!;
            later.IsVisible = true;
            update.IsVisible = true;

            var window = HeadlessScreen.Show(banner, 360, 780);

            try
            {
                foreach (var button in new[] { later, update })
                {
                    Assert.Contains("touch", button.Classes);
                    Assert.Equal(HorizontalAlignment.Stretch, button.HorizontalAlignment);
                    Assert.Equal(HorizontalAlignment.Center, button.HorizontalContentAlignment);
                    Assert.True(button.Bounds.Height >= 48, $"{button.Name}: высота {button.Bounds.Height:F0} меньше 48");
                    AssertCentered(button);
                    Assert.Equal(12, Face(button).CornerRadius.TopLeft);
                }

                Assert.Equal(later.Bounds.Width, update.Bounds.Width, 1);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Иконочные_Кнопки_Разбора_Круглые_И_Целятся_48()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ReviewView();
            var window = HeadlessScreen.Show(view, 920, 720);

            try
            {
                foreach (var name in ReviewIconButtonNames)
                {
                    var button = view.FindControl<Button>(name)!;

                    Assert.Contains("app-icon-btn", button.Classes);
                    Assert.DoesNotContain("app-icon", button.Classes);
                    Assert.Equal(48, button.Bounds.Width, 1);
                    Assert.Equal(48, button.Bounds.Height, 1);
                    Assert.True(
                        Face(button).CornerRadius.TopLeft >= 999,
                        $"{name}: радиус лица {Face(button).CornerRadius.TopLeft}");
                }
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
    public void Кнопка_Меню_Партии_Круглая_48_И_Без_Квадратного_Адорнера(string themeName)
    {
        // Регрессия задачи 5: отдельная кнопка меню — такая же круглая 48×48 цель, как
        // «Подробности» и «Настройки», и в фокусе с клавиатуры не получает квадратный адорнер.
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var application = Application.Current!;
            var previousTheme = application.RequestedThemeVariant;
            application.RequestedThemeVariant = themeName == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            HeadlessScreen.Pump();

            try
            {
                foreach (var (width, height) in new[] { (920d, 720d), (380d, 780d) })
                {
                    var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
                    var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
                    var view = new BoardView(settings, viewModel: model);
                    var window = HeadlessScreen.Show(view, width, height);

                    try
                    {
                        var button = view.FindControl<Button>("GameMenuButton")!;

                        Assert.Contains("app-icon-btn", button.Classes);
                        Assert.Equal(48, button.Bounds.Width, 1);
                        Assert.Equal(48, button.Bounds.Height, 1);
                        AssertShape(button, 999);

                        button.Focus(NavigationMethod.Tab);
                        HeadlessScreen.Pump();
                        Assert.True(button.IsFocused, "кнопка «Меню партии» не получила фокус");
                        AssertShape(button, 999);
                        AssertNoFocusAdorner(button);

                        view.ShowMenu();
                        HeadlessScreen.Pump();
                        AssertShape(button, 999);
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            }
            finally
            {
                application.RequestedThemeVariant = previousTheme;
            }
        });
    }

    [Fact]
    public void Шторка_Настроек_На_Телефоне_Имеет_Поля_А_На_Столе_Без_Лишних()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            AssertSettingsDialogPadding(360, 780, new Thickness(16, 18, 16, 22), expectBottomSheet: true);
            AssertSettingsDialogPadding(1280, 800, new Thickness(0), expectBottomSheet: false);
        });
    }

    [Fact]
    public void Пилюля_Хода_На_360_Не_Выталкивает_Кнопки_Шапки()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
            var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, 360, 780);

            try
            {
                view.FindControl<TextBlock>("TurnPillText")!.Text =
                    "Ход 1234 · Чёрные — очень длинная строка хода для проверки шапки";
                HeadlessScreen.Pump();
                window.UpdateLayout();
                HeadlessScreen.Pump();

                var details = view.FindControl<Button>("DetailsButton")!;
                var settingsButton = view.FindControl<Button>("SettingsButton")!;
                var menuButton = view.FindControl<Button>("GameMenuButton")!;
                var host = view.FindControl<Grid>("TurnPillHost")!;

                Assert.True(details.Bounds.Width >= 48, $"Подробности: ширина {details.Bounds.Width:F0}");
                Assert.True(settingsButton.Bounds.Width >= 48, $"Настройки: ширина {settingsButton.Bounds.Width:F0}");
                Assert.True(menuButton.Bounds.Width >= 48, $"Меню партии: ширина {menuButton.Bounds.Width:F0}");

                var right = menuButton.TranslatePoint(new Point(menuButton.Bounds.Width, 0), view)!.Value.X;
                Assert.True(right <= 360 + 0.5, $"кнопка «Меню партии» вышла за экран 360: правый край {right:F1}");

                var hostRight = host.TranslatePoint(new Point(host.Bounds.Width, 0), view)!.Value.X;
                var detailsLeft = details.TranslatePoint(new Point(0, 0), view)!.Value.X;
                Assert.True(hostRight <= detailsLeft + 0.5, $"пилюля ({hostRight:F1}) налезает на кнопки ({detailsLeft:F1})");

                // Четвёртая круглая кнопка встала правее «Настроек», не перекрывая их.
                // В компактной шапке зазор 4 при целях 48×48: так на 360 dp пилюле хода
                // достаётся 108 DIP под текст — хватает широким шрифтам Linux (98 DIP).
                var settingsRight = settingsButton.TranslatePoint(new Point(settingsButton.Bounds.Width, 0), view)!.Value.X;
                var menuLeft = menuButton.TranslatePoint(new Point(0, 0), view)!.Value.X;
                Assert.True(menuLeft >= settingsRight + 4 - 0.5, $"зазор «Настройки» — «Меню партии» {menuLeft - settingsRight:F1} меньше 4");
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
    public void Кнопки_В_Клавиатурном_Фокусе_Не_Получают_Системный_Квадратный_Адорнер(string themeName)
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
                var primary = MakeButton("app-primary", "Сохранить");
                var action = MakeButton("app-action", "Действие");
                var ghost = MakeButton("app-ghost", "Отмена");
                var iconButton = MakeButton("app-icon-btn", "×");
                var toggle = MakeToggle("app-action", "Переключатель");
                var stack = new StackPanel { Spacing = 8, Margin = new Thickness(12) };
                foreach (var control in new Control[] { primary, action, ghost, iconButton, toggle })
                {
                    stack.Children.Add(control);
                }

                var window = HeadlessScreen.Show(stack, 920, 720);

                try
                {
                    // Normal и наведение/нажатие: квадратного адорнера быть не должно ни в одном состоянии.
                    AssertShape(iconButton, 999);
                    AssertNoFocusAdorner(iconButton);

                    HeadlessScreen.MoveTo(window, iconButton, new Point(iconButton.Bounds.Width / 2, iconButton.Bounds.Height / 2));
                    Assert.True(iconButton.IsPointerOver, "наведение не попало в круглую кнопку");
                    AssertShape(iconButton, 999);
                    AssertNoFocusAdorner(iconButton);

                    HeadlessScreen.PressAt(window, iconButton, new Point(iconButton.Bounds.Width / 2, iconButton.Bounds.Height / 2));
                    AssertShape(iconButton, 999);
                    AssertNoFocusAdorner(iconButton);
                    HeadlessScreen.ReleaseAt(window, iconButton, new Point(iconButton.Bounds.Width + 60, 0));

                    // Регрессия задачи 4: Fluent при фокусе с клавиатуры (NavigationMethod.Tab) добавлял
                    // в AdornerLayer прямоугольную рамку Border без скругления — круглый крестик
                    // оказывался в чёрном (светлая тема) или белом (тёмная) квадрате, а кнопки
                    // диалогов получали лишний квадрат поверх своей рамки фокуса 2 DIP.
                    foreach (var (button, radius) in new (Button Button, double Radius)[]
                    {
                        (primary, 12),
                        (ghost, 12),
                        (iconButton, 999),
                        (action, 12),
                        (toggle, 12)
                    })
                    {
                        button.Focus(NavigationMethod.Tab);
                        HeadlessScreen.Pump();

                        Assert.True(button.IsFocused, $"кнопка «{button.Content}» не получила фокус с клавиатуры");
                        AssertShape(button, radius);
                        AssertNoFocusAdorner(button);
                        Assert.Equal(new Thickness(2), Face(button).BorderThickness);
                    }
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

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Крестик_Подробностей_В_Фокусе_Круглый_И_Без_Квадратного_Адорнера(string themeName)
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
                var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
                var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
                var view = new BoardView(settings, viewModel: model);
                var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

                try
                {
                    model.StartGame();
                    HeadlessScreen.Pump();
                    view.ShowDetails();
                    HeadlessScreen.Pump();

                    var close = view.FindControl<Button>("DetailsCloseIconButton")!;

                    Assert.True(close.IsFocused, "фокус не перешёл на крестик подробностей");
                    AssertShape(close, 999);
                    AssertNoFocusAdorner(close);
                    Assert.Equal(new Thickness(2), Face(close).BorderThickness);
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

    [Theory]
    [InlineData("Light", 920d, 720d)]
    [InlineData("Light", 380d, 780d)]
    [InlineData("Dark", 920d, 720d)]
    [InlineData("Dark", 380d, 780d)]
    public void Кнопки_Настроек_Не_Получают_Лишний_Квадрат_В_Фокусе(string themeName, double width, double height)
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
                var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
                var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
                var view = new BoardView(settings, viewModel: model);
                var window = HeadlessScreen.Show(view, width, height);

                try
                {
                    model.StartGame();
                    HeadlessScreen.Pump();
                    view.ShowSettingsModal();
                    HeadlessScreen.Pump();

                    var area = view.FindControl<SettingsView>("SettingsArea")!;
                    var save = area.FindControl<Button>("SaveButton")!;
                    var cancel = area.FindControl<Button>("CancelButton")!;

                    Assert.True(view.IsSettingsShown, "настройки не открылись");
                    Assert.True(save.IsFocused, "при открытии «Настроек» фокус не перешёл на «Сохранить»");

                    foreach (var button in new[] { save, cancel })
                    {
                        // Обычное состояние: радиус 12, квадратной подложки и адорнера нет.
                        AssertShape(button, 12);
                        AssertNoFocusAdorner(button);

                        // Фокус с клавиатуры: раньше здесь поверх кнопки появлялась системная
                        // квадратная рамка Fluent, и «Сохранить»/«Отмена» выглядели в лишнем квадрате.
                        button.Focus(NavigationMethod.Tab);
                        HeadlessScreen.Pump();

                        Assert.True(button.IsFocused, $"кнопка «{button.Content}» не получила фокус с клавиатуры");
                        AssertShape(button, 12);
                        AssertNoFocusAdorner(button);
                        Assert.Equal(new Thickness(2), Face(button).BorderThickness);

                        // Наведение и нажатие: форма та же, квадратного артефакта нет.
                        var center = new Point(button.Bounds.Width / 2, button.Bounds.Height / 2);
                        HeadlessScreen.MoveTo(window, button, center);
                        AssertShape(button, 12);
                        AssertNoFocusAdorner(button);

                        HeadlessScreen.PressAt(window, button, center);
                        AssertShape(button, 12);
                        AssertNoFocusAdorner(button);
                        HeadlessScreen.ReleaseAt(window, button, new Point(button.Bounds.Width + 80, center.Y));
                        Assert.True(view.IsSettingsShown, "отпускание вне кнопки не должно закрывать настройки");
                    }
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

    /// <summary>Проверяет, что в AdornerLayer нет видимой системной рамки фокуса вокруг элемента.</summary>
    /// <param name="control">Элемент в фокусе.</param>
    private static void AssertNoFocusAdorner(Control control)
    {
        var layer = AdornerLayer.GetAdornerLayer(control);

        Assert.NotNull(layer);
        var visible = layer!.Children
            .OfType<Control>()
            .Where(child => child.IsVisible && child.Bounds.Width > 0 && child.Bounds.Height > 0)
            .ToArray();

        Assert.True(
            visible.Length == 0,
            $"«{control.Name ?? control.GetType().Name}» в фокусе получил системную квадратную рамку: {string.Join(", ", visible.Select(child => child.GetType().Name))}");
    }

    /// <summary>Строит набор кнопок всех ролей и проверяет радиус и его неизменность в состояниях.</summary>
    /// <param name="width">Ширина окна.</param>
    /// <param name="height">Высота окна.</param>
    private static void AssertRoleShapes(double width, double height)
    {
        var primary = MakeButton("app-primary", "Сохранить");
        var action = MakeButton("app-action", "Действие");
        var ghost = MakeButton("app-ghost", "Отмена");
        var toggle = MakeToggle("app-toggle", "Территория");
        var toggleAction = MakeToggle("app-action", "Переключатель");
        var firstSegment = MakeButton("app-seg-btn", "Девять");
        var secondSegment = MakeButton("app-seg-btn", "Тринадцать");
        Grid.SetColumn(secondSegment, 1);
        var segmentGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 4 };
        segmentGrid.Children.Add(firstSegment);
        segmentGrid.Children.Add(secondSegment);
        var segmented = new Border { Child = segmentGrid };
        segmented.Classes.Add("app-segmented");
        var iconButton = MakeButton("app-icon-btn", "×");
        var chip = MakeButton("app-chip", "Чип");

        var stack = new StackPanel { Spacing = 8, Margin = new Thickness(12) };
        foreach (var control in new Control[]
        {
            primary, action, ghost, toggle, toggleAction, segmented, iconButton, chip
        })
        {
            stack.Children.Add(control);
        }

        var window = HeadlessScreen.Show(stack, width, height);

        try
        {
            AssertShape(primary, 12);
            AssertShape(action, 12);
            AssertShape(ghost, 12);
            AssertShape(toggle, 12);
            AssertShape(toggleAction, 12);
            AssertShape(firstSegment, 10);
            AssertShape(secondSegment, 10);
            AssertShape(iconButton, 999);
            AssertShape(chip, 999);

            HeadlessScreen.MoveTo(window, primary, new Point(primary.Bounds.Width / 2, primary.Bounds.Height / 2));
            Assert.True(primary.IsPointerOver, "наведение не попало в кнопку");
            AssertShape(primary, 12);

            HeadlessScreen.PressAt(window, primary, new Point(primary.Bounds.Width / 2, primary.Bounds.Height / 2));
            AssertShape(primary, 12);
            HeadlessScreen.ReleaseAt(window, primary, new Point(primary.Bounds.Width / 2, primary.Bounds.Height / 2));

            firstSegment.Classes.Set("selected", true);
            HeadlessScreen.Pump();
            AssertShape(firstSegment, 10);

            toggle.IsChecked = true;
            HeadlessScreen.Pump();
            AssertShape(toggle, 12);

            primary.Focus(NavigationMethod.Tab);
            HeadlessScreen.Pump();
            Assert.True(primary.IsFocused, "кнопка не получила фокус");
            AssertShape(primary, 12);

            primary.IsEnabled = false;
            HeadlessScreen.Pump();
            AssertShape(primary, 12);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Проверяет радиус самой кнопки и её лица в шаблоне.</summary>
    /// <param name="button">Кнопка.</param>
    /// <param name="expected">Ожидаемый радиус.</param>
    private static void AssertShape(Button button, double expected)
    {
        Assert.Equal(expected, button.CornerRadius.TopLeft);
        Assert.Equal(expected, Face(button).CornerRadius.TopLeft);
    }

    /// <summary>Открывает настройки партии и проверяет фактические поля диалога.</summary>
    /// <param name="width">Ширина окна.</param>
    /// <param name="height">Высота окна.</param>
    /// <param name="expectedPadding">Ожидаемые поля.</param>
    /// <param name="expectBottomSheet">Ожидается ли форма шторки.</param>
    private static void AssertSettingsDialogPadding(
        double width,
        double height,
        Thickness expectedPadding,
        bool expectBottomSheet)
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var view = new BoardView(settings, viewModel: model);
        var window = HeadlessScreen.Show(view, width, height);

        try
        {
            HeadlessScreen.Click(window, view.FindControl<Button>("SettingsButton")!);
            HeadlessScreen.Pump();

            var dialog = view.FindControl<Border>("SettingsDialog")!;

            Assert.True(view.IsSettingsShown, "настройки не открылись");
            Assert.Equal(expectBottomSheet, dialog.Classes.Contains("bottom-sheet"));
            Assert.Equal(expectedPadding, dialog.Padding);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Проверяет, что сегмент растянут на ширину колонки своей сетки.</summary>
    /// <param name="button">Кнопка-сегмент.</param>
    /// <param name="grid">Сетка колонок сегмента.</param>
    /// <param name="columns">Число колонок.</param>
    /// <param name="spacing">Зазор между колонками.</param>
    /// <remarks>
    /// Ширина колонки считается по весу её звёздной величины: у «Настроек» колонка «Как в
    /// оформлении» шире остальных (длинная подпись на Linux-шрифтах), у остальных сегментов
    /// веса равны и формула совпадает с делением на число колонок.
    /// </remarks>
    private static void AssertSegmentFillsColumn(Button button, Grid grid, int columns, double spacing)
    {
        Assert.Equal(columns, grid.ColumnDefinitions.Count);

        var totalWeight = 0.0;
        foreach (var definition in grid.ColumnDefinitions)
        {
            Assert.Equal(GridUnitType.Star, definition.Width.GridUnitType);
            totalWeight += definition.Width.Value;
        }

        var column = Grid.GetColumn(button);
        var weight = grid.ColumnDefinitions[column].Width.Value;
        var columnWidth = (grid.Bounds.Width - (spacing * (columns - 1))) * weight / totalWeight;
        var occupied = button.Bounds.Width + button.Margin.Left + button.Margin.Right;

        Assert.InRange(occupied, columnWidth - 2, columnWidth + 2);
    }

    /// <summary>Проверяет, что центр подписи совпадает с центром кнопки.</summary>
    /// <param name="button">Кнопка с текстовой подписью.</param>
    private static void AssertCentered(Button button)
    {
        var text = button.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();

        Assert.NotNull(text);
        var center = text!.TranslatePoint(new Point(text.Bounds.Width / 2, text.Bounds.Height / 2), button);

        Assert.NotNull(center);
        Assert.InRange(center!.Value.X, (button.Bounds.Width / 2) - 2, (button.Bounds.Width / 2) + 2);
        Assert.InRange(center.Value.Y, (button.Bounds.Height / 2) - 2, (button.Bounds.Height / 2) + 2);
    }

    /// <summary>Создаёт кнопку с классами роли.</summary>
    /// <param name="classes">Классы через пробел.</param>
    /// <param name="content">Подпись кнопки.</param>
    /// <returns>Кнопка.</returns>
    private static Button MakeButton(string classes, string content)
    {
        var button = new Button { Content = content };
        foreach (var name in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            button.Classes.Add(name);
        }

        return button;
    }

    /// <summary>Создаёт переключатель с классами роли.</summary>
    /// <param name="classes">Классы через пробел.</param>
    /// <param name="content">Подпись переключателя.</param>
    /// <returns>Переключатель.</returns>
    private static ToggleButton MakeToggle(string classes, string content)
    {
        var toggle = new ToggleButton { Content = content };
        foreach (var name in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            toggle.Classes.Add(name);
        }

        return toggle;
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
}

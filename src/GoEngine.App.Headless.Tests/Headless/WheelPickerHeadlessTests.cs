using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using Point = Avalonia.Point;

namespace GoEngine.App.Headless.Tests;

/// <summary>Колесо уровня: пять строк по 48, ввод, доступность и внешняя прокрутка.</summary>
/// <remarks>
/// Проверяется настоящий ввод headless-платформы: щелчок, перетаскивание, колесо мыши и клавиши
/// доходят до контрола через дерево вида, как у игрока. Внешний <see cref="ScrollViewer"/>
/// проверяет, что колесо не ломает прокрутку страницы настройки ИИ.
/// </remarks>
public sealed class WheelPickerHeadlessTests
{
    /// <summary>Подписи всех уровней лестницы.</summary>
    private static readonly string[] LevelLabels =
    [
        "30 кю", "25 кю", "20 кю", "15 кю", "10 кю", "8 кю", "5 кю", "1 кю", "1 дан", "5 дан"
    ];

    [Fact]
    public void Показывает_Пять_Строк_48_И_Выделяет_Центр()
    {
        var wheel = CreateWheel();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(wheel, 380, 400);

            try
            {
                var rows = Rows(wheel);
                var selected = rows.Single(row => row.Classes.Contains("selected"));

                Assert.Equal(5, rows.Count);
                Assert.All(rows, row => Assert.True(row.Bounds.Height >= 48, $"строка {TextOf(row)}: высота {row.Bounds.Height:F1}"));
                Assert.True(wheel.Bounds.Height >= 240, $"колесо ниже пяти строк: {wheel.Bounds.Height:F1}");
                Assert.Equal("Уровень соперника: 10 кю", AutomationProperties.GetName(wheel));
                Assert.Equal("10 кю", TextOf(selected));
                Assert.Equal("выбрано", AutomationProperties.GetItemStatus(selected));
                Assert.All(
                    rows.Where(row => !row.Classes.Contains("selected")),
                    row => Assert.Equal("не выбрано", AutomationProperties.GetItemStatus(row)));
                Assert.Contains(rows, row => row.Classes.Contains("near"));
                Assert.Contains(rows, row => row.Classes.Contains("far"));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Щелчок_По_Строке_Выбирает_Новый_Уровень()
    {
        var wheel = CreateWheel();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(wheel, 380, 400);

            try
            {
                HeadlessScreen.ClickAt(window, wheel, new Point(100, (4 * WheelPicker.RowHeight) + 24));

                Assert.Equal(6, wheel.SelectedIndex);
                Assert.Equal("5 кю", TextOf(SelectedRow(wheel)));
                Assert.Equal("выбрано", AutomationProperties.GetItemStatus(SelectedRow(wheel)));
                Assert.Equal("Уровень соперника: 5 кю", AutomationProperties.GetName(wheel));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Перетаскивание_Меняет_Выбор_И_Доводит_Выбранную_Строку_К_Центру()
    {
        var wheel = CreateWheel();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(wheel, 380, 400);

            try
            {
                HeadlessScreen.PressAt(window, wheel, new Point(100, 120));
                HeadlessScreen.MoveTo(window, wheel, new Point(100, 120 - (2 * WheelPicker.RowHeight)));
                HeadlessScreen.ReleaseAt(window, wheel, new Point(100, 120 - (2 * WheelPicker.RowHeight)));

                var selected = SelectedRow(wheel);

                Assert.Equal(6, wheel.SelectedIndex);
                Assert.Equal("5 кю", TextOf(selected));
                Assert.Equal(96, selected.Bounds.Top);
                Assert.Equal(5, Rows(wheel).Count);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Малый_Сдвиг_Указателя_Считается_Щелчком_А_Не_Перетаскиванием()
    {
        var wheel = CreateWheel();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(wheel, 380, 400);

            try
            {
                // Сдвиг 4 DIP меньше порога 8 DIP: это щелчок по нижней строке.
                HeadlessScreen.PressAt(window, wheel, new Point(100, (4 * WheelPicker.RowHeight) + 24));
                HeadlessScreen.MoveTo(window, wheel, new Point(100, (4 * WheelPicker.RowHeight) + 20));
                HeadlessScreen.ReleaseAt(window, wheel, new Point(100, (4 * WheelPicker.RowHeight) + 20));

                Assert.Equal(6, wheel.SelectedIndex);
                Assert.Equal(240, wheel.Bounds.Height);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Колесо_Мыши_И_Клавиатура_Меняют_Уровень_И_Видят_Фокус()
    {
        var wheel = CreateWheel();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(wheel, 380, 400);

            try
            {
                wheel.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                var ring = wheel.GetVisualDescendants()
                    .OfType<Border>()
                    .Single(border => border.Classes.Contains("wheel-focus"));

                Assert.True(wheel.IsFocused);
                Assert.True(ring.IsVisible, "рамка фокуса колеса не видна");

                window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, string.Empty);
                HeadlessScreen.Pump();
                Assert.Equal(5, wheel.SelectedIndex);

                window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, string.Empty);
                HeadlessScreen.Pump();
                Assert.Equal(9, wheel.SelectedIndex);

                window.KeyPress(Key.Home, RawInputModifiers.None, PhysicalKey.Home, string.Empty);
                HeadlessScreen.Pump();
                Assert.Equal(0, wheel.SelectedIndex);

                window.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.PageDown, string.Empty);
                HeadlessScreen.Pump();
                Assert.Equal(5, wheel.SelectedIndex);

                window.KeyPress(Key.PageUp, RawInputModifiers.None, PhysicalKey.PageUp, string.Empty);
                HeadlessScreen.Pump();
                Assert.Equal(0, wheel.SelectedIndex);

                window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, string.Empty);
                HeadlessScreen.Pump();
                Assert.Equal(0, wheel.SelectedIndex);

                Point point = wheel.TranslatePoint(new Point(100, 120), window)
                    ?? throw new InvalidOperationException("Колесо не попало в дерево вида.");
                window.MouseWheel(point, new Vector(0, -1), RawInputModifiers.None);
                HeadlessScreen.Pump();

                Assert.Equal(1, wheel.SelectedIndex);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Колесо_Мыши_Над_Колесом_Не_Прокручивает_Страницу_А_Вне_Него_Прокручивает()
    {
        var wheel = CreateWheel();
        var scroll = new ScrollViewer
        {
            Height = 300,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = new StackPanel
            {
                Children =
                {
                    new Border { Height = 20 },
                    wheel,
                    new Border { Height = 900 }
                }
            }
        };

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(scroll, 380, 300);

            try
            {
                Point onWheel = wheel.TranslatePoint(new Point(100, 120), window)
                    ?? throw new InvalidOperationException("Колесо не попало в дерево вида.");
                window.MouseWheel(onWheel, new Vector(0, -1), RawInputModifiers.None);
                HeadlessScreen.Pump();

                Assert.Equal(5, wheel.SelectedIndex);
                Assert.Equal(0, scroll.Offset.Y);

                Point below = scroll.TranslatePoint(new Point(100, 280), window)
                    ?? throw new InvalidOperationException("Область прокрутки не попала в дерево вида.");
                window.MouseWheel(below, new Vector(0, -1), RawInputModifiers.None);
                HeadlessScreen.Pump();

                Assert.True(scroll.Offset.Y > 0, "внешняя прокрутка не сработала вне колеса");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Колесо_В_Настройке_ИИ_Выбирает_Уровень_И_Сохраняет_Ранг()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu10, StoneColor.Black, Komi.For9x9);
        var model = new AiSetupViewModel(settings, new Random(TestViewModel.Seed), _ => true);
        var view = new AiSetupView(model);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var wheel = view.FindControl<WheelPicker>("LevelWheel")!;

                wheel.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();
                window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, string.Empty);
                HeadlessScreen.Pump();

                Assert.Equal(DifficultyLevel.Dan5, model.Level);
                Assert.Equal(-5, model.BuildSettings().AiRankKyu);
                Assert.Equal("5 дан", model.LevelLabel);
                Assert.Equal("Предельная сложность", view.FindControl<TextBlock>("LevelHintText")!.Text);
                Assert.Equal(9, wheel.SelectedIndex);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Без_Модели_Колесо_В_Настройке_ИИ_Показывает_Семь_Уровней()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu10, StoneColor.Black, Komi.For9x9);
        var model = new AiSetupViewModel(settings, new Random(TestViewModel.Seed), _ => false);
        var view = new AiSetupView(model);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var wheel = view.FindControl<WheelPicker>("LevelWheel")!;
                var hint = view.FindControl<TextBlock>("LevelAvailabilityHintText")!;

                Assert.Equal(7, wheel.Items!.Count);
                Assert.True(hint.IsVisible);
                Assert.Contains("кю 30–8", hint.Text);
                Assert.Equal(0, wheel.SelectedIndex - model.SelectedLevelIndex);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Доступность_И_Контраст_Колеса_В_Обоих_Скинах()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                var owner = Application.Current as Application;
                var previous = owner?.RequestedThemeVariant;
                if (owner is not null)
                {
                    owner.RequestedThemeVariant = variant;
                }

                var wheel = CreateWheel();
                var window = HeadlessScreen.Show(wheel, 380, 400);

                try
                {
                    var selected = SelectedRow(wheel);
                    var text = selected.GetVisualDescendants().OfType<TextBlock>().Single();
                    var background = Assert.IsAssignableFrom<ISolidColorBrush>(selected.Background).Color;
                    var foreground = Assert.IsAssignableFrom<ISolidColorBrush>(text.Foreground).Color;
                    var ratio = ContrastRatio(foreground, background);

                    Assert.True(ratio >= 4.5, $"контраст выбранной строки {variant}: {ratio:F2}");
                    Assert.Equal("выбрано", AutomationProperties.GetItemStatus(selected));
                }
                finally
                {
                    window.Close();
                    if (owner is not null)
                    {
                        owner.RequestedThemeVariant = previous;
                    }
                }
            }
        });
    }

    [Fact]
    public void Колесо_Отдаёт_Пеер_Списка_И_Текущее_Значение_В_Имени()
    {
        var wheel = CreateWheel();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(wheel, 380, 400);

            try
            {
                var peer = ControlAutomationPeer.CreatePeerForElement(wheel);

                Assert.NotNull(peer);
                Assert.Equal(AutomationControlType.List, peer!.GetAutomationControlType());
                Assert.Equal("Уровень соперника: 10 кю", peer.GetName());
                Assert.Equal(
                    "Свайп вверх или вниз, стрелки, Home и End меняют уровень.",
                    peer.GetHelpText());
                Assert.True(wheel.Focusable);
                Assert.True(wheel.IsTabStop);

                wheel.SelectedIndex = 6;
                HeadlessScreen.Pump();

                Assert.Equal("Уровень соперника: 5 кю", AutomationProperties.GetName(wheel));
                Assert.Equal("Уровень соперника: 5 кю", peer.GetName());
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Создаёт колесо с лестницей уровней и выбранным 10 кю.</summary>
    /// <returns>Колесо уровня.</returns>
    private static WheelPicker CreateWheel() =>
        new() { Items = LevelLabels, SelectedIndex = 4 };

    /// <summary>Видимые строки колеса сверху вниз.</summary>
    /// <param name="wheel">Колесо уровня.</param>
    /// <returns>Видимые строки.</returns>
    private static List<Border> Rows(WheelPicker wheel) =>
        [.. wheel.GetVisualDescendants()
            .OfType<Border>()
            .Where(row => row.IsVisible && row.Classes.Contains("wheel-row"))
            .OrderBy(row => row.Bounds.Y)];

    /// <summary>Выбранная строка колеса.</summary>
    /// <param name="wheel">Колесо уровня.</param>
    /// <returns>Строка с классом selected.</returns>
    private static Border SelectedRow(WheelPicker wheel) =>
        Rows(wheel).Single(row => row.Classes.Contains("selected"));

    /// <summary>Текст строки колеса.</summary>
    /// <param name="row">Строка колеса.</param>
    /// <returns>Подпись строки.</returns>
    private static string TextOf(Border row) =>
        row.GetVisualDescendants().OfType<TextBlock>().Single().Text ?? string.Empty;

    /// <summary>Отношение контраста двух цветов по WCAG.</summary>
    /// <param name="first">Первый цвет.</param>
    /// <param name="second">Второй цвет.</param>
    /// <returns>Отношение яркостей от 1 до 21.</returns>
    private static double ContrastRatio(Color first, Color second)
    {
        var lighter = Math.Max(Luminance(first), Luminance(second));
        var darker = Math.Min(Luminance(first), Luminance(second));

        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>Относительная яркость цвета по WCAG.</summary>
    /// <param name="color">Цвет.</param>
    /// <returns>Яркость от 0 до 1.</returns>
    private static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            var normalized = value / 255.0;

            return normalized <= 0.03928
                ? normalized / 12.92
                : Math.Pow((normalized + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }
}

using Avalonia;
using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Настольная раскладка: панель по ширине окна, доска квадратом по центру.</summary>
/// <remarks>
/// Жалоба пользователя 2026-10-11: «сделай для Desktop версии, в полноэкранном режиме, более лучшее
/// отображение: доску центровать, а правую панель с информацией сделать пошире… для всех режимов».
/// Здесь проверяются числа: ширина панели в границах читаемости, доска — квадрат со сторонами,
/// равными отступами и без выхода за высоту окна. Проверка идёт на всех разделах: партия, задачи,
/// уроки и разбор партий раскладываются одним помощником.
/// </remarks>
public sealed class DesktopLayoutTests
{
    /// <summary>Типичные размеры настольного окна: ноутбук и большой монитор.</summary>
    public static TheoryData<double, double> Screens => new()
    {
        { 1366, 768 },
        { 1600, 900 },
        { 1920, 1080 }
    };

    [Theory]
    [MemberData(nameof(Screens))]
    public void Панель_Занимает_Читаемую_Долю_Окна(double width, double height)
    {
        _ = height;
        var panel = BoardLayoutRules.DesktopPanelWidth(width);

        Assert.InRange(panel, BoardLayoutRules.MinimumDesktopPanelWidth, BoardLayoutRules.MaximumDesktopPanelWidth);
        Assert.InRange(panel, 300, 320);
        Assert.True(width - panel > panel, "доске должно остаться больше места, чем панели");
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void Доска_Квадратная_И_Помещается_По_Высоте(double width, double height)
    {
        var panel = BoardLayoutRules.DesktopPanelWidth(width);
        var side = BoardLayoutRules.DesktopBoardSide(width - panel, height);

        Assert.True(side > 0, "доска не помещается");
        Assert.True(side <= height - (2 * BoardLayoutRules.DesktopGutter) + 0.5, $"доска {side:F0} выше окна {height:F0}");
        Assert.True(side <= BoardLayoutRules.MaximumBoardSide, $"доска {side:F0} больше предела");
        Assert.InRange(side, 620, 660);
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void Вид_Партии_Держит_Панель_300_320_И_Доску_620_660(double width, double height)
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var view = new BoardView(settings, new MainViewModel(settings, new Random(7)));

        Arrange(view, width, height);

        var panel = view.FindControl<Border>("Panel")!;
        var board = view.FindControl<GoEngine.App.Controls.BoardControl>("Board")!;

        Assert.InRange(panel.Bounds.Width, 300, 320);
        Assert.InRange(board.Bounds.Width, 620, 660);
        Assert.Equal(board.Bounds.Width, board.Bounds.Height, 1);
    }

    [Fact]
    public void Доска_И_Панель_Стоят_Группой_По_Центру_С_Зазором_32()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var view = new BoardView(settings, new MainViewModel(settings, new Random(7)));

        Arrange(view, 1440, 900);

        var board = view.FindControl<GoEngine.App.Controls.BoardControl>("Board")!;
        var host = view.FindControl<Border>("DesktopBoardHost")!;
        var layout = view.FindControl<Grid>("Layout")!;
        var panel = view.FindControl<Border>("Panel")!;

        Assert.True(board.Bounds.Width > 0, "доска не разложена");
        Assert.Equal(board.Bounds.Width, board.Bounds.Height, 1);

        // Layout — ряд из доски и панели с ColumnSpacing=32, выровненный по центру окна.
        var gap = panel.Bounds.Left - host.Bounds.Right;
        var left = layout.Bounds.Left;
        var right = 1440 - layout.Bounds.Right;

        Assert.InRange(gap, 31.5, 32.5);
        Assert.True(Math.Abs(left - right) <= 1, $"группа не по центру: слева {left:F0}, справа {right:F0}");
        Assert.True(gap < 100, $"между доской и панелью разрыв {gap:F0} больше 32");
    }

    [Fact]
    public void Панель_Разбора_В_Границах_Макета()
    {
        var view = Arrange(new ReviewView(new ReviewViewModel()), 1920, 1080);
        var panel = view.FindControl<Border>("Panel")!;

        Assert.InRange(panel.Bounds.Width, 300, 320);
        Assert.True(panel.Bounds.Width >= BoardLayoutRules.MinimumDesktopPanelWidth, $"панель {panel.Bounds.Width:F0}");
    }

    [Theory]
    [InlineData(920, 720)]
    public void Доска_Разбора_На_Компактном_Столе_По_Центру_Области(double width, double height)
    {
        var view = Arrange(new ReviewView(new ReviewViewModel()), width, height);
        var layout = view.FindControl<Grid>("Layout")!;
        var board = view.FindControl<GoEngine.App.Controls.BoardControl>("Board")!;
        var panel = view.FindControl<Border>("Panel")!;

        Assert.Equal(board.Bounds.Width, board.Bounds.Height, 1);

        var left = board.Bounds.Left;
        var right = panel.Bounds.Left - board.Bounds.Right;

        Assert.True(
            Math.Abs(left - right) <= 1.5,
            $"доска не по центру области: слева {left:F1}, справа {right:F1} (ширина {layout.Bounds.Width:F0})");
    }

    [Fact]
    public void Разделы_Раскладываются_Одним_Правилом()
    {
        // Партия, задачи, уроки и разбор: панель везде одной ширины, доска везде квадратная.
        var views = new UserControl[]
        {
            new ProblemView(new ProblemViewModel()),
            new LessonView(new LessonViewModel()),
            new ReviewView(new ReviewViewModel())
        };

        foreach (var view in views)
        {
            Arrange(view, 1920, 1080);

            var panel = view.FindControl<Border>("Panel")!;
            var board = view.FindControl<GoEngine.App.Controls.BoardControl>("Board")!;
            var expected = BoardLayoutRules.DesktopPanelWidth(1920);

            Assert.True(Math.Abs(panel.Bounds.Width - expected) <= 2, $"{view.GetType().Name}: панель {panel.Bounds.Width:F0}, ожидалось {expected:F0}");
            Assert.Equal(board.Bounds.Width, board.Bounds.Height, 1);
        }
    }

    /// <summary>Укладывает вид в размер настольного окна.</summary>
    /// <param name="view">Вид раздела.</param>
    /// <param name="width">Ширина окна.</param>
    /// <param name="height">Высота окна.</param>
    /// <returns>Тот же вид: раскладка видом выбирается по своему размеру.</returns>
    private static T Arrange<T>(T view, double width, double height)
        where T : UserControl
    {
        // Два прохода: раскладку вид выбирает по своему размеру на первом, а размеры элементов
        // появляются на втором — после смены строк и колонок сетки.
        for (var pass = 0; pass < 2; pass++)
        {
            view.Measure(new Size(width, height));
            view.Arrange(new Rect(0, 0, width, height));

            if (view.Content is Control content)
            {
                content.Measure(new Size(width, height));
                content.Arrange(new Rect(0, 0, width, height));
            }
        }

        return view;
    }
}

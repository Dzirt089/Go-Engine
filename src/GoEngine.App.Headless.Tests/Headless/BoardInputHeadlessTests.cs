using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Tests;
using GoEngine.App.Views;
using GoEngine.Core;
using AvaloniaPoint = Avalonia.Point;
using GoPoint = GoEngine.Core.Point;

namespace GoEngine.App.Headless.Tests;

/// <summary>Доска партии в настоящем дереве вида: щелчок по точке ставит камень.</summary>
/// <remarks>
/// Проверяется проводка окна партии: попадание указателя в пересечение линий превращается
/// в событие доски, обработчик вида передаёт точку модели, а модель ставит камень. Правила
/// хода и ответ соперника проверяются тестами модели — здесь важно, что щелчок доходит.
/// </remarks>
public sealed class BoardInputHeadlessTests
{
    [Fact]
    public void Щелчок_По_Доске_Ставит_Камень_В_Модель()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var point = new GoPoint(4, 4);

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);

                HeadlessScreen.ClickAt(window, board, Pixel(board, point));

                await HeadlessScreen.WaitAsync(
                    () => !model.Board.IsEmpty(point),
                    "после щелчка по доске камень не появился в модели");

                Assert.Equal(StoneColor.Black, model.Board.At(point));
                Assert.NotEqual("0", model.MoveNumber);
                Assert.True(model.IsGameStarted, "первый щелчок обязан начать партию");

                // Поиск соперника отменяется: его ответ пришёл бы уже после конца проверки.
                model.CancelThinking();
                await HeadlessScreen.WaitAsync(() => !model.IsThinking, "поиск хода соперника не остановился");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Перетаскивание_Ставит_Камень_Только_После_Отпускания()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var start = new GoPoint(4, 4);
        var target = new GoPoint(5, 5);

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);

                HeadlessScreen.PressAt(window, board, Pixel(board, start));

                Assert.Equal(start, board.PreviewPoint);
                Assert.Equal(StoneColor.Black, board.PreviewColor);
                Assert.True(model.Board.IsEmpty(start), "нажатие ещё не считается ходом");
                Assert.Equal("0", model.MoveNumber);

                HeadlessScreen.MoveTo(window, board, Pixel(board, target));

                Assert.Equal(target, board.PreviewPoint);
                Assert.True(model.Board.IsEmpty(target), "перемещение камня ещё не считается ходом");
                Assert.Equal("0", model.MoveNumber);

                HeadlessScreen.ReleaseAt(window, board, Pixel(board, target));

                await HeadlessScreen.WaitAsync(
                    () => !model.Board.IsEmpty(target),
                    "после отпускания камня ход не применился");

                Assert.Equal(StoneColor.Black, model.Board.At(target));
                Assert.True(model.Board.IsEmpty(start), "камень должен встать в точку отпускания, а не нажатия");
                Assert.Null(board.PreviewPoint);
                Assert.NotEqual("0", model.MoveNumber);

                model.CancelThinking();
                await HeadlessScreen.WaitAsync(() => !model.IsThinking, "поиск хода соперника не остановился");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Отпускание_Вне_Доски_Отменяет_Перетаскивание()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var start = new GoPoint(4, 4);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);
                var outside = new AvaloniaPoint(board.Bounds.Width + 20, board.Bounds.Height / 2);

                HeadlessScreen.PressAt(window, board, Pixel(board, start));
                HeadlessScreen.MoveTo(window, board, outside);

                Assert.Null(board.PreviewPoint);

                HeadlessScreen.ReleaseAt(window, board, outside);

                Assert.True(model.Board.IsEmpty(start), "отпускание вне доски не должно ставить камень");
                Assert.Equal("0", model.MoveNumber);
                Assert.Null(board.PreviewPoint);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Правая_Кнопка_Мыши_Не_Начинает_Перетаскивание()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var start = new GoPoint(4, 4);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);
                var pixel = Pixel(board, start);

                HeadlessScreen.PressAt(window, board, pixel, MouseButton.Right);
                Assert.Null(board.PreviewPoint);

                HeadlessScreen.ReleaseAt(window, board, pixel, MouseButton.Right);

                Assert.True(model.Board.IsEmpty(start), "правая кнопка не должна делать ход");
                Assert.Equal("0", model.MoveNumber);
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Доска вида партии: она принимает щелчки.</summary>
    /// <param name="view">Вид партии.</param>
    /// <returns>Элемент доски.</returns>
    private static BoardControl Board(BoardView view)
    {
        var board = view.FindControl<BoardControl>("Board");

        Assert.NotNull(board);

        return board!;
    }

    /// <summary>Пиксели пересечения линий внутри элемента доски.</summary>
    /// <param name="board">Элемент доски.</param>
    /// <param name="point">Точка доски.</param>
    /// <returns>Точка в координатах элемента — там, где нарисован центр пересечения.</returns>
    /// <remarks>
    /// Геометрия та же, что у <c>BoardControl.PointAt</c>: щелчок в центр пересечения обязан
    /// попасть в эту точку, иначе проверка ловила бы промах, а не проводку.
    /// </remarks>
    private static AvaloniaPoint Pixel(BoardControl board, GoPoint point)
    {
        var geometry = BoardGeometry.Fit(
            board.Board!.Size,
            (float)board.Bounds.Width,
            (float)board.Bounds.Height);

        var pixel = geometry.Pixel(point);

        return new AvaloniaPoint(pixel.X, pixel.Y);
    }
}
using Avalonia;
using Avalonia.Controls;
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
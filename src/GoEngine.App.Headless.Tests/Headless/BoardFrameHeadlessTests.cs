using Avalonia.Controls;
using GoEngine.App.Controls;
using GoEngine.App.Tests;
using GoEngine.App.Views;

namespace GoEngine.App.Headless.Tests;

/// <summary>Кадр доски в настоящем дереве вида: смена свойств отрисовки просит перерисовку.</summary>
/// <remarks>
/// <para>
/// Счётчик <c>RenderRequests</c> стоит в том же обработчике, что и <c>InvalidateVisual</c>,
/// поэтому он ловит и потерю подписки, и потерю привязки: без окна кадр иначе не увидеть.
/// Здесь проверяется вторая половина цепочки — что свойства доски действительно меняются
/// от модели через привязку, а не только что обработчик зарегистрирован.
/// </para>
/// <para>
/// Регрессия 2026-11-06: выбор формы менял точки формы в модели, а доска оставалась прежней —
/// свойства формы не были подписаны на перерисовку. Без этого теста проверка списка свойств
/// зеленела бы на снятой подписке (находка ревью D-116).
/// </para>
/// </remarks>
public sealed class BoardFrameHeadlessTests
{
    [Fact]
    public void Выбор_Другой_Формы_Меняет_Камни_Доски_И_Запрашивает_Кадр()
    {
        var model = ShapeScenarios.ProblemWithSeveralShapes();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ProblemView(model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);
                var before = board.RenderRequests;
                var shown = board.ShapePoints;

                // Выбор идёт через модель: так же его меняет нажатие чипа. Привязка обязана
                // донести новые камни до элемента и попросить кадр.
                model.SelectedShapeIndex = 1;
                HeadlessScreen.Pump();

                Assert.True(board.RenderRequests > before, "смена формы не запросила перерисовку доски");
                Assert.Equal(model.ShapePoints, board.ShapePoints);
                Assert.NotEqual(shown, board.ShapePoints);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Смена_Признака_Хорошей_Формы_Запрашивает_Кадр()
    {
        var board = new BoardControl();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(board, 400, 400);

            try
            {
                var before = board.RenderRequests;

                board.ShapeIsGood = false;
                HeadlessScreen.Pump();

                Assert.Equal(before + 1, board.RenderRequests);
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Доска вида задач: по ней рисуется подсветка формы.</summary>
    /// <param name="view">Вид задач.</param>
    /// <returns>Элемент доски.</returns>
    private static BoardControl Board(ProblemView view)
    {
        var board = view.FindControl<BoardControl>("Board");

        Assert.NotNull(board);

        return board!;
    }
}
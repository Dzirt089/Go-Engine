using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoPoint = GoEngine.Core.Point;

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

    [Fact]
    public void Смена_Материала_Доски_Запрашивает_Кадр_И_Меняет_Отрисовку()
    {
        var board = new BoardControl
        {
            Board = new Board(BoardSize.Size9).ApplyMove(Move.Play(new GoPoint(4, 4), StoneColor.Black)),
            Material = BoardMaterial.Cedar
        };

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(board, 400, 400);

            try
            {
                var cedar = CapturePixels(window);
                var before = board.RenderRequests;

                board.Material = BoardMaterial.Obsidian;
                HeadlessScreen.Pump();

                Assert.Equal(before + 1, board.RenderRequests);

                var obsidian = CapturePixels(window);

                Assert.False(cedar.SequenceEqual(obsidian), "смена материала не изменила кадр доски");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Авто_Материал_Следует_За_Сменой_Темы_И_Просит_Перерисовку()
    {
        var board = new BoardControl
        {
            Board = new Board(BoardSize.Size9).ApplyMove(Move.Play(new GoPoint(4, 4), StoneColor.Black))
        };

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var application = Application.Current!;
            var previousTheme = application.RequestedThemeVariant;
            application.RequestedThemeVariant = ThemeVariant.Light;
            HeadlessScreen.Pump();

            var window = HeadlessScreen.Show(board, 400, 400);

            try
            {
                Assert.Equal(BoardMaterial.Auto, board.Material);

                var autoLight = CapturePixels(window);

                board.Material = BoardMaterial.Cedar;
                HeadlessScreen.Pump();

                var cedarLight = CapturePixels(window);

                Assert.True(
                    autoLight.SequenceEqual(cedarLight),
                    "в светлой теме авто-материал должен совпадать с явным кедром");

                board.Material = BoardMaterial.Auto;
                HeadlessScreen.Pump();
                var before = board.RenderRequests;

                application.RequestedThemeVariant = ThemeVariant.Dark;

                // Смена темы приходит событием вне цикла кадра: headless-рендерер без
                // принудительного тика таймера отдаёт прежний кадр, хотя перерисовка запрошена.
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                HeadlessScreen.Pump();

                Assert.True(
                    board.RenderRequests > before,
                    "смена темы не запросила перерисовку доски с авто-материалом");

                var autoDark = CapturePixels(window);

                Assert.False(autoLight.SequenceEqual(autoDark), "авто-материал не сменился вместе с темой");

                board.Material = BoardMaterial.Obsidian;
                HeadlessScreen.Pump();

                var obsidianDark = CapturePixels(window);

                Assert.True(
                    autoDark.SequenceEqual(obsidianDark),
                    "в тёмной теме авто-материал должен совпадать с явным обсидианом");
            }
            finally
            {
                application.RequestedThemeVariant = previousTheme;
                window.Close();
            }
        });
    }

    [Fact]
    public void Изменение_Материала_У_Модели_Меняет_Материал_Доски_И_Запрашивает_Кадр()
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
                var board = view.FindControl<BoardControl>("Board");

                Assert.NotNull(board);
                Assert.Equal(BoardMaterial.Auto, board!.Material);

                var before = board.RenderRequests;
                var chosen = settings with { BoardMaterial = nameof(BoardMaterial.Obsidian) };

                _ = model.ApplyChosenSettings(chosen);
                HeadlessScreen.Pump();

                Assert.Equal(BoardMaterial.Obsidian, board.Material);
                Assert.True(board.RenderRequests > before, "смена материала у модели не запросила кадр доски");
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Снимает пиксели последнего нарисованного кадра окна.</summary>
    /// <param name="window">Верхний уровень стенда.</param>
    /// <returns>Байты пикселей кадра.</returns>
    private static byte[] CapturePixels(Window window)
    {
        using var frame = window.CaptureRenderedFrame();

        Assert.NotNull(frame);

        using var buffer = frame!.Lock();
        var pixels = new byte[buffer.RowBytes * buffer.Size.Height];

        Marshal.Copy(buffer.Address, pixels, 0, pixels.Length);

        return pixels;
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
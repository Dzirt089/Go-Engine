using Avalonia;
using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.App.Tests;
using GoEngine.Core;
using AvaloniaPoint = Avalonia.Point;
using GoPoint = GoEngine.Core.Point;

namespace GoEngine.App.Headless.Tests;

/// <summary>Переключение экранов оболочки в настоящем дереве вида не теряет состояние партии.</summary>
/// <remarks>
/// <para>
/// Регрессия R-001: уход из раздела и возврат не должны пересоздавать модель партии — иначе
/// игрок теряет позицию. Виды разделов живут в оболочке одновременно и только меняют
/// видимость, поэтому проверяется именно проводка: нажатие нижней навигации переключает
/// раздел, а камень и счётчик ходов остаются на месте.
/// </para>
/// <para>
/// Экран телефона: нижняя навигация есть только в узкой раскладке, и это тот путь, которым
/// игрок уходит с доски и возвращается к ней.
/// </para>
/// </remarks>
public sealed class ShellNavigationHeadlessTests
{
    [Fact]
    public void Уход_В_Обучение_И_Возврат_Сохраняют_Ход_И_Партию()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));
        var point = new GoPoint(4, 4);

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                HeadlessScreen.Click(window, Nav(view, "NavGameButton"));
                Assert.True(shell.IsGameSection, "навигация не открыла раздел партии");

                var board = Board(view);

                HeadlessScreen.ClickAt(window, board, Pixel(board, point));
                await HeadlessScreen.WaitAsync(
                    () => !game.Board.IsEmpty(point),
                    "щелчок по доске не поставил камень");

                game.CancelThinking();
                await HeadlessScreen.WaitAsync(() => !game.IsThinking, "поиск хода соперника не остановился");

                var moves = game.MoveNumber;

                HeadlessScreen.Click(window, Nav(view, "NavLessonButton"));
                Assert.True(shell.IsLessonSection, "навигация не открыла раздел обучения");
                Assert.False(view.GameArea!.IsVisible, "экран партии остался в кадре");

                HeadlessScreen.Click(window, Nav(view, "NavGameButton"));

                Assert.True(shell.IsGameSection, "навигация не вернула раздел партии");
                Assert.True(view.GameArea!.IsVisible, "экран партии не вернулся в кадр");
                Assert.Same(game, shell.Game);
                Assert.Equal(moves, game.MoveNumber);
                Assert.Equal(StoneColor.Black, game.Board.At(point));
                Assert.Equal(game.Board, Board(view).Board);
            }
            finally
            {
                // Флаг «экран не гаснет» — статический: раздел партии его поднимает, и он не должен
                // пережить проверку.
                global::GoEngine.App.App.KeepScreenOn = false;

                window.Close();
            }
        });
    }

    [Fact]
    public void Подтверждения_Выхода_На_Телефоне_Шторки_На_Общей_Карточке()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                view.ShowExitConfirm();
                HeadlessScreen.Pump();

                var exitDialog = view.FindControl<Border>("ExitDialog")!;
                Assert.Contains("app-modal-card", exitDialog.Classes);
                Assert.Contains("bottom-sheet", exitDialog.Classes);
                Assert.Equal(400, exitDialog.MaxWidth);

                HeadlessScreen.Click(window, view.FindControl<Button>("ExitCancelButton")!);
                Assert.False(view.IsExitConfirmShown, "«Остаться» не закрыло подтверждение выхода");

                view.ShowNetworkLeaveConfirm();
                HeadlessScreen.Pump();

                var networkDialog = view.FindControl<Border>("NetworkLeaveDialog")!;
                Assert.Contains("app-modal-card", networkDialog.Classes);
                Assert.Contains("bottom-sheet", networkDialog.Classes);

                HeadlessScreen.Click(window, view.FindControl<Button>("NetworkLeaveCancelButton")!);
                Assert.False(view.IsNetworkLeaveConfirmShown, "«Остаться» не закрыло подтверждение выхода из сети");
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Кнопка нижней навигации по имени из разметки оболочки.</summary>
    /// <param name="view">Вид оболочки.</param>
    /// <param name="name">Имя кнопки в разметке.</param>
    /// <returns>Кнопка навигации.</returns>
    private static Button Nav(ShellView view, string name)
    {
        var button = view.FindControl<Button>(name);

        Assert.NotNull(button);

        return button!;
    }

    /// <summary>Доска партии внутри оболочки.</summary>
    /// <param name="view">Вид оболочки.</param>
    /// <returns>Элемент доски.</returns>
    private static BoardControl Board(ShellView view)
    {
        var board = view.GameArea!.FindControl<BoardControl>("Board");

        Assert.NotNull(board);

        return board!;
    }

    /// <summary>Пиксели пересечения линий внутри элемента доски.</summary>
    /// <param name="board">Элемент доски.</param>
    /// <param name="point">Точка доски.</param>
    /// <returns>Точка в координатах элемента.</returns>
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
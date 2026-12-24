using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты анимации вида партии: отмена хода не запускает камень заново.</summary>
/// <remarks>
/// Регрессия аудита W3: после отмены вид получал уведомление о <c>LastMove</c> и запускал
/// анимацию без хода. Теперь вид реагирует только на смену серийного номера хода.
/// </remarks>
public sealed class BoardAnimationSignalTests
{
    [Fact]
    public void Отмена_Хода_Не_Запускает_Анимацию_Камня()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var view = new BoardView(settings, model);
        var board = view.FindControl<BoardControl>("Board")!;
        _ = model.PlayMove(new Point(4, 4));
        _ = model.PlayMove(new Point(2, 2));
        board.Animate(null, [], StoneColor.Empty);

        Assert.True(model.Undo());

        Assert.False(board.HasActiveAnimation, "отмена хода запустила анимацию без хода");
    }

    [Fact]
    public void Новый_Ход_Запускает_Анимацию_Камня()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var view = new BoardView(settings, model);
        var board = view.FindControl<BoardControl>("Board")!;
        board.Animate(null, [], StoneColor.Empty);

        Assert.True(model.PlayMove(new Point(4, 4)));

        Assert.True(board.HasActiveAnimation);
    }
}

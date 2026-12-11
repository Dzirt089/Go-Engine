using Avalonia.Automation;
using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Имя доски для экранного диктора: размер, очередь хода и итог.</summary>
/// <remarks>
/// Камни диктор не читает — доска без имени остаётся для него безымянной областью. Имя
/// собирается из того же состояния, что и строка статуса, и обязано меняться вместе с ним.
/// </remarks>
public sealed class BoardAutomationTests
{
    [Fact]
    public void Доска_Называет_Размер_И_Очередь_Хода()
    {
        var (view, _) = Create();

        Assert.Equal("Доска 9×9, ход чёрных", AutomationProperties.GetName(Board(view)));
    }

    [Fact]
    public void Доска_Называет_Конец_Партии()
    {
        var (view, model) = Create();

        _ = model.LoadGame(FinishedGame());

        Assert.Equal("Доска 9×9, партия окончена", AutomationProperties.GetName(Board(view)));
    }

    /// <summary>Доска вида партии.</summary>
    /// <param name="view">Вид партии.</param>
    /// <returns>Элемент доски.</returns>
    private static BoardControl Board(BoardView view) => view.FindControl<BoardControl>("Board")!;

    /// <summary>Создаёт вид партии 9×9 вместе с его моделью представления.</summary>
    /// <returns>Вид и модель, которой он показывает партию.</returns>
    private static (BoardView View, MainViewModel Model) Create()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        return (new BoardView(settings, null, model), model);
    }

    /// <summary>Партия, оконченная двумя пасами: имя доски обязано назвать и это.</summary>
    /// <returns>Партия для <see cref="MainViewModel.LoadGame"/>.</returns>
    /// <remarks>
    /// Сценарий тот же, что у проверок вида и итога: позиция не важна, важно состояние
    /// «партия окончена», которое приходит в вид сменой свойства модели.
    /// </remarks>
    private static SgfGame FinishedGame() => new(
        BoardSize.Size9,
        Komi.For9x9,
        [
            Move.Play(new Point(2, 0), StoneColor.Black),
            Move.Play(new Point(0, 0), StoneColor.White),
            Move.Play(new Point(2, 1), StoneColor.Black),
            Move.Play(new Point(1, 0), StoneColor.White),
            Move.Pass(StoneColor.Black),
            Move.Pass(StoneColor.White)
        ],
        null);
}

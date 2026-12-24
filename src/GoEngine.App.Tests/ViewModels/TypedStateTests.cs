using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты типизированных свойств состояния партии для вида.</summary>
/// <remarks>
/// Регрессия аудита W3: вид сравнивал строку состояния с «Идёт» и подпись очереди с «Чёрные».
/// Типизированные свойства не зависят от локализации и проверяются здесь.
/// </remarks>
public sealed class TypedStateTests
{
    [Fact]
    public void IsGameInProgress_Отражает_Состояние_Партии()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        Assert.True(model.IsGameInProgress);

        model.StartGame();
        Assert.True(model.FinishGame());
        Assert.False(model.IsGameInProgress);
    }

    [Fact]
    public void IsBlackTurn_Отражает_Очередь_Хода()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.White, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        Assert.True(model.IsBlackTurn);

        model.StartGame();

        Assert.False(model.IsBlackTurn);
        Assert.Equal("Белые", model.ToMove);
    }
}

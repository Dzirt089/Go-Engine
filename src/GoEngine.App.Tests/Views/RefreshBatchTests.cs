using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты пакетного обновления вида и баннера итога.</summary>
/// <remarks>
/// Вид и баннер обязаны пересобираться один раз на пакет состояния, а не на каждое из
/// свойств, которые поднимает модель представления.
/// </remarks>
public sealed class RefreshBatchTests
{
    [Fact]
    public void Ход_Даёт_Один_RefreshSummary()
    {
        var (view, model) = Create();
        var before = view.RefreshSummaryCount;

        Assert.True(model.PlayMove(new Point(4, 4)));

        Assert.Equal(1, view.RefreshSummaryCount - before);
    }

    [Fact]
    public void Пакет_Пометок_Даёт_Один_RefreshSummary()
    {
        var (view, model) = Create();
        var before = view.RefreshSummaryCount;

        model.ShowTerritory = true;

        Assert.Equal(1, view.RefreshSummaryCount - before);
    }

    [Fact]
    public void Баннер_Обновляется_Один_Раз_На_Пакет()
    {
        var model = TestViewModel.Create();
        var banner = new GameResultBanner();
        banner.Attach(model);
        var before = banner.RefreshCount;

        model.ShowTerritory = true;

        Assert.Equal(1, banner.RefreshCount - before);
    }

    [Fact]
    public void Баннер_Показывает_Итог_После_Загрузки_Партии_Одним_Обновлением()
    {
        var model = TestViewModel.Create();
        var banner = new GameResultBanner();
        banner.Attach(model);
        var before = banner.RefreshCount;

        _ = model.LoadGame(new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [Move.Pass(StoneColor.Black), Move.Pass(StoneColor.White)],
            null));

        Assert.True(banner.IsVisible);
        Assert.Equal(1, banner.RefreshCount - before);
    }

    /// <summary>Создаёт вид и модель партии 9×9 для проверки обновлений.</summary>
    /// <returns>Вид и его модель.</returns>
    private static (BoardView View, MainViewModel Model) Create()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        return (new BoardView(settings, model), model);
    }
}

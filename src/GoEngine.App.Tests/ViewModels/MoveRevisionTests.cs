using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты серийного номера хода: он растёт только при настоящем ходе.</summary>
/// <remarks>
/// Регрессия аудита W3: вид звучал и анимировал камень по <c>LastMove</c>, который поднимается
/// при каждой отмене, возврате и смене настроек. Серийный номер меняется только в <c>TryPlay</c>.
/// </remarks>
public sealed class MoveRevisionTests
{
    [Fact]
    public void Ход_Увеличивает_Серийный_Номер_И_Поднимает_Уведомление()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var changed = false;
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.MoveRevision))
            {
                changed = true;
            }
        };
        var before = model.MoveRevision;

        Assert.True(model.PlayMove(new Point(4, 4)));

        Assert.True(model.MoveRevision > before);
        Assert.True(changed);
    }

    [Fact]
    public void Отмена_И_Возврат_Не_Меняют_Серийный_Номер()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        _ = model.PlayMove(new Point(4, 4));
        var revision = model.MoveRevision;
        var notifications = 0;
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.MoveRevision))
            {
                notifications++;
            }
        };

        Assert.True(model.Undo());
        Assert.Equal(revision, model.MoveRevision);
        Assert.Equal(0, notifications);

        Assert.True(model.Redo());
        Assert.Equal(revision, model.MoveRevision);
        Assert.Equal(0, notifications);
    }

    [Fact]
    public void Новая_Партия_И_Загрузка_SGF_Не_Меняют_Серийный_Номер()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        _ = model.PlayMove(new Point(4, 4));
        var revision = model.MoveRevision;

        model.StartGame();
        Assert.Equal(revision, model.MoveRevision);

        _ = model.LoadGame(new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [Move.Play(new Point(2, 2), StoneColor.Black), Move.Play(new Point(3, 3), StoneColor.White)],
            null));
        Assert.Equal(revision, model.MoveRevision);
    }
}

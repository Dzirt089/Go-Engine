using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты пакетного события состояния и кэша счёта партии.</summary>
/// <remarks>
/// Один ход или пакет пометок обязан давать одно событие <see cref="MainViewModel.StateChanged"/>
/// и один пересчёт счёта: иначе вид на каждое из десятков свойств пересобирает панель заново,
/// а каждый геттер счёта запускает перебор мёртвых групп.
/// </remarks>
public sealed class StateBatchAndScoreCacheTests
{
    [Fact]
    public void Пакет_Свойств_Даёт_Одно_Событие_StateChanged()
    {
        var model = TestViewModel.Create();
        var stateChanged = 0;
        var propertyChanged = 0;
        model.StateChanged += (_, _) => stateChanged++;
        model.PropertyChanged += (_, _) => propertyChanged++;

        model.ShowTerritory = true;

        Assert.Equal(1, stateChanged);
        Assert.True(propertyChanged > 10, $"свойств пришло {propertyChanged}");
    }

    [Fact]
    public void Ход_Даёт_Одно_Событие_StateChanged()
    {
        var model = TestViewModel.Create(StoneColor.Black, DifficultyLevel.Kyu30);
        var stateChanged = 0;
        model.StateChanged += (_, _) => stateChanged++;

        Assert.True(model.PlayMove(new Point(4, 4)));

        Assert.Equal(1, stateChanged);
    }

    [Fact]
    public void Повторные_Чтения_Счёта_Не_Пересчитывают_Итог()
    {
        var model = TestViewModel.Create();
        _ = model.PlayMove(new Point(4, 4));
        _ = model.Score;
        var before = model.ScoreCalculationCount;

        for (var index = 0; index < 20; index++)
        {
            _ = model.Score;
            _ = model.Outcome;
            _ = model.ResultTone;
            _ = model.DetailsScoreRows;
            _ = model.Margin;
            _ = model.ScoreJapanese;
            _ = model.ScoreChinese;
            _ = model.ScoreDeadGroups;
            _ = model.BlackScoreText;
            _ = model.WhiteScoreText;
        }

        Assert.Equal(before, model.ScoreCalculationCount);
    }

    [Fact]
    public void После_Изменения_Состояния_Счёт_Считается_Один_Раз()
    {
        var model = TestViewModel.Create();
        _ = model.PlayMove(new Point(4, 4));
        _ = model.Score;
        var before = model.ScoreCalculationCount;

        Assert.True(model.Undo());

        for (var index = 0; index < 20; index++)
        {
            _ = model.Score;
            _ = model.Outcome;
            _ = model.ResultTone;
            _ = model.DetailsScoreRows;
            _ = model.Margin;
            _ = model.ScoreJapanese;
            _ = model.ScoreChinese;
        }

        Assert.Equal(before + 1, model.ScoreCalculationCount);
    }

    [Fact]
    public void Кэш_Счёта_Согласован_После_Хода_Отмены_И_Возврата()
    {
        var model = TestViewModel.Create(StoneColor.Black, DifficultyLevel.Kyu20);
        Assert.True(model.PlayMove(new Point(4, 4)));
        _ = model.Score;
        _ = model.Outcome;
        _ = model.ResultTone;
        _ = model.DetailsScoreRows;
        var afterMove = Snapshot(model);

        Assert.True(model.Undo());
        _ = model.Score;
        Assert.Equal(string.Empty, model.Outcome);
        Assert.Equal(GameTone.None, model.ResultTone);
        Assert.NotEqual(afterMove, Snapshot(model));

        Assert.True(model.Redo());
        _ = model.Score;
        Assert.Equal(afterMove, Snapshot(model));
    }

    [Fact]
    public void Кэш_Счёта_Согласован_При_Смене_Правила_Подсчёта()
    {
        // Позиция из ScoringRuleTests: японская величина 0, китайская — 1 (камень чёрных).
        var model = TestViewModel.Create(StoneColor.Black, DifficultyLevel.Kyu30);
        _ = model.LoadGame(new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [
                Move.Play(new Point(4, 4), StoneColor.Black),
                Move.Play(new Point(5, 5), StoneColor.White),
                Move.Pass(StoneColor.Black),
                Move.Pass(StoneColor.White)
            ],
            null));

        Assert.Equal("Чёрные 0 : 5.5 Белые", model.Score);
        var beforeDetails = model.DetailsScoreRows[0].Value;
        Assert.Equal("0", beforeDetails);

        model.ScoringRule = ScoringRule.Chinese;

        Assert.Equal("Чёрные 1 : 6.5 Белые", model.Score);
        _ = model.Outcome;
        _ = model.ResultTone;
        Assert.Equal("1", model.DetailsScoreRows[0].Value);
        Assert.Equal("Белые +5,5", model.DetailsScoreRows[^1].Value);
    }

    [Fact]
    public void Кэш_Счёта_Согласован_После_Сдачи_Новой_Партии_И_Загрузки()
    {
        var model = TestViewModel.Create(StoneColor.Black, DifficultyLevel.Kyu30);
        _ = model.LoadGame(new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [Move.Resign(StoneColor.Black)],
            null));

        Assert.Equal("Победили белые", model.Outcome);
        Assert.Equal(GameTone.Loss, model.ResultTone);
        Assert.Contains("Белые победили", model.ResultScoreLine, StringComparison.Ordinal);
        Assert.Equal("Победа белых", model.DetailsScoreRows[^1].Value);

        model.StartNewGame();
        _ = model.Score;
        Assert.Equal(string.Empty, model.Outcome);
        Assert.Equal("Чёрные 0 : 5.5 Белые", model.Score);
        Assert.Equal(GameTone.None, model.ResultTone);
    }

    /// <summary>Слепок счёта и итога, по которому видно согласованность кэша.</summary>
    /// <param name="model">Модель представления.</param>
    /// <returns>Строка со счётом, исходом, тоном и итоговой строкой подробностей.</returns>
    private static string Snapshot(MainViewModel model) =>
        string.Join(
            '|',
            model.MoveNumber,
            model.ToMove,
            model.Score,
            model.Outcome,
            model.ResultTone,
            model.DetailsScoreRows[^1].Value);
}

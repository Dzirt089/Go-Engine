using GoEngine.App.Services;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Загрузка форовой партии из дерева SGF в модель представления.</summary>
/// <remarks>
/// Регрессия ревью T-086: раньше <c>Result</c> применения отбрасывался, а <c>AB</c>/<c>AW</c>
/// и очередь хода не попадали в партию. Проверяется путь «дерево → GameState → экран».
/// </remarks>
public sealed class HandicapLoadTests
{
    /// <summary>Фора 2 камня, ход белых; первый ход SGF — белые.</summary>
    private const string HandicapSgf = "(;GM[1]FF[4]SZ[9]HA[2]AB[cc][gg]AW[ee]PL[W];W[aa];B[bb])";

    /// <summary>Чёрные камни форы для сверки после сохранения.</summary>
    private static readonly string[] BlackSetup = ["cc", "gg"];

    /// <summary>Белый камень форы для сверки после сохранения.</summary>
    private static readonly string[] WhiteSetup = ["ee"];

    [Fact]
    public void Загрузка_Форовой_Партии_Ставит_Камни()
    {
        var model = TestViewModel.Create(color: StoneColor.White);
        var tree = SgfReader.ReadTree(HandicapSgf).Value!;

        var loaded = model.LoadGame(tree);

        Assert.True(loaded.IsSuccess, loaded.Error);
        Assert.Equal(StoneColor.Black, model.Board.At(new Point(2, 2)));
        Assert.Equal(StoneColor.White, model.Board.At(new Point(4, 4)));
    }

    [Fact]
    public void Загрузка_Форовой_Партии_Применяет_Ходы()
    {
        var model = TestViewModel.Create(color: StoneColor.White);
        var tree = SgfReader.ReadTree(HandicapSgf).Value!;

        _ = model.LoadGame(tree);

        Assert.Equal("2", model.MoveNumber);
    }

    [Fact]
    public void Загрузка_Форовой_Партии_Возвращает_Ошибку_Применения()
    {
        var model = TestViewModel.Create(color: StoneColor.White);
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]PL[W];B[aa])").Value!;
        var board = model.Board;
        var toMove = model.ToMove;
        var moveNumber = model.MoveNumber;

        var loaded = model.LoadGame(tree);

        Assert.False(loaded.IsSuccess);
        Assert.Contains("Первый ход", loaded.Error, StringComparison.Ordinal);
        Assert.Same(board, model.Board);
        Assert.Equal(toMove, model.ToMove);
        Assert.Equal(moveNumber, model.MoveNumber);
    }

    [Fact]
    public void Сохранение_Загруженной_Форовой_Партии_Не_Теряет_Расстановку()
    {
        var model = TestViewModel.Create(color: StoneColor.White);
        var tree = SgfReader.ReadTree(HandicapSgf).Value!;
        Assert.True(model.LoadGame(tree).IsSuccess);

        Assert.True(model.PlayMove(new Point(0, 1)));
        Assert.True(model.HasLoadedSgfTree);

        var built = model.ToSgfTree();
        Assert.True(built.IsSuccess, built.Error);

        using var stream = new MemoryStream();
        Assert.True(SgfStore.SaveTree(built.Value!, stream).IsSuccess);

        stream.Position = 0;
        var loaded = SgfStore.LoadTree(stream);
        Assert.True(loaded.IsSuccess, loaded.Error);

        var root = loaded.Value!.Root;
        Assert.Equal("2", root.GetValue(SgfPropertyNames.Handicap));
        Assert.Equal(BlackSetup, root.GetValues(SgfPropertyNames.AddBlack));
        Assert.Equal(WhiteSetup, root.GetValues(SgfPropertyNames.AddWhite));
        Assert.Equal("W", root.GetValue(SgfPropertyNames.PlayerToMove));

        var reread = loaded.Value.ToGameState();
        Assert.True(reread.IsSuccess, reread.Error);
        AssertSamePosition(model.Board, reread.Value!.Board);
    }

    [Fact]
    public void Новая_Партия_Сбрасывает_Загруженное_Дерево()
    {
        var model = TestViewModel.Create(color: StoneColor.White);
        var tree = SgfReader.ReadTree(HandicapSgf).Value!;
        Assert.True(model.LoadGame(tree).IsSuccess);

        model.StartNewGame();

        Assert.False(model.HasLoadedSgfTree);
        Assert.False(model.ToSgfTree().IsSuccess);
    }

    /// <summary>Сверяет позиции по всем точкам доски.</summary>
    /// <param name="expected">Ожидаемая позиция.</param>
    /// <param name="actual">Фактическая позиция.</param>
    private static void AssertSamePosition(Board expected, Board actual)
    {
        Assert.Equal(expected.Size, actual.Size);

        foreach (var point in expected.AllPoints())
        {
            Assert.Equal(expected.At(point), actual.At(point));
        }
    }
}

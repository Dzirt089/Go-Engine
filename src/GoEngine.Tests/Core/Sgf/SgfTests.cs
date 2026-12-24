using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Тесты формата SGF — <c>AGENTS.md</c>, п. 10.</summary>
public sealed class SgfTests
{
    [Fact]
    public void Sgf_Круговорот_Сохраняет_Позицию()
    {
        var game = SgfGameOf(
            Move.Play(new Point(4, 4), StoneColor.Black),
            Move.Play(new Point(2, 2), StoneColor.White),
            Move.Play(new Point(6, 6), StoneColor.Black));

        var restored = SgfReader.Read(SgfWriter.Write(game));

        Assert.Equal(game.Moves, restored.Value.Moves);
    }

    [Fact]
    public void Sgf_Размер_Доски_И_Коми_Сохраняются()
    {
        var game = new SgfGame(BoardSize.Size13, Komi.For13x13, [], null);

        var restored = SgfReader.Read(SgfWriter.Write(game)).Value;

        Assert.Equal(BoardSize.Size13, restored.Size);
    }

    [Fact]
    public void Sgf_Коми_Читается_Из_Свойства()
    {
        var restored = SgfReader.Read("(;GM[1]FF[4]SZ[9]KM[6.5])").Value;

        Assert.Equal(6.5, restored.Komi.Value);
    }

    [Fact]
    public void Sgf_Без_Коми_Берётся_Стандартное()
    {
        var restored = SgfReader.Read("(;GM[1]FF[4]SZ[9];B[ee])").Value;

        Assert.Equal(Komi.For9x9, restored.Komi);
    }

    [Fact]
    public void Sgf_Пас_Записывается_И_Читается()
    {
        var game = SgfGameOf(Move.Pass(StoneColor.Black), Move.Pass(StoneColor.White));

        var restored = SgfReader.Read(SgfWriter.Write(game)).Value;

        Assert.All(restored.Moves, move => Assert.Equal(MoveType.Pass, move.Type));
    }

    [Fact]
    public void Sgf_Комментарий_Сохраняется()
    {
        var game = new SgfGame(BoardSize.Size9, Komi.For9x9, [], "Партия из теста");

        var restored = SgfReader.Read(SgfWriter.Write(game)).Value;

        Assert.Equal("Партия из теста", restored.Comment);
    }

    [Fact]
    public void Sgf_Скобки_В_Комментарии_Экранируются()
    {
        var game = new SgfGame(BoardSize.Size9, Komi.For9x9, [], "партия [1] из теста");

        var restored = SgfReader.Read(SgfWriter.Write(game)).Value;

        Assert.Equal("партия [1] из теста", restored.Comment);
    }

    [Fact]
    public void Sgf_Неизвестные_Свойства_Пропускаются()
    {
        var restored = SgfReader.Read("(;GM[1]FF[4]SZ[9]PB[Игрок]PW[AI]RU[Chinese];B[ee])").Value;

        Assert.Single(restored.Moves);
    }

    [Fact]
    public void Sgf_Варианты_В_Скобках_Не_Ломают_Чтение()
    {
        var restored = SgfReader.Read("(;GM[1]SZ[9];B[ee](;W[cc])(;W[gg]))").Value;

        Assert.Single(restored.Moves);
    }

    [Fact]
    public void Sgf_Партия_Восстанавливается_В_GameState()
    {
        var game = SgfGameOf(
            Move.Play(new Point(4, 4), StoneColor.Black),
            Move.Play(new Point(2, 2), StoneColor.White));

        var restored = SgfReader.Read(SgfWriter.Write(game)).Value.ToGameState();

        Assert.Equal(2, restored.Value!.MoveNumber);
    }

    [Fact]
    public void Sgf_Без_SZ_Отказ()
    {
        Assert.False(SgfReader.Read("(;GM[1]FF[4];B[ee])").IsSuccess);
    }

    [Fact]
    public void Sgf_Недопустимый_Размер_Отказ()
    {
        Assert.False(SgfReader.Read("(;GM[1]FF[4]SZ[10])").IsSuccess);
    }

    [Fact]
    public void Sgf_Битый_Текст_Отказ()
    {
        Assert.False(SgfReader.Read("это не SGF").IsSuccess);
    }

    [Fact]
    public void Sgf_Пустой_Текст_Бросает()
    {
        Assert.Throws<ArgumentException>(() => SgfReader.Read("   "));
    }

    [Fact]
    public void Sgf_Ход_Вне_Доски_Отказ()
    {
        // Регрессия ревью T-086: B[kk] на 9×9 — не ход, а ошибка координаты.
        Assert.False(SgfReader.Read("(;GM[1]SZ[9];B[kk])").IsSuccess);
    }

    [Fact]
    public void Sgf_TT_На_19_Читается_Как_Пас()
    {
        var restored = SgfReader.Read("(;GM[1]SZ[19];B[tt])").Value;

        Assert.Equal(MoveType.Pass, restored.Moves[0].Type);
    }

    [Fact]
    public void Sgf_Несколько_Партий_Отказ()
    {
        var parsed = SgfReader.ReadTree("(;GM[1]SZ[9])(;GM[1]SZ[9])");

        Assert.Contains("несколько партий", parsed.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Sgf_Повтор_Хода_В_Узле_Отказ()
    {
        Assert.False(SgfReader.Read("(;GM[1]SZ[9];B[aa][bb])").IsSuccess);
    }

    [Fact]
    public void Sgf_Запись_Начинается_С_Корневого_Узла()
    {
        var text = SgfWriter.Write(SgfGameOf(Move.Play(new Point(0, 0), StoneColor.Black)));

        Assert.StartsWith("(;GM[1]FF[4]", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Sgf_Сдача_НеЗаписываетсяКакПас()
    {
        var game = SgfGameOf(
            Move.Play(new Point(4, 4), StoneColor.Black),
            Move.Resign(StoneColor.White));

        var text = SgfWriter.Write(game);

        Assert.DoesNotContain("W[]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("B[]", text, StringComparison.Ordinal);
        Assert.Contains("RE[B+R]", text, StringComparison.Ordinal);
        var restored = SgfReader.Read(text);
        Assert.True(restored.IsSuccess, restored.Error);
        Assert.Equal("B+R", restored.Value.Result);
        Assert.Single(restored.Value.Moves);
        Assert.Equal(MoveType.Play, restored.Value.Moves[0].Type);
        var state = restored.Value.ToGameState();
        Assert.True(state.IsSuccess, state.Error);
        Assert.Equal(GameStatus.FinishedByResign, state.Value!.Status);
        var result = state.Value.Finish();
        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(GameStatus.FinishedByResign, result.Value.Status);
        Assert.Equal(StoneColor.Black, result.Value.Winner);
    }

    [Fact]
    public void Sgf_Сдача_Белых_Даёт_Результат_W_R()
    {
        var game = SgfGameOf(Move.Resign(StoneColor.Black));

        var text = SgfWriter.Write(game);

        Assert.Contains("RE[W+R]", text, StringComparison.Ordinal);
        var restored = SgfReader.Read(text);
        Assert.True(restored.IsSuccess, restored.Error);
        Assert.Empty(restored.Value.Moves);
        var state = restored.Value.ToGameState();
        Assert.True(state.IsSuccess, state.Error);
        Assert.Equal(GameStatus.FinishedByResign, state.Value!.Status);
        var result = state.Value.Finish();
        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(StoneColor.White, result.Value.Winner);
    }

    [Fact]
    public void Sgf_Результат_Сдачи_Читается_Из_RE()
    {
        var restored = SgfReader.Read("(;GM[1]FF[4]SZ[9]KM[5.5];B[ee];W[cc]RE[W+R])").Value;

        Assert.Equal("W+R", restored.Result);
        var state = restored.ToGameState();

        Assert.True(state.IsSuccess, state.Error);
        Assert.Equal(GameStatus.FinishedByResign, state.Value!.Status);
        var result = state.Value.Finish();
        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(StoneColor.White, result.Value.Winner);
    }

    [Fact]
    public void Sgf_Результат_ПоОчкам_Сохраняется_При_Чтении_И_Записи()
    {
        var restored = SgfReader.Read("(;GM[1]FF[4]SZ[9];B[ee]RE[W+2.5])").Value;

        Assert.Equal("W+2.5", restored.Result);
        var text = SgfWriter.Write(restored);

        Assert.Contains("RE[W+2.5]", text, StringComparison.Ordinal);
        var reread = SgfReader.Read(text);
        Assert.True(reread.IsSuccess, reread.Error);
        Assert.Equal("W+2.5", reread.Value.Result);
    }

    [Fact]
    public void Sgf_ПустойХод_НеЗаписывается()
    {
        var game = SgfGameOf(Move.None);

        var text = SgfWriter.Write(game);

        Assert.DoesNotContain("W[]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("B[]", text, StringComparison.Ordinal);
        Assert.Empty(SgfReader.Read(text).Value.Moves);
    }

    [Fact]
    public void Sgf_СлишкомБольшойТекст_Отказ()
    {
        var text = "(;GM[1]SZ[9];B[aa])" + new string(' ', 2_100_000);

        Assert.False(SgfReader.Read(text).IsSuccess);
        Assert.False(SgfReader.ReadTree(text).IsSuccess);
    }

    [Fact]
    public void Sgf_СлишкомМногоУзлов_Отказ()
    {
        var text = "(;SZ[9]" + new string(';', 10_500) + ")";

        Assert.False(SgfReader.Read(text).IsSuccess);
        Assert.False(SgfReader.ReadTree(text).IsSuccess);
    }

    /// <summary>Создаёт партию SGF с ходами на доске 9×9.</summary>
    /// <param name="moves">Ходы партии.</param>
    /// <returns>Партия для записи.</returns>
    private static SgfGame SgfGameOf(params Move[] moves) =>
        new(BoardSize.Size9, Komi.For9x9, moves, null);
}

using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Регрессии аудита раунда 3: конечность коми и отказ неинициализированного размера доски.</summary>
public sealed class AuditR3CoreTests
{
    [Fact]
    public void Komi_Отклоняет_Положительную_Бесконечность()
    {
        Assert.Throws<DomainException>(() => new Komi(double.PositiveInfinity));
    }

    [Fact]
    public void Komi_Отклоняет_Отрицательную_Бесконечность()
    {
        Assert.Throws<DomainException>(() => new Komi(double.NegativeInfinity));
    }

    [Fact]
    public void SgfReader_Read_Отклоняет_Бесконечное_Коми()
    {
        var parsed = SgfReader.Read("(;GM[1]FF[4]SZ[9]KM[1e400])");

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void SgfReader_ReadTree_Отклоняет_Бесконечное_Коми()
    {
        var parsed = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]KM[1e400])");

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void Board_Отклоняет_Неинициализированный_Размер()
    {
        Assert.Throws<DomainException>(() => new Board(default(BoardSize)));
    }

    [Fact]
    public void NewGame_Отклоняет_Неинициализированный_Размер()
    {
        Assert.Throws<DomainException>(() => GameState.NewGame(default(BoardSize), Komi.For9x9));
    }

    [Fact]
    public void Komi_For_Отклоняет_Неинициализированный_Размер()
    {
        Assert.Throws<DomainException>(() => Komi.For(default(BoardSize)));
    }
}

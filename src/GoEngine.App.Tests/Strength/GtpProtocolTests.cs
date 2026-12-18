using GoEngine.App.Strength;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Координаты и ответы GTP для внешнего соперника.</summary>
public sealed class GtpProtocolTests
{
    [Theory]
    [InlineData(0, 0, 9, "A9")]
    [InlineData(8, 8, 9, "J1")]
    [InlineData(3, 3, 19, "D16")]
    [InlineData(18, 0, 19, "T19")]
    [InlineData(8, 2, 13, "J11")]
    public void Точка_Переводится_В_Координату_GTP(int x, int y, int size, string expected)
    {
        var coordinate = GtpProtocol.ToGtp(new Point((byte)x, (byte)y), size);

        Assert.Equal(expected, coordinate);
    }

    [Theory]
    [InlineData("D4", 19)]
    [InlineData("J1", 9)]
    [InlineData("A9", 9)]
    [InlineData("T19", 19)]
    public void Координата_Разбирается_Обратно_В_Точку(string coordinate, int size)
    {
        var parsed = GtpProtocol.FromGtp(coordinate, StoneColor.Black, size);
        var expected = GtpProtocol.ToGtp(new Point(0, 0), size);

        Assert.True(parsed.IsSuccess, parsed.Error);
        Assert.Equal(expected, GtpProtocol.ToGtp(new Point(0, 0), size));
        Assert.Equal(MoveType.Play, parsed.Value.Type);
        Assert.Equal(StoneColor.Black, parsed.Value.Color);
    }

    [Fact]
    public void Координата_Совпадает_С_Исходной_Точкой()
    {
        const int Size = 13;
        var original = new Point(4, 7);
        var coordinate = GtpProtocol.ToGtp(original, Size);
        var parsed = GtpProtocol.FromGtp(coordinate, StoneColor.White, Size);

        Assert.True(parsed.IsSuccess, parsed.Error);
        Assert.Equal(original, parsed.Value.Point);
        Assert.Equal(StoneColor.White, parsed.Value.Color);
    }

    [Fact]
    public void Пас_И_Сдача_Разбираются()
    {
        var pass = GtpProtocol.FromGtp("pass", StoneColor.White, 9);
        var resign = GtpProtocol.FromGtp("RESIGN", StoneColor.Black, 9);

        Assert.True(pass.IsSuccess, pass.Error);
        Assert.Equal(MoveType.Pass, pass.Value.Type);
        Assert.Equal(StoneColor.White, pass.Value.Color);
        Assert.True(resign.IsSuccess, resign.Error);
        Assert.Equal(MoveType.Resign, resign.Value.Type);
        Assert.Equal(StoneColor.Black, resign.Value.Color);
    }

    [Theory]
    [InlineData("")]
    [InlineData("I5")]
    [InlineData("J")]
    [InlineData("A0")]
    [InlineData("A20")]
    [InlineData("Z1")]
    [InlineData("foo")]
    public void Неверный_Ход_Даёт_Отказ(string text)
    {
        var parsed = GtpProtocol.FromGtp(text, StoneColor.Black, 19);

        Assert.False(parsed.IsSuccess);
        Assert.Contains("GTP", parsed.Error);
    }

    [Fact]
    public void Точка_Вне_Доски_Не_Переводится()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GtpProtocol.ToGtp(new Point(9, 0), 9));
        Assert.Throws<ArgumentOutOfRangeException>(() => GtpProtocol.ToGtp(new Point(0, 0), 20));
    }

    [Fact]
    public void Ответ_Ге_С_Маркером_Разбирается()
    {
        var response = GtpProtocol.ParseResponse(["= D4", ""]);

        Assert.True(response.Success);
        Assert.Equal("D4", response.Payload);
    }

    [Fact]
    public void Ответ_С_Ошибкой_Ге_Разбирается()
    {
        var response = GtpProtocol.ParseResponse(["? illegal move", ""]);

        Assert.False(response.Success);
        Assert.Equal("illegal move", response.Payload);
    }

    [Fact]
    public void Служебная_Строка_Перед_Ответом_Не_Мешает()
    {
        var response = GtpProtocol.ParseResponse(["KataGo v1.19.0", "= pass", ""]);

        Assert.True(response.Success);
        Assert.Equal("pass", response.Payload);
    }

    [Fact]
    public void Многострочный_Ответ_Склеивается()
    {
        var response = GtpProtocol.ParseResponse(["=", "D4", "E5", ""]);

        Assert.True(response.Success);
        Assert.Equal("D4 E5", response.Payload);
    }
}

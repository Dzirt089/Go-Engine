using GoEngine.App.Calibration;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Разбор аргументов ручного режима <c>--calibrate</c>.</summary>
/// <remarks>
/// Ошибка в аргументах не должна открывать окно или запускать часы self-play: режим сообщает
/// причину и возвращает код 1. Поэтому проверяется каждое значение, которое попадает в план.
/// </remarks>
public sealed class CalibrationOptionsTests
{
    private static readonly string[] Kyu30ThenKyu25 = ["Kyu30", "Kyu25"];

    [Fact]
    public void По_Умолчанию_Девять_На_Девять_Десять_Партий_И_Фиксированный_Seed()
    {
        var parsed = CalibrationOptions.TryParse([], out var options, out var error);

        Assert.True(parsed, error);
        Assert.Equal(BoardSize.Size9, options.Size);
        Assert.Equal(CalibrationOptions.DefaultGames, options.Games);
        Assert.Equal(CalibrationPairMode.All, options.Pairs);
        Assert.Equal(CalibrationOptions.DefaultSeed, options.Seed);
        Assert.Equal(Path.Combine("artifacts", "calibration-9x9.csv"), options.OutputPath);
    }

    [Fact]
    public void Аргументы_Режима_Читаются()
    {
        var parsed = CalibrationOptions.TryParse(
            ["--size", "13", "--games", "4", "--pairs", "adjacent", "--seed", "7", "--out", "artifacts/своя.csv"],
            out var options,
            out var error);

        Assert.True(parsed, error);
        Assert.Equal(13, options.Size.Value);
        Assert.Equal(4, options.Games);
        Assert.Equal(CalibrationPairMode.Adjacent, options.Pairs);
        Assert.Equal(7, options.Seed);
        Assert.Equal("artifacts/своя.csv", options.OutPath);
        Assert.Equal("artifacts/своя.csv", options.OutputPath);
    }

    [Fact]
    public void Фильтр_Уровней_Читается_Без_Учёта_Регистра()
    {
        var parsed = CalibrationOptions.TryParse(
            ["--levels", "kyu30,Kyu25"],
            out var options,
            out var error);

        Assert.True(parsed, error);
        Assert.Equal(Kyu30ThenKyu25, options.Levels.Select(level => level.Name));
    }

    [Theory]
    [InlineData("Kyu30")]
    [InlineData("Kyu30,Nope")]
    public void Неверный_Фильтр_Уровней_Даёт_Ошибку(string value)
    {
        var parsed = CalibrationOptions.TryParse(["--levels", value], out _, out var error);

        Assert.False(parsed);
        Assert.Contains("--levels", error);
    }

    [Fact]
    public void Неизвестный_Аргумент_Даёт_Ошибку()
    {
        var parsed = CalibrationOptions.TryParse(["--depth", "3"], out _, out var error);

        Assert.False(parsed);
        Assert.Contains("--depth", error);
    }

    [Theory]
    [InlineData("--size")]
    [InlineData("--games")]
    [InlineData("--pairs")]
    [InlineData("--seed")]
    [InlineData("--out")]
    public void Аргумент_Без_Значения_Даёт_Ошибку(string argument)
    {
        var parsed = CalibrationOptions.TryParse([argument], out _, out var error);

        Assert.False(parsed);
        Assert.Contains(argument, error);
    }

    [Fact]
    public void Значение_Похожее_На_Ключ_Считается_Пропущенным()
    {
        var parsed = CalibrationOptions.TryParse(["--out", "--games", "4"], out _, out var error);

        Assert.False(parsed);
        Assert.Contains("--out", error);
    }

    [Theory]
    [InlineData("--size", "10")]
    [InlineData("--games", "0")]
    [InlineData("--games", "-2")]
    [InlineData("--games", "100001")]
    [InlineData("--seed", "-1")]
    [InlineData("--pairs", "diagonal")]
    public void Неверное_Значение_Даёт_Ошибку(string argument, string value)
    {
        var parsed = CalibrationOptions.TryParse([argument, value], out _, out var error);

        Assert.False(parsed);
        Assert.Contains(argument, error);
    }

    [Fact]
    public void Верхняя_Граница_Числа_Партий_Сообщает_Допустимый_Диапазон()
    {
        var parsed = CalibrationOptions.TryParse(["--games", "100001"], out _, out var error);

        Assert.False(parsed);
        Assert.Contains(CalibrationOptions.MaxGames.ToString(System.Globalization.CultureInfo.InvariantCulture), error);
    }

    [Fact]
    public void Число_Партий_На_Верхней_Границе_Принимается()
    {
        var parsed = CalibrationOptions.TryParse(
            ["--games", CalibrationOptions.MaxGames.ToString(System.Globalization.CultureInfo.InvariantCulture)],
            out var options,
            out var error);

        Assert.True(parsed, error);
        Assert.Equal(CalibrationOptions.MaxGames, options.Games);
    }

    [Fact]
    public void Лишний_Аргумент_Даёт_Ошибку()
    {
        var parsed = CalibrationOptions.TryParse(["9"], out _, out var error);

        Assert.False(parsed);
        Assert.Contains("9", error);
    }
}

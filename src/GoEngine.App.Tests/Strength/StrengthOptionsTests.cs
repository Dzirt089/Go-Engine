using GoEngine.App.Strength;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Разбор аргументов режима <c>--strength</c>.</summary>
public sealed class StrengthOptionsTests
{
    [Fact]
    public void По_Умолчанию_Тринадцать_На_Тринадцать_И_Фиксированный_Seed()
    {
        var parsed = StrengthOptions.TryParse([], out var options, out var error);

        Assert.True(parsed, error);
        Assert.Equal(BoardSize.Size13, options.Size);
        Assert.Equal("Kyu15", options.Level.Name);
        Assert.Equal("rank_15k", options.Profile);
        Assert.Equal(StrengthOptions.DefaultGames, options.Games);
        Assert.Equal(StrengthOptions.DefaultSeed, options.Seed);
        Assert.Equal(StrengthOptions.DefaultMaxVisits, options.MaxVisits);
        Assert.Equal(StrengthOptions.DefaultEigenThreads, options.EigenThreads);
        Assert.Equal(
            Path.Combine("artifacts", "strength", "strength-13x13-Kyu15-rank_15k.csv"),
            options.OutputPath);
    }

    [Fact]
    public void Аргументы_Режима_Читаются()
    {
        var parsed = StrengthOptions.TryParse(
            [
                "--size", "9", "--level", "Kyu10", "--profile", "rank_5k", "--games", "4",
                "--seed", "7", "--max-visits", "3", "--eigen-threads", "4",
                "--out", "artifacts/своя.csv", "--katago", @"C:\k\katago.exe",
                "--katago-config", @"C:\k\gtp.cfg", "--human-model", @"C:\m\human.bin.gz",
                "--normal-model", @"C:\m\normal.gz"
            ],
            out var options,
            out var error);

        Assert.True(parsed, error);
        Assert.Equal(9, options.Size.Value);
        Assert.Equal("Kyu10", options.Level.Name);
        Assert.Equal("rank_5k", options.Profile);
        Assert.Equal(4, options.Games);
        Assert.Equal(7, options.Seed);
        Assert.Equal(3, options.MaxVisits);
        Assert.Equal(4, options.EigenThreads);
        Assert.Equal("artifacts/своя.csv", options.OutputPath);
        Assert.Equal(@"C:\k\katago.exe", options.KataGoExecutable);
        Assert.Equal(@"C:\k\gtp.cfg", options.KataGoConfig);
        Assert.Equal(@"C:\m\human.bin.gz", options.HumanModel);
        Assert.Equal(@"C:\m\normal.gz", options.NormalModel);
    }

    [Theory]
    [InlineData("rank_5k")]
    [InlineData("preaz_20k")]
    [InlineData("proyear_2016")]
    public void Допустимые_Профили_Принимаются(string profile)
    {
        var parsed = StrengthOptions.TryParse(["--profile", profile], out var options, out var error);

        Assert.True(parsed, error);
        Assert.Equal(profile, options.Profile);
    }

    [Theory]
    [InlineData("")]
    [InlineData("5k")]
    [InlineData("rank_")]
    [InlineData("rank_5k,rank_1k")]
    [InlineData("rank 5k")]
    public void Неверный_Профиль_Даёт_Ошибку(string profile)
    {
        var parsed = StrengthOptions.TryParse(["--profile", profile], out _, out var error);

        Assert.False(parsed);
        Assert.Contains("--profile", error);
    }

    [Theory]
    [InlineData("--size", "10")]
    [InlineData("--level", "Kyu99")]
    [InlineData("--games", "0")]
    [InlineData("--games", "1001")]
    [InlineData("--seed", "-1")]
    [InlineData("--max-visits", "0")]
    [InlineData("--eigen-threads", "0")]
    [InlineData("--eigen-threads", "65")]
    public void Неверное_Значение_Даёт_Ошибку(string argument, string value)
    {
        var parsed = StrengthOptions.TryParse([argument, value], out _, out var error);

        Assert.False(parsed);
        Assert.Contains(argument, error);
    }

    [Theory]
    [InlineData("--size")]
    [InlineData("--level")]
    [InlineData("--profile")]
    [InlineData("--games")]
    [InlineData("--seed")]
    [InlineData("--max-visits")]
    [InlineData("--eigen-threads")]
    [InlineData("--out")]
    [InlineData("--katago")]
    [InlineData("--katago-config")]
    [InlineData("--human-model")]
    [InlineData("--normal-model")]
    public void Аргумент_Без_Значения_Даёт_Ошибку(string argument)
    {
        var parsed = StrengthOptions.TryParse([argument], out _, out var error);

        Assert.False(parsed);
        Assert.Contains(argument, error);
    }

    [Fact]
    public void Неизвестный_Аргумент_Даёт_Ошибку()
    {
        var parsed = StrengthOptions.TryParse(["--depth", "3"], out _, out var error);

        Assert.False(parsed);
        Assert.Contains("--depth", error);
    }

    [Fact]
    public void Значение_Похожее_На_Ключ_Считается_Пропущенным()
    {
        var parsed = StrengthOptions.TryParse(["--out", "--games", "4"], out _, out var error);

        Assert.False(parsed);
        Assert.Contains("--out", error);
    }
}

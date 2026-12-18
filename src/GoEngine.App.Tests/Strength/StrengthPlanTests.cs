using GoEngine.App.Strength;
using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>План замера силы: детерминизм seed и чередование цвета.</summary>
public sealed class StrengthPlanTests
{
    private static StrengthOptions Options(int games = 4, int seed = 42) => new()
    {
        Size = BoardSize.Size13,
        Level = DifficultyLevel.Kyu15,
        Profile = "rank_15k",
        Games = games,
        Seed = seed
    };

    [Fact]
    public void Одинаковые_Настройки_Дают_Одинаковый_План()
    {
        var first = StrengthPlan.Create(Options());
        var second = StrengthPlan.Create(Options());

        Assert.Equal(
            first.Select(game => (game.Index, game.Seed, game.AppIsBlack, game.Level.Name, game.Profile)),
            second.Select(game => (game.Index, game.Seed, game.AppIsBlack, game.Level.Name, game.Profile)));
    }

    [Fact]
    public void Цвет_Приложения_Чередуется_Начиная_С_Чёрных()
    {
        var plan = StrengthPlan.Create(Options());

        Assert.Equal(4, plan.Count);
        Assert.Equal([true, false, true, false], plan.Select(game => game.AppIsBlack));
        Assert.Equal(StoneColor.Black, plan[0].AppColor);
        Assert.Equal(StoneColor.White, plan[1].AppColor);
    }

    [Fact]
    public void Seed_Партий_Различается_И_Неотрицателен()
    {
        var plan = StrengthPlan.Create(Options());

        Assert.All(plan, game => Assert.True(game.Seed >= 0));
        Assert.Equal(plan.Count, plan.Select(game => game.Seed).Distinct().Count());
    }

    [Fact]
    public void Другой_Базовый_Seed_Меняет_Seed_Партий()
    {
        var first = StrengthPlan.Create(Options(seed: 42));
        var second = StrengthPlan.Create(Options(seed: 43));

        Assert.NotEqual(first[0].Seed, second[0].Seed);
    }

    [Fact]
    public void План_Переносит_Настройки_В_Партии()
    {
        var options = Options(games: 2) with
        {
            Size = BoardSize.Size9,
            Level = DifficultyLevel.Kyu5,
            Profile = "rank_5k"
        };

        var plan = StrengthPlan.Create(options);

        Assert.All(plan, game =>
        {
            Assert.Equal(BoardSize.Size9, game.Size);
            Assert.Equal("Kyu5", game.Level.Name);
            Assert.Equal("rank_5k", game.Profile);
        });
    }
}

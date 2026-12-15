using GoEngine.AI;
using GoEngine.App.Calibration;

namespace GoEngine.App.Tests;

/// <summary>План калибровки: пары, seed и чередование цветов.</summary>
/// <remarks>
/// Полный self-play здесь не запускается: план — чистые данные, и проверяются именно они.
/// Те же входные данные обязаны давать тот же план, иначе таблица винрейтов невоспроизводима.
/// </remarks>
public sealed class CalibrationPlanTests
{
    private static readonly DifficultyLevel[] Ladder =
    [
        DifficultyLevel.Kyu30,
        DifficultyLevel.Kyu25,
        DifficultyLevel.Kyu20,
        DifficultyLevel.Kyu15
    ];

    private static readonly string[] AdjacentLabels =
    [
        "Kyu30-Kyu25",
        "Kyu25-Kyu20",
        "Kyu20-Kyu15"
    ];

    private static readonly string[] FullLadderNames =
    [
        "Kyu30",
        "Kyu25",
        "Kyu20",
        "Kyu15",
        "Kyu10",
        "Kyu8",
        "Kyu5",
        "Kyu1",
        "Dan1",
        "Dan5"
    ];

    [Fact]
    public void Лестница_Содержит_Все_Десять_Уровней_По_Возрастанию_Силы()
    {
        Assert.Equal(FullLadderNames, CalibrationLadder.All.Select(level => level.Name));
    }

    [Fact]
    public void Все_Пары_Содержат_Каждую_Комбинацию()
    {
        var pairs = CalibrationPlan.Pairs(Ladder, CalibrationPairMode.All);

        Assert.Equal(6, pairs.Count);
    }

    [Fact]
    public void Соседние_Пары_Идут_По_Лестнице()
    {
        var pairs = CalibrationPlan.Pairs(Ladder, CalibrationPairMode.Adjacent);

        Assert.Equal(AdjacentLabels, pairs.Select(pair => pair.Label));
    }

    [Fact]
    public void Сильнейший_В_Паре_Не_Зависит_От_Порядка_Входа()
    {
        var pair = Assert.Single(
            CalibrationPlan.Pairs([DifficultyLevel.Kyu25, DifficultyLevel.Kyu30], CalibrationPairMode.All));

        Assert.Equal("Kyu25", pair.Stronger.Name);
        Assert.Equal("Kyu30", pair.Weaker.Name);
    }

    [Fact]
    public void План_Детерминирован()
    {
        var first = CalibrationPlan.Games(Ladder, CalibrationPairMode.All, 3, 42);
        var second = CalibrationPlan.Games(Ladder, CalibrationPairMode.All, 3, 42);

        Assert.Equal(first.Select(game => game.Seed), second.Select(game => game.Seed));
    }

    [Fact]
    public void Seed_Меняется_С_Номером_Партии()
    {
        var pair = new CalibrationPair(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);

        var first = CalibrationPlan.CreateGame(pair, 0, CalibrationOptions.DefaultSeed);
        var second = CalibrationPlan.CreateGame(pair, 1, CalibrationOptions.DefaultSeed);

        Assert.NotEqual(first.Seed, second.Seed);
    }

    [Fact]
    public void Seed_Меняется_С_Базовым_Seed()
    {
        var pair = new CalibrationPair(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);

        var first = CalibrationPlan.CreateGame(pair, 0, 1);
        var second = CalibrationPlan.CreateGame(pair, 0, 2);

        Assert.NotEqual(first.Seed, second.Seed);
    }

    [Fact]
    public void Цвета_Чередуются_От_Партии_К_Партии()
    {
        var pair = new CalibrationPair(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);

        var first = CalibrationPlan.CreateGame(pair, 0, CalibrationOptions.DefaultSeed);
        var second = CalibrationPlan.CreateGame(pair, 1, CalibrationOptions.DefaultSeed);

        Assert.Equal("Kyu25", first.Black.Name);
        Assert.Equal("Kyu30", second.Black.Name);
    }

    [Fact]
    public void План_Содержит_Запрошенное_Число_Партий_На_Пару()
    {
        var games = CalibrationPlan.Games(Ladder, CalibrationPairMode.Adjacent, 2, 1);

        Assert.Equal(6, games.Count);
    }
}

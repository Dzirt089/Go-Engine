using GoEngine.AI;
using GoEngine.App.Calibration;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Подсчёт калибровочного прогона и вывод таблицы.</summary>
/// <remarks>
/// Настоящий self-play не запускается: исполнитель партий подставной, поэтому тесты идут
/// секунды и не зависят от силы уровней. Проверяются счёт, аборты, пропуск уровней без модели,
/// CSV и время из <see cref="TimeProvider"/>.
/// </remarks>
public sealed class CalibrationRunTests
{
    private static readonly string[] UnavailableNames = ["Kyu1"];

    private static readonly string[] PairLabels = ["Kyu30-Kyu25"];

    [Fact]
    public void Винрейт_Считается_По_Победам_Сильнейшего()
    {
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);
        var games = new FakeGameRunner(
            CalibrationGameOutcome.Won(StoneColor.Black),
            CalibrationGameOutcome.Won(StoneColor.Black));

        var report = new CalibrationRunner(TimeProvider.System).Run(options, games);
        var pair = Assert.Single(report.Pairs);

        Assert.Equal(2, pair.Games);
        Assert.Equal(2, pair.BlackWins);
        Assert.Equal(0, pair.WhiteWins);
        Assert.Equal(1, pair.StrongerWins);
        Assert.Equal(0.5, pair.Winrate, 3);
    }

    [Fact]
    public void Аборты_Не_Входят_В_Знаменатель_Винрейта()
    {
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25) with { Games = 4 };
        var games = new FakeGameRunner(
            CalibrationGameOutcome.Won(StoneColor.Black),
            CalibrationGameOutcome.Won(StoneColor.White),
            CalibrationGameOutcome.Aborted("нет модели"),
            CalibrationGameOutcome.Aborted("сбой сети"));

        var report = new CalibrationRunner(TimeProvider.System).Run(options, games);
        var pair = Assert.Single(report.Pairs);

        Assert.Equal(4, pair.Games);
        Assert.Equal(2, pair.Aborted);
        Assert.Equal(2, pair.StrongerWins);
        Assert.Equal(1.0, pair.Winrate, 3);
        Assert.Contains("сбой сети", pair.AbortReasons);
    }

    [Fact]
    public void Уровни_Без_Модели_Пропускаются_И_Называются()
    {
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25, DifficultyLevel.Kyu1)
            with { Games = 1, NeuralModelAvailable = false };
        var games = new FakeGameRunner(CalibrationGameOutcome.Won(StoneColor.Black));

        var report = new CalibrationRunner(TimeProvider.System).Run(options, games);

        Assert.Equal(UnavailableNames, report.UnavailableLevels.Select(level => level.Name));
        Assert.Equal(PairLabels, report.Pairs.Select(pair => pair.Pair.Label));
        Assert.Single(games.Played);
    }

    [Fact]
    public void CSV_Содержит_Заголовок_И_Строку_Пары()
    {
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);
        var games = new FakeGameRunner(
            CalibrationGameOutcome.Won(StoneColor.Black),
            CalibrationGameOutcome.Won(StoneColor.Black));

        var report = new CalibrationRunner(TimeProvider.System).Run(options, games);
        var lines = report.ToCsv().Split(
            '\n',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Assert.Equal(CalibrationReport.CsvHeader, lines[0]);
        Assert.Equal("Kyu30-Kyu25;2;2;0;Kyu25;0.500;0;42;1;1;1;0;0;", lines[1]);
    }

    [Fact]
    public void CSV_Печатает_Цвета_И_Запас_Сильного()
    {
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);
        var games = new FakeGameRunner(
            CalibrationGameOutcome.Won(StoneColor.Black, 5.0, 5.0),
            CalibrationGameOutcome.Won(StoneColor.Black, -2.5, 2.5));

        var report = new CalibrationRunner(TimeProvider.System).Run(options, games);
        var lines = report.ToCsv().Split(
            '\n',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Assert.Equal("Kyu30-Kyu25;2;2;0;Kyu25;0.500;0;42;1;1;1;0;2;1.250", lines[1]);
    }

    [Fact]
    public void Победы_Сильного_Считаются_По_Цветам()
    {
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25) with { Games = 4 };
        var games = new FakeGameRunner(
            CalibrationGameOutcome.Won(StoneColor.Black),
            CalibrationGameOutcome.Won(StoneColor.White),
            CalibrationGameOutcome.Won(StoneColor.White),
            CalibrationGameOutcome.Won(StoneColor.Black));

        var report = new CalibrationRunner(TimeProvider.System).Run(options, games);
        var pair = Assert.Single(report.Pairs);

        Assert.Equal(2, pair.StrongerBlackGames);
        Assert.Equal(1, pair.StrongerBlackWins);
        Assert.Equal(2, pair.StrongerWhiteGames);
        Assert.Equal(1, pair.StrongerWhiteWins);
        Assert.Equal(2, pair.StrongerWins);
    }

    [Fact]
    public void Запас_Из_Счёта_Меняет_Знак_По_Цвету_Сильного()
    {
        var pair = new CalibrationPair(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);
        var strongBlack = CalibrationPlan.CreateGame(pair, 0, 42);
        var strongWhite = CalibrationPlan.CreateGame(pair, 1, 42);

        Assert.Equal(4.0, strongBlack.StrongerMargin(new Score(7, 3)));
        Assert.Equal(-4.0, strongWhite.StrongerMargin(new Score(7, 3)));
        Assert.Equal(4.0, strongWhite.StrongerMargin(new Score(3, 7)));
        Assert.Null(strongWhite.StrongerMargin(null));
    }

    [Fact]
    public void Средний_Запас_Сильного_Считается_Со_Знаком()
    {
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25) with { Games = 2 };
        var games = new FakeGameRunner(
            CalibrationGameOutcome.Won(StoneColor.White, -3.0, -3.0),
            CalibrationGameOutcome.Won(StoneColor.White, 1.0, -1.0));

        var report = new CalibrationRunner(TimeProvider.System).Run(options, games);
        var pair = Assert.Single(report.Pairs);

        Assert.Equal(2, pair.MarginGames);
        Assert.Equal(-1.0, pair.StrongerMargin!.Value, 3);
    }

    [Fact]
    public void Партии_Без_Счёта_Не_Входят_В_Запас()
    {
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25) with { Games = 3 };
        var games = new FakeGameRunner(
            CalibrationGameOutcome.Won(StoneColor.Black, 5.0, 5.0),
            CalibrationGameOutcome.Won(StoneColor.White),
            CalibrationGameOutcome.Aborted("сбой сети"));

        var report = new CalibrationRunner(TimeProvider.System).Run(options, games);
        var pair = Assert.Single(report.Pairs);

        Assert.Equal(1, pair.MarginGames);
        Assert.Equal(5.0, pair.StrongerMargin!.Value, 3);
        Assert.Equal(2, pair.StrongerWins);
    }

    [Fact]
    public void Markdown_Печатает_Цвета_И_Средний_Запас()
    {
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);
        var games = new FakeGameRunner(
            CalibrationGameOutcome.Won(StoneColor.Black, 4.0, 4.0),
            CalibrationGameOutcome.Won(StoneColor.White, 3.0, -3.0));

        var markdown = new CalibrationRunner(TimeProvider.System).Run(options, games).ToMarkdown();

        Assert.Contains("| Чёрными | Белыми | Запас сильного |", markdown);
        Assert.Contains("| 1/1 | 1/1 | 3.5 |", markdown);
    }

    [Fact]
    public void Пустая_Пара_Печатается_Без_Деления_На_Ноль()
    {
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);
        var pair = new CalibrationPair(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);
        var row = new CalibrationPairReport(pair, 0, 0, 0, 0, 0, []);
        var report = new CalibrationReport(options, [row], [], TimeSpan.Zero);

        Assert.Equal(0.0, row.Winrate);
        Assert.Null(row.StrongerMargin);
        Assert.Contains("| Запас сильного |", report.ToMarkdown());
        Assert.Equal(
            2,
            report.ToCsv().Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public void Один_Уровень_Даёт_Пустой_Отчёт()
    {
        var options = Options(DifficultyLevel.Kyu30) with { Games = 1 };
        var report = new CalibrationRunner(TimeProvider.System).Run(options, new FakeGameRunner());

        Assert.Empty(report.Pairs);
    }

    [Fact]
    public void Время_Прогона_Берётся_Из_TimeProvider()
    {
        var time = new FakeTime();
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);
        var games = new FakeGameRunner(
            CalibrationGameOutcome.Won(StoneColor.Black),
            CalibrationGameOutcome.Won(StoneColor.Black))
        {
            OnPlay = _ => time.Advance(TimeSpan.FromSeconds(5))
        };

        var report = new CalibrationRunner(time).Run(options, games);

        Assert.Equal(TimeSpan.FromSeconds(10), report.Elapsed);
    }

    [Fact]
    public void Markdown_Печатает_Seed_И_Время_В_Конце()
    {
        var time = new FakeTime();
        var options = Options(DifficultyLevel.Kyu30, DifficultyLevel.Kyu25);
        var games = new FakeGameRunner(
            CalibrationGameOutcome.Won(StoneColor.Black),
            CalibrationGameOutcome.Won(StoneColor.Black))
        {
            OnPlay = _ => time.Advance(TimeSpan.FromSeconds(5))
        };

        var markdown = new CalibrationRunner(time).Run(options, games).ToMarkdown();

        Assert.Contains("Seed: 42", markdown);
        Assert.Contains("Время прогона: 00:00:10", markdown);
    }

    private static CalibrationOptions Options(params DifficultyLevel[] levels) => new()
    {
        Size = BoardSize.Size9,
        Levels = levels,
        Games = 2,
        Seed = 42,
        NeuralModelAvailable = true
    };

    private sealed class FakeGameRunner : ICalibrationGameRunner
    {
        private readonly Queue<CalibrationGameOutcome> _outcomes;

        public FakeGameRunner(params CalibrationGameOutcome[] outcomes) => _outcomes = new(outcomes);

        public Action<CalibrationGame>? OnPlay { get; init; }

        public List<CalibrationGame> Played { get; } = [];

        public CalibrationGameOutcome Play(CalibrationGame game)
        {
            Played.Add(game);
            OnPlay?.Invoke(game);

            return _outcomes.Dequeue();
        }
    }
}

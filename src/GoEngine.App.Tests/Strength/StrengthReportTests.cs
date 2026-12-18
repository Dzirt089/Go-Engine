using GoEngine.App.Strength;
using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Подсчёт, CSV и Markdown отчёта замера силы.</summary>
public sealed class StrengthReportTests
{
    private sealed class FakeGameRunner : IStrengthGameRunner
    {
        private readonly Func<StrengthGame, StrengthGameOutcome> _play;

        public FakeGameRunner(Func<StrengthGame, StrengthGameOutcome> play) => _play = play;

        public List<StrengthGame> Played { get; } = [];

        public StrengthGameOutcome Play(StrengthGame game)
        {
            Played.Add(game);
            return _play(game);
        }
    }

    private static StrengthOptions Options(int games = 4) => new()
    {
        Size = BoardSize.Size13,
        Level = DifficultyLevel.Kyu15,
        Profile = "rank_15k",
        Games = games,
        Seed = 42
    };

    private static StrengthGameOutcome Won(StoneColor winner, double black, double white, int moves = 10) =>
        StrengthGameOutcome.Won(winner, new Score(black, white), moves, TimeSpan.FromSeconds(1));

    [Fact]
    public void Прогон_Играет_Партии_Плана_И_Считает_Победы_И_Аборты()
    {
        var options = Options();
        var runner = new FakeGameRunner(game => game.Index switch
        {
            0 => Won(StoneColor.Black, 20, 10),
            1 => Won(StoneColor.White, 5, 9),
            2 => Won(StoneColor.White, 3, 7),
            _ => StrengthGameOutcome.Aborted("сбой сети")
        });

        var report = new StrengthRunner(TimeProvider.System).Run(options, runner);

        Assert.Equal(StrengthPlan.Create(options), runner.Played);
        Assert.Equal(4, report.Games);
        Assert.Equal(2, report.AppWins);
        Assert.Equal(1, report.Aborted);
        Assert.Equal(3, report.Decided);
        Assert.Equal(2.0 / 3.0, report.Winrate, 3);
        Assert.Equal(10.0 / 3.0, report.AverageMargin!.Value, 3);
    }

    [Fact]
    public void Запас_Меняет_Знак_По_Цвету_Приложения()
    {
        var outcome = StrengthGameOutcome.Won(StoneColor.Black, new Score(7, 3), 1, TimeSpan.Zero);

        Assert.Equal(4.0, outcome.AppMargin(appIsBlack: true));
        Assert.Equal(-4.0, outcome.AppMargin(appIsBlack: false));
        Assert.Null(StrengthGameOutcome.Aborted("сбой").AppMargin(true));
        Assert.Null(StrengthGameOutcome.Won(StoneColor.Black, null, 1, TimeSpan.Zero).AppMargin(true));
    }

    [Fact]
    public void CSV_Печатает_Заголовок_И_Строку_Партии()
    {
        var options = Options(games: 1);
        var runner = new FakeGameRunner(_ => StrengthGameOutcome.Won(
            StoneColor.Black,
            new Score(111, 63.5),
            170,
            TimeSpan.FromSeconds(333.9),
            "B:K4 W:D10"));
        var report = new StrengthRunner(TimeProvider.System).Run(options, runner);
        var lines = report.ToCsv().Split(
            '\n',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Assert.Equal(StrengthReport.CsvHeader, lines[0]);
        Assert.Equal(
            "0;13;Kyu15;rank_15k;B;B;1;111;63.5;170;333.9;-;B:K4 W:D10",
            lines[1]);
    }

    [Fact]
    public void CSV_Печатает_Аборт_И_Экранирует_Разделитель()
    {
        var options = Options(games: 1);
        var runner = new FakeGameRunner(_ => StrengthGameOutcome.Aborted("сбой; сети", 5, TimeSpan.FromSeconds(1.5)));
        var report = new StrengthRunner(TimeProvider.System).Run(options, runner);
        var lines = report.ToCsv().Split(
            '\n',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Assert.Equal("0;13;Kyu15;rank_15k;B;-;-;-;-;5;1.5;сбой, сети;", lines[1]);
    }

    [Fact]
    public void Markdown_Печатает_Сводку_И_Таблицу()
    {
        var options = Options(games: 2);
        var runner = new FakeGameRunner(game => game.Index == 0
            ? Won(StoneColor.Black, 20, 10)
            : StrengthGameOutcome.Aborted("сбой сети"));
        var report = new StrengthRunner(TimeProvider.System).Run(options, runner);
        var markdown = report.ToMarkdown();

        Assert.Contains("Замер силы: доска 13x13, Kyu15 против rank_15k", markdown);
        Assert.Contains("побед приложения 1 из 1 (винрейт 1.000)", markdown);
        Assert.Contains("средний запас +10.0", markdown);
        Assert.Contains("абортов 1", markdown);
        Assert.Contains("сбой сети", markdown);
    }
}

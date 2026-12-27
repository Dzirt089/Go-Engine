using System.ComponentModel;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Агрегаты статистики: периоды, винрейт, серии, разбивки, последние партии и обучение.</summary>
public sealed class StatsViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-stats-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Пустая_История_Показывает_Пустое_Состояние()
    {
        var vm = Create(records: []);
        vm.Refresh();

        Assert.True(vm.IsEmptyState);
        Assert.False(vm.HasAnyGames);
        Assert.False(vm.HasGames);
        Assert.Equal(0, vm.TotalGames);
        Assert.Equal("—", vm.WinrateText);
        Assert.Equal("—", vm.StreakText);
        Assert.Equal("—", vm.AverageMovesText);
        Assert.Equal("00:00", vm.TotalDurationText);
        Assert.Equal(0, vm.Wins);
        Assert.Equal(0, vm.Losses);
        Assert.Equal(0, vm.Draws);
        Assert.True(vm.DailyChart.IsEmpty);
        Assert.True(vm.WinrateChart.IsEmpty);
        Assert.True(vm.OutcomeChart.IsEmpty);
        Assert.True(vm.OutcomeCenterNumber == "0");
        Assert.Empty(vm.RecentGames);
        Assert.False(vm.HasRecentGames);
        Assert.Equal("Партий пока нет.", vm.RecentEmptyText);
        Assert.Contains("Пока нет сыгранных партий", vm.EmptyStateText, StringComparison.Ordinal);
        Assert.Equal("игр", vm.OutcomeCenterCaption);
        Assert.Equal(3, vm.SizeChart.Rows.Count);
        Assert.True(vm.SizeChart.IsEmpty);
        Assert.True(vm.DifficultyChart.IsEmpty);
    }

    [Fact]
    public void Агрегаты_Считаются_Верно()
    {
        var vm = Create(
        [
            Record("1", Now.AddDays(-2), GameMode.AI, GameOutcome.Win, moves: 10, seconds: 60, difficulty: "20 кю"),
            Record("2", Now.AddDays(-1), GameMode.AI, GameOutcome.Loss, moves: 20, seconds: 120, difficulty: "20 кю"),
            Record("3", Now.AddDays(-1).AddHours(1), GameMode.Network, GameOutcome.Win, moves: 30, seconds: 0, size: 13, color: StoneColor.White),
            Record("4", Now.AddHours(-1), GameMode.Friend, GameOutcome.Draw, moves: 40, seconds: 40)
        ]);
        vm.Refresh();

        Assert.False(vm.IsEmptyState);
        Assert.True(vm.HasGames);
        Assert.Equal(4, vm.TotalGames);
        Assert.Equal("4", vm.GamesText);
        Assert.Equal(2, vm.Wins);
        Assert.Equal(1, vm.Losses);
        Assert.Equal(1, vm.Draws);
        Assert.Equal("2", vm.WinsText);
        Assert.Equal("1", vm.LossesText);
        Assert.Equal("1", vm.DrawsText);
        Assert.Equal(3, vm.PersonalGames);
        Assert.Equal(2 * 100.0 / 3, vm.WinratePercent!.Value, 6);
        Assert.Equal("67%", vm.WinrateText);
        Assert.Equal("—", vm.StreakText);
        Assert.Equal(25, vm.AverageMoves!.Value, 6);
        Assert.Equal("25", vm.AverageMovesText);
        Assert.Equal(220, vm.TotalDurationSeconds);
        Assert.Equal("00:03", vm.TotalDurationText);

        Assert.Equal(2, vm.OutcomeChart.Wins);
        Assert.Equal(1, vm.OutcomeChart.Losses);
        Assert.Equal(1, vm.OutcomeChart.Draws);
        Assert.Equal("4", vm.OutcomeCenterNumber);
        Assert.Equal("игры", vm.OutcomeCenterCaption);
        Assert.Equal("Победы: 2", vm.OutcomeLegendWinText);
        Assert.Equal("Поражения: 1", vm.OutcomeLegendLossText);
        Assert.Equal("Ничьи: 1", vm.OutcomeLegendDrawText);
    }

    [Fact]
    public void Винрейт_Считает_Только_Личные_Партии()
    {
        var vm = Create(
        [
            Record("1", Now.AddDays(-3), GameMode.AI, GameOutcome.Win),
            Record("2", Now.AddDays(-2), GameMode.Network, GameOutcome.Loss, color: StoneColor.White),
            Record("3", Now.AddDays(-1), GameMode.Friend, GameOutcome.Win)
        ]);
        vm.Refresh();

        Assert.Equal(3, vm.TotalGames);
        Assert.Equal(2, vm.Wins);
        Assert.Equal(2, vm.PersonalGames);
        Assert.Equal("50%", vm.WinrateText);
    }

    [Fact]
    public void Винрейт_Не_Включает_Ничьи_В_Знаменатель()
    {
        // Контрольный набор QA: AI 4 = 2 победы и 2 поражения, Network 1 = ничья, Friend 1 = победа.
        // Всё время: 2 / (2 + 2) = 50%, а не 2 / 5 = 40%; 30 дней: 1 / (1 + 2) = 33%, а не 25%.
        var vm = Create(
        [
            Record("old-win", Now.AddDays(-40), GameMode.AI, GameOutcome.Win, difficulty: "20 кю"),
            Record("far-loss", Now.AddDays(-20), GameMode.AI, GameOutcome.Loss, difficulty: "20 кю"),
            Record("net-draw", Now.AddDays(-10), GameMode.Network, GameOutcome.Draw, color: StoneColor.White),
            Record("recent-win", Now.AddDays(-5), GameMode.AI, GameOutcome.Win, difficulty: "20 кю"),
            Record("recent-loss", Now.AddDays(-3), GameMode.AI, GameOutcome.Loss, difficulty: "20 кю"),
            Record("friend-win", Now, GameMode.Friend, GameOutcome.Win)
        ]);
        vm.Refresh();

        Assert.Equal(6, vm.TotalGames);
        Assert.Equal(3, vm.Wins);
        Assert.Equal(2, vm.Losses);
        Assert.Equal(1, vm.Draws);
        Assert.Equal(5, vm.PersonalGames);
        Assert.Equal(50, vm.WinratePercent!.Value, 6);
        Assert.Equal("50%", vm.WinrateText);

        Assert.Equal(5, vm.WinrateChart.Values.Count);
        Assert.Equal(100, vm.WinrateChart.Values[0], 6);
        Assert.Equal(50, vm.WinrateChart.Values[1], 6);
        Assert.Equal(50, vm.WinrateChart.Values[2], 6);
        Assert.Equal(2 * 100.0 / 3, vm.WinrateChart.Values[3], 6);
        Assert.Equal(50, vm.WinrateChart.Values[4], 6);

        Assert.Equal("50%", vm.SizeChart.Rows.Single(static row => row.Label == "9×9").WinrateText);
        Assert.Equal("50%", vm.ModeChart.Rows.Single(static row => row.Label == "С ИИ").WinrateText);
        Assert.Equal("—", vm.ModeChart.Rows.Single(static row => row.Label == "По сети").WinrateText);
        Assert.Equal("—", vm.ModeChart.Rows.Single(static row => row.Label == "С другом").WinrateText);
        Assert.Equal("50%", vm.ColorChart.Rows.Single(static row => row.Label == "Чёрные").WinrateText);
        Assert.Equal("—", vm.ColorChart.Rows.Single(static row => row.Label == "Белые").WinrateText);
        Assert.Equal("50%", vm.DifficultyChart.Rows.Single(static row => row.Label == "20 кю").WinrateText);

        vm.Select30Days();
        Assert.Equal(5, vm.TotalGames);
        Assert.Equal(2, vm.Wins);
        Assert.Equal(2, vm.Losses);
        Assert.Equal(1, vm.Draws);
        Assert.Equal(4, vm.PersonalGames);
        Assert.Equal(100.0 / 3, vm.WinratePercent!.Value, 6);
        Assert.Equal("33%", vm.WinrateText);
        Assert.Equal(4, vm.WinrateChart.Values.Count);
        Assert.Equal(100.0 / 3, vm.WinrateChart.Values[^1], 6);
        Assert.Equal("33%", vm.SizeChart.Rows.Single(static row => row.Label == "9×9").WinrateText);
        Assert.Equal("33%", vm.ModeChart.Rows.Single(static row => row.Label == "С ИИ").WinrateText);
        Assert.Equal("—", vm.ModeChart.Rows.Single(static row => row.Label == "По сети").WinrateText);
        Assert.Equal("33%", vm.ColorChart.Rows.Single(static row => row.Label == "Чёрные").WinrateText);
        Assert.Equal("33%", vm.DifficultyChart.Rows.Single(static row => row.Label == "20 кю").WinrateText);

        vm.Select7Days();
        Assert.Equal(3, vm.TotalGames);
        Assert.Equal(2, vm.Wins);
        Assert.Equal(1, vm.Losses);
        Assert.Equal(0, vm.Draws);
        Assert.Equal(2, vm.PersonalGames);
        Assert.Equal("50%", vm.WinrateText);
        Assert.Equal([100, 50], vm.WinrateChart.Values.ToArray());
    }

    [Fact]
    public void Фильтр_Периодов_Не_Пропускает_Даты_В_Будущем()
    {
        var vm = Create(
        [
            Record("today", Now, GameMode.AI, GameOutcome.Win),
            Record("tomorrow", Now.AddDays(1), GameMode.AI, GameOutcome.Win),
            Record("far", Now.AddDays(40), GameMode.AI, GameOutcome.Loss)
        ]);
        vm.Refresh();

        Assert.Equal(1, vm.TotalGames);
        Assert.Equal(1, vm.Wins);
        Assert.Equal(0, vm.Losses);
        Assert.True(vm.HasGames);

        vm.Select7Days();
        Assert.Equal(1, vm.TotalGames);
        Assert.Equal(1, vm.Wins);

        vm.Select30Days();
        Assert.Equal(1, vm.TotalGames);
        Assert.Equal(1, vm.Wins);
    }

    [Fact]
    public void Серия_Побед_И_Поражений_Считается_С_Конца()
    {
        var wins = Create(
        [
            Record("1", Now.AddDays(-3), GameMode.AI, GameOutcome.Loss),
            Record("2", Now.AddDays(-2), GameMode.AI, GameOutcome.Win),
            Record("3", Now.AddDays(-1), GameMode.AI, GameOutcome.Win),
            Record("4", Now, GameMode.AI, GameOutcome.Win)
        ]);
        wins.Refresh();

        Assert.Equal(3, wins.StreakCount);
        Assert.True(wins.IsWinStreak);
        Assert.Equal("3 победы подряд", wins.StreakText);

        var losses = Create(
        [
            Record("1", Now.AddDays(-2), GameMode.AI, GameOutcome.Win),
            Record("2", Now.AddDays(-1), GameMode.AI, GameOutcome.Loss),
            Record("3", Now, GameMode.AI, GameOutcome.Loss)
        ]);
        losses.Refresh();

        Assert.Equal(2, losses.StreakCount);
        Assert.False(losses.IsWinStreak);
        Assert.Equal("2 поражения подряд", losses.StreakText);
    }

    [Fact]
    public void Фильтр_Периодов_Отсекает_Старые_Партии()
    {
        var vm = Create(
        [
            Record("today", Now, GameMode.AI, GameOutcome.Win),
            Record("5days", Now.AddDays(-5), GameMode.AI, GameOutcome.Win),
            Record("10days", Now.AddDays(-10), GameMode.AI, GameOutcome.Loss),
            Record("40days", Now.AddDays(-40), GameMode.AI, GameOutcome.Loss)
        ]);
        vm.Refresh();

        Assert.True(vm.IsAllTimePeriod);
        Assert.Equal(4, vm.TotalGames);

        vm.Select7Days();
        Assert.True(vm.Is7DaysPeriod);
        Assert.Equal(StatsPeriod.Days7, vm.SelectedPeriod);
        Assert.Equal(2, vm.TotalGames);
        Assert.Equal(2, vm.Wins);
        Assert.Equal(100, vm.WinratePercent!.Value, 6);
        Assert.Equal(7, vm.DailyChart.Bars.Count);
        Assert.Equal("Последние 7 дней", vm.DailyChartCaption);

        vm.Select30Days();
        Assert.True(vm.Is30DaysPeriod);
        Assert.Equal(3, vm.TotalGames);
        Assert.Equal(30, vm.DailyChart.Bars.Count);
        Assert.Equal("Последние 30 дней", vm.DailyChartCaption);

        vm.SelectAllTime();
        Assert.True(vm.IsAllTimePeriod);
        Assert.Equal(4, vm.TotalGames);
        Assert.Equal(30, vm.DailyChart.Bars.Count);
    }

    [Fact]
    public void Партии_Вне_Периода_Дают_Подсказку_А_Не_Пустую_Историю()
    {
        var vm = Create([Record("old", Now.AddDays(-100), GameMode.AI, GameOutcome.Win)]);
        vm.Refresh();
        vm.Select7Days();

        Assert.True(vm.HasAnyGames);
        Assert.False(vm.HasGames);
        Assert.False(vm.IsEmptyState);
        Assert.True(vm.ShowPeriodEmpty);
        Assert.Equal(0, vm.TotalGames);
        Assert.Equal(StatsViewModel.NoGamesInPeriodHint, vm.NoGamesInPeriodText);
    }

    [Fact]
    public void Разбивки_По_Размеру_Сложности_Режиму_И_Цвету()
    {
        var vm = Create(
        [
            Record("1", Now.AddDays(-3), GameMode.AI, GameOutcome.Win, difficulty: "20 кю"),
            Record("2", Now.AddDays(-2), GameMode.AI, GameOutcome.Loss, color: StoneColor.White, difficulty: "20 кю"),
            Record("3", Now.AddDays(-1), GameMode.AI, GameOutcome.Win, size: 13, difficulty: "5 кю"),
            Record("4", Now, GameMode.Friend, GameOutcome.Win)
        ]);
        vm.Refresh();

        var size9 = vm.SizeChart.Rows.Single(static row => row.Label == "9×9");
        var size13 = vm.SizeChart.Rows.Single(static row => row.Label == "13×13");
        var size19 = vm.SizeChart.Rows.Single(static row => row.Label == "19×19");
        Assert.Equal(3, size9.Games);
        Assert.Equal("50%", size9.WinrateText);
        Assert.Equal(1, size13.Games);
        Assert.Equal("100%", size13.WinrateText);
        Assert.Equal(0, size19.Games);
        Assert.Equal("—", size19.WinrateText);

        var hard = vm.DifficultyChart.Rows.Single(static row => row.Label == "20 кю");
        var easy = vm.DifficultyChart.Rows.Single(static row => row.Label == "5 кю");
        Assert.Equal(2, hard.Games);
        Assert.Equal("50%", hard.WinrateText);
        Assert.Equal(1, easy.Games);
        Assert.Equal("100%", easy.WinrateText);

        var ai = vm.ModeChart.Rows.Single(static row => row.Label == "С ИИ");
        var friend = vm.ModeChart.Rows.Single(static row => row.Label == "С другом");
        var network = vm.ModeChart.Rows.Single(static row => row.Label == "По сети");
        Assert.Equal(3, ai.Games);
        Assert.Equal("67%", ai.WinrateText);
        Assert.Equal(1, friend.Games);
        Assert.Equal("—", friend.WinrateText);
        Assert.False(friend.HasWinrate);
        Assert.Equal(0, network.Games);
        Assert.Equal("—", network.WinrateText);

        var black = vm.ColorChart.Rows.Single(static row => row.Label == "Чёрные");
        var white = vm.ColorChart.Rows.Single(static row => row.Label == "Белые");
        Assert.Equal(3, black.Games);
        Assert.Equal("100%", black.WinrateText);
        Assert.Equal(1, white.Games);
        Assert.Equal("0%", white.WinrateText);
    }

    [Fact]
    public void График_По_Дням_Раскладывает_Партии_По_Датам()
    {
        var vm = Create(
        [
            Record("1", Now.AddDays(-1), GameMode.AI, GameOutcome.Win),
            Record("2", Now, GameMode.AI, GameOutcome.Win),
            Record("3", Now.AddHours(-1), GameMode.AI, GameOutcome.Loss),
            Record("4", Now.AddHours(-2), GameMode.Friend, GameOutcome.Draw)
        ]);
        vm.Refresh();
        vm.Select7Days();

        var bars = vm.DailyChart.Bars;
        Assert.Equal(7, bars.Count);
        Assert.Equal(Now.Date, bars[^1].Date);
        Assert.Equal(1, bars[^2].Total);
        Assert.Equal(1, bars[^1].Wins);
        Assert.Equal(1, bars[^1].Losses);
        Assert.Equal(1, bars[^1].Draws);
        Assert.Equal(3, vm.DailyChart.MaxTotal);
    }

    [Fact]
    public void Линия_Винрейта_Идёт_Накопленным_Процентом_По_Личным_Партиям()
    {
        var vm = Create(
        [
            Record("1", Now.AddDays(-4), GameMode.AI, GameOutcome.Win),
            Record("2", Now.AddDays(-3), GameMode.Friend, GameOutcome.Win),
            Record("3", Now.AddDays(-2), GameMode.AI, GameOutcome.Loss),
            Record("4", Now.AddDays(-1), GameMode.Network, GameOutcome.Win)
        ]);
        vm.Refresh();

        Assert.Equal(3, vm.WinrateChart.Values.Count);
        Assert.Equal(100, vm.WinrateChart.Values[0], 6);
        Assert.Equal(50, vm.WinrateChart.Values[1], 6);
        Assert.Equal(2 * 100.0 / 3, vm.WinrateChart.Values[2], 6);
        Assert.Contains("последние 3 из 3", vm.WinrateChartCaption, StringComparison.Ordinal);
    }

    [Fact]
    public void Последние_Партии_Показывают_До_Десяти_От_Новых_К_Старым()
    {
        var records = Enumerable.Range(0, 12)
            .Select(index => Record(
                $"game-{index:D2}",
                Now.AddMinutes(index - 11),
                index % 2 == 0 ? GameMode.AI : GameMode.Network,
                GameOutcome.Win,
                moves: index,
                color: index % 2 == 0 ? StoneColor.Black : StoneColor.White,
                size: index % 3 == 0 ? 13 : 9))
            .ToList();
        var vm = Create(records);
        vm.Refresh();

        Assert.Equal(10, vm.RecentGames.Count);
        Assert.True(vm.HasRecentGames);
        var newest = vm.RecentGames[0];
        Assert.Contains("27.12 12:00", newest.WhenText, StringComparison.Ordinal);
        Assert.Equal("По сети", newest.ModeText);
        Assert.Equal("9×9", newest.SizeText);
        Assert.Equal("Белые", newest.ColorText);
        Assert.Equal("Победа", newest.OutcomeText);
        Assert.Equal("11", newest.MovesText);
    }

    [Fact]
    public void Прогресс_Обучения_Показывается_В_Сводке()
    {
        var progress = StudyProgress.Empty;
        progress.SaveLesson("go-01", 3, completed: true);
        progress.SaveLesson("go-02", 1, completed: false);
        progress.SaveGame("game-01", 20, completed: true);
        var vm = Create(records: [], progress: progress);
        vm.Refresh();

        Assert.Equal(1, vm.LessonsCompleted);
        Assert.Equal(LessonLibrary.All.Count, vm.LessonsTotal);
        Assert.Contains($"Пройдено 1 из {LessonLibrary.All.Count}", vm.LessonsProgressText, StringComparison.Ordinal);
        Assert.True(vm.LessonsProgressValue > 0 && vm.LessonsProgressValue <= 100);

        Assert.Equal(1, vm.ReviewsCompleted);
        Assert.Equal(ReviewLibrary.All.Count, vm.ReviewsTotal);
        Assert.Contains($"Пройдено 1 из {ReviewLibrary.All.Count}", vm.ReviewsProgressText, StringComparison.Ordinal);
        Assert.True(vm.ReviewsProgressValue > 0 && vm.ReviewsProgressValue <= 100);
    }

    [Fact]
    public void Refresh_Перечитывает_Файл_Истории()
    {
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        var vm = new StatsViewModel(store, StudyProgress.Empty, new TestClock(Now));
        vm.Refresh();
        Assert.Equal(0, vm.TotalGames);

        Assert.True(store.Save(GameHistory.Empty.Append(Record("1", Now, GameMode.AI, GameOutcome.Win))).IsSuccess);
        vm.Refresh();

        Assert.Equal(1, vm.TotalGames);
        Assert.Equal("100%", vm.WinrateText);
    }

    [Fact]
    public void Выбор_Периода_Сообщает_Об_Изменениях()
    {
        var vm = Create([Record("1", Now, GameMode.AI, GameOutcome.Win)]);
        vm.Refresh();
        List<string> changed = [];
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        vm.Select7Days();

        Assert.Contains(nameof(StatsViewModel.SelectedPeriod), changed);
        Assert.Contains(nameof(StatsViewModel.Is7DaysPeriod), changed);
        Assert.Contains(nameof(StatsViewModel.DailyChart), changed);

        changed.Clear();
        vm.Select7Days();
        Assert.Empty(changed);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private StatsViewModel Create(IReadOnlyList<GameRecord> records, StudyProgress? progress = null)
    {
        var store = new GameHistoryStore(Path.Combine(_directory, "games.json"));
        Assert.True(store.Save(new GameHistory(records)).IsSuccess);

        return new StatsViewModel(store, progress ?? StudyProgress.Empty, new TestClock(Now));
    }

    private static GameRecord Record(
        string id,
        DateTimeOffset playedAt,
        GameMode mode,
        GameOutcome outcome,
        int size = 9,
        StoneColor? color = null,
        int moves = 12,
        int seconds = 60,
        string? difficulty = null) => new()
    {
        Id = id,
        PlayedAt = playedAt,
        Mode = mode,
        BoardSize = size,
        Komi = size == 13 ? Komi.For13x13.Value : size == 19 ? Komi.For19x19.Value : Komi.For9x9.Value,
        PlayerColor = color ?? StoneColor.Black,
        Outcome = outcome,
        MoveCount = moves,
        DurationSeconds = seconds,
        Difficulty = mode == GameMode.AI ? difficulty ?? "20 кю" : null
    };
}

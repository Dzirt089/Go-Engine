using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.ViewModels;

/// <summary>Модель экрана «Статистика»: показатели, графики, последние партии и обучение.</summary>
/// <remarks>
/// <para>
/// Все числа считаются здесь из двух источников: истории партий (<see cref="GameHistoryStore"/>,
/// файл <c>games.json</c>) и прогресса обучения (<see cref="StudyProgress"/>). Вид только
/// показывает готовые строки и данные графиков и ничего не пересчитывает.
/// </para>
/// <para>
/// Винрейт считается только по личным партиям (с ИИ и по сети): у партии с другом за одним
/// устройством нет одного «игрока», относительно которого называть победу. Формула —
/// победы / (победы + поражения): ничьи в знаменатель не входят, а без решающих личных партий
/// винрейт не определён и показывается «—». Серия побед/поражений подряд считается по всем
/// партиям периода; ничья серию обрывает.
/// </para>
/// <para>
/// Период «7 дней» и «30 дней» включают сегодняшний день: семь календарных дней от сегодня
/// минус шесть и тридцать от сегодня минус двадцать девять. «Всё время» считает все записи,
/// а график по дням на нём показывает последние 30 дней — столько столбцов ещё читается.
/// </para>
/// </remarks>
public sealed class StatsViewModel : INotifyPropertyChanged
{
    /// <summary>Текст пустого состояния: партий ещё не было.</summary>
    public const string EmptyHistoryText =
        "Пока нет сыгранных партий. Сыграйте партию с ИИ или с другом — здесь появится подробная статистика.";

    /// <summary>Текст пустого периода: партии есть, но не за выбранный срок.</summary>
    public const string NoGamesInPeriodHint =
        "За выбранный период партий нет. Выберите «Всё время» или сыграйте новую партию.";

    /// <summary>Сколько последних партий показывается списком.</summary>
    private const int RecentLimit = 10;

    /// <summary>Сколько последних личных партий попадает на график винрейта.</summary>
    private const int WinrateChartLimit = 30;

    /// <summary>Число дней на графике по дням для периодов «30 дней» и «всё время».</summary>
    private const int MonthDays = 30;

    /// <summary>Число дней на графике по дням для периода «7 дней».</summary>
    private const int WeekDays = 7;

    /// <summary>Свойства, которые вид перечитывает при обновлении статистики.</summary>
    private static readonly string[] PropertyNames =
    [
        nameof(SelectedPeriod), nameof(IsAllTimePeriod), nameof(Is30DaysPeriod), nameof(Is7DaysPeriod),
        nameof(TotalGames), nameof(GamesText), nameof(Wins), nameof(WinsText),
        nameof(Losses), nameof(LossesText), nameof(Draws), nameof(DrawsText),
        nameof(PersonalGames), nameof(WinratePercent), nameof(WinrateText),
        nameof(StreakCount), nameof(IsWinStreak), nameof(StreakText),
        nameof(AverageMoves), nameof(AverageMovesText), nameof(TotalDurationSeconds), nameof(TotalDurationText),
        nameof(HasAnyGames), nameof(HasGames), nameof(IsEmptyState), nameof(ShowPeriodEmpty),
        nameof(EmptyStateText), nameof(NoGamesInPeriodText),
        nameof(DailyChart), nameof(DailyChartCaption),
        nameof(WinrateChart), nameof(WinrateChartCaption),
        nameof(OutcomeChart), nameof(OutcomeCenterNumber), nameof(OutcomeCenterCaption),
        nameof(OutcomeLegendWinText), nameof(OutcomeLegendLossText), nameof(OutcomeLegendDrawText),
        nameof(SizeChart), nameof(DifficultyChart), nameof(ModeChart), nameof(ColorChart),
        nameof(RecentGames), nameof(HasRecentGames), nameof(RecentEmptyText),
        nameof(LessonsCompleted), nameof(LessonsTotal), nameof(LessonsProgressText), nameof(LessonsProgressValue),
        nameof(ReviewsCompleted), nameof(ReviewsTotal), nameof(ReviewsProgressText), nameof(ReviewsProgressValue)
    ];

    private readonly GameHistoryStore _historyStore;
    private readonly StudyProgress _progress;
    private readonly TimeProvider _time;

    private IReadOnlyList<GameRecord> _allRecords = [];
    private StatsPeriod _period = StatsPeriod.AllTime;

    /// <summary>Создаёт модель экрана статистики.</summary>
    /// <param name="historyStore">Хранилище истории партий.</param>
    /// <param name="progress">Прогресс обучения: уроки и разборы.</param>
    /// <param name="time">Источник времени для периодов и дат; <c>null</c> — часы приложения.</param>
    public StatsViewModel(GameHistoryStore historyStore, StudyProgress progress, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(historyStore);
        ArgumentNullException.ThrowIfNull(progress);

        _historyStore = historyStore;
        _progress = progress;
        _time = time ?? AppLog.Time;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Выбранный период.</summary>
    public StatsPeriod SelectedPeriod => _period;

    /// <summary>Выбран период «Всё время».</summary>
    public bool IsAllTimePeriod => _period == StatsPeriod.AllTime;

    /// <summary>Выбран период «30 дней».</summary>
    public bool Is30DaysPeriod => _period == StatsPeriod.Days30;

    /// <summary>Выбран период «7 дней».</summary>
    public bool Is7DaysPeriod => _period == StatsPeriod.Days7;

    /// <summary>Всего партий за период.</summary>
    public int TotalGames { get; private set; }

    /// <summary>Всего партий строкой.</summary>
    public string GamesText => TotalGames.ToString(CultureInfo.InvariantCulture);

    /// <summary>Побед за период.</summary>
    public int Wins { get; private set; }

    /// <summary>Побед строкой.</summary>
    public string WinsText => Wins.ToString(CultureInfo.InvariantCulture);

    /// <summary>Поражений за период.</summary>
    public int Losses { get; private set; }

    /// <summary>Поражений строкой.</summary>
    public string LossesText => Losses.ToString(CultureInfo.InvariantCulture);

    /// <summary>Ничьих за период.</summary>
    public int Draws { get; private set; }

    /// <summary>Ничьих строкой.</summary>
    public string DrawsText => Draws.ToString(CultureInfo.InvariantCulture);

    /// <summary>Личных партий (с ИИ и по сети) за период.</summary>
    public int PersonalGames { get; private set; }

    /// <summary>Винрейт по личным партиям (победы / (победы + поражения)), 0…100, или <c>null</c>, если решающих партий нет.</summary>
    public double? WinratePercent { get; private set; }

    /// <summary>Винрейт строкой: «62%» или «—».</summary>
    public string WinrateText => WinratePercent is { } value
        ? string.Create(CultureInfo.InvariantCulture, $"{Math.Round(value, MidpointRounding.AwayFromZero):0}%")
        : "—";

    /// <summary>Длина текущей серии побед или поражений; 0 — серии нет.</summary>
    public int StreakCount { get; private set; }

    /// <summary>Текущая серия — победы; иначе поражения (при ненулевой длине).</summary>
    public bool IsWinStreak { get; private set; }

    /// <summary>Серия строкой: «3 победы подряд» или «—».</summary>
    public string StreakText { get; private set; } = "—";

    /// <summary>Среднее число ходов на партию или <c>null</c>, если партий нет.</summary>
    public double? AverageMoves { get; private set; }

    /// <summary>Среднее число ходов строкой: «12,4» или «—».</summary>
    public string AverageMovesText { get; private set; } = "—";

    /// <summary>Суммарное время партий за период в секундах.</summary>
    public long TotalDurationSeconds { get; private set; }

    /// <summary>Суммарное время партий строкой «чч:мм».</summary>
    public string TotalDurationText { get; private set; } = "00:00";

    /// <summary>В истории (за всё время) есть хотя бы одна партия.</summary>
    public bool HasAnyGames { get; private set; }

    /// <summary>За выбранный период есть хотя бы одна партия.</summary>
    public bool HasGames { get; private set; }

    /// <summary>Показать пустое состояние: партий нет вовсе.</summary>
    public bool IsEmptyState => !HasAnyGames;

    /// <summary>Показать подсказку пустого периода: партии есть, но не за выбранный срок.</summary>
    public bool ShowPeriodEmpty => HasAnyGames && !HasGames;

    /// <summary>Дружелюбный текст пустого состояния.</summary>
    public string EmptyStateText => EmptyHistoryText;

    /// <summary>Текст пустого периода.</summary>
    public string NoGamesInPeriodText => NoGamesInPeriodHint;

    /// <summary>Данные графика «Партии по дням».</summary>
    public DailyChartData DailyChart { get; private set; } = DailyChartData.Empty;

    /// <summary>Подпись к графику «Партии по дням»: сколько дней показано.</summary>
    public string DailyChartCaption { get; private set; } = "Последние 30 дней";

    /// <summary>Данные графика «Винрейт по партиям».</summary>
    public WinrateChartData WinrateChart { get; private set; } = WinrateChartData.Empty;

    /// <summary>Подпись к графику винрейта.</summary>
    public string WinrateChartCaption { get; private set; } = "Нет личных партий за период";

    /// <summary>Данные кольцевой диаграммы «Исходы».</summary>
    public OutcomeChartData OutcomeChart { get; private set; } = OutcomeChartData.Empty;

    /// <summary>Число в центре кольца — всего партий.</summary>
    public string OutcomeCenterNumber => TotalGames.ToString(CultureInfo.InvariantCulture);

    /// <summary>Подпись под числом в центре кольца.</summary>
    public string OutcomeCenterCaption => GamesWord(TotalGames);

    /// <summary>Строка легенды «Победы».</summary>
    public string OutcomeLegendWinText => $"Победы: {Wins}";

    /// <summary>Строка легенды «Поражения».</summary>
    public string OutcomeLegendLossText => $"Поражения: {Losses}";

    /// <summary>Строка легенды «Ничьи».</summary>
    public string OutcomeLegendDrawText => $"Ничьи: {Draws}";

    /// <summary>Данные разбивки по размеру доски.</summary>
    public BreakdownChartData SizeChart { get; private set; } = BreakdownChartData.Empty;

    /// <summary>Данные разбивки по сложности ИИ.</summary>
    public BreakdownChartData DifficultyChart { get; private set; } = BreakdownChartData.Empty;

    /// <summary>Данные разбивки по режиму.</summary>
    public BreakdownChartData ModeChart { get; private set; } = BreakdownChartData.Empty;

    /// <summary>Данные разбивки по цвету игрока.</summary>
    public BreakdownChartData ColorChart { get; private set; } = BreakdownChartData.Empty;

    /// <summary>Последние партии периода от новых к старым.</summary>
    public IReadOnlyList<RecentGameRow> RecentGames { get; private set; } = [];

    /// <summary>В списке последних партий есть записи.</summary>
    public bool HasRecentGames => RecentGames.Count > 0;

    /// <summary>Текст пустого списка последних партий.</summary>
    public string RecentEmptyText => HasAnyGames ? "За выбранный период партий нет." : "Партий пока нет.";

    /// <summary>Пройдено уроков.</summary>
    public int LessonsCompleted { get; private set; }

    /// <summary>Всего уроков в курсе.</summary>
    public int LessonsTotal { get; private set; }

    /// <summary>Строка прогресса уроков: «Пройдено 2 из 10».</summary>
    public string LessonsProgressText => $"Пройдено {LessonsCompleted} из {LessonsTotal}";

    /// <summary>Доля пройденных уроков в процентах, 0…100.</summary>
    public double LessonsProgressValue { get; private set; }

    /// <summary>Пройдено разборов партий.</summary>
    public int ReviewsCompleted { get; private set; }

    /// <summary>Всего разборов партий в курсе.</summary>
    public int ReviewsTotal { get; private set; }

    /// <summary>Строка прогресса разборов: «Пройдено 1 из 6».</summary>
    public string ReviewsProgressText => $"Пройдено {ReviewsCompleted} из {ReviewsTotal}";

    /// <summary>Доля пройденных разборов в процентах, 0…100.</summary>
    public double ReviewsProgressValue { get; private set; }

    /// <summary>Перечитывает историю партий из файла и пересчитывает показатели.</summary>
    /// <remarks>
    /// Вызывается при каждом открытии экрана: экран живёт один раз, а партии могли сыграться
    /// после его создания.
    /// </remarks>
    public void Refresh()
    {
        _allRecords = _historyStore.Load().Records;

        Recompute();
    }

    /// <summary>Выбирает период и пересчитывает показатели.</summary>
    /// <param name="period">Новый период.</param>
    public void SelectPeriod(StatsPeriod period)
    {
        if (!Enum.IsDefined(period))
        {
            throw new ArgumentOutOfRangeException(nameof(period), period, "Неизвестный период статистики.");
        }

        if (_period == period)
        {
            return;
        }

        _period = period;

        Recompute();
    }

    /// <summary>Выбирает период «Всё время».</summary>
    public void SelectAllTime() => SelectPeriod(StatsPeriod.AllTime);

    /// <summary>Выбирает период «30 дней».</summary>
    public void Select30Days() => SelectPeriod(StatsPeriod.Days30);

    /// <summary>Выбирает период «7 дней».</summary>
    public void Select7Days() => SelectPeriod(StatsPeriod.Days7);

    /// <summary>Пересчитывает все показатели по текущему периоду.</summary>
    private void Recompute()
    {
        var today = LocalDate(_time.GetUtcNow()).Date;
        DateTime? from = _period switch
        {
            StatsPeriod.Days7 => today.AddDays(-(WeekDays - 1)),
            StatsPeriod.Days30 => today.AddDays(-(MonthDays - 1)),
            _ => null
        };

        // Даты в будущем отсекаются наравне со старыми: при сбое часов или правке файла запись
        // «из будущего» не должна попадать в итоги и разбивки, хотя в столбцы по дням она и так не входит.
        var filtered = _allRecords
            .Where(record =>
            {
                var date = LocalDate(record.PlayedAt);

                return date <= today && (from is null || date >= from.Value);
            })
            .ToList();

        TotalGames = filtered.Count;
        Wins = filtered.Count(static record => record.Outcome == GameOutcome.Win);
        Losses = filtered.Count(static record => record.Outcome == GameOutcome.Loss);
        Draws = filtered.Count(static record => record.Outcome == GameOutcome.Draw);

        var personal = filtered.Where(static record => record.IsPersonal).ToList();
        PersonalGames = personal.Count;
        WinratePercent = WinrateOf(personal);

        ComputeStreak(filtered);

        AverageMoves = filtered.Count > 0 ? filtered.Average(static record => record.MoveCount) : null;
        AverageMovesText = AverageMoves is { } average ? FormatNumber(average) : "—";

        TotalDurationSeconds = filtered.Sum(static record => (long)Math.Max(0, record.DurationSeconds));
        TotalDurationText = string.Create(
            CultureInfo.InvariantCulture,
            $"{TotalDurationSeconds / 3600:D2}:{(TotalDurationSeconds % 3600) / 60:D2}");

        HasAnyGames = _allRecords.Any(record => LocalDate(record.PlayedAt) <= today);
        HasGames = filtered.Count > 0;

        DailyChart = BuildDaily(today, filtered);
        DailyChartCaption = _period == StatsPeriod.Days7
            ? "Последние 7 дней"
            : "Последние 30 дней";

        WinrateChart = BuildWinrate(personal);
        WinrateChartCaption = personal.Count == 0
            ? "Нет личных партий за период"
            : WinrateChart.IsEmpty
                ? "Личные партии: только ничьи"
                : $"Личные партии: последние {WinrateChart.Values.Count} из {personal.Count}";

        OutcomeChart = new OutcomeChartData(Wins, Losses, Draws);

        SizeChart = BuildBySize(filtered, personal);
        DifficultyChart = BuildByDifficulty(filtered);
        ModeChart = BuildByMode(filtered);
        ColorChart = BuildByColor(filtered, personal);

        RecentGames = filtered
            .AsEnumerable()
            .Reverse()
            .Take(RecentLimit)
            .Select(ToRecentRow)
            .ToList()
            .AsReadOnly();

        LessonsCompleted = _progress.CompletedLessons;
        LessonsTotal = LessonLibrary.All.Count;
        LessonsProgressValue = ProgressOf(LessonsCompleted, LessonsTotal);

        ReviewsCompleted = _progress.CompletedGames;
        ReviewsTotal = ReviewLibrary.All.Count;
        ReviewsProgressValue = ProgressOf(ReviewsCompleted, ReviewsTotal);

        foreach (var name in PropertyNames)
        {
            OnPropertyChanged(name);
        }
    }

    /// <summary>Считает текущую серию побед или поражений по последним партиям.</summary>
    /// <param name="filtered">Партии периода от старых к новым.</param>
    private void ComputeStreak(IReadOnlyList<GameRecord> filtered)
    {
        StreakCount = 0;
        IsWinStreak = false;

        if (filtered.Count == 0)
        {
            StreakText = "—";

            return;
        }

        var outcome = filtered[^1].Outcome;

        if (outcome != GameOutcome.Win && outcome != GameOutcome.Loss)
        {
            StreakText = "—";

            return;
        }

        IsWinStreak = outcome == GameOutcome.Win;

        for (var index = filtered.Count - 1; index >= 0 && filtered[index].Outcome == outcome; index--)
        {
            StreakCount++;
        }

        StreakText = IsWinStreak
            ? $"{StreakCount} {Plural(StreakCount, "победа", "победы", "побед")} подряд"
            : $"{StreakCount} {Plural(StreakCount, "поражение", "поражения", "поражений")} подряд";
    }

    /// <summary>Строит столбцы по дням за последние 7 или 30 дней.</summary>
    /// <param name="today">Сегодняшняя дата по местному времени.</param>
    /// <param name="filtered">Партии периода от старых к новым.</param>
    /// <returns>Данные графика.</returns>
    private DailyChartData BuildDaily(DateTime today, IReadOnlyList<GameRecord> filtered)
    {
        var days = _period == StatsPeriod.Days7 ? WeekDays : MonthDays;
        var start = today.AddDays(-(days - 1));
        Dictionary<DateTime, (int Wins, int Losses, int Draws)> counts = [];

        foreach (var record in filtered)
        {
            var date = LocalDate(record.PlayedAt);

            if (date < start || date > today)
            {
                continue;
            }

            var current = counts.GetValueOrDefault(date);

            counts[date] = record.Outcome switch
            {
                var value when value == GameOutcome.Win => (current.Wins + 1, current.Losses, current.Draws),
                var value when value == GameOutcome.Loss => (current.Wins, current.Losses + 1, current.Draws),
                _ => (current.Wins, current.Losses, current.Draws + 1)
            };
        }

        List<DailyGameBar> bars = [];

        for (var index = 0; index < days; index++)
        {
            var date = start.AddDays(index);
            var day = counts.GetValueOrDefault(date);

            bars.Add(new DailyGameBar(date, day.Wins, day.Losses, day.Draws));
        }

        return new DailyChartData(bars.AsReadOnly(), days);
    }

    /// <summary>Строит линию накопленного винрейта по последним личным партиям.</summary>
    /// <param name="personal">Личные партии периода от старых к новым.</param>
    /// <returns>Данные графика.</returns>
    private static WinrateChartData BuildWinrate(IReadOnlyList<GameRecord> personal)
    {
        if (personal.Count == 0)
        {
            return WinrateChartData.Empty;
        }

        List<double> values = [];
        var winsSoFar = 0;
        var lossesSoFar = 0;
        var firstIndex = Math.Max(0, personal.Count - WinrateChartLimit);

        for (var index = 0; index < personal.Count; index++)
        {
            if (personal[index].Outcome == GameOutcome.Win)
            {
                winsSoFar++;
            }
            else if (personal[index].Outcome == GameOutcome.Loss)
            {
                lossesSoFar++;
            }

            // Ничьи не меняют знаменатель. Пока решающих партий не было, винрейт не определён:
            // точку не рисуем, иначе линия начиналась бы с ложного нуля.
            var decisive = winsSoFar + lossesSoFar;

            if (index >= firstIndex && decisive > 0)
            {
                values.Add(winsSoFar * 100.0 / decisive);
            }
        }

        return new WinrateChartData(values.AsReadOnly());
    }

    /// <summary>Винрейт: победы / (победы + поражения), ничьи в знаменатель не входят.</summary>
    /// <param name="games">Партии, по которым считается винрейт.</param>
    /// <returns>Проценты 0…100 или <c>null</c>, если решающих партий нет.</returns>
    private static double? WinrateOf(IEnumerable<GameRecord> games)
    {
        var wins = 0;
        var losses = 0;

        foreach (var record in games)
        {
            if (record.Outcome == GameOutcome.Win)
            {
                wins++;
            }
            else if (record.Outcome == GameOutcome.Loss)
            {
                losses++;
            }
        }

        var decisive = wins + losses;

        return decisive > 0 ? wins * 100.0 / decisive : null;
    }

    /// <summary>Строит разбивку по размеру доски: все три размера, даже с нулями.</summary>
    /// <param name="filtered">Партии периода.</param>
    /// <param name="personal">Личные партии периода.</param>
    /// <returns>Строки разбивки.</returns>
    private static BreakdownChartData BuildBySize(IReadOnlyList<GameRecord> filtered, IReadOnlyList<GameRecord> personal)
    {
        List<BreakdownRow> rows = [];

        foreach (var size in BoardSizes.All)
        {
            var games = filtered.Count(record => record.BoardSize == size.Value);
            var personalSize = personal.Where(record => record.BoardSize == size.Value);

            rows.Add(new BreakdownRow(BoardSizes.Label(size), games, WinrateOf(personalSize)));
        }

        return new BreakdownChartData(rows.AsReadOnly());
    }

    /// <summary>Строит разбивку по сложности ИИ: только уровни, с которыми играли.</summary>
    /// <param name="filtered">Партии периода.</param>
    /// <returns>Строки разбивки.</returns>
    private static BreakdownChartData BuildByDifficulty(IReadOnlyList<GameRecord> filtered)
    {
        var rows = filtered
            .Where(static record => record.Mode == GameMode.AI && !string.IsNullOrWhiteSpace(record.Difficulty))
            .GroupBy(static record => record.Difficulty!)
            .OrderByDescending(static group => group.Count())
            .ThenBy(static group => group.Key, StringComparer.Ordinal)
            .Select(static group => new BreakdownRow(
                group.Key,
                group.Count(),
                WinrateOf(group)))
            .ToList()
            .AsReadOnly();

        return new BreakdownChartData(rows);
    }

    /// <summary>Строит разбивку по режиму: все режимы, винрейт только у личных.</summary>
    /// <param name="filtered">Партии периода.</param>
    /// <returns>Строки разбивки.</returns>
    private static BreakdownChartData BuildByMode(IReadOnlyList<GameRecord> filtered)
    {
        List<BreakdownRow> rows = [];

        foreach (var mode in GameMode.All)
        {
            var games = filtered.Count(record => record.Mode == mode);
            double? winrate = mode == GameMode.Friend
                ? null
                : WinrateOf(filtered.Where(record => record.Mode == mode));

            rows.Add(new BreakdownRow(ModeLabel(mode), games, winrate));
        }

        return new BreakdownChartData(rows.AsReadOnly());
    }

    /// <summary>Строит разбивку по цвету игрока: оба цвета всегда.</summary>
    /// <param name="filtered">Партии периода.</param>
    /// <param name="personal">Личные партии периода.</param>
    /// <returns>Строки разбивки.</returns>
    private static BreakdownChartData BuildByColor(IReadOnlyList<GameRecord> filtered, IReadOnlyList<GameRecord> personal)
    {
        List<BreakdownRow> rows = [];

        foreach (var color in new[] { StoneColor.Black, StoneColor.White })
        {
            var games = filtered.Count(record => record.PlayerColor == color);
            var personalColor = personal.Where(record => record.PlayerColor == color);

            rows.Add(new BreakdownRow(StoneColorLabels.Label(color), games, WinrateOf(personalColor)));
        }

        return new BreakdownChartData(rows.AsReadOnly());
    }

    /// <summary>Превращает запись истории в строку списка последних партий.</summary>
    /// <param name="record">Запись истории.</param>
    /// <returns>Строка для вида.</returns>
    private RecentGameRow ToRecentRow(GameRecord record) => new(
        TimeZoneInfo.ConvertTime(record.PlayedAt, _time.LocalTimeZone)
            .ToString("dd.MM HH:mm", CultureInfo.InvariantCulture),
        ModeLabel(record.Mode),
        string.Create(CultureInfo.InvariantCulture, $"{record.BoardSize}×{record.BoardSize}"),
        StoneColorLabels.Label(record.PlayerColor),
        OutcomeLabel(record.Outcome),
        record.MoveCount.ToString(CultureInfo.InvariantCulture));

    /// <summary>Местная дата момента времени.</summary>
    /// <param name="moment">Момент времени.</param>
    /// <returns>Дата в часовом поясе источника времени.</returns>
    private DateTime LocalDate(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, _time.LocalTimeZone).Date;

    /// <summary>Подпись режима для игрока.</summary>
    /// <param name="mode">Режим партии.</param>
    /// <returns>«С ИИ», «С другом» или «По сети».</returns>
    private static string ModeLabel(GameMode mode) =>
        mode == GameMode.AI ? "С ИИ" : mode == GameMode.Friend ? "С другом" : "По сети";

    /// <summary>Подпись исхода для игрока.</summary>
    /// <param name="outcome">Исход партии.</param>
    /// <returns>«Победа», «Поражение» или «Ничья».</returns>
    private static string OutcomeLabel(GameOutcome outcome) =>
        outcome == GameOutcome.Win ? "Победа" : outcome == GameOutcome.Loss ? "Поражение" : "Ничья";

    /// <summary>Склонение существительного по числу.</summary>
    /// <param name="count">Число.</param>
    /// <param name="one">Форма для одного.</param>
    /// <param name="few">Форма для двух-четырёх.</param>
    /// <param name="many">Форма для пяти и более.</param>
    /// <returns>Нужная форма слова.</returns>
    private static string Plural(int count, string one, string few, string many)
    {
        var remainder100 = count % 100;
        var remainder10 = count % 10;

        if (remainder100 is >= 11 and <= 14)
        {
            return many;
        }

        return remainder10 switch
        {
            1 => one,
            >= 2 and <= 4 => few,
            _ => many
        };
    }

    /// <summary>Слово «игра» в нужной форме для числа в центре кольца.</summary>
    /// <param name="count">Число партий.</param>
    /// <returns>«игра», «игры» или «игр».</returns>
    private static string GamesWord(int count) => Plural(count, "игра", "игры", "игр");

    /// <summary>Доля в процентах с ограничением 0…100.</summary>
    /// <param name="completed">Пройдено.</param>
    /// <param name="total">Всего.</param>
    /// <returns>Проценты для полосы прогресса.</returns>
    private static double ProgressOf(int completed, int total) =>
        total <= 0 ? 0 : Math.Clamp(completed * 100.0 / total, 0, 100);

    /// <summary>Форматирует дробное число по-русски: один знак после запятой, без лишнего нуля.</summary>
    /// <param name="value">Число.</param>
    /// <returns>Например, «12,4» или «12».</returns>
    private static string FormatNumber(double value) =>
        value.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Сообщает виду об изменении свойства.</summary>
    /// <param name="propertyName">Имя свойства; пустая строка — обновить все привязки.</param>
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    /// <summary>Полный список имён свойств для проверок и отладки.</summary>
    internal static IReadOnlyList<string> NotifiedPropertyNames => PropertyNames;
}

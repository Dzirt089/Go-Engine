using System.Globalization;
using System.Text;
using GoEngine.AI;

namespace GoEngine.App.Calibration;

/// <summary>Итог одной пары уровней: победы, аборты, винрейт и запас сильнейшего.</summary>
/// <param name="Pair">Пара уровней.</param>
/// <param name="Games">Сколько партий пытались сыграть, включая аборты.</param>
/// <param name="BlackWins">Победы чёрных.</param>
/// <param name="WhiteWins">Победы белых.</param>
/// <param name="StrongerWins">Победы сильнейшего уровня пары.</param>
/// <param name="Aborted">Партии, прерванные ошибкой или без победителя.</param>
/// <param name="AbortReasons">Причины абортов в порядке появления.</param>
/// <param name="StrongerBlackGames">Решившиеся партии, где сильнейший играл чёрными.</param>
/// <param name="StrongerBlackWins">Победы сильнейшего, когда он играл чёрными.</param>
/// <param name="StrongerWhiteGames">Решившиеся партии, где сильнейший играл белыми.</param>
/// <param name="StrongerWhiteWins">Победы сильнейшего, когда он играл белыми.</param>
/// <param name="MarginGames">Партии с известным счётом; сдачи и аборты не входят.</param>
/// <param name="StrongerMargin">Средний запас в очках с точки зрения сильнейшего; <c>null</c>, если счёта нет.</param>
/// <remarks>
/// Счётчики по цветам отделяют силу уровня от перевеса первого хода: на 9×9 чёрные
/// выигрывают чаще, и общий винрейт сильнейшего это скрывает. Запас в очках не зависит
/// от победителя партии и показывает, насколько сильный был впереди в среднем.
/// Аборты не входят ни в один знаменатель.
/// </remarks>
public sealed record CalibrationPairReport(
    CalibrationPair Pair,
    int Games,
    int BlackWins,
    int WhiteWins,
    int StrongerWins,
    int Aborted,
    IReadOnlyList<string> AbortReasons,
    int StrongerBlackGames = 0,
    int StrongerBlackWins = 0,
    int StrongerWhiteGames = 0,
    int StrongerWhiteWins = 0,
    int MarginGames = 0,
    double? StrongerMargin = null)
{
    /// <summary>Доля побед сильнейшего среди решившихся партий.</summary>
    /// <remarks>
    /// Аборты не входят в знаменатель: партия, упавшая с <c>AiException</c>, не говорит о силе
    /// уровня. Если решившихся партий нет, винрейт — 0, а не деление на ноль.
    /// </remarks>
    public double Winrate
    {
        get
        {
            var decided = Games - Aborted;

            return decided <= 0 ? 0 : (double)StrongerWins / decided;
        }
    }
}

/// <summary>Отчёт калибровки: строки пар, пропущенные уровни и время прогона.</summary>
/// <remarks>
/// Отчёт только собирает данные и печатает их: Markdown — для консоли и отчёта задачи, CSV —
/// для таблицы. Файл пишет голова Desktop, чтобы у библиотеки интерфейса не появлялось лишнего
/// знания о расположении артефактов.
/// </remarks>
public sealed class CalibrationReport
{
    /// <summary>Заголовок CSV: прежние колонки T-086, затем запас и цвета сильнейшего.</summary>
    /// <remarks>
    /// Порядок первых колонок зафиксирован задачей T-086 и не меняется: новые колонки
    /// дописаны в конец, чтобы старые таблицы читались по тем же индексам.
    /// </remarks>
    public const string CsvHeader =
        "pair;games;black_wins;white_wins;stronger;winrate;aborted;seed;"
        + "stronger_black_games;stronger_black_wins;stronger_white_games;stronger_white_wins;"
        + "margin_games;stronger_margin";

    /// <summary>Собирает отчёт прогона.</summary>
    /// <param name="options">Настройки прогона.</param>
    /// <param name="pairs">Итоги пар.</param>
    /// <param name="unavailableLevels">Уровни, пропущенные из-за отсутствия модели.</param>
    /// <param name="elapsed">Время прогона.</param>
    public CalibrationReport(
        CalibrationOptions options,
        IReadOnlyList<CalibrationPairReport> pairs,
        IReadOnlyList<DifficultyLevel> unavailableLevels,
        TimeSpan elapsed)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(pairs);
        ArgumentNullException.ThrowIfNull(unavailableLevels);

        Options = options;
        Pairs = pairs;
        UnavailableLevels = unavailableLevels;
        Elapsed = elapsed;
    }

    /// <summary>Настройки прогона.</summary>
    public CalibrationOptions Options { get; }

    /// <summary>Итоги пар в порядке плана.</summary>
    public IReadOnlyList<CalibrationPairReport> Pairs { get; }

    /// <summary>Уровни, пропущенные из-за отсутствия модели.</summary>
    public IReadOnlyList<DifficultyLevel> UnavailableLevels { get; }

    /// <summary>Время прогона.</summary>
    public TimeSpan Elapsed { get; }

    /// <summary>Собирает Markdown-таблицу с временем и seed в конце.</summary>
    /// <returns>Текст для консоли и отчёта задачи.</returns>
    public string ToMarkdown()
    {
        var builder = new StringBuilder();
        builder.AppendLine(
            $"### Калибровка AI: доска {Options.Size.Value}x{Options.Size.Value}, "
            + $"seed {Options.Seed.ToString(CultureInfo.InvariantCulture)}, "
            + $"партий на пару {Options.Games.ToString(CultureInfo.InvariantCulture)}");
        builder.AppendLine();
        builder.AppendLine("| Пара | Партий | Чёрные | Белые | Сильнейший | Винрейт сильного | Аборты | Чёрными | Белыми | Запас сильного |");
        builder.AppendLine("|---|---:|---:|---:|---|---:|---:|---|---|---:|");

        foreach (var pair in Pairs)
        {
            builder.AppendLine(
                $"| {pair.Pair.Label} | {pair.Games} | {pair.BlackWins} | {pair.WhiteWins} | "
                + $"{pair.Pair.Stronger.Name} | {FormatWinrate(pair.Winrate)} | {pair.Aborted} | "
                + $"{FormatColorRecord(pair.StrongerBlackWins, pair.StrongerBlackGames)} | "
                + $"{FormatColorRecord(pair.StrongerWhiteWins, pair.StrongerWhiteGames)} | "
                + $"{FormatMarkdownMargin(pair.StrongerMargin)} |");
        }

        if (UnavailableLevels.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine(
                $"Уровни без модели (пропущены): {string.Join(", ", UnavailableLevels.Select(level => level.Name))}.");
        }

        var aborts = Pairs.Where(pair => pair.Aborted > 0).ToArray();

        if (aborts.Length > 0)
        {
            builder.AppendLine();
            builder.AppendLine("Аборты:");

            foreach (var pair in aborts)
            {
                foreach (var group in pair.AbortReasons.GroupBy(reason => reason))
                {
                    builder.AppendLine($"- {pair.Pair.Label}: {group.Count()} — {group.Key}");
                }
            }
        }

        builder.AppendLine();
        builder.AppendLine($"Время прогона: {FormatElapsed(Elapsed)}.");
        builder.AppendLine($"Seed: {Options.Seed.ToString(CultureInfo.InvariantCulture)}.");

        return builder.ToString();
    }

    /// <summary>Собирает CSV с заголовком и строкой на каждую пару.</summary>
    /// <returns>Текст CSV с разделителем «точка с запятой».</returns>
    public string ToCsv()
    {
        var builder = new StringBuilder();
        builder.AppendLine(CsvHeader);

        foreach (var pair in Pairs)
        {
            builder
                .Append(pair.Pair.Label).Append(';')
                .Append(pair.Games.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(pair.BlackWins.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(pair.WhiteWins.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(pair.Pair.Stronger.Name).Append(';')
                .Append(FormatWinrate(pair.Winrate)).Append(';')
                .Append(pair.Aborted.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(Options.Seed.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(pair.StrongerBlackGames.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(pair.StrongerBlackWins.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(pair.StrongerWhiteGames.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(pair.StrongerWhiteWins.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(pair.MarginGames.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(FormatCsvMargin(pair.StrongerMargin))
                .AppendLine();
        }

        return builder.ToString();
    }

    /// <summary>Печатает винрейт с тремя знаками после запятой и точкой.</summary>
    /// <param name="winrate">Доля побед от 0 до 1.</param>
    /// <returns>Строка вида <c>0.500</c>.</returns>
    private static string FormatWinrate(double winrate) =>
        winrate.ToString("0.000", CultureInfo.InvariantCulture);

    /// <summary>Печатает счёт по цвету сильнейшего как «победы/партии».</summary>
    /// <param name="wins">Победы сильнейшего этим цветом.</param>
    /// <param name="games">Решившиеся партии этим цветом.</param>
    /// <returns>Строка вида <c>3/5</c>.</returns>
    private static string FormatColorRecord(int wins, int games) =>
        $"{wins.ToString(CultureInfo.InvariantCulture)}/{games.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Печатает средний запас в очках с тремя знаками для CSV.</summary>
    /// <param name="margin">Средний запас; <c>null</c> — счёта не было.</param>
    /// <returns>Строка вида <c>-2.500</c> или пустая ячейка.</returns>
    private static string FormatCsvMargin(double? margin) =>
        margin is { } value ? value.ToString("0.000", CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>Печатает средний запас в очках с одним знаком для Markdown.</summary>
    /// <param name="margin">Средний запас; <c>null</c> — счёта не было.</param>
    /// <returns>Строка вида <c>-2.5</c> или прочерк.</returns>
    private static string FormatMarkdownMargin(double? margin) =>
        margin is { } value ? value.ToString("0.0", CultureInfo.InvariantCulture) : "—";

    /// <summary>Печатает время прогона без долей секунды.</summary>
    /// <param name="elapsed">Время прогона.</param>
    /// <returns>Строка вида <c>00:12:34</c>.</returns>
    private static string FormatElapsed(TimeSpan elapsed) =>
        elapsed.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
}

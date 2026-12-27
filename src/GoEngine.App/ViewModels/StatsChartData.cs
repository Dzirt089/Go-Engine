namespace GoEngine.App.ViewModels;

using System.Globalization;

/// <summary>Период, за который считается статистика.</summary>
public enum StatsPeriod
{
    /// <summary>Всё время.</summary>
    AllTime,

    /// <summary>Последние 30 дней, включая сегодняшний.</summary>
    Days30,

    /// <summary>Последние 7 дней, включая сегодняшний.</summary>
    Days7
}

/// <summary>Столбец одного дня на графике «Партии по дням».</summary>
/// <param name="Date">День (локальная дата).</param>
/// <param name="Wins">Побед в этот день.</param>
/// <param name="Losses">Поражений в этот день.</param>
/// <param name="Draws">Ничьих в этот день.</param>
public readonly record struct DailyGameBar(DateTime Date, int Wins, int Losses, int Draws)
{
    /// <summary>Всего партий за день.</summary>
    public int Total => Wins + Losses + Draws;
}

/// <summary>Данные столбчатого графика «Партии по дням».</summary>
/// <param name="Bars">Столбцы по дням от старого к новому.</param>
/// <param name="Days">Сколько дней показано: 7 или 30.</param>
public sealed record DailyChartData(IReadOnlyList<DailyGameBar> Bars, int Days)
{
    /// <summary>Пустой график без партий.</summary>
    public static DailyChartData Empty { get; } = new([], 0);

    /// <summary>Ни одной партии за показанные дни нет.</summary>
    public bool IsEmpty => Bars.All(static bar => bar.Total == 0);

    /// <summary>Самое высокое значение столбца: по нему масштабируется ось.</summary>
    public int MaxTotal => Bars.Count == 0 ? 0 : Bars.Max(static bar => bar.Total);
}

/// <summary>Данные линейного графика «Винрейт по партиям».</summary>
/// <param name="Values">Накопленный винрейт после каждой из последних личных партий, 0…100.</param>
public sealed record WinrateChartData(IReadOnlyList<double> Values)
{
    /// <summary>Пустой график.</summary>
    public static WinrateChartData Empty { get; } = new([]);

    /// <summary>Точек нет: личных партий за период не было.</summary>
    public bool IsEmpty => Values.Count == 0;
}

/// <summary>Данные кольцевой диаграммы «Исходы».</summary>
/// <param name="Wins">Побед.</param>
/// <param name="Losses">Поражений.</param>
/// <param name="Draws">Ничьих.</param>
public sealed record OutcomeChartData(int Wins, int Losses, int Draws)
{
    /// <summary>Пустая диаграмма.</summary>
    public static OutcomeChartData Empty { get; } = new(0, 0, 0);

    /// <summary>Всего партий.</summary>
    public int Total => Wins + Losses + Draws;

    /// <summary>Партий нет.</summary>
    public bool IsEmpty => Total == 0;
}

/// <summary>Строка горизонтального графика разбивки: подпись, партии и винрейт.</summary>
/// <param name="Label">Подпись строки: режим, цвет, размер или уровень.</param>
/// <param name="Games">Число партий в строке.</param>
/// <param name="WinratePercent">Винрейт в процентах или <c>null</c>, если его не считать.</param>
public sealed record BreakdownRow(string Label, int Games, double? WinratePercent)
{
    /// <summary>Есть ли винрейт: у партий с другом его нет, как и при отсутствии личных партий.</summary>
    public bool HasWinrate => WinratePercent is not null;

    /// <summary>Винрейт строкой: «62%» или «—».</summary>
    public string WinrateText => WinratePercent is { } value
        ? string.Create(CultureInfo.InvariantCulture, $"{Math.Round(value, MidpointRounding.AwayFromZero):0}%")
        : "—";

    /// <summary>Число партий строкой.</summary>
    public string GamesText => Games.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Данные горизонтальных баров разбивки.</summary>
/// <param name="Rows">Строки в порядке показа.</param>
public sealed record BreakdownChartData(IReadOnlyList<BreakdownRow> Rows)
{
    /// <summary>Пустой график.</summary>
    public static BreakdownChartData Empty { get; } = new([]);

    /// <summary>Партий нет ни в одной строке.</summary>
    public bool IsEmpty => Rows.All(static row => row.Games == 0);
}

/// <summary>Строка списка «Последние партии».</summary>
/// <param name="WhenText">Дата и время партии.</param>
/// <param name="ModeText">Режим словами.</param>
/// <param name="SizeText">Размер доски.</param>
/// <param name="ColorText">Цвет игрока.</param>
/// <param name="OutcomeText">Исход словами.</param>
/// <param name="MovesText">Число ходов.</param>
public sealed record RecentGameRow(
    string WhenText,
    string ModeText,
    string SizeText,
    string ColorText,
    string OutcomeText,
    string MovesText);

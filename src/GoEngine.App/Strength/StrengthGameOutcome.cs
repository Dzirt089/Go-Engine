using GoEngine.Core;

namespace GoEngine.App.Strength;

/// <summary>Итог одной партии замера силы.</summary>
/// <param name="Winner">Победитель; <c>null</c>, если партия прервана или победитель не назван.</param>
/// <param name="Score">Счёт по правилам приложения; <c>null</c> при сдаче или аборте.</param>
/// <param name="AbortReason">Причина аборта; <c>null</c>, если партия доиграна.</param>
/// <param name="Moves">Число сделанных ходов.</param>
/// <param name="Elapsed">Время партии.</param>
/// <param name="MovesText">Ходы в краткой записи GTP для CSV; может быть пустой.</param>
public readonly record struct StrengthGameOutcome(
    StoneColor? Winner,
    Score? Score,
    string? AbortReason,
    int Moves,
    TimeSpan Elapsed,
    string MovesText)
{
    /// <summary>Партия прервана и не говорит о силе уровня.</summary>
    public bool IsAborted => AbortReason is not null;

    /// <summary>Создаёт итог доигранной партии.</summary>
    /// <param name="winner">Победитель.</param>
    /// <param name="score">Счёт партии; <c>null</c> при сдаче.</param>
    /// <param name="moves">Число ходов.</param>
    /// <param name="elapsed">Время партии.</param>
    /// <param name="movesText">Ходы в краткой записи.</param>
    /// <returns>Итог без причины аборта.</returns>
    public static StrengthGameOutcome Won(
        StoneColor winner,
        Score? score,
        int moves,
        TimeSpan elapsed,
        string movesText = "")
    {
        ArgumentNullException.ThrowIfNull(winner);

        return new StrengthGameOutcome(winner, score, null, moves, elapsed, movesText);
    }

    /// <summary>Создаёт итог прерванной партии.</summary>
    /// <param name="reason">Понятная причина для отчёта.</param>
    /// <param name="moves">Сколько ходов успели сделать.</param>
    /// <param name="elapsed">Время до аборта.</param>
    /// <returns>Итог без победителя и счёта.</returns>
    public static StrengthGameOutcome Aborted(string reason, int moves = 0, TimeSpan elapsed = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new StrengthGameOutcome(null, null, reason, moves, elapsed, string.Empty);
    }

    /// <summary>Запас в очках с точки зрения приложения.</summary>
    /// <param name="appIsBlack">Играло ли приложение чёрными.</param>
    /// <returns>Разница очков со знаком приложения; <c>null</c>, если счёта нет.</returns>
    public double? AppMargin(bool appIsBlack)
    {
        if (Score is not { } score)
        {
            return null;
        }

        var blackMargin = score.Black - score.White;

        return appIsBlack ? blackMargin : -blackMargin;
    }
}

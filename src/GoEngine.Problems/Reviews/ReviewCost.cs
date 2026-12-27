namespace GoEngine.Problems;

using System.Globalization;
using GoEngine.Core;

/// <summary>Цена хода партии: насколько сыгранный ход хуже лучшего хода политики.</summary>
/// <param name="MoveNumber">Номер сыгранного хода партии с нуля.</param>
/// <param name="PlayedMove">Сыгранный ход партии.</param>
/// <param name="BestMove">Лучший ход политики или <c>null</c>, если оценка недоступна.</param>
/// <param name="LossPoints">
/// Потеря в очках: положительное значение — сыгранный ход хуже лучшего. <c>null</c> — очков нет:
/// доска 9×9, модель без головы владения или оценщик не подключён.
/// </param>
/// <param name="LossWinProbability">
/// Запасная оценка по вероятности победы (доли от 0 до 1), когда очков нет; положительное значение —
/// сыгранный ход хуже лучшего. <c>null</c> — оценка недоступна.
/// </param>
/// <remarks>
/// Цена ошибки — разница между лучшим ходом политики и сыгранным на одной глубине (D-153):
/// абсолютный счёт не обещается, а число в очках показывается только там, где сеть его считает
/// (13×13 и 19×19 с моделью). На 9×9 и без модели обе величины <c>null</c> — разбор говорит
/// «оценка недоступна», ничего не выдумывая.
/// </remarks>
public readonly record struct ReviewCost(
    int MoveNumber,
    Move PlayedMove,
    Move? BestMove,
    double? LossPoints,
    double? LossWinProbability)
{
    /// <summary>
    /// Оценка позиции после хода: вероятность победы игрока, сделавшего ход, от 0 до 1.
    /// <c>null</c> — оценщик недоступен или позиция не оценивалась.
    /// </summary>
    public double? PositionWinProbability { get; init; }

    /// <summary>
    /// Оценка доступна: есть число в очках, потеря вероятности победы или хотя бы оценка позиции.
    /// </summary>
    /// <remarks>
    /// На 9×9 сеть не считает счёт и потерю, но вероятность позиции после хода есть: считать
    /// такую цену «недоступной» значило бы показывать «оценка недоступна» при живой оценке.
    /// </remarks>
    public bool IsAvailable => LossPoints.HasValue || LossWinProbability.HasValue || PositionWinProbability.HasValue;

    /// <summary>Комментарий к ходу для SGF с оценкой или <c>null</c>, если оценивать нечего.</summary>
    public string? Comment
    {
        get
        {
            if (!IsAvailable)
            {
                return null;
            }

            var best = BestMove is { } move ? DescribeMove(move) : "—";

            if (LossPoints is { } points)
            {
                return FormatPointsComment(best, points);
            }

            if (LossWinProbability is { } probability)
            {
                return FormatProbabilityComment(best, probability);
            }

            return null;
        }
    }

    /// <summary>Собирает комментарий о потере в очках: отрицательное значение — прирост, ноль без минуса.</summary>
    /// <param name="best">Лучший ход словами.</param>
    /// <param name="points">Потеря в очках; положительная — сыгранный ход хуже.</param>
    /// <returns>Комментарий для SGF.</returns>
    private static string FormatPointsComment(string best, double points)
    {
        if (Math.Abs(points) < 0.05)
        {
            return $"Лучший ход: {best}; потеря: 0.0 очка";
        }

        return points < 0
            ? $"Лучший ход: {best}; прирост: {Math.Abs(points).ToString("0.0", CultureInfo.InvariantCulture)} очка"
            : $"Лучший ход: {best}; потеря: {points.ToString("0.0", CultureInfo.InvariantCulture)} очка";
    }

    /// <summary>Собирает комментарий о потере вероятности победы; малые доли не схлопываются в ноль.</summary>
    /// <param name="best">Лучший ход словами.</param>
    /// <param name="probability">Потеря доли вероятности победы от 0 до 1.</param>
    /// <returns>Комментарий для SGF.</returns>
    private static string FormatProbabilityComment(string best, double probability)
    {
        var percent = probability * 100;

        if (Math.Abs(percent) < 0.005)
        {
            return $"Лучший ход: {best}; потеря: 0.0% вероятности победы";
        }

        var format = Math.Abs(percent) < 0.1 ? "0.00" : "0.0";

        return percent < 0
            ? $"Лучший ход: {best}; прирост: {Math.Abs(percent).ToString(format, CultureInfo.InvariantCulture)}% вероятности победы"
            : $"Лучший ход: {best}; потеря: {percent.ToString(format, CultureInfo.InvariantCulture)}% вероятности победы";
    }

    /// <summary>Описывает ход для комментария: координата точки, «пас», имя типа или «—».</summary>
    /// <param name="move">Лучший ход политики (не сыгранный ход партии).</param>
    /// <returns>
    /// Координата точки для <see cref="MoveType.Play"/>, «пас» для <see cref="MoveType.Pass"/>,
    /// имя типа для прочих ходов и «—», если тип хода не задан (<see cref="Move.None"/>).
    /// </returns>
    private static string DescribeMove(Move move)
    {
        if (move.Type == MoveType.Play)
        {
            return move.Point.ToString();
        }

        return move.Type == MoveType.Pass ? "пас" : move.Type?.Name ?? "—";
    }
}

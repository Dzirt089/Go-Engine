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

    /// <summary>Оценка доступна: есть число в очках или по вероятности победы.</summary>
    public bool IsAvailable => LossPoints.HasValue || LossWinProbability.HasValue;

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
                return $"Лучший ход: {best}; потеря: {points.ToString("0.0", CultureInfo.InvariantCulture)} очка";
            }

            if (LossWinProbability is { } probability)
            {
                return $"Лучший ход: {best}; потеря: {(probability * 100).ToString("0.0", CultureInfo.InvariantCulture)}% вероятности победы";
            }

            return null;
        }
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

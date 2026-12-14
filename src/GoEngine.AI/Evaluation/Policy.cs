namespace GoEngine.AI;

using GoEngine.Core;

/// <summary>Лучший ход по вектору политики сети.</summary>
/// <remarks>
/// Политика сети задаёт вероятность каждого хода, но не учитывает правила: занятая точка или
/// самоубийство в ней возможны. Поэтому лучший ход выбирается среди <b>легальных</b> ходов
/// позиции — иначе разбор показал бы ход, которого в партии сделать нельзя.
/// </remarks>
public static class Policy
{
    /// <summary>Выбирает лучший легальный ход по вектору вероятностей политики.</summary>
    /// <param name="board">Позиция, в которой выбирается ход.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <param name="evaluation">Оценка позиции сетью: вероятности ходов и площадь доски.</param>
    /// <returns>Легальный ход с наибольшей вероятностью; пас, если других легальных ходов нет.</returns>
    /// <remarks>
    /// Индекс точки — <c>y * размер + x</c>, тот же порядок, что в MCTS (T-033); индекс паса —
    /// <see cref="PositionEvaluation.PassIndex"/>. Пас всегда легален и остаётся запасным ходом.
    /// </remarks>
    public static Move Best(Board board, StoneColor toMove, PositionEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(toMove);

        var pass = Move.Pass(toMove);
        var best = pass;
        var bestProbability = -1.0;
        var size = board.Size.Value;
        var area = board.Size.Area;
        var limit = Math.Min(evaluation.Policy.Count, area + 1);

        for (var index = 0; index < limit; index++)
        {
            var probability = evaluation.ProbabilityOf(index);

            if (probability <= bestProbability)
            {
                continue;
            }

            var move = MoveAt(index, size, toMove, pass);

            if (move is null || !board.IsLegal(move.Value).IsSuccess)
            {
                continue;
            }

            best = move.Value;
            bestProbability = probability;
        }

        return best;
    }

    /// <summary>Переводит индекс политики в ход: точка доски или пас.</summary>
    /// <param name="index">Индекс в векторе вероятностей.</param>
    /// <param name="boardSize">Сторона доски.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <param name="pass">Заранее собранный ход-пас.</param>
    /// <returns>Ход или <c>null</c>, если индекс вне доски.</returns>
    private static Move? MoveAt(int index, int boardSize, StoneColor toMove, Move pass)
    {
        var area = boardSize * boardSize;

        if (index == area)
        {
            return pass;
        }

        if (index < 0 || index > area)
        {
            return null;
        }

        var x = index % boardSize;
        var y = index / boardSize;

        return Move.Play(new Point((byte)x, (byte)y), toMove);
    }
}

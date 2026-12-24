namespace GoEngine.AI;

using GoEngine.Core;

/// <summary>Эвристики атари, общие для селекторов и playout-политики.</summary>
/// <remarks>
/// Кандидаты берутся из групп на доске, а не перебором всех ходов: группы в атари находятся
/// одним обходом (<see cref="GroupTracker.AllGroups"/>), после чего проверяется легальность
/// одного хода. Для playout'ов это решающая экономия: перебор всех ходов на каждом ходу
/// партии стоил бы сотни проверок правил.
/// </remarks>
internal static class AtariHeuristics
{
    /// <summary>Ищет ход, снимающий группу противника в атари.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="color">Цвет, который ходит.</param>
    /// <returns>Легальный ход с наибольшим захватом или <c>null</c>, если захватов нет.</returns>
    internal static Move? FindCapturingMove(Board board, StoneColor color)
    {
        // Чем больше группа, тем ценнее захват: ищем самую крупную группу в атари за один проход,
        // без сортировки — эта эвристика вызывается на каждом ходу playout'а.
        Group? target = null;

        foreach (var group in GroupTracker.AllGroups(board, color.Opponent()))
        {
            if (group.IsInAtari && (target is null || group.Stones.Count > target.Value.Stones.Count))
            {
                target = group;
            }
        }

        if (target is null)
        {
            return null;
        }

        var move = Move.Play(target.Value.Liberties.First(), color);

        return board.IsLegal(move).IsSuccess ? move : null;
    }

    /// <summary>Проверяет, остаётся ли своя группа после хода без дамэ или в атари.</summary>
    /// <param name="board">Позиция до хода.</param>
    /// <param name="move">Ход, легальность которого уже проверена.</param>
    /// <returns><c>true</c>, если после хода у своей группы меньше двух дамэ.</returns>
    /// <remarks>
    /// Случайные playout'ы чаще всего губят свои группы тем, что сами закрывают их дамэ,
    /// в том числе заполняют собственный глаз. Проверка считается без копии доски: дамэ будущей
    /// группы — пустые соседи её камней плюс точки снятых групп противника, кроме самой точки хода.
    /// Снятые камни обязательны: захват освобождает дамэ, и без них ход-захват ошибочно
    /// считался бы самоатари (регрессия G6#10).
    /// </remarks>
    internal static bool LeavesOwnGroupInAtari(Board board, Move move)
    {
        var color = move.Color;
        var opponent = color.Opponent();
        HashSet<Point> ownStones = [move.Point];
        HashSet<Point> captured = [];
        HashSet<Point> visited = [];

        foreach (var neighbor in move.Point.Neighbors(board.Size))
        {
            var neighborColor = board.At(neighbor);

            if (neighborColor == StoneColor.Empty || !visited.Add(neighbor))
            {
                continue;
            }

            var group = GroupTracker.FindGroup(board, neighbor);
            visited.UnionWith(group.Stones);

            if (neighborColor == color)
            {
                ownStones.UnionWith(group.Stones);
            }
            else if (neighborColor == opponent
                && group.Liberties.Count == 1
                && group.Liberties.Contains(move.Point))
            {
                captured.UnionWith(group.Stones);
            }
        }

        HashSet<Point> liberties = [];

        foreach (var stone in ownStones)
        {
            foreach (var neighbor in stone.Neighbors(board.Size))
            {
                if (neighbor == move.Point)
                {
                    continue;
                }

                if (board.At(neighbor) == StoneColor.Empty || captured.Contains(neighbor))
                {
                    liberties.Add(neighbor);
                }
            }
        }

        return liberties.Count <= 1;
    }

    /// <summary>Ищет ход, спасающий свою группу в атари.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="color">Цвет, который ходит.</param>
    /// <returns>Легальный ход в последнее дамэ своей группы или <c>null</c>, если таких групп нет.</returns>
    internal static Move? FindRescueMove(Board board, StoneColor color)
    {
        foreach (var group in GroupTracker.AllGroups(board, color))
        {
            if (!group.IsInAtari)
            {
                continue;
            }

            var move = Move.Play(group.Liberties.First(), color);

            if (board.IsLegal(move).IsSuccess)
            {
                return move;
            }
        }

        return null;
    }
}

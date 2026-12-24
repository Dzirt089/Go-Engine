namespace GoEngine.Core;

/// <summary>Партия в формате SGF: размер доски, коми, ходы, комментарий и результат.</summary>
/// <param name="Size">Размер доски.</param>
/// <param name="Komi">Коми партии.</param>
/// <param name="Moves">Ходы партии по порядку: постановка камня и пас.</param>
/// <param name="Comment">Комментарий к партии (<c>C</c> корневого узла) или <c>null</c>.</param>
/// <param name="MoveComments">
/// Комментарии к ходам главной линии: элемент с тем же номером, что и ход; <c>null</c> или пустая
/// строка — у хода комментария нет. <c>null</c> — комментариев к ходам нет вовсе.
/// </param>
/// <param name="Result">
/// Результат партии в записи SGF (<c>RE</c>): например, <c>B+R</c>, <c>W+R</c> или <c>W+2.5</c>;
/// <c>null</c> — результата нет. Сырое значение сохраняется без потерь, а сдача по <c>B+R</c>/<c>W+R</c>
/// восстанавливается в <see cref="GameState"/> как <see cref="GameStatus.FinishedByResign"/>.
/// </param>
/// <remarks>
/// Сдача (<see cref="MoveType.Resign"/>) ходом не записывается: в SGF её место — свойство
/// результата <c>RE</c>, а не ход. Чтение и запись не работают с файлами: файловый ввод-вывод
/// остаётся слою <c>App</c>, а здесь только формат.
/// </remarks>
public readonly record struct SgfGame(
    BoardSize Size,
    Komi Komi,
    IReadOnlyList<Move> Moves,
    string? Comment,
    IReadOnlyList<string?>? MoveComments = null,
    string? Result = null)
{
    /// <summary>Результат победы чёрных сдачей соперника (<c>B+R</c>).</summary>
    internal const string BlackWinByResign = "B+R";

    /// <summary>Результат победы белых сдачей соперника (<c>W+R</c>).</summary>
    internal const string WhiteWinByResign = "W+R";

    /// <summary>Создаёт партию по разобранным данным.</summary>
    /// <returns>Партия или причина отказа, если ход не проходит по правилам.</returns>
    public Result<GameState> ToGameState()
    {
        var game = GameState.NewGame(Size, Komi);

        foreach (var move in Moves)
        {
            var played = game.Play(move);

            if (!played.IsSuccess)
            {
                return Result<GameState>.Fail($"Ход {move.Point} в партии из SGF не проходит по правилам: {played.Error}");
            }
        }

        if (game.Status == GameStatus.InProgress && TryParseResignResult(Result, out var winner))
        {
            var resigning = winner.Opponent();

            if (game.ToMove != resigning)
            {
                return Result<GameState>.Fail(
                    $"Результат {SgfPropertyNames.Result}[{Result}] противоречит очереди хода: сдаваться должен {resigning.Name}.");
            }

            var resigned = game.Play(Move.Resign(resigning));

            if (!resigned.IsSuccess)
            {
                return Result<GameState>.Fail($"Сдача из результата SGF не прошла по правилам: {resigned.Error}");
            }
        }

        return Result<GameState>.Ok(game);
    }

    /// <summary>Разбирает результат сдачи из значения <c>RE</c>.</summary>
    /// <param name="result">Сырое значение свойства <c>RE</c> или <c>null</c>.</param>
    /// <param name="winner">Цвет победителя при успехе.</param>
    /// <returns><c>true</c>, если результат означает победу сдачей (<c>B+R</c> или <c>W+R</c>).</returns>
    internal static bool TryParseResignResult(string? result, out StoneColor winner)
    {
        winner = StoneColor.Empty;

        if (string.IsNullOrWhiteSpace(result))
        {
            return false;
        }

        var text = result.Trim();

        if (string.Equals(text, BlackWinByResign, StringComparison.OrdinalIgnoreCase))
        {
            winner = StoneColor.Black;

            return true;
        }

        if (string.Equals(text, WhiteWinByResign, StringComparison.OrdinalIgnoreCase))
        {
            winner = StoneColor.White;

            return true;
        }

        return false;
    }
}

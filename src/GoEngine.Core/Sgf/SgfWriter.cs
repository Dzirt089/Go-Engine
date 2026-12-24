namespace GoEngine.Core;

using System.Globalization;
using System.Text;

/// <summary>Запись партии в SGF (FF[4]).</summary>
/// <remarks>
/// Поддерживаются свойства <c>GM</c>, <c>FF</c>, <c>CA</c>, <c>SZ</c>, <c>KM</c>, <c>C</c>, <c>RE</c>
/// и ходы <c>B</c>/<c>W</c> — минимальный набор из <c>AGENTS.md</c>, п. 10.
/// Координаты — буквы <c>a</c>…<c>s</c> от левого верхнего угла; пас записывается пустым
/// значением <c>B[]</c>. Сдача и пустой ход не пишутся: <c>B[]</c>/<c>W[]</c> означали бы пас,
/// а сдаче место в свойстве результата <c>RE</c>.
/// </remarks>
public static class SgfWriter
{
    /// <summary>Первый символ координатной буквы.</summary>
    private const char FirstCoordinateLetter = 'a';

    /// <summary>Записывает партию в текст SGF.</summary>
    /// <param name="game">Партия.</param>
    /// <returns>Текст SGF одной строкой.</returns>
    public static string Write(SgfGame game)
    {
        var builder = new StringBuilder();

        builder.Append('(');
        builder.Append(';');
        builder.Append(SgfPropertyNames.GameInfo).Append("[1]");
        builder.Append(SgfPropertyNames.FileFormat).Append("[4]");
        builder.Append(SgfPropertyNames.Charset).Append("[UTF-8]");
        builder.Append(SgfPropertyNames.Size).Append(CultureInfo.InvariantCulture, $"[{game.Size.Value}]");
        builder.Append(SgfPropertyNames.Komi).Append(CultureInfo.InvariantCulture, $"[{game.Komi.Value}]");

        if (ResolveResult(game) is { } result)
        {
            builder.Append(SgfPropertyNames.Result.AsSpan()).Append(CultureInfo.InvariantCulture, $"[{Escape(result)}]");
        }

        if (!string.IsNullOrEmpty(game.Comment))
        {
            builder.Append(SgfPropertyNames.Comment.AsSpan()).Append(CultureInfo.InvariantCulture, $"[{Escape(game.Comment)}]");
        }

        for (var index = 0; index < game.Moves.Count; index++)
        {
            var move = game.Moves[index];

            // Сдача и пустой ход не пишутся ходом SGF: B[]/W[] означали бы пас.
            // Сдаче место в RE, которое пишется выше из Result или последнего Resign.
            if (move.Type != MoveType.Play && move.Type != MoveType.Pass)
            {
                continue;
            }

            builder.Append(CultureInfo.InvariantCulture, $";{Property(move)}[{Value(move)}]");

            if (CommentOf(game, index) is { } moveComment)
            {
                builder.Append(SgfPropertyNames.Comment.AsSpan()).Append(CultureInfo.InvariantCulture, $"[{Escape(moveComment)}]");
            }
        }

        return builder.Append(')').ToString();
    }

    /// <summary>Записывает дерево SGF: свойства, ходы, варианты и комментарии.</summary>
    /// <param name="tree">Дерево партии.</param>
    /// <returns>Текст SGF одной строкой.</returns>
    /// <remarks>
    /// Свойства пишутся в порядке узла и без добавления служебных <c>GM</c>/<c>FF</c>/<c>CA</c>:
    /// так круг «прочитал → записал → прочитал» не меняет файл. Неизвестные свойства пишутся
    /// обратно, значения экранируются.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Дерево не передано.</exception>
    public static string WriteTree(SgfTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);

        var builder = new StringBuilder();
        builder.Append('(');
        WriteSequence(tree.Root, builder);
        builder.Append(')');

        return builder.ToString();
    }

    /// <summary>Пишет последовательность узлов и варианты после её последнего узла.</summary>
    /// <param name="node">Первый узел последовательности.</param>
    /// <param name="builder">Приёмник текста.</param>
    private static void WriteSequence(SgfNode node, StringBuilder builder)
    {
        while (true)
        {
            WriteNode(node, builder);

            if (node.Children.Count == 0)
            {
                return;
            }

            if (node.Children.Count == 1)
            {
                node = node.Children[0];
                continue;
            }

            foreach (var child in node.Children)
            {
                builder.Append('(');
                WriteSequence(child, builder);
                builder.Append(')');
            }

            return;
        }
    }

    /// <summary>Пишет один узел: свойства и их значения.</summary>
    /// <param name="node">Узел дерева.</param>
    /// <param name="builder">Приёмник текста.</param>
    private static void WriteNode(SgfNode node, StringBuilder builder)
    {
        builder.Append(';');

        foreach (var property in node.Properties)
        {
            builder.Append(property.Name);

            foreach (var value in property.Values)
            {
                builder.Append('[');
                builder.Append(Escape(value));
                builder.Append(']');
            }
        }
    }

    /// <summary>Возвращает результат для свойства <c>RE</c>.</summary>
    /// <param name="game">Партия с явным результатом или завершённая сдачей ходом.</param>
    /// <returns>Значение <c>RE</c> или <c>null</c>, если результата нет.</returns>
    /// <remarks>
    /// Явный результат сохраняется без потерь. Если его нет, а в ходах есть сдача,
    /// победа соперника записывается как <c>B+R</c>/<c>W+R</c>: сдача ходом в SGF недопустима.
    /// </remarks>
    private static string? ResolveResult(SgfGame game)
    {
        if (!string.IsNullOrWhiteSpace(game.Result))
        {
            return game.Result.Trim();
        }

        for (var index = game.Moves.Count - 1; index >= 0; index--)
        {
            var move = game.Moves[index];

            if (move.Type == MoveType.Resign)
            {
                return move.Color == StoneColor.Black
                    ? SgfGame.WhiteWinByResign
                    : SgfGame.BlackWinByResign;
            }
        }

        return null;
    }

    /// <summary>Возвращает комментарий к ходу по его номеру.</summary>
    /// <param name="game">Партия с возможными комментариями к ходам.</param>
    /// <param name="index">Номер хода.</param>
    /// <returns>Комментарий или <c>null</c>, если его нет.</returns>
    private static string? CommentOf(SgfGame game, int index) =>
        game.MoveComments is { } comments
            && index < comments.Count
            && !string.IsNullOrEmpty(comments[index])
            ? comments[index]
            : null;

    /// <summary>Возвращает свойство хода: <c>B</c> для чёрных, <c>W</c> для белых.</summary>
    /// <param name="move">Ход.</param>
    /// <returns>Имя свойства SGF.</returns>
    private static string Property(Move move) =>
        move.Color == StoneColor.Black ? SgfPropertyNames.BlackMove : SgfPropertyNames.WhiteMove;

    /// <summary>Возвращает значение хода: координаты или пусто для паса.</summary>
    /// <param name="move">Ход.</param>
    /// <returns>Значение свойства SGF.</returns>
    private static string Value(Move move) => move.Type == MoveType.Play
        ? $"{(char)(FirstCoordinateLetter + move.Point.X)}{(char)(FirstCoordinateLetter + move.Point.Y)}"
        : string.Empty;

    /// <summary>Экранирует значение свойства SGF.</summary>
    /// <param name="value">Исходный текст.</param>
    /// <returns>Текст, безопасный внутри квадратных скобок.</returns>
    private static string Escape(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("]", "\\]", StringComparison.Ordinal);
}

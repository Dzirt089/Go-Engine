using System.Globalization;
using GoEngine.Core;

namespace GoEngine.App.Strength;

/// <summary>Преобразование ходов и ответов протокола GTP для внешнего соперника.</summary>
/// <remarks>
/// GTP использует координаты вида «D4»: буквы A..T без I слева направо и цифры 1..19 снизу
/// вверх. Внутренняя модель приложения — <see cref="Point"/> с Y сверху вниз, поэтому
/// преобразование сосредоточено здесь и покрыто тестами без запуска KataGo.
/// </remarks>
public static class GtpProtocol
{
    /// <summary>Буквы столбцов GTP: без I, всего 19.</summary>
    private const string Letters = "ABCDEFGHJKLMNOPQRST";

    /// <summary>Наибольшая сторона доски, поддерживаемая GTP.</summary>
    private const int MaxBoardSize = 19;

    /// <summary>Переводит точку приложения в координату GTP.</summary>
    /// <param name="point">Точка на доске.</param>
    /// <param name="boardSize">Сторона доски.</param>
    /// <returns>Координата GTP, например <c>D4</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Точка вне доски или размер вне 1..19.</exception>
    public static string ToGtp(Point point, int boardSize)
    {
        if (boardSize is < 1 or > MaxBoardSize)
        {
            throw new ArgumentOutOfRangeException(nameof(boardSize), boardSize, "Размер доски GTP: от 1 до 19.");
        }

        if (point.X >= boardSize || point.Y >= boardSize)
        {
            throw new ArgumentOutOfRangeException(nameof(point), point, "Точка вне доски.");
        }

        var column = Letters[point.X];
        var row = boardSize - point.Y;

        return $"{column}{row.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>Разбирает ход соперника из ответа GTP.</summary>
    /// <param name="text">Текст ответа: координата, <c>pass</c> или <c>resign</c>.</param>
    /// <param name="color">Цвет, который делает ход.</param>
    /// <param name="boardSize">Сторона доски.</param>
    /// <returns>Ход или причина отказа.</returns>
    /// <remarks>
    /// <c>resign</c> превращается в <see cref="Move.Resign"/>: партия завершается в
    /// <see cref="GameState"/>, а отчёт показывает сдачу без счёта, как и калибровка.
    /// </remarks>
    public static Result<Move> FromGtp(string text, StoneColor color, int boardSize)
    {
        ArgumentNullException.ThrowIfNull(color);

        if (string.IsNullOrWhiteSpace(text))
        {
            return Result<Move>.Fail("Пустой ход GTP.");
        }

        if (boardSize is < 1 or > MaxBoardSize)
        {
            return Result<Move>.Fail($"Недопустимый размер доски GTP: {boardSize}.");
        }

        var token = text.Trim();

        if (token.Equals("pass", StringComparison.OrdinalIgnoreCase))
        {
            return Result<Move>.Ok(Move.Pass(color));
        }

        if (token.Equals("resign", StringComparison.OrdinalIgnoreCase))
        {
            return Result<Move>.Ok(Move.Resign(color));
        }

        if (token.Length < 2)
        {
            return Result<Move>.Fail($"Не разобран ход GTP: «{text}».");
        }

        var column = char.ToUpperInvariant(token[0]);
        var x = Letters.IndexOf(column);
        var rowText = token[1..];

        if (x < 0 || x >= boardSize
            || !int.TryParse(rowText, NumberStyles.None, CultureInfo.InvariantCulture, out var row)
            || row < 1
            || row > boardSize)
        {
            return Result<Move>.Fail($"Не разобран ход GTP: «{text}».");
        }

        return Result<Move>.Ok(Move.Play(new Point((byte)x, (byte)(boardSize - row)), color));
    }

    /// <summary>Разбирает строки ответа GTP на успех и текст.</summary>
    /// <param name="lines">Строки ответа до пустой строки.</param>
    /// <returns>Признак успеха и текст после маркера <c>=</c> или <c>?</c>.</returns>
    /// <remarks>
    /// KataGo может печатать служебные строки перед ответом; маркер ищется по первой строке,
    /// начинающейся с <c>=</c> или <c>?</c>. Продолжение ответа (многострочный ответ GTP)
    /// склеивается пробелом.
    /// </remarks>
    public static (bool Success, string Payload) ParseResponse(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var markerIndex = -1;

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];

            if (line.Length > 0 && (line[0] == '=' || line[0] == '?'))
            {
                markerIndex = index;
                break;
            }
        }

        if (markerIndex < 0)
        {
            var text = string.Join(' ', lines.Select(line => line.Trim()).Where(line => line.Length > 0));

            return (false, text);
        }

        var marker = lines[markerIndex];
        var success = marker[0] == '=';
        var parts = new List<string>();
        var first = marker[1..].Trim();

        if (first.Length > 0)
        {
            parts.Add(first);
        }

        for (var index = markerIndex + 1; index < lines.Count; index++)
        {
            var line = lines[index].Trim();

            if (line.Length > 0)
            {
                parts.Add(line);
            }
        }

        return (success, string.Join(' ', parts));
    }
}

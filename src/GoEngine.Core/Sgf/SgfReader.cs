namespace GoEngine.Core;

using System.Globalization;
using System.Text;

/// <summary>Чтение партии из SGF (FF[4]).</summary>
/// <remarks>
/// <para>
/// <see cref="Read(string)"/> разбирает линейную партию минимальным набором свойств:
/// <c>SZ</c>, <c>KM</c>, <c>C</c>, <c>RE</c> и ходы <c>B</c>/<c>W</c>. Варианты (<c>(…)</c> после узла)
/// в этом режиме пропускаются: старый контракт линейной партии не изменился. Неизвестные
/// свойства игнорируются — так открываются файлы других программ.
/// </para>
/// <para>
/// <see cref="ReadTree(string)"/> читает всё дерево: главную линию, варианты и свойства
/// без потерь. Именно этот режим знает про <c>AB</c>/<c>AW</c>/<c>AE</c>/<c>HA</c>/<c>PL</c>/
/// <c>RE</c>/<c>TB</c>/<c>TW</c>. Любая непонятная или недопустимая часть файла даёт
/// <see cref="Result{T}"/> с причиной, а не исключение.
/// </para>
/// </remarks>
public static class SgfReader
{
    /// <summary>Первый символ координатной буквы.</summary>
    private const char FirstCoordinateLetter = 'a';

    /// <summary>Последняя координатная буква: <c>y</c> соответствует числу 24.</summary>
    private const int MaxCoordinate = 'y' - FirstCoordinateLetter;

    /// <summary>Метка порядка байтов в начале текста.</summary>
    private const char ByteOrderMark = '\uFEFF';

    /// <summary>Предел размера текста SGF в символах: защита от гигантских файлов.</summary>
    private const int MaxTextLength = 2_000_000;

    /// <summary>Предел числа узлов дерева: больше не бывает у настоящей партии.</summary>
    private const int MaxNodes = 10_000;

    /// <summary>Размер доски по умолчанию, если в дереве нет <c>SZ</c> (FF[4]).</summary>
    private static readonly BoardSize DefaultTreeSize = BoardSize.Size19;

    /// <summary>Свойства, у которых в одном узле допустимо ровно одно значение.</summary>
    private static readonly HashSet<string> SingleValueProperties =
    [
        SgfPropertyNames.BlackMove,
        SgfPropertyNames.WhiteMove,
        SgfPropertyNames.Size,
        SgfPropertyNames.Komi,
        SgfPropertyNames.Handicap,
        SgfPropertyNames.PlayerToMove,
        SgfPropertyNames.Result
    ];

    /// <summary>Читает линейную партию из текста SGF.</summary>
    /// <param name="sgf">Текст файла SGF.</param>
    /// <returns>Партия или причина отказа.</returns>
    /// <remarks>
    /// Размер доски обязателен: без <c>SZ</c> партия не восстанавливается. Варианты
    /// пропускаются, неизвестные свойства игнорируются. Для дерева без потерь —
    /// <see cref="ReadTree(string)"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">Текст пуст или состоит из пробелов.</exception>
    public static Result<SgfGame> Read(string sgf)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sgf);

        if (sgf.Length > MaxTextLength)
        {
            return Result<SgfGame>.Fail(
                $"Файл SGF слишком большой: {sgf.Length} символов при пределе {MaxTextLength}.");
        }

        var reader = new Cursor(sgf);
        List<(string Name, string Value)> properties = [];
        var hasNodes = false;
        var nodes = 0;

        while (reader.TryReadNode(out var nodeProperties))
        {
            if (++nodes > MaxNodes)
            {
                return Result<SgfGame>.Fail($"В файле SGF слишком много узлов: предел {MaxNodes}.");
            }

            hasNodes = true;

            var cardinality = ValidateCardinality(nodeProperties);

            if (!cardinality.IsSuccess)
            {
                return Result<SgfGame>.Fail(cardinality.Error!);
            }

            properties.AddRange(nodeProperties);
        }

        if (!hasNodes)
        {
            return Result<SgfGame>.Fail("В файле SGF нет ни одного узла: ожидался символ ';'.");
        }

        return BuildGame(properties, requireSize: true);
    }

    /// <summary>Читает дерево SGF: главную линию и варианты.</summary>
    /// <param name="sgf">Текст файла SGF.</param>
    /// <returns>Дерево или причина отказа с русским текстом.</returns>
    /// <remarks>
    /// <para>
    /// В отличие от <see cref="Read(string)"/>, читаются все узлы и ветки <c>(…)</c>. Свойства
    /// сохраняются сырыми и в порядке появления, поэтому неизвестные свойства переживают круг
    /// «прочитал → записал → прочитал».
    /// </para>
    /// <para>
    /// Проверяются структура, <c>SZ</c> (отсутствие — 19 по FF[4]), кардинальность свойств
    /// и координаты <c>B</c>/<c>W</c>/<c>AB</c>/<c>AW</c>/<c>AE</c>/<c>TB</c>/<c>TW</c> по объявленному
    /// размеру. Файл с несколькими партиями не принимается: приложение загружает одну партию.
    /// Кривой файл даёт <see cref="Result{T}"/> с причиной, а не исключение.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">Текст пуст или состоит из пробелов.</exception>
    public static Result<SgfTree> ReadTree(string sgf)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sgf);

        if (sgf.Length > MaxTextLength)
        {
            return Result<SgfTree>.Fail(
                $"Файл SGF слишком большой: {sgf.Length} символов при пределе {MaxTextLength}.");
        }

        var parsed = new TreeParser(sgf).Parse();

        if (!parsed.IsSuccess)
        {
            return parsed;
        }

        var tree = parsed.Value!;
        var structure = ValidateTree(tree.Root);

        return structure.IsSuccess ? parsed : Result<SgfTree>.Fail(structure.Error!);
    }

    /// <summary>Разбирает ход из свойства SGF с проверкой по размеру доски.</summary>
    /// <param name="name">Имя свойства: <c>B</c> или <c>W</c>.</param>
    /// <param name="value">Значение свойства.</param>
    /// <param name="size">Размер доски: координата обязана лежать на ней.</param>
    /// <returns>Ход или причина отказа с русским текстом.</returns>
    /// <remarks>
    /// Пустое значение — пас. <c>tt</c> на доске 19×19 тоже считается пасом: так писали пас
    /// в FF[3], и такие файлы ещё встречаются. На других размерах <c>tt</c> — ошибка, а не пас.
    /// </remarks>
    internal static Result<Move> ParseMove(string name, string value, BoardSize size)
    {
        var color = string.Equals(name, SgfPropertyNames.BlackMove, StringComparison.Ordinal)
            ? StoneColor.Black
            : StoneColor.White;

        if (value.Length == 0)
        {
            return Result<Move>.Ok(Move.Pass(color));
        }

        if (!TryParsePoint(value, out var point))
        {
            return Result<Move>.Fail($"Ход «{name}[{Visible(value)}]» не разобран.");
        }

        if (!point.IsOnBoard(size))
        {
            // FF[3] кодировал пас точкой сразу за доской: tt на 19×19.
            if (size.Value == BoardSize.Size19.Value && point.X == size.Value && point.Y == size.Value)
            {
                return Result<Move>.Ok(Move.Pass(color));
            }

            return Result<Move>.Fail($"Ход «{name}[{Visible(value)}]» вне доски {size}: {point}.");
        }

        return Result<Move>.Ok(Move.Play(point, color));
    }

    /// <summary>Строит линейную партию из плоского списка свойств.</summary>
    /// <param name="properties">Свойства в порядке появления: имя и значение.</param>
    /// <param name="requireSize">Требовать <c>SZ</c> (старый режим) или брать 19 по FF[4].</param>
    /// <returns>Партия или причина отказа.</returns>
    /// <remarks>
    /// Общий билдер старого <see cref="Read(string)"/> и <see cref="SgfTree.ToSgfGame"/>:
    /// правила разбора <c>SZ</c>, <c>KM</c>, <c>C</c> и ходов живут в одном месте.
    /// </remarks>
    internal static Result<SgfGame> BuildGame(IReadOnlyList<(string Name, string Value)> properties, bool requireSize)
    {
        var sizeResult = ResolveSize(properties, requireSize);

        if (!sizeResult.IsSuccess)
        {
            return Result<SgfGame>.Fail(sizeResult.Error!);
        }

        var size = sizeResult.Value;
        double? komi = null;
        string? comment = null;
        string? result = null;
        List<Move> moves = [];
        List<string?> moveComments = [];

        foreach (var (name, value) in properties)
        {
            switch (name)
            {
                case SgfPropertyNames.Size:
                    // Размер уже проверен ResolveSize: повтор здесь не нужен.
                    break;

                case SgfPropertyNames.Komi:
                    if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedKomi)
                        || !double.IsFinite(parsedKomi)
                        || parsedKomi < 0)
                    {
                        return Result<SgfGame>.Fail($"Свойство KM не разобрано: «{Visible(value)}».");
                    }

                    komi = parsedKomi;
                    break;

                case SgfPropertyNames.Result:
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        result = value.Trim();
                    }

                    break;

                case SgfPropertyNames.Comment:
                    if (moves.Count == 0)
                    {
                        comment ??= value;
                    }
                    else if (moveComments[^1] is null)
                    {
                        // Комментарий после хода относится к этому ходу: так пишется разбор
                        // главной линии (T-086 C3) и так его читают обратно без потерь.
                        moveComments[^1] = value;
                    }

                    break;

                case SgfPropertyNames.BlackMove:
                case SgfPropertyNames.WhiteMove:
                {
                    var move = ParseMove(name, value, size);

                    if (!move.IsSuccess)
                    {
                        return Result<SgfGame>.Fail(move.Error!);
                    }

                    moves.Add(move.Value);
                    moveComments.Add(null);
                    break;
                }

                default:
                    // Неизвестные свойства пропускаем: файл мог быть записан другой программой.
                    break;
            }
        }

        var komiValue = komi ?? Komi.For(size).Value;

        if (!double.IsFinite(komiValue) || komiValue < 0)
        {
            return Result<SgfGame>.Fail($"Недопустимое коми в SGF: {komiValue}.");
        }

        var hasMoveComments = false;

        foreach (var moveComment in moveComments)
        {
            if (moveComment is not null)
            {
                hasMoveComments = true;
                break;
            }
        }

        return Result<SgfGame>.Ok(new SgfGame(
            size,
            new Komi(komiValue),
            moves.AsReadOnly(),
            comment,
            hasMoveComments ? moveComments.AsReadOnly() : null,
            result));
    }

    /// <summary>Определяет размер доски по значениям <c>SZ</c>.</summary>
    /// <param name="properties">Свойства в порядке появления.</param>
    /// <param name="requireSize">Требовать наличие <c>SZ</c>.</param>
    /// <returns>Размер доски или причина отказа.</returns>
    private static Result<BoardSize> ResolveSize(IReadOnlyList<(string Name, string Value)> properties, bool requireSize)
    {
        BoardSize? size = null;

        foreach (var (name, value) in properties)
        {
            if (!string.Equals(name, SgfPropertyNames.Size, StringComparison.Ordinal))
            {
                continue;
            }

            var parsed = ParseSizeValue(value);

            if (!parsed.IsSuccess)
            {
                return parsed;
            }

            size = parsed.Value;
        }

        if (size is null && requireSize)
        {
            return Result<BoardSize>.Fail("В файле SGF нет свойства SZ: размер доски неизвестен.");
        }

        return Result<BoardSize>.Ok(size ?? DefaultTreeSize);
    }

    /// <summary>Разбирает значение свойства <c>SZ</c>.</summary>
    /// <param name="value">Значение свойства.</param>
    /// <returns>Размер доски или причина отказа.</returns>
    /// <remarks>Проект поддерживает только квадратные доски 9×9, 13×13 и 19×19.</remarks>
    internal static Result<BoardSize> ParseSizeValue(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Result<BoardSize>.Fail("Свойство SZ не задаёт размер доски: значение пустое.");
        }

        if (value.Contains(':')
            || value.Contains('x')
            || value.Contains('X'))
        {
            return Result<BoardSize>.Fail(
                $"Прямоугольная доска SZ[{Visible(value)}] не поддерживается: проект поддерживает квадратные 9, 13 и 19.");
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var size))
        {
            return Result<BoardSize>.Fail($"Свойство SZ не разобрано: «{Visible(value)}».");
        }

        return size switch
        {
            var value9 when value9 == BoardSize.Size9.Value => Result<BoardSize>.Ok(BoardSize.Size9),
            var value13 when value13 == BoardSize.Size13.Value => Result<BoardSize>.Ok(BoardSize.Size13),
            var value19 when value19 == BoardSize.Size19.Value => Result<BoardSize>.Ok(BoardSize.Size19),
            _ => Result<BoardSize>.Fail($"Недопустимый размер доски в SGF: {size}. Разрешены только 9, 13 и 19.")
        };
    }

    /// <summary>Разбирает координату SGF без переворота вертикали.</summary>
    /// <param name="value">Две буквы от <c>a</c> до <c>y</c>.</param>
    /// <param name="point">Точка доски при успехе.</param>
    /// <returns><c>true</c>, если координата состоит из двух допустимых букв.</returns>
    internal static bool TryParsePoint(string value, out Point point)
    {
        point = default;

        if (value.Length != 2)
        {
            return false;
        }

        var x = value[0] - FirstCoordinateLetter;
        var y = value[1] - FirstCoordinateLetter;

        if (x is < 0 or > MaxCoordinate || y is < 0 or > MaxCoordinate)
        {
            return false;
        }

        point = new Point((byte)x, (byte)y);

        return true;
    }

    /// <summary>Проверяет значения свойств во всём дереве, включая варианты.</summary>
    /// <param name="root">Корень дерева.</param>
    /// <returns>Успех или первая найденная ошибка.</returns>
    private static Result ValidateTree(SgfNode root)
    {
        var sizeResult = ResolveTreeSize(root);

        if (!sizeResult.IsSuccess)
        {
            return Result.Fail(sizeResult.Error!);
        }

        var size = sizeResult.Value;
        Stack<SgfNode> stack = [];
        stack.Push(root);

        while (stack.Count > 0)
        {
            var node = stack.Pop();
            var cardinality = ValidateCardinality(node);

            if (!cardinality.IsSuccess)
            {
                return cardinality;
            }

            foreach (var property in node.Properties)
            {
                var error = ValidateProperty(property, size);

                if (error is not null)
                {
                    return Result.Fail(error);
                }
            }

            foreach (var child in node.Children)
            {
                stack.Push(child);
            }
        }

        return Result.Ok();
    }

    /// <summary>Определяет размер доски дерева; при отсутствии <c>SZ</c> — 19 по FF[4].</summary>
    /// <param name="root">Корень дерева.</param>
    /// <returns>Размер доски или причина отказа.</returns>
    private static Result<BoardSize> ResolveTreeSize(SgfNode root)
    {
        BoardSize? size = null;
        Stack<SgfNode> stack = [];
        stack.Push(root);

        while (stack.Count > 0)
        {
            var node = stack.Pop();

            foreach (var value in node.GetValues(SgfPropertyNames.Size))
            {
                var parsed = ParseSizeValue(value);

                if (!parsed.IsSuccess)
                {
                    return parsed;
                }

                size = parsed.Value;
            }

            for (var index = node.Children.Count - 1; index >= 0; index--)
            {
                stack.Push(node.Children[index]);
            }
        }

        return Result<BoardSize>.Ok(size ?? DefaultTreeSize);
    }

    /// <summary>Проверяет кардинальность свойств узла.</summary>
    /// <param name="node">Узел дерева.</param>
    /// <returns>Успех или причина отказа.</returns>
    private static Result ValidateCardinality(SgfNode node)
    {
        foreach (var name in SingleValueProperties)
        {
            var count = 0;

            foreach (var property in node.Properties)
            {
                if (string.Equals(property.Name, name, StringComparison.Ordinal))
                {
                    count += property.Values.Count;
                }
            }

            if (count > 1)
            {
                return Result.Fail(
                    $"Свойство {name} в одном узле SGF должно иметь одно значение, найдено {count}.");
            }
        }

        return Result.Ok();
    }

    /// <summary>Проверяет кардинальность свойств прочитанного узла старого режима.</summary>
    /// <param name="properties">Свойства узла в порядке появления.</param>
    /// <returns>Успех или причина отказа.</returns>
    private static Result ValidateCardinality(IReadOnlyList<(string Name, string Value)> properties)
    {
        foreach (var name in SingleValueProperties)
        {
            var count = 0;

            foreach (var (propertyName, _) in properties)
            {
                if (string.Equals(propertyName, name, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            if (count > 1)
            {
                return Result.Fail(
                    $"Свойство {name} в одном узле SGF должно иметь одно значение, найдено {count}.");
            }
        }

        return Result.Ok();
    }

    /// <summary>Проверяет одно свойство с известной семантикой.</summary>
    /// <param name="property">Свойство узла.</param>
    /// <param name="size">Размер доски для проверки координат.</param>
    /// <returns>Причина отказа или <c>null</c>, если свойство корректно.</returns>
    private static string? ValidateProperty(SgfProperty property, BoardSize size)
    {
        foreach (var value in property.Values)
        {
            switch (property.Name)
            {
                case SgfPropertyNames.Size:
                    // Значение уже проверено ResolveTreeSize; повтор оставлен для симметрии.
                    break;

                case SgfPropertyNames.Komi:
                    if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var komi)
                        || !double.IsFinite(komi)
                        || komi < 0)
                    {
                        return $"Свойство KM не разобрано: «{Visible(value)}».";
                    }

                    break;

                case SgfPropertyNames.Handicap:
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var handicap)
                        || handicap < 0)
                    {
                        return $"Свойство HA не разобрано: «{Visible(value)}».";
                    }

                    break;

                case SgfPropertyNames.PlayerToMove:
                    if (!string.Equals(value, "B", StringComparison.Ordinal)
                        && !string.Equals(value, "W", StringComparison.Ordinal))
                    {
                        return $"Свойство PL должно быть «B» или «W», получено «{Visible(value)}».";
                    }

                    break;

                case SgfPropertyNames.BlackMove:
                case SgfPropertyNames.WhiteMove:
                {
                    var move = ParseMove(property.Name, value, size);

                    if (!move.IsSuccess)
                    {
                        return move.Error;
                    }

                    break;
                }

                case SgfPropertyNames.AddBlack:
                case SgfPropertyNames.AddWhite:
                case SgfPropertyNames.AddEmpty:
                case SgfPropertyNames.BlackTerritory:
                case SgfPropertyNames.WhiteTerritory:
                {
                    var error = ValidatePointList(property.Name, value, size);

                    if (error is not null)
                    {
                        return error;
                    }

                    break;
                }

                default:
                    break;
            }
        }

        return null;
    }

    /// <summary>Проверяет значение списка точек, включая сжатую запись <c>aa:cc</c>.</summary>
    /// <param name="name">Имя свойства: для сообщения об ошибке.</param>
    /// <param name="value">Значение свойства.</param>
    /// <param name="size">Размер доски.</param>
    /// <returns>Причина отказа или <c>null</c>, если значение корректно.</returns>
    private static string? ValidatePointList(string name, string value, BoardSize size)
    {
        if (value.Length == 0)
        {
            return $"Свойство {name}: пустое значение координаты.";
        }

        if (value.Length == 5
            && value[2] == ':'
            && TryParsePoint(value[..2], out var from)
            && TryParsePoint(value[3..], out var to))
        {
            return from.IsOnBoard(size) && to.IsOnBoard(size)
                ? null
                : $"Свойство {name}: прямоугольник «{Visible(value)}» выходит за доску {size}.";
        }

        if (!TryParsePoint(value, out var point))
        {
            return $"Свойство {name}: координата «{Visible(value)}» не разобрана.";
        }

        return point.IsOnBoard(size)
            ? null
            : $"Свойство {name}: координата «{Visible(value)}» вне доски {size}.";
    }

    /// <summary>Показывает значение так, чтобы перевод строки был виден в сообщении об ошибке.</summary>
    /// <param name="value">Значение свойства.</param>
    /// <returns>Значение с заменёнными переводами строк.</returns>
    private static string Visible(string value) =>
        value.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

    /// <summary>Курсор по тексту SGF: читает узлы и их свойства.</summary>
    private sealed class Cursor
    {
        private readonly string _text;
        private int _position;

        internal Cursor(string text) => _text = text;

        /// <summary>Пропускает пробелы и открывающие скобки до первого узла.</summary>
        /// <returns><c>true</c>, если найден символ начала узла.</returns>
        internal bool TrySkipToNodeStart()
        {
            while (_position < _text.Length)
            {
                if (_text[_position] == ';')
                {
                    return true;
                }

                _position++;
            }

            return false;
        }

        /// <summary>Читает один узел со свойствами.</summary>
        /// <param name="properties">Свойства узла в порядке записи.</param>
        /// <returns><c>true</c>, если узел прочитан.</returns>
        internal bool TryReadNode(out List<(string Name, string Value)> properties)
        {
            properties = [];

            if (!TrySkipToNodeStart())
            {
                return false;
            }

            _position++;

            while (_position < _text.Length)
            {
                SkipWhitespace();

                if (_position >= _text.Length || !char.IsAsciiLetterUpper(_text[_position]))
                {
                    break;
                }

                var name = ReadIdentifier();

                while (_position < _text.Length)
                {
                    // Пробел между именем и «[» допустим: файлы чужих программ пишут по-разному.
                    SkipWhitespace();

                    if (_position >= _text.Length || _text[_position] != '[')
                    {
                        break;
                    }

                    properties.Add((name, ReadValue()));
                }
            }

            // Варианты партии не разбираются: в v1 партия линейна, ветки пропускаются целиком.
            while (SkipVariation())
            {
            }

            return true;
        }

        /// <summary>Пропускает вариант партии вместе с его ходами.</summary>
        /// <returns><c>true</c>, если вариант был пропущен.</returns>
        private bool SkipVariation()
        {
            SkipWhitespace();

            if (_position >= _text.Length || _text[_position] != '(')
            {
                return false;
            }

            var depth = 0;

            while (_position < _text.Length)
            {
                var symbol = _text[_position];

                if (symbol == '[')
                {
                    // Значения в квадратных скобках могут содержать скобки: их нужно пропустить.
                    SkipBracketValue();
                    continue;
                }

                if (symbol == '(')
                {
                    depth++;
                }
                else if (symbol == ')')
                {
                    depth--;

                    if (depth == 0)
                    {
                        _position++;

                        return true;
                    }
                }

                _position++;
            }

            return true;
        }

        /// <summary>Пропускает значение свойства в квадратных скобках.</summary>
        private void SkipBracketValue()
        {
            _position++;

            while (_position < _text.Length && _text[_position] != ']')
            {
                if (_text[_position] == '\\' && _position + 1 < _text.Length)
                {
                    _position++;
                }

                _position++;
            }

            if (_position < _text.Length)
            {
                _position++;
            }
        }

        /// <summary>Пропускает пробельные символы.</summary>
        private void SkipWhitespace()
        {
            while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
            {
                _position++;
            }
        }

        /// <summary>Читает имя свойства из заглавных букв.</summary>
        /// <returns>Имя свойства.</returns>
        private string ReadIdentifier()
        {
            var start = _position;

            while (_position < _text.Length && char.IsAsciiLetterUpper(_text[_position]))
            {
                _position++;
            }

            return _text[start.._position];
        }

        /// <summary>Читает значение свойства в квадратных скобках.</summary>
        /// <returns>Значение без экранирования; soft line break не попадает в текст.</returns>
        private string ReadValue()
        {
            _position++;

            var builder = new StringBuilder();

            while (_position < _text.Length && _text[_position] != ']')
            {
                if (_text[_position] == '\\' && _position + 1 < _text.Length)
                {
                    _position++;

                    if (char.IsWhiteSpace(_text[_position]))
                    {
                        AppendEscapedWhitespace(builder);
                        continue;
                    }
                }

                _ = builder.Append(_text[_position]);
                _position++;
            }

            if (_position < _text.Length)
            {
                _position++;
            }

            return builder.ToString();
        }

        /// <summary>Применяет правило FF[4] к пробельным символам после обратной косой.</summary>
        /// <param name="builder">Приёмник текста значения.</param>
        /// <remarks>
        /// Перевод строки после «\» — мягкий перенос: он не попадает в значение вовсе.
        /// Прочие пробелы сжимаются в один пробел. Иначе комментарий менялся бы на каждом круге.
        /// </remarks>
        private void AppendEscapedWhitespace(StringBuilder builder)
        {
            var hasLineBreak = false;

            while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
            {
                if (_text[_position] is '\n' or '\r')
                {
                    hasLineBreak = true;
                }

                _position++;
            }

            if (!hasLineBreak)
            {
                _ = builder.Append(' ');
            }
        }
    }

    /// <summary>Разбор дерева SGF: узлы и вложенные варианты.</summary>
    private sealed class TreeParser
    {
        /// <summary>Предел вложенности вариантов: защита от переполнения стека на кривом файле.</summary>
        private const int MaxDepth = 512;

        private readonly string _text;
        private int _position;
        private int _nodes;
        private string? _error;

        internal TreeParser(string text) => _text = text;

        /// <summary>Разбирает одну партию SGF.</summary>
        /// <returns>Дерево или причина отказа.</returns>
        internal Result<SgfTree> Parse()
        {
            SkipWhitespace();

            if (_position < _text.Length && _text[_position] == ByteOrderMark)
            {
                _position++;
                SkipWhitespace();
            }

            if (!TryConsume('('))
            {
                return Result<SgfTree>.Fail("Файл SGF должен начинаться с символа «(»: дерево партии не найдено.");
            }

            var root = ParseSequence(1);

            if (root is null)
            {
                return Result<SgfTree>.Fail(_error ?? "Не удалось разобрать дерево SGF.");
            }

            SkipWhitespace();

            if (_position < _text.Length)
            {
                // Несколько партий в одном файле — не «лишний текст», а другая структура.
                return _text[_position] == '('
                    ? Result<SgfTree>.Fail("Файл содержит несколько партий SGF: поддерживается одна.")
                    : Result<SgfTree>.Fail("После дерева SGF остался лишний текст: ожидалась одна партия.");
            }

            return Result<SgfTree>.Ok(new SgfTree(root));
        }

        /// <summary>Разбирает последовательность узлов и дочерние варианты.</summary>
        /// <param name="depth">Текущая глубина вложенности вариантов.</param>
        /// <returns>Первый узел последовательности или <c>null</c> при ошибке.</returns>
        private SgfNode? ParseSequence(int depth)
        {
            if (depth > MaxDepth)
            {
                _error = "Слишком глубокая вложенность вариантов SGF.";

                return null;
            }

            var root = ParseNode();

            if (root is null)
            {
                return null;
            }

            var current = root;

            while (true)
            {
                SkipWhitespace();

                if (_position >= _text.Length || _text[_position] != ';')
                {
                    break;
                }

                var next = ParseNode();

                if (next is null)
                {
                    return null;
                }

                current.AddChild(next);
                current = next;
            }

            while (true)
            {
                SkipWhitespace();

                if (_position >= _text.Length)
                {
                    _error = "Не закрыт узел SGF: ожидался символ «)».";

                    return null;
                }

                if (_text[_position] == '(')
                {
                    _position++;
                    var child = ParseSequence(depth + 1);

                    if (child is null)
                    {
                        return null;
                    }

                    current.AddChild(child);
                    continue;
                }

                if (_text[_position] == ')')
                {
                    _position++;

                    return root;
                }

                _error = $"Неожиданный символ «{_text[_position]}» в дереве SGF: ожидался символ «)» или вариант.";

                return null;
            }
        }

        /// <summary>Разбирает узел: свойства в порядке записи.</summary>
        /// <returns>Узел или <c>null</c> при ошибке.</returns>
        /// <remarks>
        /// Пробелы перед <c>;</c> разрешены: файлы из чужих программ часто пишут узел с новой
        /// строки после открывающей скобки — <c>(\n;GM[1]…</c> и <c>(;B[aa](\n;W[bb]))</c>.
        /// </remarks>
        private SgfNode? ParseNode()
        {
            SkipWhitespace();

            if (!TryConsume(';'))
            {
                _error = "Неожиданный конец файла SGF: ожидался узел «;».";

                return null;
            }

            if (++_nodes > MaxNodes)
            {
                _error = $"В файле SGF слишком много узлов: предел {MaxNodes}.";

                return null;
            }

            var node = new SgfNode();

            while (true)
            {
                SkipWhitespace();

                if (_position >= _text.Length)
                {
                    return node;
                }

                var symbol = _text[_position];

                if (symbol is ';' or '(' or ')')
                {
                    return node;
                }

                if (!char.IsAsciiLetterUpper(symbol))
                {
                    _error = $"Неожиданный символ «{symbol}» в узле SGF: ожидалось имя свойства.";

                    return null;
                }

                var name = ReadIdentifier();
                List<string> values = [];

                while (true)
                {
                    SkipWhitespace();

                    if (_position >= _text.Length || _text[_position] != '[')
                    {
                        break;
                    }

                    var value = ReadValue();

                    if (value is null)
                    {
                        return null;
                    }

                    values.Add(value);
                }

                if (values.Count == 0)
                {
                    _error = $"У свойства {name} нет значения в квадратных скобках.";

                    return null;
                }

                node.AddProperty(name, [.. values]);
            }
        }

        /// <summary>Читает имя свойства из заглавных латинских букв.</summary>
        /// <returns>Имя свойства.</returns>
        private string ReadIdentifier()
        {
            var start = _position;

            while (_position < _text.Length && char.IsAsciiLetterUpper(_text[_position]))
            {
                _position++;
            }

            return _text[start.._position];
        }

        /// <summary>Читает значение свойства с экранированием и мягкими переносами.</summary>
        /// <returns>Значение или <c>null</c>, если значение не закрыто.</returns>
        private string? ReadValue()
        {
            _position++;

            var builder = new StringBuilder();

            while (_position < _text.Length)
            {
                var symbol = _text[_position];

                if (symbol == '\\')
                {
                    _position++;

                    if (_position >= _text.Length)
                    {
                        _error = "Значение свойства SGF обрывается на символе «\\».";

                        return null;
                    }

                    if (char.IsWhiteSpace(_text[_position]))
                    {
                        AppendEscapedWhitespace(builder);
                        continue;
                    }

                    _ = builder.Append(_text[_position]);
                    _position++;
                    continue;
                }

                if (symbol == ']')
                {
                    _position++;

                    return builder.ToString();
                }

                _ = builder.Append(symbol);
                _position++;
            }

            _error = "Не закрыто значение свойства SGF: ожидался символ «]».";

            return null;
        }

        /// <summary>Применяет правило FF[4] к пробельным символам после обратной косой.</summary>
        /// <param name="builder">Приёмник текста значения.</param>
        /// <remarks>
        /// Перевод строки после «\» — мягкий перенос: в значение он не добавляется. Прочие
        /// пробелы сжимаются в один пробел. Без этого комментарий менялся бы при каждом круге
        /// «прочитал → записал → прочитал».
        /// </remarks>
        private void AppendEscapedWhitespace(StringBuilder builder)
        {
            var hasLineBreak = false;

            while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
            {
                if (_text[_position] is '\n' or '\r')
                {
                    hasLineBreak = true;
                }

                _position++;
            }

            if (!hasLineBreak)
            {
                _ = builder.Append(' ');
            }
        }

        /// <summary>Пропускает пробельные символы.</summary>
        private void SkipWhitespace()
        {
            while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
            {
                _position++;
            }
        }

        /// <summary>Поглощает указанный символ, если он стоит следующим.</summary>
        /// <param name="symbol">Ожидаемый символ.</param>
        /// <returns><c>true</c>, если символ был в тексте.</returns>
        private bool TryConsume(char symbol)
        {
            if (_position >= _text.Length || _text[_position] != symbol)
            {
                return false;
            }

            _position++;

            return true;
        }
    }
}

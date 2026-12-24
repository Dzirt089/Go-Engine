namespace GoEngine.Core;

using System.Globalization;

/// <summary>Дерево SGF: корневой узел, главная линия и варианты.</summary>
/// <remarks>
/// <para>
/// <see cref="SgfGame"/> остаётся линейным представлением главной линии для существующего кода,
/// а дерево хранит варианты и неизвестные свойства без потерь. Главная линия — корень и первые
/// дети до листа; остальные дети каждого узла считаются вариантами.
/// </para>
/// <para>
/// <see cref="ToGameState"/> — единственный способ получить позицию партии с форой: она ставит
/// <c>AB</c>/<c>AW</c>, снимает <c>AE</c> до ходов и выбирает очередь по <c>PL</c>/<c>HA</c> корня. <see cref="ToSgfGame"/>
/// отказывает, если в дереве есть свойства расстановки: линейная модель не умеет их хранить,
/// а терять данные молча нельзя. Результат <c>RE</c> линейная модель теперь хранит.
/// </para>
/// </remarks>
public sealed class SgfTree
{
    /// <summary>Свойства, которые линейная <see cref="SgfGame"/> потеряла бы.</summary>
    private static readonly HashSet<string> SetupPropertyNames =
    [
        SgfPropertyNames.AddBlack,
        SgfPropertyNames.AddWhite,
        SgfPropertyNames.AddEmpty,
        SgfPropertyNames.Handicap,
        SgfPropertyNames.PlayerToMove,
        SgfPropertyNames.BlackTerritory,
        SgfPropertyNames.WhiteTerritory
    ];

    /// <summary>Создаёт дерево с указанным корнем.</summary>
    /// <param name="root">Корневой узел без родителя.</param>
    /// <exception cref="ArgumentNullException">Корень не передан.</exception>
    /// <exception cref="ArgumentException">У переданного узла уже есть родитель.</exception>
    public SgfTree(SgfNode root)
    {
        ArgumentNullException.ThrowIfNull(root);

        if (root.Parent is not null)
        {
            throw new ArgumentException("Корень дерева SGF не может иметь родителя.", nameof(root));
        }

        root.IsTreeRoot = true;
        Root = root;
    }

    /// <summary>Корневой узел дерева.</summary>
    public SgfNode Root { get; }

    /// <summary>Узлы главной линии: корень и первые дети до листа.</summary>
    /// <remarks>Список строится при каждом обращении: дерево можно дополнить после создания.</remarks>
    public IReadOnlyList<SgfNode> MainLine
    {
        get
        {
            List<SgfNode> line = [];
            var node = Root;

            while (true)
            {
                line.Add(node);

                if (node.Children.Count == 0)
                {
                    return line.AsReadOnly();
                }

                node = node.Children[0];
            }
        }
    }

    /// <summary>Преобразует главную линию в линейную партию <see cref="SgfGame"/>.</summary>
    /// <returns>Партия или причина отказа с русским текстом.</returns>
    /// <remarks>
    /// <para>
    /// Правила разбора совпадают с <see cref="SgfReader.Read(string)"/>, но <c>SZ</c> можно
    /// не указывать: по FF[4] тогда берётся 19. Координата хода не переворачивается.
    /// </para>
    /// <para>
    /// Если в дереве есть <c>AB</c>, <c>AW</c>, <c>AE</c>, <c>HA</c>, <c>PL</c>, <c>TB</c>
    /// или <c>TW</c>, возвращается отказ: <see cref="SgfGame"/> не хранит эти данные, и молча
    /// их потерять нельзя. Результат <c>RE</c> переносится в <see cref="SgfGame.Result"/>.
    /// Для такой партии есть <see cref="ToGameState"/>.
    /// </para>
    /// </remarks>
    public Result<SgfGame> ToSgfGame()
    {
        var forbidden = FindSetupProperty(Root);

        if (forbidden is not null)
        {
            return Result<SgfGame>.Fail(
                $"Дерево SGF содержит свойство {forbidden}: линейная партия потеряет данные. Загрузите её через ToGameState().");
        }

        List<(string Name, string Value)> properties = [];

        foreach (var node in MainLine)
        {
            foreach (var property in node.Properties)
            {
                foreach (var value in property.Values)
                {
                    properties.Add((property.Name, value));
                }
            }
        }

        return SgfReader.BuildGame(properties, requireSize: false);
    }

    /// <summary>Строит позицию партии: расстановка, очередь хода и все ходы главной линии.</summary>
    /// <returns>Партия или причина отказа с русским текстом.</returns>
    /// <remarks>
    /// <para>
    /// <c>AB</c>/<c>AW</c> ставятся до ходов, а <c>AE</c> снимает камень после расстановки;
    /// снятие пустой точки — no-op по FF[4]. Очередь задаёт <c>PL</c> корня, а без него —
    /// <c>HA</c> корня: при форе больше нуля первыми ходят белые, иначе чёрные. <c>SZ</c>
    /// и <c>KM</c> тоже берутся только из корня: поздние значения остаются в дереве, но
    /// начальную позицию не меняют. Первый ход обязан совпасть с очередью, иначе файл
    /// противоречив и возвращается отказ.
    /// </para>
    /// <para>
    /// Позиция создаётся через <see cref="GameState.FromPosition"/>, поэтому история суперко
    /// начинается с расстановки. Варианты в позицию не попадают: играется главная линия.
    /// </para>
    /// <para>
    /// <c>RE</c>, <c>TB</c> и <c>TW</c> остаются в дереве и в <see cref="GameState"/> осознанно
    /// не переносятся: результат и разметка территории — данные записи партии, а не её позиция.
    /// </para>
    /// </remarks>
    public Result<GameState> ToGameState()
    {
        var sizeResult = ResolveSize();

        if (!sizeResult.IsSuccess)
        {
            return Result<GameState>.Fail(sizeResult.Error!);
        }

        var size = sizeResult.Value;
        var komiResult = ResolveKomi(size);

        if (!komiResult.IsSuccess)
        {
            return Result<GameState>.Fail(komiResult.Error!);
        }

        var turnResult = ResolveTurn(size);

        if (!turnResult.IsSuccess)
        {
            return Result<GameState>.Fail(turnResult.Error!);
        }

        var setupResult = BuildSetup(size);

        if (!setupResult.IsSuccess)
        {
            return Result<GameState>.Fail(setupResult.Error!);
        }

        var turn = turnResult.Value!;
        var state = GameState.FromPosition(setupResult.Value!, turn, new Komi(komiResult.Value));
        var isFirstMove = true;

        foreach (var node in MainLine)
        {
            foreach (var property in node.Properties)
            {
                if (!string.Equals(property.Name, SgfPropertyNames.BlackMove, StringComparison.Ordinal)
                    && !string.Equals(property.Name, SgfPropertyNames.WhiteMove, StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (var value in property.Values)
                {
                    var parsed = SgfReader.ParseMove(property.Name, value, size);

                    if (!parsed.IsSuccess)
                    {
                        return Result<GameState>.Fail(parsed.Error!);
                    }

                    var move = parsed.Value;

                    if (isFirstMove)
                    {
                        isFirstMove = false;

                        if (move.Color != turn)
                        {
                            return Result<GameState>.Fail(
                                $"Первый ход в SGF сделан за {move.Color.Name}, а очередь хода — {turn.Name}.");
                        }
                    }

                    var played = state.Play(move);

                    if (!played.IsSuccess)
                    {
                        return Result<GameState>.Fail($"Ход {move.Point} не проходит по правилам: {played.Error}");
                    }
                }
            }
        }

        return Result<GameState>.Ok(state);
    }

    /// <summary>Определяет размер доски по корню; без <c>SZ</c> — 19 по FF[4].</summary>
    /// <returns>Размер доски или причина отказа.</returns>
    /// <remarks>
    /// <c>SZ</c> после первого хода не меняет начальную позицию: файл может нести служебные
    /// значения в поздних узлах, но доска партии уже определена корнем (регрессия ревью T-086).
    /// </remarks>
    private Result<BoardSize> ResolveSize()
    {
        BoardSize? size = null;

        foreach (var value in Root.GetValues(SgfPropertyNames.Size))
        {
            var parsed = SgfReader.ParseSizeValue(value);

            if (!parsed.IsSuccess)
            {
                return parsed;
            }

            size = parsed.Value;
        }

        return Result<BoardSize>.Ok(size ?? BoardSize.Size19);
    }

    /// <summary>Определяет коми по корню; без <c>KM</c> — стандартное для доски.</summary>
    /// <param name="size">Размер доски.</param>
    /// <returns>Значение коми или причина отказа.</returns>
    /// <remarks>Позднее <c>KM</c> остаётся в дереве, но коми партии не меняет (ревью T-086).</remarks>
    private Result<double> ResolveKomi(BoardSize size)
    {
        double? komi = null;

        foreach (var value in Root.GetValues(SgfPropertyNames.Komi))
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                || !double.IsFinite(parsed)
                || parsed < 0)
            {
                return Result<double>.Fail($"Свойство KM не разобрано: «{value}».");
            }

            komi = parsed;
        }

        return Result<double>.Ok(komi ?? Komi.For(size).Value);
    }

    /// <summary>Определяет очередь хода по <c>PL</c> корня, затем по <c>HA</c> корня.</summary>
    /// <param name="size">Размер доски (для сообщений об ошибке).</param>
    /// <returns>Цвет хода или причина отказа.</returns>
    /// <remarks>
    /// <c>PL</c> после первого хода не меняет начальную очередь: иначе файл
    /// <c>(;SZ[9];B[aa];PL[W];W[bb])</c> отказывал бы «первый ход не совпал с очередью».
    /// Сырое значение при этом остаётся в дереве (регрессия ревью T-086).
    /// </remarks>
    private Result<StoneColor> ResolveTurn(BoardSize size)
    {
        var playerToMove = Root.GetValue(SgfPropertyNames.PlayerToMove);

        if (playerToMove is not null)
        {
            return playerToMove switch
            {
                "B" => Result<StoneColor>.Ok(StoneColor.Black),
                "W" => Result<StoneColor>.Ok(StoneColor.White),
                _ => Result<StoneColor>.Fail($"Свойство PL на доске {size} должно быть «B» или «W», получено «{playerToMove}».")
            };
        }

        var handicapText = Root.GetValue(SgfPropertyNames.Handicap);
        var handicap = 0;

        if (handicapText is not null
            && (!int.TryParse(handicapText, NumberStyles.Integer, CultureInfo.InvariantCulture, out handicap)
                || handicap < 0))
        {
            return Result<StoneColor>.Fail($"Свойство HA не разобрано: «{handicapText}».");
        }

        return Result<StoneColor>.Ok(handicap > 0 ? StoneColor.White : StoneColor.Black);
    }

    /// <summary>Ставит начальные камни <c>AB</c>/<c>AW</c> и снимает <c>AE</c> на пустой доске.</summary>
    /// <param name="size">Размер доски.</param>
    /// <returns>Доска с расстановкой или причина отказа.</returns>
    /// <remarks>
    /// Расстановка берётся из корня: в SGF она стоит до первого хода. <c>AB</c>/<c>AW</c>/<c>AE</c>
    /// в узле после начала партии не поддерживаются — молча пропустить их нельзя. <c>AE</c>
    /// применяется после всех <c>AB</c>/<c>AW</c> независимо от порядка свойств в узле: так
    /// свойство и определено в FF[4].
    /// </remarks>
    private Result<Board> BuildSetup(BoardSize size)
    {
        var board = new Board(size);
        List<Point> emptyPoints = [];
        var nodeIndex = 0;

        foreach (var node in MainLine)
        {
            foreach (var property in node.Properties)
            {
                var isBlack = string.Equals(property.Name, SgfPropertyNames.AddBlack, StringComparison.Ordinal);
                var isWhite = string.Equals(property.Name, SgfPropertyNames.AddWhite, StringComparison.Ordinal);
                var isEmpty = string.Equals(property.Name, SgfPropertyNames.AddEmpty, StringComparison.Ordinal);

                if (!isBlack && !isWhite && !isEmpty)
                {
                    continue;
                }

                if (nodeIndex > 0)
                {
                    return Result<Board>.Fail(
                        $"Свойство {property.Name} в узле после начала партии не поддерживается: расстановка возможна только в корне.");
                }

                if (isEmpty)
                {
                    foreach (var value in property.Values)
                    {
                        var points = ParseSetupPoints(property.Name, value, size);

                        if (!points.IsSuccess)
                        {
                            return Result<Board>.Fail(points.Error!);
                        }

                        emptyPoints.AddRange(points.Value!);
                    }

                    continue;
                }

                var color = isBlack ? StoneColor.Black : StoneColor.White;

                foreach (var value in property.Values)
                {
                    var points = ParseSetupPoints(property.Name, value, size);

                    if (!points.IsSuccess)
                    {
                        return Result<Board>.Fail(points.Error!);
                    }

                    foreach (var point in points.Value!)
                    {
                        try
                        {
                            board = board.WithStone(point, color);
                        }
                        catch (DomainException exception)
                        {
                            return Result<Board>.Fail($"Расстановка {property.Name}[{value}]: {exception.Message}");
                        }
                    }
                }
            }

            nodeIndex++;
        }

        // AE снимает камень после AB/AW: пустая точка — no-op, вне доски уже отсеян разбором.
        foreach (var point in emptyPoints)
        {
            try
            {
                board = board.WithoutStone(point);
            }
            catch (DomainException exception)
            {
                return Result<Board>.Fail($"Снятие AE: {exception.Message}");
            }
        }

        return Result<Board>.Ok(board);
    }

    /// <summary>Разбирает значение списка точек, включая сжатую запись <c>aa:cc</c>.</summary>
    /// <param name="name">Имя свойства для сообщения об ошибке.</param>
    /// <param name="value">Значение свойства.</param>
    /// <param name="size">Размер доски.</param>
    /// <returns>Точки значения или причина отказа.</returns>
    private static Result<IReadOnlyList<Point>> ParseSetupPoints(string name, string value, BoardSize size)
    {
        if (value.Length == 0)
        {
            return Result<IReadOnlyList<Point>>.Fail($"Свойство {name}: пустое значение координаты.");
        }

        if (value.Length == 5
            && value[2] == ':'
            && SgfReader.TryParsePoint(value[..2], out var from)
            && SgfReader.TryParsePoint(value[3..], out var to))
        {
            if (!from.IsOnBoard(size) || !to.IsOnBoard(size))
            {
                return Result<IReadOnlyList<Point>>.Fail(
                    $"Свойство {name}: прямоугольник «{value}» выходит за доску {size}.");
            }

            List<Point> rectangle = [];
            var minX = Math.Min(from.X, to.X);
            var maxX = Math.Max(from.X, to.X);
            var minY = Math.Min(from.Y, to.Y);
            var maxY = Math.Max(from.Y, to.Y);

            for (var y = minY; y <= maxY; y++)
            {
                for (var x = minX; x <= maxX; x++)
                {
                    rectangle.Add(new Point((byte)x, (byte)y));
                }
            }

            return Result<IReadOnlyList<Point>>.Ok(rectangle.AsReadOnly());
        }

        if (!SgfReader.TryParsePoint(value, out var point) || !point.IsOnBoard(size))
        {
            return Result<IReadOnlyList<Point>>.Fail(
                $"Свойство {name}: координата «{value}» не разобрана или выходит за доску {size}.");
        }

        return Result<IReadOnlyList<Point>>.Ok([point]);
    }

    /// <summary>Ищет в дереве свойство, которое линейная модель потеряет.</summary>
    /// <param name="root">Корень дерева.</param>
    /// <returns>Имя первого найденного свойства или <c>null</c>.</returns>
    private static string? FindSetupProperty(SgfNode root)
    {
        Stack<SgfNode> stack = [];
        stack.Push(root);

        while (stack.Count > 0)
        {
            var node = stack.Pop();

            foreach (var property in node.Properties)
            {
                if (SetupPropertyNames.Contains(property.Name))
                {
                    return property.Name;
                }
            }

            foreach (var child in node.Children)
            {
                stack.Push(child);
            }
        }

        return null;
    }
}

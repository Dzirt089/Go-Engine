using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.Tests;

/// <summary>Дерево SGF FF[4]: варианты, свойства и круг «прочитал → записал → прочитал».</summary>
public sealed class SgfTreeTests
{
    private static readonly string[] HandicapStones = ["dd", "pp"];
    private static readonly string[] WhiteHandicapStone = ["dp"];
    private static readonly string[] BlackTerritory = ["aa", "ba"];
    private static readonly string[] WhiteTerritory = ["ss"];
    private static readonly string[] MultipleBlackStones = ["aa", "bb", "cc"];
    private static readonly string[] PropertyNames = ["GM", "FF", "SZ", "AB", "AB", "AW"];

    /// <summary>Официальный пример форы: расстановка, коми, право хода, результат и территория.</summary>
    private const string HandicapSgf = """
        (;GM[1]FF[4]CA[UTF-8]SZ[19]KM[0.5]HA[2]AB[dd][pp]AW[dp]PL[W]RE[W+2.5]C[Фора 2]
        TB[aa][ba]TW[ss];B[pd];W[qp])
        """;

    /// <summary>Партия с двумя вариантами после хода чёрных.</summary>
    private const string VariationSgf = "(;GM[1]FF[4]SZ[9]C[Главная линия];B[ee](;W[cc];B[gg])(;W[ge]))";

    /// <summary>Дерево с вариантами, комментарием и неизвестным свойством.</summary>
    private const string TreeSgf =
        "(;GM[1]FF[4]CA[UTF-8]SZ[9]KM[6.5]PB[Игрок]C[Комментарий];B[ee]XU[неизвестное](;W[cc];B[gg])(;W[ge];B[gc]))";

    /// <summary>Свойство, которого нет в модели: оно должно пережить запись и чтение.</summary>
    private const string UnknownSgf = "(;GM[1]FF[4]SZ[9]XU[значение с пробелами];B[ee])";

    /// <summary>Одно свойство с несколькими значениями и повторённое свойство.</summary>
    private const string MultipleValuesSgf = "(;GM[1]FF[4]SZ[9]AB[aa][bb]AB[cc]AW[dd];B[ee])";

    /// <summary>Партия с пасом в начале и в конце.</summary>
    private const string PassSgf = "(;GM[1]FF[4]SZ[9];B[];W[ee];B[])";

    /// <summary>Файл, который старый читатель разбирает: сверка преобразования дерева.</summary>
    private const string CompatibleSgf = "(;GM[1]FF[4]CA[UTF-8]SZ[13]KM[6.5]C[Комментарий];B[dd];W[];B[mm])";

    /// <summary>Одна и та же координата для игрового читателя и разбора задачи.</summary>
    private const string ParitySgf =
        "(;GM[1]FF[4]CA[UTF-8]SZ[9]KM[5.5]GN[Паритет]GE[capture]PL[B]GT[dd]AW[dd]AB[ee];B[dd])";

    /// <summary>Фора с ходом белых: очередь и расстановка согласованы.</summary>
    private const string HandicapGameSgf = "(;GM[1]FF[4]SZ[9]HA[2]AB[cc][gg]AW[ee]PL[W];W[aa];B[bb])";

    [Fact]
    public void Дерево_Читает_Фору_Коми_Право_Хода_И_Территорию()
    {
        var parsed = SgfReader.ReadTree(HandicapSgf);

        Assert.True(parsed.IsSuccess, parsed.Error);

        var tree = parsed.Value!;
        var root = tree.Root;

        Assert.Equal("2", root.GetValue("HA"));
        Assert.Equal("W", root.GetValue("PL"));
        Assert.Equal("W+2.5", root.GetValue("RE"));
        Assert.Equal("Фора 2", root.GetValue("C"));
        Assert.Equal(HandicapStones, root.GetValues("AB"));
        Assert.Equal(WhiteHandicapStone, root.GetValues("AW"));
        Assert.Equal(BlackTerritory, root.GetValues("TB"));
        Assert.Equal(WhiteTerritory, root.GetValues("TW"));
    }

    [Fact]
    public void Дерево_ToSgfGame_Отказывает_На_Форе()
    {
        // Линейная SgfGame не хранит HA/AB/AW/PL/TB/TW (RE хранится в Result): терять их молча нельзя.
        var tree = SgfReader.ReadTree(HandicapSgf).Value!;

        var game = tree.ToSgfGame();

        Assert.False(game.IsSuccess);
        Assert.Contains("HA", game.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Дерево_Читает_Вариацию_И_Выделяет_Главную_Линию()
    {
        var tree = SgfReader.ReadTree(VariationSgf).Value!;

        Assert.Equal(4, tree.MainLine.Count);
        Assert.Same(tree.Root, tree.Root.Children[0].Parent);
        Assert.Equal(2, tree.Root.Children[0].Children.Count);
        Assert.Equal("ge", tree.Root.Children[0].Children[1].GetValue("W"));

        var game = tree.ToSgfGame().Value!;

        Assert.Equal(3, game.Moves.Count);
        Assert.Equal(new Point(6, 6), game.Moves[2].Point);
    }

    [Fact]
    public void Дерево_Круг_Сохраняет_Структуру_И_Свойства()
    {
        var first = SgfReader.ReadTree(TreeSgf).Value!;
        var text = SgfWriter.WriteTree(first);
        var second = SgfReader.ReadTree(text);

        Assert.True(second.IsSuccess, second.Error);
        Assert.Equal(TreeSgf, text);
        AssertSameTree(first.Root, second.Value!.Root);
    }

    [Fact]
    public void Дерево_Круг_Сохраняет_Неизвестное_Свойство()
    {
        var first = SgfReader.ReadTree(UnknownSgf).Value!;
        var text = SgfWriter.WriteTree(first);
        var second = SgfReader.ReadTree(text).Value!;

        Assert.Contains("XU[значение с пробелами]", text, StringComparison.Ordinal);
        Assert.Equal("значение с пробелами", second.Root.GetValue("XU"));
    }

    [Fact]
    public void Дерево_Пишет_И_Читает_Экранирование_Скобки_И_Косой()
    {
        const string comment = "скобка ] и косая \\ внутри";
        var root = new SgfNode();
        root.AddProperty("GM", "1");
        root.AddProperty("FF", "4");
        root.AddProperty("SZ", "9");
        root.AddProperty("C", comment);
        var move = root.AddChild();
        move.AddProperty("B", "ee");

        var text = SgfWriter.WriteTree(new SgfTree(root));
        var restored = SgfReader.ReadTree(text);

        Assert.Contains("C[скобка \\] и косая \\\\ внутри]", text, StringComparison.Ordinal);
        Assert.True(restored.IsSuccess, restored.Error);
        Assert.Equal(comment, restored.Value!.Root.GetValue("C"));
    }

    [Fact]
    public void Дерево_Читает_Экранированные_Скобку_И_Косую()
    {
        const string text = """(;GM[1]FF[4]SZ[9]C[скобка \] и косая \\])""";
        var tree = SgfReader.ReadTree(text).Value!;

        Assert.Equal("скобка ] и косая \\", tree.Root.GetValue("C"));
    }

    [Fact]
    public void Дерево_Сохраняет_Несколько_Значений_Одного_Свойства()
    {
        var tree = SgfReader.ReadTree(MultipleValuesSgf).Value!;
        var root = tree.Root;

        Assert.Equal(PropertyNames, root.Properties.Select(property => property.Name));
        Assert.Equal(MultipleBlackStones, root.GetValues("AB"));
        Assert.Equal(2, root.Properties.Count(property => property.Name == "AB"));

        var restored = SgfReader.ReadTree(SgfWriter.WriteTree(tree)).Value!;

        Assert.Equal(MultipleBlackStones, restored.Root.GetValues("AB"));
    }

    [Fact]
    public void Дерево_Читает_И_Пишет_Пас()
    {
        var tree = SgfReader.ReadTree(PassSgf).Value!;
        var game = tree.ToSgfGame().Value!;

        Assert.Equal(MoveType.Pass, game.Moves[0].Type);
        Assert.Equal(MoveType.Play, game.Moves[1].Type);
        Assert.Equal(MoveType.Pass, game.Moves[2].Type);

        var text = SgfWriter.WriteTree(tree);
        var restored = SgfReader.ReadTree(text).Value!.ToSgfGame().Value!;

        Assert.Contains("B[]", text, StringComparison.Ordinal);
        Assert.Equal(game.Moves, restored.Moves);
    }

    [Theory]
    [InlineData("(\n;GM[1]FF[4]SZ[9];B[ee])")]
    [InlineData("(;GM[1]FF[4]SZ[9];B[ee](\n;W[cc];B[gg]))")]
    [InlineData("(;GM[1]FF[4]SZ[9];B [ee])")]
    public void Дерево_Читает_Пробелы_Между_Токенами(string text)
    {
        var parsed = SgfReader.ReadTree(text);

        Assert.True(parsed.IsSuccess, parsed.Error);
    }

    [Fact]
    public void Дерево_Снимает_Мягкий_Перенос_Строки_В_Комментарии()
    {
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]C[abc\\\ndef])").Value!;

        Assert.Equal("abcdef", tree.Root.GetValue("C"));
    }

    [Fact]
    public void Дерево_Сжимает_Пробелы_После_Косой_В_Один_Пробел()
    {
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]C[дом\\    окно])").Value!;

        Assert.Equal("дом окно", tree.Root.GetValue("C"));
    }

    [Fact]
    public void Дерево_Круг_Сохраняет_Комментарий_С_Мягким_Переносом()
    {
        var first = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]C[abc\\\r\ndef])").Value!;
        var second = SgfReader.ReadTree(SgfWriter.WriteTree(first)).Value!;

        Assert.Equal("abcdef", second.Root.GetValue("C"));
    }

    [Fact]
    public void Дерево_Отказывает_На_Нескольких_Партиях()
    {
        var parsed = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9])(;GM[1]FF[4]SZ[9])");

        Assert.False(parsed.IsSuccess);
        Assert.Contains("несколько партий", parsed.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Дерево_Кардинальность_Хода()
    {
        var parsed = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9];B[aa][bb])");

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void Дерево_Кардинальность_Повтора_SZ()
    {
        var parsed = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]SZ[13])");

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void Дерево_Отказывает_На_Ходе_Вне_Доски()
    {
        var parsed = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9];B[kk])");

        Assert.False(parsed.IsSuccess);
        Assert.Contains("вне доски", parsed.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Дерево_Отказывает_На_Координате_SS_На_9()
    {
        // Регрессия ревью T-086: ss — последняя точка 19×19, на 9×9 её нет.
        Assert.False(SgfReader.ReadTree("(;GM[1]FF[4]SZ[9];B[ss])").IsSuccess);
    }

    [Fact]
    public void Дерево_ToGameState_Снимает_Камень()
    {
        var state = SgfReader
            .ReadTree("(;GM[1]FF[4]SZ[9];B[ba];W[aa];B[ab])")
            .Value!.ToGameState().Value!;

        Assert.Equal(StoneColor.Empty, state.Board.At(new Point(0, 0)));
    }

    [Fact]
    public void Дерево_ToGameState_Суицид_Даёт_Отказ()
    {
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9];B[ba];W[ca];B[ab];W[aa])").Value!;

        Assert.False(tree.ToGameState().IsSuccess);
    }

    [Fact]
    public void Дерево_Считает_TT_Пасом_На_19()
    {
        var game = SgfReader.ReadTree("(;GM[1]FF[4]SZ[19];B[tt])").Value!.ToSgfGame().Value!;

        Assert.Equal(MoveType.Pass, game.Moves[0].Type);
    }

    [Fact]
    public void Дерево_Отказывает_На_TT_Не_На_19()
    {
        var parsed = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9];B[tt])");

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void Дерево_Без_SZ_Берёт_19()
    {
        var game = SgfReader.ReadTree("(;GM[1]FF[4];B[pd])").Value!.ToSgfGame().Value!;

        Assert.Equal(BoardSize.Size19, game.Size);
    }

    [Fact]
    public void Дерево_Отказывает_На_Прямоугольной_Доске()
    {
        var parsed = SgfReader.ReadTree("(;GM[1]FF[4]SZ[19:19])");

        Assert.False(parsed.IsSuccess);
        Assert.Contains("Прямоугольная", parsed.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Дерево_Отказывает_На_SZ_Без_Значения()
    {
        var parsed = SgfReader.ReadTree("(;GM[1]FF[4]SZ[])");

        Assert.False(parsed.IsSuccess);
    }

    [Fact]
    public void Дерево_ToGameState_Ставит_Чёрные_Камни_Форы()
    {
        var state = SgfReader
            .ReadTree("(;GM[1]FF[4]SZ[9]HA[2]AB[cc][gg]AW[ee]PL[W])")
            .Value!.ToGameState().Value!;

        Assert.Equal(StoneColor.Black, state.Board.At(new Point(2, 2)));
    }

    [Fact]
    public void Дерево_ToGameState_Ставит_Белый_Камень_Форы()
    {
        var state = SgfReader
            .ReadTree("(;GM[1]FF[4]SZ[9]HA[2]AB[cc][gg]AW[ee]PL[W])")
            .Value!.ToGameState().Value!;

        Assert.Equal(StoneColor.White, state.Board.At(new Point(4, 4)));
    }

    [Fact]
    public void Дерево_ToGameState_После_Форы_Ходят_Белые()
    {
        var state = SgfReader
            .ReadTree("(;GM[1]FF[4]SZ[9]HA[2]AB[cc][gg])")
            .Value!.ToGameState().Value!;

        Assert.Equal(StoneColor.White, state.ToMove);
    }

    [Fact]
    public void Дерево_ToGameState_Применяет_Ходы_После_Форы()
    {
        var state = SgfReader.ReadTree(HandicapGameSgf).Value!.ToGameState().Value!;

        Assert.Equal(StoneColor.White, state.Board.At(new Point(0, 0)));
    }

    [Fact]
    public void Дерево_ToGameState_История_Начинается_С_Расстановки()
    {
        var state = SgfReader.ReadTree(HandicapGameSgf).Value!.ToGameState().Value!;
        var setup = new Board(BoardSize.Size9)
            .WithStone(new Point(2, 2), StoneColor.Black)
            .WithStone(new Point(6, 6), StoneColor.Black)
            .WithStone(new Point(4, 4), StoneColor.White);

        Assert.True(state.History.Contains(setup));
    }

    [Fact]
    public void Дерево_ToGameState_Первый_Ход_Не_Совпал_С_Очередью()
    {
        var parsed = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]PL[W];B[aa])").Value!;

        var state = parsed.ToGameState();

        Assert.False(state.IsSuccess);
    }

    [Fact]
    public void Дерево_ToGameState_Недопустимая_Расстановка()
    {
        var root = new SgfNode();
        root.AddProperty("SZ", "9");
        root.AddProperty("AB", "ee", "ee");

        var state = new SgfTree(root).ToGameState();

        Assert.False(state.IsSuccess);
    }

    [Fact]
    public void Дерево_ToGameState_Снимает_Камень_Расстановки()
    {
        // AE — свойство расстановки FF[4]: камень AB снимается до первого хода.
        var state = SgfReader
            .ReadTree("(;GM[1]FF[4]SZ[9]AB[aa]AE[aa])")
            .Value!.ToGameState().Value!;

        Assert.Equal(StoneColor.Empty, state.Board.At(new Point(0, 0)));
    }

    [Fact]
    public void Дерево_ToGameState_AE_Без_Камня_Не_Падает()
    {
        var parsed = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]AE[aa])");
        var state = parsed.Value!.ToGameState();

        Assert.True(state.IsSuccess, state.Error);
        Assert.Equal(StoneColor.Empty, state.Value!.Board.At(new Point(0, 0)));
    }

    [Fact]
    public void Дерево_ToGameState_AE_Вне_Доски_Даёт_Отказ()
    {
        var root = new SgfNode();
        root.AddProperty(SgfPropertyNames.Size, "9");
        root.AddProperty(SgfPropertyNames.AddEmpty, "kk");

        var state = new SgfTree(root).ToGameState();

        Assert.False(state.IsSuccess);
        Assert.Contains("доску", state.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Дерево_ToSgfGame_Отказывает_На_AE()
    {
        // AE без AB: отказ должен назвать именно AE, а не первое свойство расстановки.
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]AE[aa])").Value!;

        var game = tree.ToSgfGame();

        Assert.False(game.IsSuccess);
        Assert.Contains(SgfPropertyNames.AddEmpty, game.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Дерево_ToGameState_Не_Берёт_Поздний_PL()
    {
        // PL после хода остаётся в дереве, но начальную очередь не меняет.
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9];B[aa];PL[W];W[bb])").Value!;

        var state = tree.ToGameState();

        Assert.True(state.IsSuccess, state.Error);
        Assert.Equal(StoneColor.Black, state.Value!.ToMove);
        Assert.Equal(StoneColor.White, state.Value.Board.At(new Point(1, 1)));
    }

    [Fact]
    public void Дерево_ToGameState_Не_Берёт_Поздний_HA()
    {
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9];B[aa];HA[2];W[bb])").Value!;

        var state = tree.ToGameState();

        Assert.True(state.IsSuccess, state.Error);
        Assert.Equal(StoneColor.Black, state.Value!.ToMove);
    }

    [Fact]
    public void Дерево_ToGameState_Берёт_Размер_Только_Из_Корня()
    {
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9];B[aa];SZ[13])").Value!;

        var state = tree.ToGameState().Value!;

        Assert.Equal(BoardSize.Size9, state.Board.Size);
    }

    [Fact]
    public void Дерево_ToGameState_Берёт_Коми_Только_Из_Корня()
    {
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]KM[5.5];B[aa];KM[7.5])").Value!;

        var state = tree.ToGameState().Value!;

        Assert.Equal(5.5, state.Komi.Value);
    }

    [Fact]
    public void Дерево_Круг_Сохраняет_Фору_И_Служебные_Свойства()
    {
        const string text = "(;GM[1]FF[4]SZ[19]HA[2]AB[dd][pp]AW[dp]PL[W]RE[W+2.5]TB[aa]TW[ss];W[qp])";
        var first = SgfReader.ReadTree(text).Value!;
        var written = SgfWriter.WriteTree(first);
        var second = SgfReader.ReadTree(written).Value!;

        Assert.Equal(first.Root.GetValues("HA"), second.Root.GetValues("HA"));
        Assert.Equal(first.Root.GetValues("AB"), second.Root.GetValues("AB"));
        Assert.Equal(first.Root.GetValues("AW"), second.Root.GetValues("AW"));
        Assert.Equal(first.Root.GetValues("PL"), second.Root.GetValues("PL"));
        Assert.Equal(first.Root.GetValues("RE"), second.Root.GetValues("RE"));
        Assert.Equal(first.Root.GetValues("TB"), second.Root.GetValues("TB"));
        Assert.Equal(first.Root.GetValues("TW"), second.Root.GetValues("TW"));
    }

    [Fact]
    public void Свойство_Sgf_Не_Принимает_Null_Значение()
    {
        Assert.Throws<ArgumentException>(() => new SgfProperty("C", new string[] { null! }));
    }

    [Fact]
    public void Узел_С_Родителем_Нельзя_Добавить()
    {
        var root = new SgfNode();
        var child = root.AddChild();

        Assert.Throws<ArgumentException>(() => root.AddChild(child));
    }

    [Fact]
    public void Корень_Готового_Дерева_Нельзя_Переподчинить()
    {
        var first = new SgfTree(new SgfNode());
        var otherRoot = new SgfNode();
        _ = new SgfTree(otherRoot);

        Assert.Throws<ArgumentException>(() => otherRoot.AddChild(first.Root));
    }

    [Theory]
    [InlineData("(;GM[1]FF[4]SZ[9];B[e])", "битая координата хода")]
    [InlineData("(;GM[1]FF[4]SZ[9x9])", "прямоугольная доска")]
    [InlineData("(;GM[1]FF[4]SZ[9]AB[a])", "битая координата расстановки")]
    [InlineData("(;GM[1]FF[4]SZ[9];B[ee]", "незакрытая скобка")]
    [InlineData("(;GM[1]FF[4]SZ[9]C[не закрыто)", "незакрытое значение")]
    [InlineData("(;GM[1]FF[4]SZ[10])", "недопустимый размер")]
    [InlineData("это не SGF", "нет дерева")]
    public void Дерево_Кривой_Файл_Даёт_Отказ(string text, string scenario)
    {
        Result<SgfTree> parsed = default;
        var exception = Record.Exception(() => parsed = SgfReader.ReadTree(text));

        Assert.Null(exception);
        Assert.False(parsed.IsSuccess, scenario);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    [Fact]
    public void Дерево_Пустой_Текст_Бросает()
    {
        Assert.Throws<ArgumentException>(() => SgfReader.ReadTree("   "));
    }

    [Fact]
    public void Дерево_Преобразуется_В_SgfGame_Как_Старый_Читатель()
    {
        var fromTree = SgfReader.ReadTree(CompatibleSgf).Value!.ToSgfGame().Value!;
        var fromReader = SgfReader.Read(CompatibleSgf).Value;

        Assert.Equal(fromReader.Size, fromTree.Size);
        Assert.Equal(fromReader.Komi, fromTree.Komi);
        Assert.Equal(fromReader.Moves, fromTree.Moves);
        Assert.Equal(fromReader.Comment, fromTree.Comment);
    }

    [Fact]
    public void Старый_Писатель_Сохраняет_Формат()
    {
        var game = new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [Move.Play(new Point(4, 4), StoneColor.Black), Move.Pass(StoneColor.White)],
            null);

        Assert.Equal("(;GM[1]FF[4]CA[UTF-8]SZ[9]KM[5.5];B[ee];W[])", SgfWriter.Write(game));
    }

    [Fact]
    public void Паритет_ProblemSgf_Переворачивает_Вертикаль_А_Игровой_Читатель_Нет()
    {
        var game = SgfReader.Read(ParitySgf).Value;
        var problem = ProblemSgf.Parse(ParitySgf, "parity").Value!;

        Assert.Equal(new Point(3, 3), game.Moves[0].Point);
        Assert.Equal(new Point(3, 5), problem.Solution.Moves[0].Move.Point);
    }

    /// <summary>Сверяет два узла SGF: свойства в порядке записи и все дети.</summary>
    /// <param name="expected">Узел из первого чтения.</param>
    /// <param name="actual">Узел из второго чтения.</param>
    private static void AssertSameTree(SgfNode expected, SgfNode actual)
    {
        Assert.Equal(expected.Properties.Count, actual.Properties.Count);

        for (var index = 0; index < expected.Properties.Count; index++)
        {
            Assert.Equal(expected.Properties[index].Name, actual.Properties[index].Name);
            Assert.Equal(expected.Properties[index].Values, actual.Properties[index].Values);
        }

        Assert.Equal(expected.Children.Count, actual.Children.Count);

        for (var index = 0; index < expected.Children.Count; index++)
        {
            AssertSameTree(expected.Children[index], actual.Children[index]);
        }
    }
}

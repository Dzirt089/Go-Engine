using GoEngine.App.Services;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты чтения и записи партии — файлом и потоком.</summary>
/// <remarks>
/// Потоковые перегрузки появились ради мобильных систем: там у выбранного файла может не быть
/// локального пути. Круговорот «записать в поток → прочитать из потока» проверяется здесь,
/// потому что на телефоне этот путь — единственный.
/// </remarks>
public sealed class SgfStoreTests
{
    private static readonly string[] HandicapStones = ["cc", "gg"];

    [Fact]
    public void Партия_Переживает_Круговорот_Через_Поток()
    {
        var game = SampleGame();

        using var stream = new MemoryStream();

        Assert.True(SgfStore.Save(game, stream).IsSuccess);

        stream.Position = 0;

        var loaded = SgfStore.Load(stream);

        Assert.True(loaded.IsSuccess);
        Assert.Equal(game.Moves.Count, loaded.Value.Moves.Count);
    }

    [Fact]
    public void Поток_Сохраняет_Размер_Доски_И_Коми()
    {
        var game = SampleGame();

        using var stream = new MemoryStream();
        _ = SgfStore.Save(game, stream);
        stream.Position = 0;

        var loaded = SgfStore.Load(stream);

        Assert.Equal(game.Size, loaded.Value.Size);
        Assert.Equal(game.Komi, loaded.Value.Komi);
    }

    [Fact]
    public void Поток_Не_Закрывается_После_Записи()
    {
        using var stream = new MemoryStream();

        _ = SgfStore.Save(SampleGame(), stream);

        // Поток остаётся живым: им распоряжается вызывающий код (файл из диалога выбора).
        Assert.True(stream.CanWrite);
        Assert.True(stream.Length > 0);
    }

    [Fact]
    public void Пустой_Поток_Даёт_Отказ_С_Причиной()
    {
        using var stream = new MemoryStream();

        var loaded = SgfStore.Load(stream);

        Assert.False(loaded.IsSuccess);
    }

    [Fact]
    public void Запись_В_Поток_Только_Для_Чтения_Даёт_Отказ()
    {
        using var stream = new MemoryStream(new byte[16], writable: false);

        var saved = SgfStore.Save(SampleGame(), stream);

        Assert.False(saved.IsSuccess);
    }

    [Fact]
    public void SaveTree_В_Поток_Только_Для_Чтения_Даёт_Отказ()
    {
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9])").Value!;
        using var stream = new MemoryStream(new byte[16], writable: false);

        var saved = SgfStore.SaveTree(tree, stream);

        Assert.False(saved.IsSuccess);
        Assert.Equal(SgfStore.StreamWriteFailedText, saved.Error);
    }

    [Fact]
    public void SaveTree_С_Недопустимым_Путём_Даёт_Отказ_Без_Исключения()
    {
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9])").Value!;
        var path = Path.GetTempPath() + "bad\0name.sgf";

        Result saved = default;
        var exception = Record.Exception(() => saved = SgfStore.SaveTree(tree, path));

        Assert.Null(exception);
        Assert.False(saved.IsSuccess);
        Assert.Equal(SgfStore.PathFailedText, saved.Error);
        Assert.DoesNotContain("bad", saved.Error ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_С_Недопустимым_Путём_Даёт_Отказ_Без_Исключения()
    {
        var path = Path.GetTempPath() + "bad\0name.sgf";

        Result saved = default;
        var exception = Record.Exception(() => saved = SgfStore.Save(SampleGame(), path));

        Assert.Null(exception);
        Assert.False(saved.IsSuccess);
        Assert.Equal(SgfStore.PathFailedText, saved.Error);
        Assert.DoesNotContain("bad", saved.Error ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Дерево_Переживает_Круговорот_С_Вариантом_И_Неизвестным_Свойством()
    {
        const string text = "(;GM[1]FF[4]SZ[9]XU[значение];B[ee](;W[cc];B[gg])(;W[ge]))";
        var tree = SgfReader.ReadTree(text).Value!;

        using var stream = new MemoryStream();
        Assert.True(SgfStore.SaveTree(tree, stream).IsSuccess);

        stream.Position = 0;
        var loaded = SgfStore.LoadTree(stream);

        Assert.True(loaded.IsSuccess, loaded.Error);
        Assert.Equal(2, loaded.Value!.Root.Children[0].Children.Count);
        Assert.Equal("значение", loaded.Value.Root.GetValue("XU"));
    }

    [Fact]
    public void Дерево_Форы_Переживает_Круговорот_Через_Поток()
    {
        const string text = "(;GM[1]FF[4]SZ[9]HA[2]AB[cc][gg]AW[ee]PL[W])";
        var tree = SgfReader.ReadTree(text).Value!;

        using var stream = new MemoryStream();
        Assert.True(SgfStore.SaveTree(tree, stream).IsSuccess);

        stream.Position = 0;
        var loaded = SgfStore.LoadTree(stream).Value!;

        Assert.Equal(HandicapStones, loaded.Root.GetValues("AB"));
    }

    [Fact]
    public void Слишком_Большой_Поток_Даёт_Отказ_С_Причиной()
    {
        // Регрессия G2#7: импорт SGF извне не должен читать в память поток без предела.
        var bytes = new byte[(6 * 1024 * 1024) + 1];
        using var stream = new MemoryStream(bytes);

        var loaded = SgfStore.Load(stream);

        Assert.False(loaded.IsSuccess);
        Assert.Contains("больш", loaded.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Слишком_Большое_Дерево_В_Потоке_Даёт_Отказ_С_Причиной()
    {
        // Регрессия G2#7: то же ограничение для дерева вариантов.
        var bytes = new byte[(6 * 1024 * 1024) + 1];
        using var stream = new MemoryStream(bytes);

        var loaded = SgfStore.LoadTree(stream);

        Assert.False(loaded.IsSuccess);
        Assert.Contains("больш", loaded.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Слишком_Большой_Файл_Даёт_Отказ_С_Причиной()
    {
        var path = Path.Combine(Path.GetTempPath(), $"goengine-sgf-big-{Guid.NewGuid():N}.sgf");

        try
        {
            using (var stream = File.Create(path))
            {
                stream.SetLength((6 * 1024 * 1024) + 1);
            }

            var loaded = SgfStore.Load(path);

            Assert.False(loaded.IsSuccess);
            Assert.Contains("больш", loaded.Error, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void Save_Не_Оставляет_Временных_Файлов()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"goengine-sgf-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "game.sgf");

        try
        {
            _ = Directory.CreateDirectory(directory);

            Assert.True(SgfStore.Save(SampleGame(), path).IsSuccess);
            Assert.Equal(["game.sgf"], Directory.GetFiles(directory).Select(static path => Path.GetFileName(path)!).ToArray());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    /// <summary>Собирает небольшую партию для круговорота.</summary>
    /// <returns>Партия 9×9 с двумя ходами.</returns>
    private static SgfGame SampleGame()
    {
        List<Move> moves =
        [
            Move.Play(new Point(2, 2), StoneColor.Black),
            Move.Play(new Point(6, 6), StoneColor.White)
        ];

        return new SgfGame(BoardSize.Size9, Komi.For9x9, moves, "Партия для проверки круговорота");
    }
}

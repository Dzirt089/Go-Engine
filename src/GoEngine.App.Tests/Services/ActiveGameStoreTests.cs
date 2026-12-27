using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Хранилище снимка незавершённой партии: круговорот, порча файла, очистка и отказы.</summary>
public sealed class ActiveGameStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-active-game-" + Guid.NewGuid().ToString("N"));

    private static readonly DateTimeOffset BaseTime = new(2026, 12, 27, 14, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Снимок_Читается_После_Записи()
    {
        var path = Path.Combine(_directory, "active-game.json");
        var store = new ActiveGameStore(path);
        var snapshot = Snapshot();

        var saved = store.Save(snapshot);

        Assert.True(saved.IsSuccess, saved.Error);
        var loaded = store.Load();

        Assert.NotNull(loaded);
        Assert.Equal(GameMode.AI, loaded!.Mode);
        Assert.Equal(9, loaded.BoardSize);
        Assert.Equal("20 кю", loaded.Difficulty);
        Assert.Equal(5.5, loaded.Komi, 6);
        Assert.Equal("Japanese", loaded.ScoringRule);
        Assert.Equal(StoneColor.White, loaded.PlayerColor);
        Assert.Equal(["ee", "ff", ""], loaded.Moves);
        Assert.Equal(42, loaded.ElapsedSeconds);
        Assert.Equal(BaseTime, loaded.SavedAt);
    }

    [Fact]
    public void Ходы_С_Пасом_Переживают_Круговорот()
    {
        var path = Path.Combine(_directory, "active-game.json");
        var store = new ActiveGameStore(path);

        Assert.True(store.Save(Snapshot(moves: ["ee", ""])).IsSuccess);
        var loaded = store.Load();

        Assert.NotNull(loaded);
        Assert.Equal(["ee", ""], loaded!.Moves);
        Assert.Equal("Незавершённая партия: доска 9×9, 20 кю, ходов 2.", loaded.Description);
    }

    [Fact]
    public void Без_Файла_Снимка_Нет()
    {
        var store = new ActiveGameStore(Path.Combine(_directory, "нет-файла.json"));

        Assert.Null(store.Load());
    }

    [Fact]
    public void Испорченный_Файл_Даёт_Ноль_И_Копию_Corrupt()
    {
        var path = Path.Combine(_directory, "active-game.json");
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        var loaded = new ActiveGameStore(path).Load();

        Assert.Null(loaded);
        var backup = path + ".corrupt";
        Assert.True(File.Exists(backup));
        Assert.Equal("это не json", File.ReadAllText(backup));
    }

    [Fact]
    public void Испорченный_Файл_Сообщает_О_Восстановлении()
    {
        var path = Path.Combine(_directory, "active-game.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "не json");

        _ = new ActiveGameStore(path).Load(recovery: recovery);

        var item = Assert.Single(recovery.Items);
        Assert.Equal("active-game.json", item.FileName);
        Assert.True(item.BackupSaved);
    }

    [Fact]
    public void Файл_С_Сетевым_Режимом_Считается_Испорченным()
    {
        var path = Path.Combine(_directory, "active-game.json");
        _ = Directory.CreateDirectory(_directory);
        var text = Snapshot().ToJson().Replace("\"AI\"", "\"Network\"", StringComparison.Ordinal);
        File.WriteAllText(path, text);

        var loaded = new ActiveGameStore(path).Load();

        Assert.Null(loaded);
        Assert.True(File.Exists(path + ".corrupt"));
    }

    [Fact]
    public void Очистка_Удаляет_Файл_И_Повторно_Не_Падает()
    {
        var path = Path.Combine(_directory, "active-game.json");
        var store = new ActiveGameStore(path);
        Assert.True(store.Save(Snapshot()).IsSuccess);

        var first = store.Clear();
        var second = store.Clear();

        Assert.True(first.IsSuccess, first.Error);
        Assert.True(second.IsSuccess, second.Error);
        Assert.Null(store.Load());
    }

    [Fact]
    public void Отказ_Пути_Даёт_Результат_С_Ошибкой()
    {
        _ = Directory.CreateDirectory(_directory);
        var blocker = Path.Combine(_directory, "занято");
        File.WriteAllText(blocker, "файл вместо каталога");
        var store = new ActiveGameStore(Path.Combine(blocker, "active-game.json"));

        var saved = store.Save(Snapshot());

        Assert.False(saved.IsSuccess);
        Assert.Equal(ActiveGameStore.SaveFailedText, saved.Error);
        Assert.DoesNotContain("занято", saved.Error ?? string.Empty, StringComparison.Ordinal);

        var invalid = new ActiveGameStore(Path.Combine(_directory, "плохой\0путь.json"));
        var cleared = invalid.Clear();

        Assert.False(cleared.IsSuccess);
        Assert.Equal(ActiveGameStore.ClearFailedText, cleared.Error);
        Assert.DoesNotContain("плохой", cleared.Error ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Запись_Атомарна_И_Не_Оставляет_Временных_Файлов()
    {
        var path = Path.Combine(_directory, "active-game.json");
        var store = new ActiveGameStore(path);

        Assert.True(store.Save(Snapshot()).IsSuccess);
        Assert.True(store.Save(Snapshot(moves: ["dd"])).IsSuccess);

        var files = Directory.GetFiles(_directory);
        Assert.Equal(["active-game.json"], files.Select(Path.GetFileName));
        Assert.Equal(["dd"], store.Load()!.Moves);
    }

    [Fact]
    public void Снимок_Друга_Не_Хранит_Сложность()
    {
        var path = Path.Combine(_directory, "active-game.json");
        var store = new ActiveGameStore(path);
        var snapshot = Snapshot(mode: GameMode.Friend, difficulty: null, color: StoneColor.Black);

        Assert.True(store.Save(snapshot).IsSuccess);
        var loaded = store.Load();

        Assert.NotNull(loaded);
        Assert.Equal(GameMode.Friend, loaded!.Mode);
        Assert.Null(loaded.Difficulty);
        Assert.Equal("Незавершённая партия: доска 9×9, ходов 3.", loaded.Description);
    }

    private static ActiveGameSnapshot Snapshot(
        string[]? moves = null,
        GameMode? mode = null,
        string? difficulty = "20 кю",
        StoneColor? color = null) => new()
    {
        Mode = mode ?? GameMode.AI,
        BoardSize = 9,
        Difficulty = difficulty,
        Komi = 5.5,
        ScoringRule = "Japanese",
        PlayerColor = color ?? StoneColor.White,
        Moves = moves ?? ["ee", "ff", ""],
        ElapsedSeconds = 42,
        SavedAt = BaseTime
    };

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

/// <summary>Сопоставление снимка с настройками новой партии.</summary>
public sealed class ActiveGameMatchTests
{
    [Fact]
    public void Партия_С_ИИ_Совпадает_По_Размеру_И_Сложности()
    {
        var snapshot = Snapshot(GameMode.AI, 9, "20 кю");
        var settings = Settings(BoardSize.Size9, DifficultyLevel.Kyu20);

        Assert.True(snapshot.Matches(GameMode.AI, settings));
    }

    [Fact]
    public void Партия_С_ИИ_Не_Совпадает_При_Другой_Сложности()
    {
        var snapshot = Snapshot(GameMode.AI, 9, "20 кю");
        var settings = Settings(BoardSize.Size9, DifficultyLevel.Kyu10);

        Assert.False(snapshot.Matches(GameMode.AI, settings));
    }

    [Fact]
    public void Партия_С_ИИ_Не_Совпадает_При_Другом_Размере()
    {
        var snapshot = Snapshot(GameMode.AI, 9, "20 кю");
        var settings = Settings(BoardSize.Size13, DifficultyLevel.Kyu20);

        Assert.False(snapshot.Matches(GameMode.AI, settings));
    }

    [Fact]
    public void Партия_С_Другом_Совпадает_По_Размеру()
    {
        var snapshot = Snapshot(GameMode.Friend, 9, null);
        var settings = Settings(BoardSize.Size9, DifficultyLevel.Kyu20);

        Assert.True(snapshot.Matches(GameMode.Friend, settings));
    }

    [Fact]
    public void Партия_С_Другом_Не_Совпадает_При_Другом_Размере()
    {
        var snapshot = Snapshot(GameMode.Friend, 9, null);
        var settings = Settings(BoardSize.Size13, DifficultyLevel.Kyu20);

        Assert.False(snapshot.Matches(GameMode.Friend, settings));
    }

    [Fact]
    public void Сеть_Никогда_Не_Совпадает_Со_Снимком()
    {
        var snapshot = Snapshot(GameMode.AI, 9, "20 кю");
        var settings = Settings(BoardSize.Size9, DifficultyLevel.Kyu20);

        Assert.False(snapshot.Matches(GameMode.Network, settings));
    }

    [Fact]
    public void Снимок_ИИ_Не_Совпадает_С_Партией_Друга()
    {
        var snapshot = Snapshot(GameMode.AI, 9, "20 кю");
        var settings = Settings(BoardSize.Size9, DifficultyLevel.Kyu20);

        Assert.False(snapshot.Matches(GameMode.Friend, settings));
    }

    private static ActiveGameSnapshot Snapshot(GameMode mode, int size, string? difficulty) => new()
    {
        Mode = mode,
        BoardSize = size,
        Difficulty = difficulty,
        Komi = 5.5,
        ScoringRule = "Japanese",
        PlayerColor = StoneColor.Black,
        Moves = ["ee"],
        ElapsedSeconds = 5,
        SavedAt = new DateTimeOffset(2026, 12, 27, 14, 30, 0, TimeSpan.Zero)
    };

    private static AppSettings Settings(BoardSize size, DifficultyLevel level) =>
        AppSettings.From(size, level, StoneColor.Black, Komi.For(size));
}

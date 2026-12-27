using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты хранения истории партий: JSON, лимит записей, порча файла и отказы.</summary>
[Collection("Логирование")]
public sealed class GameHistoryStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-history-" + Guid.NewGuid().ToString("N"));

    private static readonly DateTimeOffset BaseTime = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Без_Файла_История_Пуста()
    {
        var store = new GameHistoryStore(Path.Combine(_directory, "нет-файла.json"));

        var history = store.Load();

        Assert.Empty(history.Records);
        Assert.Equal(0, history.Count);
    }

    [Fact]
    public void История_Читается_После_Записи()
    {
        var path = Path.Combine(_directory, "games.json");
        var store = new GameHistoryStore(path);
        var record = Record("game-1", BaseTime, GameMode.AI, GameOutcome.Win);
        var history = GameHistory.Empty.Append(record);

        Assert.True(store.Save(history).IsSuccess);

        var loaded = store.Load();
        var item = Assert.Single(loaded.Records);

        Assert.Equal("game-1", item.Id);
        Assert.Equal(BaseTime, item.PlayedAt);
        Assert.Equal(GameMode.AI, item.Mode);
        Assert.Equal(GameOutcome.Win, item.Outcome);
        Assert.Equal(9, item.BoardSize);
        Assert.Equal(5.5, item.Komi);
        Assert.Equal(StoneColor.Black, item.PlayerColor);
        Assert.Equal(42, item.MoveCount);
        Assert.Equal(120, item.DurationSeconds);
        Assert.Equal("20 кю", item.Difficulty);
        Assert.Null(item.Notes);
    }

    [Fact]
    public void Запись_Хранит_Имена_Перечислений()
    {
        var text = GameHistory.Empty.Append(Record("game-1", BaseTime, GameMode.Network, GameOutcome.Loss)).ToJson();

        Assert.Contains("\"mode\": \"Network\"", text, StringComparison.Ordinal);
        Assert.Contains("\"outcome\": \"Loss\"", text, StringComparison.Ordinal);
        Assert.Contains("\"playerColor\": \"Black\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Испорченный_Файл_Даёт_Пустую_Историю()
    {
        var path = Path.Combine(_directory, "games.json");
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        var history = new GameHistoryStore(path).Load();

        Assert.Empty(history.Records);
    }

    [Fact]
    public void Испорченный_Файл_Сохраняется_Резервной_Копией()
    {
        var path = Path.Combine(_directory, "games.json");
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        _ = new GameHistoryStore(path).Load();

        var backup = path + ".corrupt";
        Assert.True(File.Exists(backup));
        Assert.Equal("это не json", File.ReadAllText(backup));
    }

    [Fact]
    public void Испорченный_Файл_Сообщает_О_Восстановлении()
    {
        var path = Path.Combine(_directory, "games.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        _ = new GameHistoryStore(path).Load(recovery: recovery);

        var item = Assert.Single(recovery.Items);
        Assert.Equal("games.json", item.FileName);
        Assert.True(item.BackupSaved);
    }

    [Fact]
    public void Испорченный_Файл_Пишется_В_Лог()
    {
        var path = Path.Combine(_directory, "games.json");
        var logs = Path.Combine(Path.GetTempPath(), "goengine-tests", Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        try
        {
            AppLog.Initialize(logs, new TestClock(BaseTime));

            _ = new GameHistoryStore(path).Load();
            AppLog.Shutdown();

            var text = LogFile.Text(Path.Combine(logs, "goengine-20261227.log"));
            Assert.Contains("История партий не прочитана", text, StringComparison.Ordinal);
            Assert.Contains("games.json.corrupt", text, StringComparison.Ordinal);
        }
        finally
        {
            AppLog.Shutdown();

            if (Directory.Exists(logs))
            {
                Directory.Delete(logs, recursive: true);
            }
        }
    }

    [Fact]
    public void Пустой_Текст_Даёт_Пустую_Историю()
    {
        Assert.Empty(GameHistory.Parse(null).Records);
        Assert.Empty(GameHistory.Parse(string.Empty).Records);
    }

    [Fact]
    public void Пустой_Файл_Даёт_Пустую_Историю_И_Копию_Как_Испорченный()
    {
        var path = Path.Combine(_directory, "games.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, string.Empty);

        var history = new GameHistoryStore(path).Load(recovery: recovery);

        Assert.Empty(history.Records);
        Assert.True(File.Exists(path + ".corrupt"));
        var item = Assert.Single(recovery.Items);
        Assert.Equal("games.json", item.FileName);
        Assert.True(item.BackupSaved);
    }

    [Fact]
    public void Повторное_Чтение_Того_Же_Испорченного_Файла_Не_Размножает_Копии()
    {
        var path = Path.Combine(_directory, "games.json");
        var store = new GameHistoryStore(path);
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        _ = store.Load();
        _ = store.Load();
        _ = store.Load();

        var backups = Directory.GetFiles(_directory, "games.json.corrupt*");
        var backup = Assert.Single(backups);
        Assert.Equal("games.json.corrupt", Path.GetFileName(backup));
        Assert.Equal("это не json", File.ReadAllText(backup));
    }

    [Fact]
    public void Неполные_И_Неизвестные_Записи_Пропускаются()
    {
        var json = """
            {
              "games": [
                null,
                { "id": "", "playedAt": "2026-12-27T10:00:00+00:00", "mode": "AI", "boardSize": 9, "playerColor": "Black", "outcome": "Win" },
                { "id": "bad-mode", "playedAt": "2026-12-27T10:00:00+00:00", "mode": "Unknown", "boardSize": 9, "playerColor": "Black", "outcome": "Win" },
                { "id": "bad-outcome", "playedAt": "2026-12-27T10:00:00+00:00", "mode": "AI", "boardSize": 9, "playerColor": "Black", "outcome": "Unknown" },
                { "id": "bad-color", "playedAt": "2026-12-27T10:00:00+00:00", "mode": "AI", "boardSize": 9, "playerColor": "Green", "outcome": "Win" },
                { "id": "empty-color", "playedAt": "2026-12-27T10:00:00+00:00", "mode": "AI", "boardSize": 9, "playerColor": "Empty", "outcome": "Win" },
                { "id": "bad-size", "playedAt": "2026-12-27T10:00:00+00:00", "mode": "AI", "boardSize": 0, "playerColor": "Black", "outcome": "Win" },
                { "id": "bad-size-7", "playedAt": "2026-12-27T10:00:00+00:00", "mode": "AI", "boardSize": 7, "playerColor": "Black", "outcome": "Win" },
                { "id": "ok", "playedAt": "2026-12-27T10:00:00+00:00", "mode": "AI", "boardSize": 9, "komi": 5.5, "playerColor": "White", "outcome": "Draw", "moveCount": -3, "durationSeconds": -5 }
              ]
            }
            """;

        var history = GameHistory.Parse(json);
        var record = Assert.Single(history.Records);

        Assert.Equal("ok", record.Id);
        Assert.Equal(StoneColor.White, record.PlayerColor);
        Assert.Equal(GameOutcome.Draw, record.Outcome);
        Assert.Equal(0, record.MoveCount);
        Assert.Equal(0, record.DurationSeconds);
    }

    [Fact]
    public void Ограничение_Записей_Оставляет_Последние()
    {
        var records = Enumerable.Range(0, GameHistory.MaxRecords + 5)
            .Select(index => Record($"game-{index:D4}", BaseTime.AddMinutes(index), GameMode.AI, GameOutcome.Win))
            .ToList();

        var history = new GameHistory(records);

        Assert.Equal(GameHistory.MaxRecords, history.Count);
        Assert.Equal("game-0005", history.Records[0].Id);
        Assert.Equal($"game-{GameHistory.MaxRecords + 4:D4}", history.Records[^1].Id);
    }

    [Fact]
    public void Добавление_Возвращает_Новую_Историю_И_Не_Меняет_Прежнюю()
    {
        var original = GameHistory.Empty.Append(Record("game-1", BaseTime, GameMode.AI, GameOutcome.Win));
        var appended = original.Append(Record("game-2", BaseTime.AddMinutes(1), GameMode.AI, GameOutcome.Loss));

        Assert.Equal(1, original.Count);
        Assert.Equal(2, appended.Count);
        Assert.Equal("game-2", appended.Records[^1].Id);
    }

    [Fact]
    public void Записи_Упорядочиваются_Детерминированно()
    {
        var history = new GameHistory(
        [
            Record("b", BaseTime, GameMode.AI, GameOutcome.Win),
            Record("a", BaseTime, GameMode.AI, GameOutcome.Win),
            Record("c", BaseTime.AddSeconds(-1), GameMode.AI, GameOutcome.Win)
        ]);

        Assert.Equal(["c", "a", "b"], history.Records.Select(static record => record.Id).ToArray());
    }

    [Fact]
    public void Последние_Записи_Возвращаются_От_Новых_К_Старым()
    {
        var history = new GameHistory(
        [
            Record("1", BaseTime, GameMode.AI, GameOutcome.Win),
            Record("2", BaseTime.AddMinutes(1), GameMode.AI, GameOutcome.Win),
            Record("3", BaseTime.AddMinutes(2), GameMode.AI, GameOutcome.Win)
        ]);

        Assert.Equal(["3", "2"], history.Latest(2).Select(static record => record.Id).ToArray());
        Assert.Empty(history.Latest(0));
    }

    [Fact]
    public void Сохранение_По_Недопустимому_Пути_Возвращает_Отказ_С_Причиной()
    {
        var path = Path.Combine(_directory, "bad\0games.json");
        Result saved = default;
        var exception = Xunit.Record.Exception(() => saved = new GameHistoryStore(path).Save(GameHistory.Empty));

        Assert.Null(exception);
        Assert.False(saved.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(saved.Error));
    }

    [Fact]
    public void Запись_Не_Оставляет_Временных_Файлов()
    {
        var path = Path.Combine(_directory, "games.json");
        var store = new GameHistoryStore(path);

        Assert.True(store.Save(GameHistory.Empty.Append(Record("game-1", BaseTime, GameMode.AI, GameOutcome.Win))).IsSuccess);
        Assert.Equal(["games.json"], Directory.GetFiles(_directory).Select(static path => Path.GetFileName(path)!).ToArray());
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static GameRecord Record(string id, DateTimeOffset playedAt, GameMode mode, GameOutcome outcome) => new()
    {
        Id = id,
        PlayedAt = playedAt,
        Mode = mode,
        BoardSize = 9,
        Komi = 5.5,
        PlayerColor = StoneColor.Black,
        Outcome = outcome,
        MoveCount = 42,
        DurationSeconds = 120,
        Difficulty = mode == GameMode.AI ? "20 кю" : null
    };
}

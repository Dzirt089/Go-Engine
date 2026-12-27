using GoEngine.AI;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты настроек партии — T-028.</summary>
[Collection("Логирование")]
public sealed class SettingsTests
{
    [Fact]
    public void Settings_Путь_В_Windows()
    {
        var path = SettingsStore.PathFor("C:\\Users\\player", "C:\\Users\\player\\AppData\\Roaming", isWindows: true, isMacOs: false);

        Assert.EndsWith(Path.Combine("GoEngine", "settings.json"), path, StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_Путь_В_Linux()
    {
        var path = SettingsStore.PathFor("/home/player", string.Empty, isWindows: false, isMacOs: false);

        Assert.Equal(Path.Combine("/home/player", ".config", "goengine", "settings.json"), path);
    }

    [Fact]
    public void Settings_Путь_В_macOS()
    {
        var path = SettingsStore.PathFor("/Users/player", string.Empty, isWindows: false, isMacOs: true);

        Assert.Equal(
            Path.Combine("/Users/player", "Library", "Application Support", "GoEngine", "settings.json"),
            path);
    }

    [Fact]
    public void Settings_Звук_По_Умолчанию_Включён()
    {
        // Свежая установка играет звук: так же ведёт себя и старый файл без этого ключа.
        Assert.True(AppSettings.Default.SoundEnabled);
    }

    [Fact]
    public void Settings_Случайный_Цвет_Переживает_Запись_И_Чтение()
    {
        // Выбор «Случайный» хранится как выбор: следующие партии снова разыграют цвет.
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu20,
            StoneColor.Black,
            Komi.For9x9,
            randomColor: true);

        var json = settings.ToJson();
        var restored = AppSettings.Parse(json);

        Assert.Contains("\"playerColor\": \"Random\"", json, StringComparison.Ordinal);
        Assert.NotNull(restored);
        Assert.True(restored!.IsRandomPlayerColor);
        Assert.Equal(AppSettings.RandomPlayerColor, restored.PlayerColor);
        Assert.Equal(settings, restored);
    }

    [Theory]
    [InlineData("{\"boardSize\":13,\"aiRankKyu\":20}", nameof(StoneColor.Black))]
    [InlineData("{\"playerColor\":\"White\"}", nameof(StoneColor.White))]
    [InlineData("{\"playerColor\":\"Неизвестно\"}", nameof(StoneColor.Black))]
    public void Settings_Старый_Или_Неизвестный_Цвет_Не_Случайный(string json, string expected)
    {
        var restored = AppSettings.Parse(json);

        Assert.NotNull(restored);
        Assert.False(restored!.IsRandomPlayerColor);
        Assert.Equal(expected, restored.ToPlayerColor().Name);
    }

    [Fact]
    public void Settings_Выключенный_Звук_Переживает_Запись_И_Чтение()
    {
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu20,
            StoneColor.Black,
            Komi.For9x9,
            soundEnabled: false);

        var restored = AppSettings.Parse(settings.ToJson());

        Assert.NotNull(restored);
        Assert.False(restored!.SoundEnabled);
    }

    [Fact]
    public void Settings_Старый_Файл_Без_Ключа_Звука_Играет_Звук()
    {
        // Терпимость к старому файлу: ключа нет — звук включён, а не «сломанное значение».
        var restored = AppSettings.Parse("{\"boardSize\":13,\"aiRankKyu\":20}");

        Assert.NotNull(restored);
        Assert.True(restored!.SoundEnabled);
    }

    [Fact]
    public void Settings_Материал_По_Умолчанию_Равен_Авто()
    {
        Assert.Equal(BoardMaterial.Auto, AppSettings.Default.ToBoardMaterial());
    }

    [Fact]
    public void Settings_Старый_Файл_Без_Ключа_Материала_Даёт_Авто()
    {
        var restored = AppSettings.Parse("{\"boardSize\":13,\"aiRankKyu\":20}");

        Assert.NotNull(restored);
        Assert.Equal(BoardMaterial.Auto, restored!.ToBoardMaterial());
    }

    [Fact]
    public void Settings_Материал_Обсидиан_Читается_Из_Json()
    {
        var restored = AppSettings.Parse("{\"boardMaterial\":\"Obsidian\"}");

        Assert.NotNull(restored);
        Assert.Equal(BoardMaterial.Obsidian, restored!.ToBoardMaterial());
    }

    [Fact]
    public void Settings_Неизвестный_Материал_Даёт_Авто()
    {
        var restored = AppSettings.Parse("{\"boardMaterial\":\"Мрамор\"}");

        Assert.NotNull(restored);
        Assert.Equal(BoardMaterial.Auto, restored!.ToBoardMaterial());
    }

    [Theory]
    [InlineData("Cedar")]
    [InlineData("Obsidian")]
    public void Settings_Материал_Переживает_Запись_И_Чтение(string materialName)
    {
        var path = Path.Combine(Path.GetTempPath(), $"go-engine-settings-{Guid.NewGuid():N}.json");
        var material = Enumeration.FromName<BoardMaterial>(materialName);
        var settings = AppSettings.From(
            BoardSize.Size19,
            DifficultyLevel.Kyu8,
            StoneColor.White,
            Komi.For19x19,
            material: material);

        try
        {
            Assert.True(SettingsStore.Save(settings, path).IsSuccess);
            Assert.Equal(settings, SettingsStore.Load(path));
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
    public void Settings_From_С_Материалом_Сохраняет_Выбор()
    {
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu20,
            StoneColor.Black,
            Komi.For9x9,
            material: BoardMaterial.Obsidian);

        Assert.Equal(BoardMaterial.Obsidian, settings.ToBoardMaterial());
    }

    [Fact]
    public void Settings_Круговорот_Через_Файл()
    {
        var path = Path.Combine(Path.GetTempPath(), $"go-engine-settings-{Guid.NewGuid():N}.json");
        var settings = AppSettings.From(BoardSize.Size19, DifficultyLevel.Kyu8, StoneColor.White, Komi.For19x19);

        try
        {
            Assert.True(SettingsStore.Save(settings, path).IsSuccess);
            Assert.Equal(settings, SettingsStore.Load(path));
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
    public void Settings_Битый_Файл_Даёт_Значения_По_Умолчанию()
    {
        var path = Path.Combine(Path.GetTempPath(), $"go-engine-broken-{Guid.NewGuid():N}.json");

        try
        {
            File.WriteAllText(path, "{ это не JSON");

            Assert.Equal(AppSettings.Default, SettingsStore.Load(path));
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".corrupt");
        }
    }

    [Fact]
    public void Settings_Испорченный_Файл_Сохраняется_Резервной_Копией()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"go-engine-settings-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "settings.json");

        try
        {
            _ = Directory.CreateDirectory(directory);
            File.WriteAllText(path, "{ это не JSON");

            _ = SettingsStore.Load(path);

            var backup = path + ".corrupt";
            Assert.True(File.Exists(backup));
            Assert.Equal("{ это не JSON", File.ReadAllText(backup));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Settings_Испорченный_Файл_Сообщает_О_Восстановлении()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"go-engine-settings-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "settings.json");
        var recovery = new DataRecoveryNotice();

        try
        {
            _ = Directory.CreateDirectory(directory);
            File.WriteAllText(path, "{ это не JSON");

            _ = SettingsStore.Load(path, recovery);

            var item = Assert.Single(recovery.Items);
            Assert.Equal("settings.json", item.FileName);
            Assert.True(item.BackupSaved);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Settings_Без_Файла_Уведомления_Нет()
    {
        var recovery = new DataRecoveryNotice();

        _ = SettingsStore.Load(Path.Combine(Path.GetTempPath(), $"нет-{Guid.NewGuid():N}.json"), recovery);

        Assert.Empty(recovery.Items);
    }

    [Fact]
    public void Settings_Испорченный_Файл_Пишется_В_Лог()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"go-engine-settings-{Guid.NewGuid():N}");
        var logs = Path.Combine(Path.GetTempPath(), "goengine-tests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");

        try
        {
            _ = Directory.CreateDirectory(directory);
            File.WriteAllText(path, "{ это не JSON");
            AppLog.Initialize(logs, new TestClock(new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.Zero)));

            _ = SettingsStore.Load(path);
            AppLog.Shutdown();

            var text = LogFile.Text(Path.Combine(logs, "goengine-20260929.log"));
            Assert.Contains("Настройки не прочитаны", text, StringComparison.Ordinal);
            Assert.Contains("settings.json.corrupt", text, StringComparison.Ordinal);
        }
        finally
        {
            AppLog.Shutdown();

            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }

            if (Directory.Exists(logs))
            {
                Directory.Delete(logs, recursive: true);
            }
        }
    }

    [Fact]
    public void Settings_Неизвестный_Уровень_Даёт_Двадцать_Кю()
    {
        var settings = new AppSettings { AiRankKyu = 999 };

        Assert.Equal(DifficultyLevel.Kyu20, settings.ToDifficultyLevel());
    }

    [Fact]
    public void Settings_Недопустимое_Коми_Заменяется_Стандартным()
    {
        var settings = new AppSettings { BoardSize = 13, Komi = -1 };

        Assert.Equal(Komi.For13x13, settings.ToKomi());
    }

    [Fact]
    public void Settings_Сохранение_По_Недопустимому_Пути_Возвращает_Отказ_С_Причиной()
    {
        // Регрессия G1#12 (сторона сервисов): отказ записи — Result с русской причиной, не исключение.
        var path = Path.Combine(Path.GetTempPath(), $"go-engine\0settings-{Guid.NewGuid():N}.json");
        Result saved = default;
        var exception = Record.Exception(() => saved = SettingsStore.Save(AppSettings.Default, path));

        Assert.Null(exception);
        Assert.False(saved.IsSuccess);
        Assert.Equal(SettingsStore.PathFailedText, saved.Error);
    }

    [Fact]
    public void Settings_Запись_Не_Оставляет_Временных_Файлов()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"go-engine-settings-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "settings.json");

        try
        {
            Assert.True(SettingsStore.Save(AppSettings.Default, path).IsSuccess);
            Assert.Equal(["settings.json"], Directory.GetFiles(directory).Select(static path => Path.GetFileName(path)!).ToArray());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Settings_Отказ_Записи_Копии_Помечается_Как_Несохранённая()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"go-engine-settings-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "settings.json");
        var recovery = new DataRecoveryNotice();

        try
        {
            _ = Directory.CreateDirectory(path + ".corrupt");
            File.WriteAllText(path, "{ это не JSON");

            _ = SettingsStore.Load(path, recovery);

            var item = Assert.Single(recovery.Items);
            Assert.Equal("settings.json", item.FileName);
            Assert.False(item.BackupSaved);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Settings_Отказ_Записи_Копии_Пишется_В_Лог_Без_Машинного_Пути()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"go-engine-settings-{Guid.NewGuid():N}");
        var logs = Path.Combine(Path.GetTempPath(), "goengine-tests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");

        try
        {
            _ = Directory.CreateDirectory(path + ".corrupt");
            File.WriteAllText(path, "{ это не JSON");
            AppLog.Initialize(logs, new TestClock(new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.Zero)));

            _ = SettingsStore.Load(path);
            AppLog.Shutdown();

            var text = LogFile.Text(Path.Combine(logs, "goengine-20260929.log"));
            var line = Assert.Single(
                text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries),
                line => line.Contains("Настройки не прочитаны", StringComparison.Ordinal));
            Assert.Contains("копию сохранить не удалось", line, StringComparison.Ordinal);
            Assert.DoesNotContain(directory, line, StringComparison.Ordinal);
            Assert.DoesNotContain(Path.GetFileName(directory), line, StringComparison.Ordinal);
            Assert.DoesNotContain("~", line, StringComparison.Ordinal);
        }
        finally
        {
            AppLog.Shutdown();

            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }

            if (Directory.Exists(logs))
            {
                Directory.Delete(logs, recursive: true);
            }
        }
    }

    [Fact]
    public void Settings_Прошлая_Копия_Испорченного_Файла_Не_Теряется()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"go-engine-settings-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "settings.json");
        var backup = path + ".corrupt";

        try
        {
            _ = Directory.CreateDirectory(directory);
            File.WriteAllText(path, "{ новая порча");
            File.WriteAllText(backup, "старая копия");

            _ = SettingsStore.Load(path);

            Assert.Equal("{ новая порча", File.ReadAllText(backup));
            var previous = Assert.Single(
                Directory.GetFiles(directory),
                file => !string.Equals(file, path, StringComparison.Ordinal)
                    && !string.Equals(file, backup, StringComparison.Ordinal));
            Assert.Equal("старая копия", File.ReadAllText(previous));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Settings_Копия_Пишется_Без_Временных_Файлов()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"go-engine-settings-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "settings.json");

        try
        {
            _ = Directory.CreateDirectory(directory);
            File.WriteAllText(path, "{ это не JSON");

            _ = SettingsStore.Load(path);

            var names = Directory.GetFiles(directory)
                .Select(static file => Path.GetFileName(file)!)
                .Order(StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(["settings.json", "settings.json.corrupt"], names);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void DataRecoveryNotice_Items_Возвращает_Один_Снимок()
    {
        var recovery = new DataRecoveryNotice();
        recovery.Report(new DataRecovery("settings.json", BackupSaved: true));

        Assert.Same(recovery.Items, recovery.Items);
    }

    [Fact]
    public void DataRecoveryNotice_Снимок_Не_Меняется_После_Нового_Уведомления()
    {
        var recovery = new DataRecoveryNotice();
        recovery.Report(new DataRecovery("settings.json", BackupSaved: true));
        var snapshot = recovery.Items;

        recovery.Report(new DataRecovery("theme.json", BackupSaved: true));

        Assert.Single(snapshot);
        Assert.Equal(2, recovery.Items.Count);
    }
}

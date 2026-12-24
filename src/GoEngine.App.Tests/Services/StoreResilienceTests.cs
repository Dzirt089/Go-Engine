using GoEngine.App.Services;
using GoEngine.App.Services.Logging;

namespace GoEngine.App.Tests;

/// <summary>Тесты устойчивости хранилищ: отказ чтения виден в логе и оболочке, размер чтения ограничен.</summary>
/// <remarks>
/// Молчаливый <c>catch</c> в хранилищах запрещён (<c>backend.md</c>, п. 3): отказ доступа
/// и битый файл одинаково важны для игрока, а огромный файл не должен копироваться целиком.
/// </remarks>
[Collection("Логирование")]
public sealed class StoreResilienceTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-resilience-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Settings_Нечитаемый_Файл_Пишет_В_Лог_И_Сообщает_О_Восстановлении()
    {
        var path = Path.Combine(_directory, "settings.json");
        var logs = Path.Combine(_directory, "logs");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "{\"boardSize\":13}");

        AppSettings loaded;
        string text;

        using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            AppLog.Initialize(logs, new TestClock(new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.Zero)));
            loaded = SettingsStore.Load(path, recovery);
            AppLog.Shutdown();
            text = LogFile.Text(Path.Combine(logs, "goengine-20260929.log"));
        }

        Assert.Equal(AppSettings.Default, loaded);
        var item = Assert.Single(recovery.Items);
        Assert.Equal("settings.json", item.FileName);
        Assert.False(item.BackupSaved);
        Assert.Contains("Настройки не прочитаны", text, StringComparison.Ordinal);

        // Проверяем именно строку отказа хранилища: стартовая запись лога намеренно называет
        // каталог логов (домашний путь в ней сокращён до «~»), а сообщение SettingsStore не
        // должно содержать машинный путь ни при каком расположении TEMP (в check.ps1 он в artifacts).
        var failureLine = Assert.Single(
            text.Split('\n'),
            line => line.Contains("Настройки не прочитаны", StringComparison.Ordinal));
        Assert.Contains("settings.json", failureLine, StringComparison.Ordinal);
        Assert.DoesNotContain(_directory, failureLine, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(path + ".corrupt"));
    }

    [Fact]
    public void Settings_Слишком_Большой_Файл_Не_Создаёт_Копию_И_Сообщает_О_Восстановлении()
    {
        var path = Path.Combine(_directory, "settings.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, new string(' ', 2_000_000));

        var loaded = SettingsStore.Load(path, recovery);

        Assert.Equal(AppSettings.Default, loaded);
        var item = Assert.Single(recovery.Items);
        Assert.Equal("settings.json", item.FileName);
        Assert.False(item.BackupSaved);
        Assert.False(File.Exists(path + ".corrupt"));
    }

    [Fact]
    public void Theme_Нечитаемый_Файл_Сообщает_О_Восстановлении()
    {
        var path = Path.Combine(_directory, "theme.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "{\"theme\":\"Dark\"}");

        ThemeChoice loaded;

        using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            loaded = ThemeStore.Load(path, recovery);
        }

        Assert.Equal(ThemeChoice.System, loaded);
        var item = Assert.Single(recovery.Items);
        Assert.Equal("theme.json", item.FileName);
        Assert.False(item.BackupSaved);
        Assert.False(File.Exists(path + ".corrupt"));
    }

    [Fact]
    public void Theme_Слишком_Большой_Файл_Даёт_Системную_Тему_Без_Копии()
    {
        var path = Path.Combine(_directory, "theme.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, new string(' ', 2_000_000));

        var loaded = ThemeStore.Load(path, recovery);

        Assert.Equal(ThemeChoice.System, loaded);
        var item = Assert.Single(recovery.Items);
        Assert.Equal("theme.json", item.FileName);
        Assert.False(item.BackupSaved);
        Assert.False(File.Exists(path + ".corrupt"));
    }

    [Fact]
    public void Progress_Нечитаемый_Файл_Сообщает_О_Восстановлении()
    {
        var path = Path.Combine(_directory, "progress.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "{}");

        StudyProgress loaded;

        using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            loaded = ProgressStore.Load(path, recovery);
        }

        Assert.Empty(loaded.Lessons);
        var item = Assert.Single(recovery.Items);
        Assert.Equal("progress.json", item.FileName);
        Assert.False(item.BackupSaved);
        Assert.False(File.Exists(path + ".corrupt"));
    }

    [Fact]
    public void Progress_Слишком_Большой_Файл_Даёт_Пустой_Прогресс_Без_Копии()
    {
        var path = Path.Combine(_directory, "progress.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, new string(' ', 2_000_000));

        var loaded = ProgressStore.Load(path, recovery);

        Assert.Empty(loaded.Lessons);
        var item = Assert.Single(recovery.Items);
        Assert.Equal("progress.json", item.FileName);
        Assert.False(item.BackupSaved);
        Assert.False(File.Exists(path + ".corrupt"));
    }

    [Fact]
    public void Загрузчик_Слишком_Большой_Файл_Даёт_Отказ()
    {
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "big.sgf"), new string('a', 5_000_000));

        var loaded = LocalContentLoader.LoadProblems(_directory);

        Assert.False(loaded.IsSuccess);
        Assert.Contains("big.sgf", loaded.Error, StringComparison.Ordinal);
        Assert.Contains("больш", loaded.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Settings_DefaultPath_Учитывает_GOENGINE_DATA()
    {
        var previous = Environment.GetEnvironmentVariable(AppDataPaths.DataDirectoryVariable);
        var portable = Path.Combine(Path.GetTempPath(), "goengine-portable-data");

        try
        {
            Environment.SetEnvironmentVariable(AppDataPaths.DataDirectoryVariable, portable);

            Assert.Equal(Path.Combine(portable, "settings.json"), SettingsStore.DefaultPath);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppDataPaths.DataDirectoryVariable, previous);
        }
    }

    [Fact]
    public void LogPaths_DefaultDirectory_Учитывает_GOENGINE_DATA()
    {
        var previous = Environment.GetEnvironmentVariable(AppDataPaths.DataDirectoryVariable);
        var portable = Path.Combine(Path.GetTempPath(), "goengine-portable-data");

        try
        {
            Environment.SetEnvironmentVariable(AppDataPaths.DataDirectoryVariable, portable);

            Assert.Equal(Path.Combine(portable, "logs"), LogPaths.DefaultDirectory);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppDataPaths.DataDirectoryVariable, previous);
        }
    }

    [Fact]
    public void LogPaths_Свой_Каталог_Важнее_Профиля_И_На_macOS()
    {
        var portable = Path.Combine(Path.GetTempPath(), "goengine-portable-data");

        Assert.Equal(
            Path.Combine(portable, "logs"),
            LogPaths.DirectoryOf(portable, "/Users/player", string.Empty, isWindows: false, isMacOs: true));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch
        {
            // Временный каталог мог остаться занятым: уборка теста не влияет на результат.
        }
    }
}

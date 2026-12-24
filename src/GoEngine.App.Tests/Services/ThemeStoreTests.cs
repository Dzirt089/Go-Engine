using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты хранения выбранного оформления.</summary>
/// <remarks>
/// Тема — свойство приложения, а не партии: у неё свой файл рядом с настройками, и его порча
/// не должна мешать играть — игрок получает системную тему, а не исключение.
/// </remarks>
[Collection("Логирование")]
public sealed class ThemeStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-theme-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Без_Файла_Выбрана_Системная_Тема()
    {
        Assert.Equal(ThemeChoice.System, ThemeStore.Load(Path.Combine(_directory, "нет-файла.json")));
    }

    [Fact]
    public void Тёмная_Тема_Читается_После_Записи()
    {
        var path = Path.Combine(_directory, "theme.json");

        Assert.True(ThemeStore.Save(ThemeChoice.Dark, path).IsSuccess);
        Assert.Equal(ThemeChoice.Dark, ThemeStore.Load(path));
    }

    [Fact]
    public void Светлая_Тема_Читается_После_Записи()
    {
        var path = Path.Combine(_directory, "theme.json");

        Assert.True(ThemeStore.Save(ThemeChoice.Light, path).IsSuccess);
        Assert.Equal(ThemeChoice.Light, ThemeStore.Load(path));
    }

    [Fact]
    public void Испорченный_Файл_Даёт_Системную_Тему()
    {
        var path = Path.Combine(_directory, "theme.json");
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        Assert.Equal(ThemeChoice.System, ThemeStore.Load(path));
    }

    [Fact]
    public void Испорченный_Файл_Сохраняется_Резервной_Копией()
    {
        var path = Path.Combine(_directory, "theme.json");
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        _ = ThemeStore.Load(path);

        var backup = path + ".corrupt";
        Assert.True(File.Exists(backup));
        Assert.Equal("это не json", File.ReadAllText(backup));
    }

    [Fact]
    public void Испорченный_Файл_Сообщает_О_Восстановлении()
    {
        var path = Path.Combine(_directory, "theme.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        _ = ThemeStore.Load(path, recovery);

        var item = Assert.Single(recovery.Items);
        Assert.Equal("theme.json", item.FileName);
        Assert.True(item.BackupSaved);
    }

    [Fact]
    public void Без_Файла_Уведомления_Нет()
    {
        var recovery = new DataRecoveryNotice();

        _ = ThemeStore.Load(Path.Combine(_directory, "нет-файла.json"), recovery);

        Assert.Empty(recovery.Items);
    }

    [Fact]
    public void Испорченный_Файл_Пишется_В_Лог()
    {
        var path = Path.Combine(_directory, "theme.json");
        var logs = Path.Combine(Path.GetTempPath(), "goengine-tests", Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        try
        {
            AppLog.Initialize(logs, new TestClock(new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.Zero)));

            _ = ThemeStore.Load(path);
            AppLog.Shutdown();

            var text = LogFile.Text(Path.Combine(logs, "goengine-20260929.log"));
            Assert.Contains("Оформление не прочитано", text, StringComparison.Ordinal);
            Assert.Contains("theme.json.corrupt", text, StringComparison.Ordinal);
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
    public void Отказ_Записи_Копии_Помечается_Как_Несохранённая()
    {
        var path = Path.Combine(_directory, "theme.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(path + ".corrupt");
        File.WriteAllText(path, "это не json");

        _ = ThemeStore.Load(path, recovery);

        var item = Assert.Single(recovery.Items);
        Assert.Equal("theme.json", item.FileName);
        Assert.False(item.BackupSaved);
    }

    [Fact]
    public void Неизвестное_Имя_Темы_Даёт_Системную()
    {
        var path = Path.Combine(_directory, "theme.json");
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, """{"theme":"Neon"}""");

        Assert.Equal(ThemeChoice.System, ThemeStore.Load(path));
    }

    [Theory]
    [InlineData("""{"theme":"   "}""")]
    [InlineData("""{"theme":"\t"}""")]
    public void Пробельное_Имя_Темы_Даёт_Системную(string json)
    {
        // Регрессия G6#4: пробельное имя — испорченные данные, а не повод ронять запуск.
        var path = Path.Combine(_directory, "theme.json");
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, json);

        Assert.Equal(ThemeChoice.System, ThemeStore.Load(path));
    }

    [Fact]
    public void Сохранение_По_Недопустимому_Пути_Возвращает_Отказ_С_Причиной()
    {
        // Регрессия G1#12 (сторона сервисов): отказ записи — Result с русской причиной, не исключение.
        var path = Path.Combine(_directory, "bad\0theme.json");
        Result saved = default;
        var exception = Record.Exception(() => saved = ThemeStore.Save(ThemeChoice.Dark, path));

        Assert.Null(exception);
        Assert.False(saved.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(saved.Error));
    }

    [Fact]
    public void Запись_Не_Оставляет_Временных_Файлов()
    {
        var path = Path.Combine(_directory, "theme.json");

        Assert.True(ThemeStore.Save(ThemeChoice.Dark, path).IsSuccess);
        Assert.Equal(["theme.json"], Directory.GetFiles(_directory).Select(static path => Path.GetFileName(path)!).ToArray());
    }

    [Fact]
    public void Все_Темы_Перечислены_В_Порядке_Показа()
    {
        Assert.Equal(
            [ThemeChoice.System, ThemeChoice.Light, ThemeChoice.Dark],
            ThemeChoice.All);
    }

    [Fact]
    public void Выбор_Темы_Переводится_В_Вариант_Платформы()
    {
        Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, global::GoEngine.App.App.ThemeVariantOf(ThemeChoice.Dark));
        Assert.Equal(Avalonia.Styling.ThemeVariant.Light, global::GoEngine.App.App.ThemeVariantOf(ThemeChoice.Light));
        Assert.Equal(Avalonia.Styling.ThemeVariant.Default, global::GoEngine.App.App.ThemeVariantOf(ThemeChoice.System));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

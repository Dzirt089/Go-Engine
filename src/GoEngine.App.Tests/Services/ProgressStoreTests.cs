using GoEngine.App.Services;
using GoEngine.App.Services.Logging;

namespace GoEngine.App.Tests;

/// <summary>Тесты хранения прогресса обучения.</summary>
/// <remarks>
/// Прогресс — свойство обучения, а не партии: у него свой файл рядом с настройками, и его порча
/// не должна мешать учиться — игрок теряет отметки, но приложение работает.
/// </remarks>
[Collection("Логирование")]
public sealed class ProgressStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-progress-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Без_Файла_Прогресс_Пуст()
    {
        var progress = ProgressStore.Load(Path.Combine(_directory, "нет-файла.json"));

        Assert.Empty(progress.Lessons);
        Assert.Empty(progress.Games);
        Assert.Equal(0, progress.CompletedLessons);
    }

    [Fact]
    public void Прогресс_Читается_После_Записи()
    {
        var path = Path.Combine(_directory, "progress.json");
        var progress = StudyProgress.Empty;

        progress.SaveLesson("go-03", 4, completed: false);
        progress.SaveGame("game-02", 57, completed: true);

        Assert.True(ProgressStore.Save(progress, path).IsSuccess);

        var loaded = ProgressStore.Load(path);

        Assert.Equal(4, loaded.ForLesson("go-03")?.Step);
        Assert.False(loaded.ForLesson("go-03")?.Completed);
        Assert.Equal(57, loaded.ForGame("game-02")?.Step);
        Assert.True(loaded.ForGame("game-02")?.Completed);
        Assert.Equal("go-03", loaded.LastLesson);
        Assert.Equal("game-02", loaded.LastGame);
        Assert.Equal(0, loaded.CompletedLessons);
        Assert.Equal(1, loaded.CompletedGames);
    }

    [Fact]
    public void Испорченный_Файл_Даёт_Пустой_Прогресс()
    {
        var path = Path.Combine(_directory, "progress.json");
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        var progress = ProgressStore.Load(path);

        Assert.Empty(progress.Lessons);
        Assert.Null(progress.ForLesson("go-01"));
    }

    [Fact]
    public void Испорченный_Файл_Сохраняется_Резервной_Копией()
    {
        // Регрессия G1#12: порча не должна молча обнулять прогресс навсегда — оригинал остаётся рядом.
        var path = Path.Combine(_directory, "progress.json");
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        _ = ProgressStore.Load(path);

        var backup = path + ".corrupt";
        Assert.True(File.Exists(backup));
        Assert.Equal("это не json", File.ReadAllText(backup));
    }

    [Fact]
    public void Испорченный_Файл_Сообщает_О_Восстановлении()
    {
        var path = Path.Combine(_directory, "progress.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        _ = ProgressStore.Load(path, recovery);

        var item = Assert.Single(recovery.Items);
        Assert.Equal("progress.json", item.FileName);
        Assert.True(item.BackupSaved);
    }

    [Fact]
    public void Без_Файла_Уведомления_Нет()
    {
        var recovery = new DataRecoveryNotice();

        _ = ProgressStore.Load(Path.Combine(_directory, "нет-файла.json"), recovery);

        Assert.Empty(recovery.Items);
    }

    [Fact]
    public void Испорченный_Файл_Пишется_В_Лог()
    {
        var path = Path.Combine(_directory, "progress.json");
        var logs = Path.Combine(Path.GetTempPath(), "goengine-tests", Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(_directory);
        File.WriteAllText(path, "это не json");

        try
        {
            AppLog.Initialize(logs, new TestClock(new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.Zero)));

            _ = ProgressStore.Load(path);
            AppLog.Shutdown();

            var text = LogFile.Text(Path.Combine(logs, "goengine-20260929.log"));
            Assert.Contains("Прогресс обучения не прочитан", text, StringComparison.Ordinal);
            Assert.Contains("progress.json.corrupt", text, StringComparison.Ordinal);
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
        var path = Path.Combine(_directory, "progress.json");
        var recovery = new DataRecoveryNotice();
        _ = Directory.CreateDirectory(path + ".corrupt");
        File.WriteAllText(path, "это не json");

        _ = ProgressStore.Load(path, recovery);

        var item = Assert.Single(recovery.Items);
        Assert.Equal("progress.json", item.FileName);
        Assert.False(item.BackupSaved);
    }

    [Fact]
    public void Пустой_Текст_Даёт_Пустой_Прогресс()
    {
        Assert.Empty(StudyProgress.Parse(null).Games);
        Assert.Empty(StudyProgress.Parse(string.Empty).Lessons);
    }

    [Fact]
    public void Явный_Null_Словарей_Даёт_Пустые_Словари()
    {
        // Регрессия G6#5: JSON с null вместо словаря не должен давать NullReferenceException.
        var progress = StudyProgress.Parse("""{"lessons":null,"games":null}""");

        Assert.Empty(progress.Lessons);
        Assert.Empty(progress.Games);
        Assert.Equal(0, progress.CompletedLessons);
        Assert.Equal(0, progress.CompletedGames);
        Assert.Null(progress.ForLesson("go-01"));
        Assert.Null(progress.ForGame("game-01"));
    }

    [Fact]
    public void Null_Записи_Внутри_Словаря_Игнорируются()
    {
        // Регрессия G6#5: null вместо записи прогресса не должен ронять подсчёт и поиск.
        var progress = StudyProgress.Parse("""{"lessons":{"go-01":null},"games":{"game-01":null}}""");

        Assert.Equal(0, progress.CompletedLessons);
        Assert.Equal(0, progress.CompletedGames);
        Assert.Null(progress.ForLesson("go-01"));
        Assert.Null(progress.ForGame("game-01"));
    }

    [Fact]
    public void Сохранение_По_Недопустимому_Пути_Возвращает_Отказ_С_Причиной()
    {
        // Регрессия G1#12 (сторона сервисов): отказ записи — Result с русской причиной, не исключение.
        var path = Path.Combine(_directory, "bad\0progress.json");
        var progress = StudyProgress.Empty;
        GoEngine.Core.Result saved = default;
        var exception = Record.Exception(() => saved = ProgressStore.Save(progress, path));

        Assert.Null(exception);
        Assert.False(saved.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(saved.Error));
    }

    [Fact]
    public void Запись_Не_Оставляет_Временных_Файлов()
    {
        var path = Path.Combine(_directory, "progress.json");
        var progress = StudyProgress.Empty;
        progress.SaveLesson("go-01", 2, completed: false);

        Assert.True(ProgressStore.Save(progress, path).IsSuccess);
        Assert.Equal(["progress.json"], Directory.GetFiles(_directory).Select(static path => Path.GetFileName(path)!).ToArray());
    }

    [Fact]
    public void Свой_Каталог_Данных_Важнее_Профиля()
    {
        // Переносимая установка и живые проверки задают каталог данных переменной окружения:
        // иначе песочница запрещает запись в профиль, и сохранение проверить нельзя.
        var portable = Path.Combine(Path.GetTempPath(), "goengine-portable");
        var profile = Path.Combine(Path.GetTempPath(), "goengine-profile");
        var roaming = Path.Combine(profile, "AppData", "Roaming");

        var root = AppDataPaths.RootOf(portable, profile, roaming, isWindows: true, isMacOs: false);

        Assert.Equal(portable, root);

        var byProfile = AppDataPaths.RootOf(null, profile, roaming, true, false);

        Assert.Equal(Path.Combine(roaming, AppDataPaths.FolderName), byProfile);
    }

    [Fact]
    public void Незнакомый_Идентификатор_Не_Находится()
    {
        Assert.Null(StudyProgress.Empty.ForLesson("нет-такого"));
        Assert.Null(StudyProgress.Empty.ForGame("нет-такой"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

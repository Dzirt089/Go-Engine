namespace GoEngine.App.Tests;

using GoEngine.App.Services;

/// <summary>Тесты атомарной записи файлов: замена целиком и уборка временных файлов.</summary>
public sealed class AtomicFileTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-atomic-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Запись_Заменяет_Содержимое_И_Не_Оставляет_Временных_Файлов()
    {
        var path = Path.Combine(_directory, "data.json");
        _ = Directory.CreateDirectory(_directory);

        AtomicFile.WriteAllText(path, "первое");
        AtomicFile.WriteAllText(path, "второе");

        Assert.Equal("второе", File.ReadAllText(path));
        Assert.Equal(["data.json"], Directory.GetFiles(_directory).Select(static file => Path.GetFileName(file)!).ToArray());
    }

    [Fact]
    public void Ошибка_Замены_Не_Оставляет_Временных_Файлов()
    {
        var target = Path.Combine(_directory, "цель");
        _ = Directory.CreateDirectory(target);

        var exception = Record.Exception(() => AtomicFile.WriteAllText(target, "данные"));

        Assert.NotNull(exception);
        Assert.True(Directory.Exists(target));
        Assert.Empty(Directory.GetFiles(_directory));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

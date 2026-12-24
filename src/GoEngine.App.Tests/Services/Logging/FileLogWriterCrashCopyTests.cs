using GoEngine.App.Services.Logging;

namespace GoEngine.App.Tests;

/// <summary>Тесты копии лога при сбое через полночь.</summary>
/// <remarks>
/// Регрессия аудита W3: копия брала только части за дату момента сбоя, и строки предыдущего дня,
/// накопленные в той же сессии, терялись. Копия обязана содержать части за дату открытого файла
/// (сессии) и за дату сбоя, без дублей и в хронологическом порядке.
/// </remarks>
public sealed class FileLogWriterCrashCopyTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "goengine-crash-copy-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Копия_После_Полуночи_Без_Записи_Новых_Суток_Сохраняет_Прошлый_День()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 9, 29, 23, 55, 0, TimeSpan.Zero));
        using var writer = new FileLogWriter(_directory, clock);

        writer.Write("до полуночи");
        clock.Now = new DateTimeOffset(2026, 9, 30, 0, 5, 0, TimeSpan.Zero);

        var copy = writer.CopyForCrash(clock.Now);

        Assert.NotNull(copy);
        Assert.Equal(["до полуночи"], LogFile.Lines(copy!));
    }

    [Fact]
    public void Копия_После_Записи_Новых_Суток_Содержит_Оба_Дня_По_Порядку()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 9, 29, 23, 55, 0, TimeSpan.Zero));
        using var writer = new FileLogWriter(_directory, clock);

        writer.Write("день первый");
        clock.Now = new DateTimeOffset(2026, 9, 30, 0, 5, 0, TimeSpan.Zero);
        writer.Write("день второй");

        var copy = writer.CopyForCrash(clock.Now);

        Assert.NotNull(copy);
        Assert.Equal(["день первый", "день второй"], LogFile.Lines(copy!));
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

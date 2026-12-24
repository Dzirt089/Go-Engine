using System.Net;
using System.Security.Cryptography;
using System.Text;
using GoEngine.App.Services.Updates;

namespace GoEngine.App.Tests;

/// <summary>Тесты загрузки обновления: размер и SHA-256 проверяются до установки.</summary>
public sealed class UpdateDownloaderTests
{
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("содержимое обновления");

    [Fact]
    public async Task Загрузка_Сохраняет_Проверенный_Файл()
    {
        var directory = NewDirectory();

        try
        {
            var asset = Asset(Payload);
            var result = await Downloader(Payload, HttpStatusCode.OK).DownloadAsync(asset, directory);

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(Payload, await File.ReadAllBytesAsync(result.Value!));
            Assert.False(File.Exists(result.Value + ".part"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Отказывает_При_Несовпадении_Хеша_И_Удаляет_Файл()
    {
        var directory = NewDirectory();

        try
        {
            var asset = Asset(Payload) with { Sha256 = new string('A', 64) };
            var result = await Downloader(Payload, HttpStatusCode.OK).DownloadAsync(asset, directory);

            Assert.False(result.IsSuccess);
            Assert.Contains("SHA-256", result.Error, StringComparison.Ordinal);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Отказывает_При_Несовпадении_Размера()
    {
        var directory = NewDirectory();

        try
        {
            var asset = Asset(Payload) with { Size = Payload.Length + 1 };
            var result = await Downloader(Payload, HttpStatusCode.OK).DownloadAsync(asset, directory);

            Assert.False(result.IsSuccess);
            Assert.Contains("Размер", result.Error, StringComparison.Ordinal);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Сообщает_Код_Ответа()
    {
        var directory = NewDirectory();

        try
        {
            var result = await Downloader(Payload, HttpStatusCode.Forbidden).DownloadAsync(Asset(Payload), directory);

            Assert.False(result.IsSuccess);
            Assert.Contains("403", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Создаёт_Каталог()
    {
        var root = NewDirectory();
        var directory = Path.Combine(root, "вложенный");

        try
        {
            var result = await Downloader(Payload, HttpStatusCode.OK).DownloadAsync(Asset(Payload), directory);

            Assert.True(result.IsSuccess, result.Error);
            Assert.True(File.Exists(result.Value));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Сообщает_Ход_По_Байтам()
    {
        var directory = NewDirectory();
        var reports = new List<DownloadProgress>();

        try
        {
            var asset = Asset(Payload);
            var result = await Downloader(Payload, HttpStatusCode.OK)
                .DownloadAsync(asset, directory, new CollectingProgress(reports));

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(Payload.Length, reports[^1].Received);
            Assert.Equal(100, reports[^1].Percent);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Начинает_Отчёт_С_Нуля()
    {
        var directory = NewDirectory();
        var reports = new List<DownloadProgress>();

        try
        {
            // Нулевой отчёт нужен полосе хода: без него она появляется только после первой порции.
            await Downloader(Payload, HttpStatusCode.OK)
                .DownloadAsync(Asset(Payload), directory, new CollectingProgress(reports));

            Assert.Equal(0, reports[0].Received);
            Assert.Equal(Payload.Length, reports[0].Total);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Прерывается_По_Отмене()
    {
        var directory = NewDirectory();

        try
        {
            // Отменённый признак — ожидаемый исход: загрузка возвращает причину, а не исключение.
            var result = await Downloader(Payload, HttpStatusCode.OK)
                .DownloadAsync(Asset(Payload), directory, new CancellationToken(canceled: true));

            Assert.False(result.IsSuccess);
            Assert.Contains("прервана", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("..\\..\\evil.exe")]
    [InlineData("sub/evil.exe")]
    [InlineData("..")]
    public async Task Загрузка_Отказывает_При_Враждебном_Имени_Файла(string name)
    {
        var root = NewDirectory();
        var directory = Path.Combine(root, "work", "downloads");

        try
        {
            var result = await Downloader(Payload, HttpStatusCode.OK)
                .DownloadAsync(Asset(Payload) with { Name = name }, directory);

            Assert.False(result.IsSuccess);
            Assert.Contains("имя", result.Error, StringComparison.Ordinal);
            Assert.Empty(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Отказывает_При_Абсолютном_Пути_Имени()
    {
        var root = NewDirectory();
        var directory = Path.Combine(root, "downloads");
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(outside);
        var hostile = Path.Combine(outside, "evil.exe");

        try
        {
            var result = await Downloader(Payload, HttpStatusCode.OK)
                .DownloadAsync(Asset(Payload) with { Name = hostile }, directory);

            Assert.False(result.IsSuccess);
            Assert.False(File.Exists(hostile));
            Assert.Empty(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("http://github.com/Dzirt089/Go-Engine/releases/download/v0.2.15/update.bin")]
    [InlineData("file:///C:/evil.exe")]
    [InlineData("мусор")]
    [InlineData("https://updates.invalid/update.bin")]
    [InlineData("https://github.com/Other/Repo/releases/download/v0.2.15/update.bin")]
    public async Task Загрузка_Отказывает_При_Недопустимом_Адресе(string url)
    {
        var root = NewDirectory();
        var directory = Path.Combine(root, "downloads");

        try
        {
            var result = await Downloader(Payload, HttpStatusCode.OK)
                .DownloadAsync(Asset(Payload) with { Url = url }, directory);

            Assert.False(result.IsSuccess);
            Assert.Contains("адрес", result.Error, StringComparison.Ordinal);
            Assert.Empty(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Отказывает_Без_Размера()
    {
        // Регрессия G2#12: без размера файл копировался бы до конца потока без предела.
        var directory = NewDirectory();

        try
        {
            var result = await Downloader(Payload, HttpStatusCode.OK)
                .DownloadAsync(Asset(Payload) with { Size = 0 }, directory);

            Assert.False(result.IsSuccess);
            Assert.Contains("Размер", result.Error, StringComparison.Ordinal);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Отказывает_При_Слишком_Большом_Размере()
    {
        var directory = NewDirectory();

        try
        {
            var result = await Downloader(Payload, HttpStatusCode.OK)
                .DownloadAsync(Asset(Payload) with { Size = 400L * 1024 * 1024 }, directory);

            Assert.False(result.IsSuccess);
            Assert.Contains("больш", result.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Отказывает_При_Недопустимой_Контрольной_Сумме()
    {
        // Регрессия G2#12: формат SHA-256 проверяется до обращения к сети.
        var directory = NewDirectory();
        var noNetwork = new HttpClient(new StubHttpHandler(_ => throw new HttpRequestException("сеть не должна вызываться")));

        try
        {
            var result = await new UpdateDownloader(noNetwork)
                .DownloadAsync(Asset(Payload) with { Sha256 = "AA11" }, directory);

            Assert.False(result.IsSuccess);
            Assert.Contains("контрольн", result.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Загрузка_Отказывает_Если_Сервер_Прислал_Больше_Заявленного()
    {
        // Регрессия G2#12: поток ответа обрывается при превышении заявленного размера.
        var directory = NewDirectory();

        try
        {
            var result = await Downloader(Payload, HttpStatusCode.OK)
                .DownloadAsync(Asset(Payload) with { Size = Payload.Length - 1 }, directory);

            Assert.False(result.IsSuccess);
            Assert.Contains("превыс", result.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string NewDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "goengine-update-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        return directory;
    }

    private static UpdateAsset Asset(byte[] payload) => new(
        "update.bin",
        "https://github.com/Dzirt089/Go-Engine/releases/download/v0.2.15/update.bin",
        payload.Length,
        Convert.ToHexString(SHA256.HashData(payload)));

    private static UpdateDownloader Downloader(byte[] payload, HttpStatusCode status) =>
        new(new HttpClient(StubHttpHandler.Bytes(payload, status)));
}

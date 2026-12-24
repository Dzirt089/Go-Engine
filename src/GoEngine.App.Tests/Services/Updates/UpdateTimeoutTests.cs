using System.Net;
using System.Security.Cryptography;
using System.Text;
using GoEngine.App.Services.Logging;
using GoEngine.App.Services.Updates;
using GoEngine.App.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.App.Tests;

/// <summary>Тесты ограничения времени операций обновления и тихой проверки.</summary>
/// <remarks>
/// Регрессия аудита W3: после <c>ResponseHeadersRead</c> таймаут <see cref="HttpClient"/>
/// не покрывает чтение тела, а тихая проверка при непредвиденном сбое показывала баннер ошибки.
/// Часы подменяются <see cref="FakeTimeProvider"/>: тест не ждёт реальные 30 секунд.
/// </remarks>
public sealed class UpdateTimeoutTests
{
    private static readonly Uri ManifestUrl = new("https://github.com/Dzirt089/Go-Engine/releases/download/latest/update.json");

    [Fact]
    public async Task Проверка_Таймаут_Чтения_Тела_Сообщает_Вовремя()
    {
        var time = new FakeTimeProvider();
        var content = new StallingHttpContent();
        var http = new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = content,
        }));
        var checker = new UpdateChecker(http, ManifestUrl, new AppVersion(0, 2, 9), localBuild: false, timeProvider: time);

        var check = checker.CheckAsync();
        await content.Stream.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        time.Advance(TimeSpan.FromSeconds(31));

        var result = await check.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(result.IsSuccess);
        Assert.Contains("вовремя", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Проверка_Отмена_Пользователя_Отличается_От_Таймаута()
    {
        var http = new HttpClient(StubHttpHandler.Text("{}"));
        var checker = new UpdateChecker(http, ManifestUrl, new AppVersion(0, 2, 9), localBuild: false);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = await checker.CheckAsync(cancellation.Token);

        Assert.False(result.IsSuccess);
        Assert.Contains("отмен", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Загрузка_Таймаут_Чтения_Тела_Сообщает_Вовремя()
    {
        var time = new FakeTimeProvider();
        var directory = Path.Combine(Path.GetTempPath(), "goengine-download-timeout-" + Guid.NewGuid().ToString("N"));
        var content = new StallingHttpContent();
        var http = new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = content,
        }));
        var downloader = new UpdateDownloader(http, time);
        var asset = new UpdateAsset("update.bin", "https://github.com/Dzirt089/Go-Engine/releases/download/v0.2.15/update.bin", 64, new string('A', 64));

        try
        {
            var download = downloader.DownloadAsync(asset, directory);
            await content.Stream.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            time.Advance(TimeSpan.FromSeconds(31));

            var result = await download.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(result.IsSuccess);
            Assert.Contains("вовремя", result.Error, StringComparison.Ordinal);
            Assert.Empty(Directory.GetFiles(directory));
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
    public async Task Загрузка_Медленная_С_Прогрессом_Не_Прерывается_По_Времени()
    {
        // Регрессия аудита W6: прежний общий таймаут 30 секунд на всю загрузку обрывал
        // 139-мегабайтный APK на канале медленнее 4,64 МБ/с. Пока порции идут, простой не наступает.
        var time = new FakeTimeProvider();
        var directory = Path.Combine(Path.GetTempPath(), "goengine-download-slow-" + Guid.NewGuid().ToString("N"));
        var payload = Enumerable.Range(0, 64).Select(static value => (byte)value).ToArray();
        var content = new PacedHttpContent(payload, chunkSize: 32);
        var http = new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = content,
        }));
        var downloader = new UpdateDownloader(http, time);
        var asset = Asset(payload);

        try
        {
            var download = downloader.DownloadAsync(asset, directory);

            for (var index = 0; index < 2; index++)
            {
                await content.Stream.ReadStarted.WaitAsync(TimeSpan.FromSeconds(5));
                time.Advance(TimeSpan.FromSeconds(20));
                content.Stream.Proceed.Release();
            }

            var result = await download.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(payload, await File.ReadAllBytesAsync(result.Value!));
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
    public async Task Загрузка_Зависшая_После_Прогресса_Отказывает_По_Простою()
    {
        var time = new FakeTimeProvider();
        var directory = Path.Combine(Path.GetTempPath(), "goengine-download-stall-" + Guid.NewGuid().ToString("N"));
        var payload = Enumerable.Range(0, 64).Select(static value => (byte)value).ToArray();
        var content = new PacedHttpContent(payload, chunkSize: 32);
        var http = new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = content,
        }));
        var downloader = new UpdateDownloader(http, time);
        var asset = Asset(payload);

        try
        {
            var download = downloader.DownloadAsync(asset, directory);
            await content.Stream.ReadStarted.WaitAsync(TimeSpan.FromSeconds(5));
            time.Advance(TimeSpan.FromSeconds(20));
            content.Stream.Proceed.Release();

            await content.Stream.ReadStarted.WaitAsync(TimeSpan.FromSeconds(5));
            time.Advance(TimeSpan.FromSeconds(31));

            var result = await download.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(result.IsSuccess);
            Assert.Contains("вовремя", result.Error, StringComparison.Ordinal);
            Assert.Empty(Directory.GetFiles(directory));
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
    public async Task Загрузка_Заголовки_Не_Пришли_Вовремя_Отказ()
    {
        var time = new FakeTimeProvider();
        var directory = Path.Combine(Path.GetTempPath(), "goengine-download-headers-" + Guid.NewGuid().ToString("N"));
        var handler = new HangingHandler();
        var http = new HttpClient(handler);
        var downloader = new UpdateDownloader(http, time);
        var asset = new UpdateAsset(
            "update.bin",
            "https://github.com/Dzirt089/Go-Engine/releases/download/v0.2.15/update.bin",
            64,
            new string('A', 64));

        try
        {
            var download = downloader.DownloadAsync(asset, directory);
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            time.Advance(TimeSpan.FromSeconds(31));

            var result = await download.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(result.IsSuccess);
            Assert.Contains("вовремя", result.Error, StringComparison.Ordinal);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static UpdateAsset Asset(byte[] payload) => new(
        "update.bin",
        "https://github.com/Dzirt089/Go-Engine/releases/download/v0.2.15/update.bin",
        payload.Length,
        Convert.ToHexString(SHA256.HashData(payload)));

    [Fact]
    public async Task Загрузка_Отмена_Пользователя_Остаётся_Прерванной()
    {
        var directory = Path.Combine(Path.GetTempPath(), "goengine-download-cancel-" + Guid.NewGuid().ToString("N"));
        var downloader = new UpdateDownloader(new HttpClient(StubHttpHandler.Bytes(new byte[64])));
        var asset = new UpdateAsset("update.bin", "https://github.com/Dzirt089/Go-Engine/releases/download/v0.2.15/update.bin", 64, new string('A', 64));

        try
        {
            var result = await downloader.DownloadAsync(asset, directory, new CancellationToken(canceled: true));

            Assert.False(result.IsSuccess);
            Assert.Contains("прервана", result.Error, StringComparison.Ordinal);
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
    public async Task Тихая_Проверка_При_Непредвиденном_Сбое_Не_Показывает_Баннер()
    {
        var handler = new ThrowingHandler();
        var directory = Path.Combine(Path.GetTempPath(), "goengine-update-silent-" + Guid.NewGuid().ToString("N"));
        var service = new UpdateService(
            new UpdateChecker(new HttpClient(handler), ManifestUrl, new AppVersion(0, 1, 0), localBuild: false),
            new UpdateDownloader(new HttpClient(handler)),
            new StubInstaller(),
            directory);
        var model = new UpdateViewModel(service);

        var result = await model.CheckAsync(silent: true);

        Assert.False(result.IsSuccess);
        Assert.Equal(UpdateStage.Idle, model.Stage);
        Assert.False(model.IsBannerVisible);
        Assert.DoesNotContain("Не удалось", model.Headline, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Явная_Проверка_При_Непредвиденном_Сбое_Показывает_Отказ()
    {
        var handler = new ThrowingHandler();
        var directory = Path.Combine(Path.GetTempPath(), "goengine-update-loud-" + Guid.NewGuid().ToString("N"));
        var service = new UpdateService(
            new UpdateChecker(new HttpClient(handler), ManifestUrl, new AppVersion(0, 1, 0), localBuild: false),
            new UpdateDownloader(new HttpClient(handler)),
            new StubInstaller(),
            directory);
        var model = new UpdateViewModel(service);

        var result = await model.CheckAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(UpdateStage.Failed, model.Stage);
        Assert.StartsWith("Не удалось: ", model.Headline, StringComparison.Ordinal);
    }

    /// <summary>Тело ответа, поток которого ждёт отмены: так проверяется таймаут чтения тела.</summary>
    private sealed class StallingHttpContent : HttpContent
    {
        /// <summary>Поток чтения тела.</summary>
        public StallingStream Stream { get; } = new();

        /// <inheritdoc />
        protected override Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken) =>
            Task.FromResult<Stream>(Stream);

        /// <inheritdoc />
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            throw new NotSupportedException("Тело отдаётся только потоком чтения.");

        /// <inheritdoc />
        protected override bool TryComputeLength(out long length)
        {
            length = 64;

            return true;
        }
    }

    /// <summary>Поток ответа, который не отдаёт байты до отмены токена.</summary>
    private sealed class StallingStream : Stream
    {
        /// <summary>Чтение потока началось.</summary>
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            _ = Started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);

            return 0;
        }

        /// <inheritdoc />
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Тело ответа, отдающее байты порциями по команде теста.</summary>
    private sealed class PacedHttpContent : HttpContent
    {
        /// <summary>Создаёт тело с заданным размером порции.</summary>
        /// <param name="payload">Содержимое ответа.</param>
        /// <param name="chunkSize">Размер одной порции.</param>
        public PacedHttpContent(byte[] payload, int chunkSize)
        {
            Stream = new PacedStream(payload, chunkSize);
        }

        /// <summary>Поток чтения тела.</summary>
        public PacedStream Stream { get; }

        /// <inheritdoc />
        protected override Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken) =>
            Task.FromResult<Stream>(Stream);

        /// <inheritdoc />
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            throw new NotSupportedException("Тело отдаётся только потоком чтения.");

        /// <inheritdoc />
        protected override bool TryComputeLength(out long length)
        {
            length = Stream.Length;

            return true;
        }
    }

    /// <summary>Поток, который отдаёт каждую порцию после явного разрешения теста.</summary>
    private sealed class PacedStream : Stream
    {
        private readonly byte[] _payload;
        private readonly int _chunkSize;
        private int _offset;

        /// <summary>Создаёт размеренный поток.</summary>
        /// <param name="payload">Содержимое.</param>
        /// <param name="chunkSize">Размер порции.</param>
        public PacedStream(byte[] payload, int chunkSize)
        {
            _payload = payload;
            _chunkSize = chunkSize;
        }

        /// <summary>Очередное чтение потока началось.</summary>
        public SemaphoreSlim ReadStarted { get; } = new(0);

        /// <summary>Разрешение выдать очередную порцию.</summary>
        public SemaphoreSlim Proceed { get; } = new(0);

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => _payload.Length;

        /// <inheritdoc />
        public override long Position
        {
            get => _offset;
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_offset >= _payload.Length)
            {
                return 0;
            }

            ReadStarted.Release();
            await Proceed.WaitAsync(cancellationToken).ConfigureAwait(false);
            var count = Math.Min(_chunkSize, _payload.Length - _offset);
            _payload.AsMemory(_offset, count).CopyTo(buffer);
            _offset += count;

            return count;
        }

        /// <inheritdoc />
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Обработчик, не отдающий заголовки ответа до отмены запроса.</summary>
    private sealed class HangingHandler : HttpMessageHandler
    {
        /// <summary>Запрос начался.</summary>
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _ = Started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);

            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    /// <summary>Обработчик, роняющий проверку непредвиденным исключением.</summary>
    private sealed class ThrowingHandler : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("непредвиденный сбой проверки");
    }

    /// <summary>Минимальный установщик: проверке обновлений установка не нужна.</summary>
    private sealed class StubInstaller : IUpdateInstaller
    {
        /// <inheritdoc />
        public string PlatformKey => "win-x64";

        /// <inheritdoc />
        public GoEngine.Core.Result<string> Install(string filePath) =>
            GoEngine.Core.Result<string>.Ok("Установлено.");

        /// <inheritdoc />
        public GoEngine.Core.Result<string> OpenDownloadPage(Uri url) =>
            GoEngine.Core.Result<string>.Ok("Открыто.");
    }
}

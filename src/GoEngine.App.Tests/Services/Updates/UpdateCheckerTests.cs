using System.Net;
using GoEngine.App.Services.Updates;

namespace GoEngine.App.Tests;

/// <summary>Тесты проверки обновления: сеть и битый манифест — ожидаемые исходы, а не падения.</summary>
public sealed class UpdateCheckerTests
{
    private static readonly string Newer = $$"""
        { "version": "0.2.15", "tag": "v0.2.15", "assets": { "win-x64": { "name": "update.bin", "url": "https://github.com/Dzirt089/Go-Engine/releases/download/v0.2.15/update.bin", "size": 1024, "sha256": "{{new string('A', 64)}}" } } }
        """;

    [Fact]
    public async Task Проверка_Находит_Новую_Версию()
    {
        var checker = Create(Newer, new AppVersion(0, 2, 9));

        var result = await checker.CheckAsync();

        Assert.True(result.IsSuccess, result.Error);
        Assert.True(result.Value.IsAvailable);
        Assert.Equal(UpdateStatus.Available, result.Value.Status);
        Assert.Equal(new AppVersion(0, 2, 15), result.Value.Version);
    }

    [Fact]
    public async Task Проверка_Считает_Свою_Версию_Свежей()
    {
        var checker = Create(Newer, new AppVersion(0, 2, 15));

        var result = await checker.CheckAsync();

        Assert.True(result.IsSuccess, result.Error);
        Assert.False(result.Value.IsAvailable);
        Assert.Equal(UpdateStatus.UpToDate, result.Value.Status);
    }

    [Fact]
    public async Task Проверка_Предлагает_Обновление_Локальной_Сборке_Без_Версии()
    {
        var checker = Create(Newer, AppVersion.Unknown);

        var result = await checker.CheckAsync();

        Assert.True(result.IsSuccess, result.Error);
        Assert.True(result.Value.IsAvailable);
    }

    [Fact]
    public async Task Проверка_Сообщает_Код_Ответа()
    {
        var checker = Create(null, new AppVersion(0, 2, 9), HttpStatusCode.NotFound);

        var result = await checker.CheckAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("404", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Проверка_Переживает_Отсутствие_Сети()
    {
        var http = new HttpClient(new StubHttpHandler(_ => throw new HttpRequestException("сеть недоступна")));
        var checker = new UpdateChecker(http, new Uri("https://github.com/Dzirt089/Go-Engine/releases/download/latest/update.json"), new AppVersion(0, 2, 9));

        var result = await checker.CheckAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("Нет связи", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Проверка_Переживает_Таймаут()
    {
        var http = new HttpClient(new StubHttpHandler(_ => throw new TaskCanceledException("время вышло")));
        var checker = new UpdateChecker(http, new Uri("https://github.com/Dzirt089/Go-Engine/releases/download/latest/update.json"), new AppVersion(0, 2, 9));

        var result = await checker.CheckAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("вовремя", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Проверка_Отказывает_На_Битом_Манифесте()
    {
        var checker = Create("не json", new AppVersion(0, 2, 9));

        var result = await checker.CheckAsync();

        Assert.False(result.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public async Task Проверка_Отказывает_На_Слишком_Большом_Манифесте()
    {
        // Регрессия G2#12: тело ответа с манифестом читается с пределом размера.
        var checker = Create(new string('a', 70_000), new AppVersion(0, 2, 9));

        var result = await checker.CheckAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("больш", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Проверка_Отказывает_По_Длине_Без_Чтения_Тела()
    {
        // Регрессия F6: размер из Content-Length проверяется до чтения тела; иначе HttpClient
        // успевает буферизовать ответ целиком ещё до проверок статуса, адреса и размера.
        var content = new TrackedHttpContent(new byte[16], contentLength: 70_000);
        var checker = CreateWithContent(content);

        var result = await checker.CheckAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("больш", result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, content.ReadCount);
        Assert.True(content.Disposed);
    }

    [Fact]
    public async Task Проверка_Отказывает_На_Чужом_Конечном_Адресе_Без_Чтения_Тела()
    {
        // Регрессия F6: конечный адрес после перенаправления проверяется до чтения тела.
        var content = new TrackedHttpContent(new byte[16]);
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = content,
            RequestMessage = new HttpRequestMessage(
                HttpMethod.Get,
                new Uri("https://evil.example/update.json")),
        };
        var http = new HttpClient(new StubHttpHandler(_ => response));
        var checker = new UpdateChecker(
            http,
            new Uri("https://github.com/Dzirt089/Go-Engine/releases/download/latest/update.json"),
            new AppVersion(0, 2, 9));

        var result = await checker.CheckAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("недопустим", result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, content.ReadCount);
    }

    [Fact]
    public async Task Проверка_Отказывает_На_Слишком_Большом_Теле_Без_Длины()
    {
        // Потоковый предел 64 КБ работает и без Content-Length (chunked): тело читается частями.
        var content = new TrackedHttpContent(new byte[70_000]);
        var checker = CreateWithContent(content);

        var result = await checker.CheckAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("больш", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Адрес_Манифеста_Постоянный()
    {
        Assert.Equal(
            "https://github.com/Dzirt089/Go-Engine/releases/download/latest/update.json",
            UpdateChecker.DefaultManifestUrl.ToString());
    }

    [Fact]
    public async Task Проверка_Объясняет_Локальную_Сборку()
    {
        // Локальная сборка получает заводской номер 1.0.0: он «новее» любого выпуска, поэтому
        // сравнение бессмысленно, и приложение обязано сказать это словами, а не молчать.
        var checker = Create(Newer, AppVersion.Current, localBuild: true);

        var result = await checker.CheckAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("локальная сборка", result.Error, StringComparison.Ordinal);
        Assert.True(checker.IsLocalBuild);
    }

    private static UpdateChecker Create(
        string? body,
        AppVersion current,
        HttpStatusCode status = HttpStatusCode.OK,
        bool? localBuild = null)
    {
        var http = new HttpClient(StubHttpHandler.Text(body ?? string.Empty, status));

        return new UpdateChecker(http, new Uri("https://github.com/Dzirt089/Go-Engine/releases/download/latest/update.json"), current, localBuild);
    }

    private static UpdateChecker CreateWithContent(HttpContent content)
    {
        var http = new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = content,
        }));

        return new UpdateChecker(
            http,
            new Uri("https://github.com/Dzirt089/Go-Engine/releases/download/latest/update.json"),
            new AppVersion(0, 2, 9));
    }

    /// <summary>Тело ответа, считающее чтение и поддерживающее заданную длину или chunked-режим.</summary>
    private sealed class TrackedHttpContent : HttpContent
    {
        private readonly byte[] _payload;
        private int _readCount;

        /// <summary>Создаёт тело с заданным содержимым и необязательным заголовком длины.</summary>
        /// <param name="payload">Байты тела.</param>
        /// <param name="contentLength">Заявленная длина; <c>null</c> — заголовка нет (chunked).</param>
        public TrackedHttpContent(byte[] payload, long? contentLength = null)
        {
            ArgumentNullException.ThrowIfNull(payload);

            _payload = payload;

            if (contentLength is { } length)
            {
                Headers.ContentLength = length;
            }
        }

        /// <summary>Сколько раз тело пытались прочитать или буферизовать.</summary>
        public int ReadCount => Volatile.Read(ref _readCount);

        /// <summary>Освобождено ли тело вместе с ответом.</summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc />
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            Interlocked.Increment(ref _readCount);

            return stream.WriteAsync(_payload.AsMemory()).AsTask();
        }

        /// <inheritdoc />
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _readCount);

            return stream.WriteAsync(_payload.AsMemory(), cancellationToken).AsTask();
        }

        /// <inheritdoc />
        protected override Task<Stream> CreateContentReadStreamAsync()
        {
            Interlocked.Increment(ref _readCount);

            return Task.FromResult<Stream>(new MemoryStream(_payload, writable: false));
        }

        /// <summary>Не сообщает длину: так проверяется потоковый предел без Content-Length.</summary>
        /// <param name="length">Не используется.</param>
        /// <returns>Всегда <c>false</c>.</returns>
        protected override bool TryComputeLength(out long length)
        {
            length = 0;

            return false;
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Disposed = true;
            }

            base.Dispose(disposing);
        }
    }
}

using System.Text;
using GoEngine.App.Services.Logging;
using GoEngine.Core;

namespace GoEngine.App.Services.Updates;

/// <summary>Проверка обновления: читает манифест и сравнивает версии.</summary>
/// <remarks>
/// Отсутствие сети, таймаут и битый манифест — ожидаемые исходы (<see cref="Result{T}"/>),
/// а не исключения: игрок без интернета не должен видеть падение.
/// </remarks>
public sealed class UpdateChecker
{
    /// <summary>Предельное время всей операции: заголовки ответа и чтение тела.</summary>
    /// <remarks>
    /// Таймаут <see cref="HttpClient"/> после <c>ResponseHeadersRead</c> заканчивается на заголовках,
    /// поэтому чтение тела ограничивается своим связанным токеном на всю проверку.
    /// </remarks>
    public static TimeSpan OperationTimeout { get; } = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;
    private readonly AppVersion _current;
    private readonly bool _localBuild;
    private readonly TimeProvider _time;

    /// <summary>Создаёт проверку обновлений.</summary>
    /// <param name="http">Клиент HTTP; время ожидания задаёт вызывающий.</param>
    /// <param name="manifestUrl">Адрес манифеста.</param>
    /// <param name="current">Текущая версия; <c>null</c> — версия запущенной сборки.</param>
    /// <param name="localBuild">
    /// Сборка без номера версии; <c>null</c> — определить по версии запущенной сборки.
    /// </param>
    /// <param name="timeProvider">Часы для ограничения времени операции; <c>null</c> — системные.</param>
    /// <remarks>
    /// Локальная сборка получает заводской номер <c>1.0.0</c>, и сравнивать его с выпусками
    /// бессмысленно: она всегда «новее» любого выпуска. Поэтому такая сборка честно сообщает,
    /// что сравнивать не с чем, а не показывает ложное «обновлений нет».
    /// </remarks>
    public UpdateChecker(
        HttpClient http,
        Uri? manifestUrl = null,
        AppVersion? current = null,
        bool? localBuild = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(http);

        _http = http;
        ManifestUrl = manifestUrl ?? DefaultManifestUrl;
        _current = current ?? AppVersion.Current;
        _localBuild = localBuild ?? (current is null && AppVersion.IsLocalBuild);
        _time = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Сборка без номера версии: сравнивать её с выпусками нечем.</summary>
    public bool IsLocalBuild => _localBuild;

    /// <summary>Постоянный адрес манифеста: плавающий релиз <c>latest</c>.</summary>
    /// <remarks>
    /// Адрес не меняется от выпуска к выпуску, поэтому приложение знает его заранее.
    /// Файлы внутри манифеста ссылаются на версионированный тег: скачивание не «переедет»
    /// на другую сборку посреди загрузки.
    /// </remarks>
    public static Uri DefaultManifestUrl { get; } = new("https://github.com/Dzirt089/Go-Engine/releases/download/latest/update.json");

    /// <summary>Адрес манифеста, которым пользуется проверка.</summary>
    public Uri ManifestUrl { get; }

    /// <summary>Версия, с которой сравнивается выпуск.</summary>
    public AppVersion Current => _current;

    /// <summary>Проверяет, есть ли новая версия.</summary>
    /// <param name="cancellationToken">Признак отмены.</param>
    /// <returns>Результат проверки или причина отказа.</returns>
    public async Task<Result<UpdateCheck>> CheckAsync(CancellationToken cancellationToken = default)
    {
        if (_localBuild)
        {
            return Result<UpdateCheck>.Fail(
                $"Это локальная сборка ({_current}): её собирали не для выпуска, сравнивать версии нечем.");
        }

        using var timeout = new CancellationTokenSource(OperationTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var operationToken = linked.Token;

        try
        {
            // Тело читается только после проверок статуса, конечного адреса и Content-Length:
            // иначе HttpClient буферизует ответ целиком ещё до возврата из GetAsync (регрессия F6).
            using var response = await _http
                .GetAsync(ManifestUrl, HttpCompletionOption.ResponseHeadersRead, operationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return Result<UpdateCheck>.Fail($"Сервер обновлений ответил кодом {(int)response.StatusCode}.");
            }

            if (response.RequestMessage?.RequestUri is { } finalUri
                && !UpdateAssetValidation.TryCreateDownloadUri(finalUri.AbsoluteUri, out _))
            {
                return Result<UpdateCheck>.Fail("Сервер перенаправил проверку обновления на недопустимый адрес.");
            }

            if (response.Content.Headers.ContentLength is { } length && length > UpdateAssetValidation.MaxManifestBytes)
            {
                return Result<UpdateCheck>.Fail("Манифест обновления слишком большой.");
            }

            var body = await ReadBodyLimitedAsync(response.Content, operationToken).ConfigureAwait(false);

            if (!body.IsSuccess)
            {
                return Result<UpdateCheck>.Fail(body.Error!);
            }

            var manifest = UpdateManifest.Parse(body.Value);

            if (!manifest.IsSuccess)
            {
                return Result<UpdateCheck>.Fail(manifest.Error!);
            }

            var parsed = manifest.Value!;
            var status = parsed.Version > _current ? UpdateStatus.Available : UpdateStatus.UpToDate;

            return Result<UpdateCheck>.Ok(new UpdateCheck(status, parsed));
        }
        catch (HttpRequestException exception)
        {
            LogFailure(exception);

            return Result<UpdateCheck>.Fail("Нет связи с сервером обновлений.");
        }
        catch (IOException exception)
        {
            LogFailure(exception);

            return Result<UpdateCheck>.Fail("Нет связи с сервером обновлений.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Result<UpdateCheck>.Fail("Проверка обновления отменена.");
        }
        catch (OperationCanceledException)
        {
            return Result<UpdateCheck>.Fail("Сервер обновлений не ответил вовремя.");
        }
    }

    /// <summary>Пишет техническую причину сетевого отказа проверки в лог приложения.</summary>
    /// <param name="exception">Исключение сетевого запроса.</param>
    private static void LogFailure(Exception exception) =>
        AppLogMessages.UpdateFailed(
            AppLog.For(nameof(UpdateChecker)),
            $"{exception.GetType().Name}: {exception.Message}");

    /// <summary>Читает тело ответа с манифестом, не превышая предел размера.</summary>
    /// <param name="content">Тело ответа.</param>
    /// <param name="cancellationToken">Признак отмены.</param>
    /// <returns>Текст манифеста или причина отказа.</returns>
    private static async Task<Result<string>> ReadBodyLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var memory = new MemoryStream();
        var buffer = new byte[8192];

        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

            if (read == 0)
            {
                break;
            }

            if (memory.Length + read > UpdateAssetValidation.MaxManifestBytes)
            {
                return Result<string>.Fail("Манифест обновления слишком большой.");
            }

            memory.Write(buffer, 0, read);
        }

        memory.Position = 0;
        using var reader = new StreamReader(memory, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: false);

        return Result<string>.Ok(reader.ReadToEnd());
    }
}

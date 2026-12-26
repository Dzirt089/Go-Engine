using GoEngine.App.Services.Logging;

namespace GoEngine.App.Services.Reporting;

/// <summary>Исходные данные для сборки отчёта о проблеме.</summary>
/// <remarks>
/// Все поля необязательны: пустые значения означают «этого нет». Состояние приложения
/// (<see cref="AppLog"/>, настройки и тема) подставляется только при вызове
/// <see cref="ProblemReportBuilder.Build()"/> без явного контекста; явный контекст используется
/// тестами и проверочными сценариями и не читает статические файлы.
/// </remarks>
public sealed record ProblemReportContext
{
    /// <summary>Каталог логов; <c>null</c> — каталог приложения по умолчанию.</summary>
    public string? LogDirectory { get; init; }

    /// <summary>Текущий файл лога; <c>null</c> — найти последний в каталоге.</summary>
    public string? CurrentLogFile { get; init; }

    /// <summary>Последний сбой; <c>null</c> — сбоя не было.</summary>
    public CrashReport? Crash { get; init; }

    /// <summary>Настройки партии; <c>null</c> — показать, что настройки недоступны.</summary>
    public AppSettings? Settings { get; init; }

    /// <summary>Тема оформления словами; <c>null</c> — не показывать.</summary>
    public string? Theme { get; init; }
}

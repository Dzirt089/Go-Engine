namespace GoEngine.App.Services.Reporting;

/// <summary>Готовый пакет отчёта о проблеме: адресат, тема, текст, архив и список логов.</summary>
/// <param name="Recipient">Адрес получателя отчёта.</param>
/// <param name="Subject">Тема письма.</param>
/// <param name="Body">Полный текст отчёта (он же <c>report.txt</c> в архиве).</param>
/// <param name="BriefBody">Краткое тело письма: версия, система и что во вложении.</param>
/// <param name="ArchivePath">Путь к zip-архиву с отчётом и логами.</param>
/// <param name="LogFiles">Файлы логов, попавшие в архив.</param>
public sealed record ProblemReport(
    string Recipient,
    string Subject,
    string Body,
    string BriefBody,
    string ArchivePath,
    IReadOnlyList<string> LogFiles);

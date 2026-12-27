namespace GoEngine.App.Services.Reporting;

/// <summary>Тексты отчёта о проблеме: адресат, темы, подсказки и статусы для игрока.</summary>
/// <remarks>
/// Собраны в одном месте, чтобы «О программе», настольный канал и Android-голова не расходились
/// в формулировках, а тесты сверяли один источник строк.
/// </remarks>
public static class ProblemReportTexts
{
    /// <summary>Адрес, на который уходит отчёт о проблеме.</summary>
    public const string Recipient = "suoza089@gmail.com";

    /// <summary>Тема письма с отчётом о проблеме.</summary>
    public const string ReportSubject = "Отчёт о проблеме — Го: настольная игра";

    /// <summary>Тема письма с одним логом.</summary>
    public const string LogSubject = "Лог — Го: настольная игра";

    /// <summary>Заголовок системного выбора приложения для отправки отчёта.</summary>
    public const string ReportChooserTitle = "Отправить отчёт о проблеме";

    /// <summary>Заголовок системного выбора приложения для отправки лога.</summary>
    public const string LogChooserTitle = "Поделиться логом";

    /// <summary>Начало имени zip-архива отчёта.</summary>
    public const string ArchivePrefix = "problem-report-";

    /// <summary>Имя текстового файла отчёта внутри архива.</summary>
    public const string ReportEntryName = "report.txt";

    /// <summary>Статус успешного копирования сведений в буфер обмена.</summary>
    public const string CopyStatus = "Сведения о проблеме скопированы в буфер обмена";

    /// <summary>Статус, когда скопировать сведения в буфер обмена не удалось.</summary>
    public const string CopyFailedStatus = "Не удалось скопировать сведения о проблеме в буфер обмена.";

    /// <summary>Причина отказа, когда платформа не зарегистрировала отправку.</summary>
    public const string ChannelUnavailable = "Отправка на этой платформе недоступна.";

    /// <summary>Причина отказа, когда почтовое приложение не открылось.</summary>
    public const string MailUnavailable = "Почтовое приложение недоступно.";

    /// <summary>Причина отказа, когда файл лога не найден.</summary>
    public const string LogNotFound = "Файл лога не найден.";

    /// <summary>Причина отказа, когда не удалось собрать отчёт.</summary>
    public const string BuildFailed = "Не удалось собрать отчёт о проблеме.";

    /// <summary>Причина отказа, когда не удалось прочитать файл лога.</summary>
    public const string ReadFailed = "Не удалось прочитать лог.";

    /// <summary>Причина отказа, когда не удалось открыть почтовое приложение для отчёта.</summary>
    public const string SendFailed = "Не удалось открыть почтовое приложение.";

    /// <summary>Причина отказа, когда не удалось открыть выбор приложения для лога.</summary>
    public const string ShareLogFailed = "Не удалось открыть выбор приложения.";

    /// <summary>Статус, когда почтовая программа открыта для письма с отчётом.</summary>
    /// <param name="report">Собранный пакет отчёта.</param>
    /// <returns>Статус с адресом и путём к архиву.</returns>
    public static string SendOpened(ProblemReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return $"Открывается почтовое приложение: {report.Recipient}. Отчёт с логами сохранён: {report.ArchivePath}";
    }

    /// <summary>Статус, когда на Android открыт выбор приложения почты.</summary>
    /// <param name="report">Собранный пакет отчёта.</param>
    /// <returns>Статус с адресом и путём к архиву.</returns>
    public static string AndroidSendOpened(ProblemReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return $"Открывается меню «{ReportChooserTitle}». Выберите почтовое приложение: {report.Recipient}. "
            + $"Отчёт с логами сохранён: {report.ArchivePath}";
    }

    /// <summary>Статус, когда почтовая программа недоступна и сведения оставлены в буфере обмена.</summary>
    /// <param name="report">Собранный пакет отчёта.</param>
    /// <returns>Подсказка отправить сведения вручную, приложив архив.</returns>
    public static string SendFallback(ProblemReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return $"Почтовое приложение недоступно. Сведения скопированы в буфер обмена — отправьте их на "
            + $"{report.Recipient}, приложив {report.ArchivePath}.";
    }

    /// <summary>Статус, когда почтовая программа и буфер обмена недоступны.</summary>
    /// <param name="report">Собранный пакет отчёта.</param>
    /// <returns>Подсказка отправить сохранённый архив вручную.</returns>
    public static string SendFallbackNoClipboard(ProblemReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return $"Почтовое приложение недоступно, и скопировать сведения в буфер обмена не удалось. "
            + $"Отчёт сохранён: {report.ArchivePath} — отправьте его на {report.Recipient}.";
    }

    /// <summary>Статус, когда почтовая программа открыта для письма с логом.</summary>
    /// <param name="logPath">Путь к файлу лога.</param>
    /// <returns>Статус с адресом и путём к логу.</returns>
    public static string ShareLogOpened(string logPath) =>
        $"Открывается почтовое приложение: {Recipient}. Лог сохранён: {logPath}";

    /// <summary>Статус, когда на Android открыт выбор приложения для отправки лога.</summary>
    /// <returns>Статус с названием системного меню.</returns>
    public static string AndroidShareLogOpened() => $"Открывается меню «{LogChooserTitle}». Спасибо!";

    /// <summary>Статус, когда общий доступ к логу недоступен, но хвост лога скопирован в буфер.</summary>
    /// <param name="logPath">Путь к файлу лога.</param>
    /// <param name="error">Причина отказа канала.</param>
    /// <returns>Подсказка отправить скопированный хвост вручную.</returns>
    public static string ShareLogFallbackWithClipboard(string logPath, string error) =>
        $"{error} Хвост лога скопирован в буфер обмена — отправьте его на {Recipient}. Лог сохранён: {logPath}";

    /// <summary>Статус, когда общий доступ к логу и буфер обмена недоступны.</summary>
    /// <param name="logPath">Путь к файлу лога.</param>
    /// <param name="error">Причина отказа канала.</param>
    /// <returns>Подсказка отправить лог вручную.</returns>
    public static string ShareLogFallback(string logPath, string error) =>
        $"{error} Лог сохранён: {logPath} — отправьте его на {Recipient}.";
}

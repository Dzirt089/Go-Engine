using System.Globalization;

namespace GoEngine.App.Services.Reporting;

/// <summary>Ссылка <c>mailto:</c> для письма с отчётом или логом.</summary>
public static class ReportMailLink
{
    /// <summary>Собирает ссылку <c>mailto:</c> с закодированными получателем, темой и телом.</summary>
    /// <param name="recipient">Адрес получателя.</param>
    /// <param name="subject">Тема письма.</param>
    /// <param name="body">Тело письма.</param>
    /// <returns>Ссылка вида <c>mailto:адрес?subject=...&amp;body=...</c>.</returns>
    public static string Build(string recipient, string subject, string body)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipient);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentNullException.ThrowIfNull(body);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"mailto:{Uri.EscapeDataString(recipient)}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}");
    }
}

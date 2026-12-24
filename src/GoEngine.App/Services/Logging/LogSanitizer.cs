using System.Globalization;
using System.Text;

namespace GoEngine.App.Services.Logging;

/// <summary>Очистка строки лога от управляющих символов и сокращение домашнего пути.</summary>
/// <remarks>
/// Регрессия G2#11: текст сетевого сообщения приходит от другого устройства и может содержать
/// переводы строк и escape-последовательности. Такая строка не должна подделывать записи лога,
/// а путь с именем пользователя не должен уходить в файл, который игрок присылает разработчику.
/// </remarks>
internal static class LogSanitizer
{
    /// <summary>Замена домашнего каталога пользователя.</summary>
    private const string HomePlaceholder = "~";

    /// <summary>Готовит строку к записи: сокращает домашний путь и убирает управляющие символы.</summary>
    /// <param name="line">Исходная строка лога.</param>
    /// <returns>Строка без переводов строк и управляющих символов.</returns>
    public static string PrepareLine(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        var redacted = RedactUserProfile(line);

        if (!NeedsSanitizing(redacted))
        {
            return redacted;
        }

        var builder = new StringBuilder(redacted.Length);

        foreach (var symbol in redacted)
        {
            if (char.IsControl(symbol)
                || char.GetUnicodeCategory(symbol) is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                builder.Append(' ');
            }
            else
            {
                builder.Append(symbol);
            }
        }

        return builder.ToString();
    }

    /// <summary>Заменяет домашний каталог пользователя на <c>~</c>.</summary>
    /// <param name="text">Текст.</param>
    /// <returns>Текст с сокращённым домашним путём.</returns>
    public static string RedactUserProfile(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (string.IsNullOrEmpty(home) || home.Length <= 1)
        {
            return text;
        }

        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        var result = text.Replace(home, HomePlaceholder, comparison);
        var alternate = home.Replace('\\', '/');

        if (!string.Equals(alternate, home, StringComparison.Ordinal))
        {
            result = result.Replace(alternate, HomePlaceholder, comparison);
        }

        return result;
    }

    /// <summary>Проверяет, есть ли в строке символы, требующие замены.</summary>
    /// <param name="text">Текст.</param>
    /// <returns><c>true</c>, если нужна очистка.</returns>
    private static bool NeedsSanitizing(string text)
    {
        foreach (var symbol in text)
        {
            if (char.IsControl(symbol)
                || char.GetUnicodeCategory(symbol) is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                return true;
            }
        }

        return false;
    }
}

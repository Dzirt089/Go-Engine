namespace GoEngine.App.Services;

using System.Text;

/// <summary>Атомарная запись текстового файла: временный файл рядом, сброс на диск, замена целиком.</summary>
/// <remarks>
/// Регрессия G1#12/G2#10: прямая запись в целевой файл оставляет усечённый JSON при обрыве питания
/// или падении процесса. Здесь содержимое сначала пишется во временный файл в том же каталоге,
/// сбрасывается на диск и только потом заменяет целевой файл; при любой ошибке цель не тронута,
/// а временный файл удаляется.
/// </remarks>
internal static class AtomicFile
{
    /// <summary>Суффикс временного файла.</summary>
    private const string TempSuffix = ".tmp";

    /// <summary>Записывает текст в файл атомарно.</summary>
    /// <param name="path">Путь к файлу.</param>
    /// <param name="content">Содержимое файла.</param>
    /// <exception cref="ArgumentException">Путь пустой или недопустимый.</exception>
    /// <exception cref="IOException">Не удалось записать временный файл или заменить цель.</exception>
    /// <exception cref="UnauthorizedAccessException">Нет доступа к каталогу или файлу.</exception>
    public static void WriteAllText(string path, string content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);

        var fullPath = Path.GetFullPath(path);
        var temporary = fullPath + "." + Guid.NewGuid().ToString("N") + TempSuffix;

        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                writer.Write(content);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, fullPath, overwrite: true);
        }
        catch
        {
            DeleteTemporary(temporary);
            throw;
        }
    }

    /// <summary>Убирает временный файл после ошибки, не подменяя исходную причину отказа.</summary>
    /// <param name="path">Путь к временному файлу.</param>
    private static void DeleteTemporary(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Уборка временного файла — не повод подменять причину основной ошибки.
        }
        catch (UnauthorizedAccessException)
        {
            // Причина та же: основная ошибка уже сформирована, временный файл не мешает цели.
        }
    }
}

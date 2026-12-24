namespace GoEngine.App.Services;

using System.Text;
using GoEngine.Core;

/// <summary>Чтение текстового файла данных с ограничением размера.</summary>
/// <remarks>
/// Хранилища и загрузчик материалов читают файлы из профиля игрока и каталогов приложения:
/// без предела подменённый или разросшийся файл занял бы всю память, а копия «повреждённого»
/// такого файла удвоила бы его на диске. Причина отказа — слова на русском без машинного пути:
/// её видит игрок и она же попадает в присылаемый лог.
/// </remarks>
internal static class LimitedTextFile
{
    /// <summary>Предел чтения файла настроек, оформления и прогресса.</summary>
    internal const long DefaultMaxBytes = 1024 * 1024;

    /// <summary>Читает текст файла, не превышая предел размера.</summary>
    /// <param name="path">Путь к файлу.</param>
    /// <param name="maxBytes">Предельный размер файла в байтах.</param>
    /// <returns>Текст файла или причина отказа словами.</returns>
    internal static Result<string> Read(string path, long maxBytes)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

            if (stream.Length > maxBytes)
            {
                return Result<string>.Fail("файл слишком большой");
            }

            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

            return Result<string>.Ok(reader.ReadToEnd());
        }
        catch (UnauthorizedAccessException exception)
        {
            return Result<string>.Fail($"нет доступа к файлу ({exception.GetType().Name})");
        }
        catch (IOException exception)
        {
            return Result<string>.Fail($"не удалось прочитать файл ({exception.GetType().Name})");
        }
    }
}

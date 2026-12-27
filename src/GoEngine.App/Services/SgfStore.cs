using System.Text;
using GoEngine.App.Services.Logging;
using GoEngine.Core;

namespace GoEngine.App.Services;

/// <summary>Чтение и запись партии в SGF: файлом или потоком.</summary>
/// <remarks>
/// Файловый ввод-вывод живёт в слое <c>App</c> (<c>AGENTS.md</c>, п. 1): <c>Core</c> знает
/// только формат. Ошибки чтения и записи — ожидаемый исход, поэтому возвращается
/// <see cref="Result{T}"/>, а не исключение.
/// Потоковые перегрузки нужны мобильным системам: там выбранный файл — это поток, локального
/// пути у него может не быть вовсе, а <c>TryGetLocalPath()</c> возвращает <c>null</c>.
/// Путевые перегрузки оставлены для настольных систем и тестов и работают через потоки,
/// поэтому правило разбора и записи в проекте одно.
/// </remarks>
public static class SgfStore
{
    /// <summary>Расширение файлов партий.</summary>
    public const string Extension = "sgf";

    /// <summary>Предельный размер файла SGF при импорте.</summary>
    /// <remarks>
    /// Регрессия G2#7: файл приходит извне (от другого человека или из интернета), и чтение
    /// в строку без предела превращает импорт в OOM/зависание на слабом устройстве.
    /// </remarks>
    public const int MaxFileBytes = 5 * 1024 * 1024;

    /// <summary>Размер порции чтения при ограничении размера файла.</summary>
    private const int BufferSize = 8192;

    /// <summary>Причина отказа записи партии для игрока.</summary>
    internal const string WriteFailedText = "Не удалось записать партию.";

    /// <summary>Причина отказа чтения партии для игрока.</summary>
    internal const string ReadFailedText = "Не удалось прочитать партию.";

    /// <summary>Причина отказа доступа к файлу партии для игрока.</summary>
    internal const string AccessFailedText = "Нет доступа к файлу партии.";

    /// <summary>Причина отказа из-за недопустимого пути к файлу партии.</summary>
    internal const string PathFailedText = "Недопустимый путь к файлу партии.";

    /// <summary>Причина отказа записи в поток для игрока.</summary>
    internal const string StreamWriteFailedText = "Поток не годится для записи партии.";

    /// <summary>Причина отказа чтения пустого потока для игрока.</summary>
    internal const string EmptyFailedText = "Файл партии пуст.";

    /// <summary>Записывает партию в файл.</summary>
    /// <param name="game">Партия.</param>
    /// <param name="path">Путь к файлу.</param>
    /// <returns>Успех или причина отказа словами.</returns>
    public static Result Save(SgfGame game, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Сначала строка, потом файл: неудачная сериализация не должна усечь существующий файл.
        var text = SgfWriter.Write(game);

        try
        {
            // Атомарная запись не усекает существующую партию до успешной замены (регрессия G2#10).
            AtomicFile.WriteAllText(path, text);

            return Result.Ok();
        }
        catch (IOException exception)
        {
            return FailWithLog(exception, "Сохранение партии", WriteFailedText);
        }
        catch (UnauthorizedAccessException exception)
        {
            return FailWithLog(exception, "Сохранение партии", AccessFailedText);
        }
        catch (ArgumentException exception)
        {
            return FailWithLog(exception, "Сохранение партии", PathFailedText);
        }
        catch (NotSupportedException exception)
        {
            return FailWithLog(exception, "Сохранение партии", PathFailedText);
        }
    }

    /// <summary>Записывает партию в поток.</summary>
    /// <param name="game">Партия.</param>
    /// <param name="stream">Поток для записи; остаётся открытым.</param>
    /// <returns>Успех или причина отказа словами.</returns>
    public static Result Save(SgfGame game, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(stream);

        // Поток не трогаем, пока текст не готов: при отказе сериализации он остаётся как был.
        var text = SgfWriter.Write(game);

        return WriteText(text, stream);
    }

    /// <summary>Пишет готовый текст партии в поток; поток остаётся открытым.</summary>
    /// <param name="text">Текст SGF.</param>
    /// <param name="stream">Поток для записи.</param>
    /// <returns>Успех или причина отказа словами.</returns>
    private static Result WriteText(string text, Stream stream)
    {
        try
        {
            // Поток не закрываем: им распоряжается вызывающий (файл из диалога выбора файла).
            using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true);

            writer.Write(text);
            writer.Flush();

            return Result.Ok();
        }
        catch (IOException exception)
        {
            return FailWithLog(exception, "Сохранение партии", WriteFailedText);
        }
        catch (UnauthorizedAccessException exception)
        {
            return FailWithLog(exception, "Сохранение партии", AccessFailedText);
        }
        catch (NotSupportedException exception)
        {
            // Поток открыт только для чтения: запись в него невозможна.
            return FailWithLog(exception, "Сохранение партии", StreamWriteFailedText);
        }
        catch (ArgumentException exception)
        {
            return FailWithLog(exception, "Сохранение партии", StreamWriteFailedText);
        }
    }

    /// <summary>Читает партию из файла.</summary>
    /// <param name="path">Путь к файлу.</param>
    /// <returns>Партия или причина отказа.</returns>
    public static Result<SgfGame> Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            return Result<SgfGame>.Fail($"Файл партии не найден: {path}");
        }

        try
        {
            if (new FileInfo(path).Length > MaxFileBytes)
            {
                return Result<SgfGame>.Fail(TooLargeMessage());
            }

            using var stream = File.OpenRead(path);

            return Load(stream);
        }
        catch (IOException exception)
        {
            return FailWithLog<SgfGame>(exception, "Загрузка партии", ReadFailedText);
        }
        catch (UnauthorizedAccessException exception)
        {
            return FailWithLog<SgfGame>(exception, "Загрузка партии", AccessFailedText);
        }
    }

    /// <summary>Читает партию из потока.</summary>
    /// <param name="stream">Поток с содержимым файла; остаётся открытым.</param>
    /// <returns>Партия или причина отказа.</returns>
    public static Result<SgfGame> Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        try
        {
            var text = ReadTextLimited(stream);

            return text.IsSuccess
                ? SgfReader.Read(text.Value!)
                : Result<SgfGame>.Fail(text.Error!);
        }
        catch (IOException exception)
        {
            return FailWithLog<SgfGame>(exception, "Загрузка партии", ReadFailedText);
        }
        catch (UnauthorizedAccessException exception)
        {
            return FailWithLog<SgfGame>(exception, "Загрузка партии", AccessFailedText);
        }
        catch (ArgumentException exception)
        {
            // Пустой поток: формат требует хотя бы один узел.
            return FailWithLog<SgfGame>(exception, "Загрузка партии", EmptyFailedText);
        }
    }

    /// <summary>Записывает дерево SGF в файл.</summary>
    /// <param name="tree">Дерево партии.</param>
    /// <param name="path">Путь к файлу.</param>
    /// <returns>Успех или причина отказа словами.</returns>
    public static Result SaveTree(SgfTree tree, string path)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Сначала строка, потом файл: неудачная сериализация не должна усечь существующий файл.
        var text = SgfWriter.WriteTree(tree);

        try
        {
            AtomicFile.WriteAllText(path, text);

            return Result.Ok();
        }
        catch (IOException exception)
        {
            return FailWithLog(exception, "Сохранение партии", WriteFailedText);
        }
        catch (UnauthorizedAccessException exception)
        {
            return FailWithLog(exception, "Сохранение партии", AccessFailedText);
        }
        catch (ArgumentException exception)
        {
            return FailWithLog(exception, "Сохранение партии", PathFailedText);
        }
        catch (NotSupportedException exception)
        {
            return FailWithLog(exception, "Сохранение партии", PathFailedText);
        }
    }

    /// <summary>Записывает дерево SGF в поток.</summary>
    /// <param name="tree">Дерево партии.</param>
    /// <param name="stream">Поток для записи; остаётся открытым.</param>
    /// <returns>Успех или причина отказа словами.</returns>
    public static Result SaveTree(SgfTree tree, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(stream);

        // Поток не трогаем, пока текст не готов: при отказе сериализации он остаётся как был.
        var text = SgfWriter.WriteTree(tree);

        return WriteText(text, stream);
    }

    /// <summary>Читает дерево SGF из файла.</summary>
    /// <param name="path">Путь к файлу.</param>
    /// <returns>Дерево партии или причина отказа.</returns>
    public static Result<SgfTree> LoadTree(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            return Result<SgfTree>.Fail($"Файл партии не найден: {path}");
        }

        try
        {
            if (new FileInfo(path).Length > MaxFileBytes)
            {
                return Result<SgfTree>.Fail(TooLargeMessage());
            }

            using var stream = File.OpenRead(path);

            return LoadTree(stream);
        }
        catch (IOException exception)
        {
            return FailWithLog<SgfTree>(exception, "Загрузка партии", ReadFailedText);
        }
        catch (UnauthorizedAccessException exception)
        {
            return FailWithLog<SgfTree>(exception, "Загрузка партии", AccessFailedText);
        }
    }

    /// <summary>Читает дерево SGF из потока.</summary>
    /// <param name="stream">Поток с содержимым файла; остаётся открытым.</param>
    /// <returns>Дерево партии или причина отказа.</returns>
    public static Result<SgfTree> LoadTree(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        try
        {
            var text = ReadTextLimited(stream);

            return text.IsSuccess
                ? SgfReader.ReadTree(text.Value!)
                : Result<SgfTree>.Fail(text.Error!);
        }
        catch (IOException exception)
        {
            return FailWithLog<SgfTree>(exception, "Загрузка партии", ReadFailedText);
        }
        catch (UnauthorizedAccessException exception)
        {
            return FailWithLog<SgfTree>(exception, "Загрузка партии", AccessFailedText);
        }
        catch (ArgumentException exception)
        {
            // Пустой поток: формат требует хотя бы один узел.
            return FailWithLog<SgfTree>(exception, "Загрузка партии", EmptyFailedText);
        }
    }

    /// <summary>Читает поток в строку с ограничением размера; поток остаётся открытым.</summary>
    /// <param name="stream">Поток с текстом SGF.</param>
    /// <returns>Текст SGF или причина отказа.</returns>
    private static Result<string> ReadTextLimited(Stream stream)
    {
        var buffer = new byte[BufferSize];
        using var memory = new MemoryStream();

        while (true)
        {
            var read = stream.Read(buffer, 0, buffer.Length);

            if (read == 0)
            {
                break;
            }

            if (memory.Length + read > MaxFileBytes)
            {
                return Result<string>.Fail(TooLargeMessage());
            }

            memory.Write(buffer, 0, read);
        }

        memory.Position = 0;
        using var reader = new StreamReader(memory, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: false);

        return Result<string>.Ok(reader.ReadToEnd());
    }

    /// <summary>Пишет техническую причину отказа в лог и возвращает русский текст игроку.</summary>
    /// <param name="exception">Исключение чтения или записи.</param>
    /// <param name="operation">Операция для лога: сохранение или загрузка партии.</param>
    /// <param name="message">Русская причина для игрока.</param>
    /// <returns>Неуспешный результат.</returns>
    private static Result FailWithLog(Exception exception, string operation, string message)
    {
        LogFailure(exception, operation);

        return Result.Fail(message);
    }

    /// <summary>Пишет техническую причину отказа в лог и возвращает типизированный неуспешный результат.</summary>
    /// <typeparam name="T">Тип значения результата.</typeparam>
    /// <param name="exception">Исключение чтения или записи.</param>
    /// <param name="operation">Операция для лога: сохранение или загрузка партии.</param>
    /// <param name="message">Русская причина для игрока.</param>
    /// <returns>Неуспешный результат с русской причиной.</returns>
    private static Result<T> FailWithLog<T>(Exception exception, string operation, string message)
    {
        LogFailure(exception, operation);

        return Result<T>.Fail(message);
    }

    /// <summary>Записывает техническую подробность отказа SGF в лог приложения.</summary>
    /// <param name="exception">Исключение чтения или записи.</param>
    /// <param name="operation">Операция для лога.</param>
    private static void LogFailure(Exception exception, string operation) =>
        AppLogMessages.SgfFailed(
            AppLog.For(nameof(SgfStore)),
            operation,
            $"{exception.GetType().Name}: {exception.Message}");

    /// <summary>Сообщение об отказе из-за превышения предела размера.</summary>
    /// <returns>Текст для игрока.</returns>
    private static string TooLargeMessage() =>
        $"Файл партии слишком большой: допустимо не более {MaxFileBytes} байт.";
}

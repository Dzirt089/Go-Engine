namespace GoEngine.App.Services;

using System.Text.Json;
using System.Text.Json.Serialization;
using GoEngine.Core;

/// <summary>История сыгранных партий игрока.</summary>
/// <remarks>
/// <para>
/// Записи хранятся от старых к новым и ограничены <see cref="MaxRecords"/> последними партиями:
/// файл истории не должен расти без предела у активного игрока. Обрезка детерминированная —
/// по времени партии, а при равном времени по идентификатору, поэтому одинаковый набор записей
/// всегда даёт одинаковый результат независимо от порядка в файле.
/// </para>
/// <para>
/// Порча файла — ожидаемый исход (<c>AGENTS.md</c>, п. 4): неразбираемый JSON даёт пустую
/// историю, а хранилище сохраняет копию рядом с суффиксом <c>.corrupt</c>.
/// </para>
/// </remarks>
public sealed class GameHistory
{
    /// <summary>Сколько последних партий хранится в истории.</summary>
    public const int MaxRecords = 1000;

    /// <summary>Параметры записи: отступы, чтобы файл читался человеком.</summary>
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private readonly IReadOnlyList<GameRecord> _records;

    /// <summary>Создаёт историю из записей: упорядочивает их и обрезает до лимита.</summary>
    /// <param name="records">Записи о партиях в любом порядке.</param>
    public GameHistory(IEnumerable<GameRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);

        _records = Normalize(records);
    }

    /// <summary>Пустая история.</summary>
    public static GameHistory Empty => new([]);

    /// <summary>Записи от старых к новым.</summary>
    public IReadOnlyList<GameRecord> Records => _records;

    /// <summary>Число записей.</summary>
    public int Count => _records.Count;

    /// <summary>Возвращает новую историю с добавленной записью.</summary>
    /// <param name="record">Запись о завершённой партии.</param>
    /// <returns>Новая история; лишние старые записи отбрасываются.</returns>
    public GameHistory Append(GameRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return new GameHistory([.. _records, record]);
    }

    /// <summary>Возвращает последние записи от новых к старым.</summary>
    /// <param name="count">Сколько записей нужно; не больше <see cref="Count"/>.</param>
    /// <returns>Последние записи от новых к старым.</returns>
    public IReadOnlyList<GameRecord> Latest(int count)
    {
        if (count <= 0)
        {
            return [];
        }

        return _records.Reverse().Take(count).ToList().AsReadOnly();
    }

    /// <summary>Записывает историю в JSON.</summary>
    /// <returns>Текст файла истории.</returns>
    public string ToJson()
    {
        var document = new GameHistoryDocument
        {
            Games = _records.Select(record => (GameRecordDocument?)ToDocument(record)).ToList()
        };

        return JsonSerializer.Serialize(document, WriteOptions);
    }

    /// <summary>Читает историю из JSON.</summary>
    /// <param name="json">Содержимое файла; <c>null</c> или мусор — пустая история.</param>
    /// <returns>История; испорченный файл не мешает играть.</returns>
    public static GameHistory Parse(string? json)
    {
        _ = TryParse(json, out var history);

        return history;
    }

    /// <summary>Разбирает историю и сообщает, был ли файл пригоден для чтения.</summary>
    /// <param name="json">Содержимое файла.</param>
    /// <param name="history">Разобранная и нормализованная история или пустая.</param>
    /// <returns><c>true</c>, если JSON разобран; иначе <c>false</c>.</returns>
    /// <remarks>
    /// Отдельный результат нужен хранилищу: испорченный файл обязан сохраниться резервной
    /// копией, а не быть молча затёртым пустой историей при следующей записи.
    /// </remarks>
    internal static bool TryParse(string? json, out GameHistory history)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            history = new GameHistory([]);

            return false;
        }

        try
        {
            var document = JsonSerializer.Deserialize<GameHistoryDocument>(json);

            if (document is null)
            {
                history = new GameHistory([]);

                return false;
            }

            List<GameRecord> records = [];

            foreach (var item in document.Games ?? [])
            {
                if (TryFromDocument(item, out var record))
                {
                    records.Add(record);
                }
            }

            history = new GameHistory(records);

            return true;
        }
        catch (JsonException)
        {
            history = new GameHistory([]);

            return false;
        }
    }

    /// <summary>Упорядочивает записи и оставляет только последние <see cref="MaxRecords"/>.</summary>
    /// <param name="records">Записи в произвольном порядке.</param>
    /// <returns>Неизменяемый список от старых к новым.</returns>
    private static IReadOnlyList<GameRecord> Normalize(IEnumerable<GameRecord> records)
    {
        var ordered = records
            .Where(static record => record is not null)
            .OrderBy(static record => record.PlayedAt)
            .ThenBy(static record => record.Id, StringComparer.Ordinal)
            .ToList();

        if (ordered.Count > MaxRecords)
        {
            ordered.RemoveRange(0, ordered.Count - MaxRecords);
        }

        return ordered.AsReadOnly();
    }

    /// <summary>Превращает запись в форму файла.</summary>
    /// <param name="record">Запись истории.</param>
    /// <returns>Запись для JSON.</returns>
    private static GameRecordDocument ToDocument(GameRecord record) => new()
    {
        Id = record.Id,
        PlayedAt = record.PlayedAt,
        Mode = record.Mode.Name,
        BoardSize = record.BoardSize,
        Komi = record.Komi,
        PlayerColor = record.PlayerColor.Name,
        Outcome = record.Outcome.Name,
        MoveCount = record.MoveCount,
        DurationSeconds = record.DurationSeconds,
        Difficulty = record.Difficulty,
        Notes = record.Notes
    };

    /// <summary>Читает запись из формы файла, отбрасывая неполные и неизвестные строки.</summary>
    /// <param name="document">Запись из JSON.</param>
    /// <param name="record">Готовая запись.</param>
    /// <returns><c>true</c>, если запись пригодна.</returns>
    private static bool TryFromDocument(GameRecordDocument? document, out GameRecord record)
    {
        record = null!;

        if (document is null
            || string.IsNullOrWhiteSpace(document.Id)
            || document.PlayedAt is not { } playedAt
            || document.BoardSize is not { } boardSize
            || !BoardSizes.All.Any(size => size.Value == boardSize))
        {
            return false;
        }

        var mode = GameMode.TryFromName<GameMode>(document.Mode);
        var color = Enumeration.TryFromName<StoneColor>(document.PlayerColor);
        var outcome = GameOutcome.TryFromName<GameOutcome>(document.Outcome);

        if (mode is null || color is null || color == StoneColor.Empty || outcome is null)
        {
            return false;
        }

        var komi = document.Komi is { } value && double.IsFinite(value) ? value : 0;

        record = new GameRecord
        {
            Id = document.Id,
            PlayedAt = playedAt,
            Mode = mode,
            BoardSize = boardSize,
            Komi = komi,
            PlayerColor = color,
            Outcome = outcome,
            MoveCount = Math.Max(0, document.MoveCount ?? 0),
            DurationSeconds = Math.Max(0, document.DurationSeconds ?? 0),
            Difficulty = string.IsNullOrWhiteSpace(document.Difficulty) ? null : document.Difficulty,
            Notes = string.IsNullOrWhiteSpace(document.Notes) ? null : document.Notes
        };

        return true;
    }

    /// <summary>Файл истории: одно поле со списком партий, чтобы формат было видно целиком.</summary>
    private sealed class GameHistoryDocument
    {
        /// <summary>Сыгранные партии.</summary>
        [JsonPropertyName("games")]
        public List<GameRecordDocument?>? Games { get; init; }
    }

    /// <summary>Запись партии в файле: перечисления и цвет — именами, остальное числами.</summary>
    private sealed class GameRecordDocument
    {
        /// <summary>Идентификатор записи.</summary>
        [JsonPropertyName("id")]
        public string? Id { get; init; }

        /// <summary>Когда партия завершилась.</summary>
        [JsonPropertyName("playedAt")]
        public DateTimeOffset? PlayedAt { get; init; }

        /// <summary>Режим: <c>AI</c>, <c>Friend</c> или <c>Network</c>.</summary>
        [JsonPropertyName("mode")]
        public string? Mode { get; init; }

        /// <summary>Сторона доски.</summary>
        [JsonPropertyName("boardSize")]
        public int? BoardSize { get; init; }

        /// <summary>Коми партии.</summary>
        [JsonPropertyName("komi")]
        public double? Komi { get; init; }

        /// <summary>Цвет игрока: <c>Black</c> или <c>White</c>.</summary>
        [JsonPropertyName("playerColor")]
        public string? PlayerColor { get; init; }

        /// <summary>Исход: <c>Win</c>, <c>Loss</c> или <c>Draw</c>.</summary>
        [JsonPropertyName("outcome")]
        public string? Outcome { get; init; }

        /// <summary>Число ходов.</summary>
        [JsonPropertyName("moveCount")]
        public int? MoveCount { get; init; }

        /// <summary>Длительность в секундах.</summary>
        [JsonPropertyName("durationSeconds")]
        public int? DurationSeconds { get; init; }

        /// <summary>Уровень ИИ словами или <c>null</c>.</summary>
        [JsonPropertyName("difficulty")]
        public string? Difficulty { get; init; }

        /// <summary>Заметка или <c>null</c>.</summary>
        [JsonPropertyName("notes")]
        public string? Notes { get; init; }
    }
}

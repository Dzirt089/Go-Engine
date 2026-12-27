namespace GoEngine.App.Services;

using System.Text.Json;
using System.Text.Json.Serialization;
using GoEngine.AI;
using GoEngine.Core;

/// <summary>Снимок незавершённой локальной партии для продолжения после выхода.</summary>
/// <remarks>
/// <para>
/// Снимок хранит только то, по чему партию можно узнать и восстановить: режим (ИИ или друг),
/// размер доски, ранг соперника, коми, систему подсчёта, фактический цвет игрока, ходы,
/// накопленное время и момент сохранения. Позиция не хранится отдельно: она восстанавливается
/// повторным применением ходов в <see cref="GameState"/>, поэтому доска, очередь, пленные
/// и история суперко после продолжения совпадают с исходной партией.
/// </para>
/// <para>
/// Запись неизменяема, как запись истории. В JSON перечисления пишутся именами, ходы —
/// двумя буквами SGF-координат (<c>aa</c> — левый верхний угол), пас — пустой строкой.
/// Цвет игрока в снимке — фактический (после розыгрыша «Случайный»), а не выбор из настроек.
/// </para>
/// </remarks>
public sealed record ActiveGameSnapshot
{
    /// <summary>Первая буква координат SGF.</summary>
    private const char FirstCoordinateLetter = 'a';

    /// <summary>Параметры записи: отступы, чтобы файл читался человеком.</summary>
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>Режим партии: с ИИ или с другом за одним устройством; сеть не сохраняется.</summary>
    public required GameMode Mode { get; init; }

    /// <summary>Сторона доски: 9, 13 или 19.</summary>
    public required int BoardSize { get; init; }

    /// <summary>Ранг уровня ИИ словами («20 кю», «5 дан»); для друга — <c>null</c>.</summary>
    public string? Difficulty { get; init; }

    /// <summary>Коми партии.</summary>
    public double Komi { get; init; }

    /// <summary>Система подсчёта: <c>Japanese</c> или <c>Chinese</c>.</summary>
    public required string ScoringRule { get; init; }

    /// <summary>Фактический цвет игрока на момент сохранения (не «Случайный»).</summary>
    public required StoneColor PlayerColor { get; init; }

    /// <summary>Ходы партии в порядке игры: две буквы координат SGF; пас — пустая строка.</summary>
    public required IReadOnlyList<string> Moves { get; init; }

    /// <summary>Сколько секунд шла партия к моменту сохранения.</summary>
    public int ElapsedSeconds { get; init; }

    /// <summary>Когда снимок сохранён (UTC).</summary>
    public required DateTimeOffset SavedAt { get; init; }

    /// <summary>Описание снимка для оверлея «Продолжить партию?».</summary>
    public string Description => string.IsNullOrWhiteSpace(Difficulty)
        ? $"Незавершённая партия: доска {BoardSize}×{BoardSize}, ходов {Moves.Count}."
        : $"Незавершённая партия: доска {BoardSize}×{BoardSize}, {Difficulty}, ходов {Moves.Count}.";

    /// <summary>Подходит ли снимок для предложения продолжить при старте в указанном режиме.</summary>
    /// <param name="mode">Режим новой партии: <see cref="GameMode.AI"/> или <see cref="GameMode.Friend"/>.</param>
    /// <param name="settings">Выбранные настройки новой партии.</param>
    /// <returns><c>true</c>, если снимок совпадает по режиму, размеру и (для ИИ) сложности.</returns>
    /// <remarks>
    /// Сеть снимок не использует никогда. Для ИИ сравниваются размер доски и ранг уровня:
    /// продолжение разрешено только в ту же партию, которую игрок мог бы начать этими настройками.
    /// </remarks>
    public bool Matches(GameMode mode, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(mode);
        ArgumentNullException.ThrowIfNull(settings);

        if (mode == GameMode.AI)
        {
            return Mode == GameMode.AI
                && BoardSize == settings.ToBoardSize().Value
                && string.Equals(Difficulty, LevelChooser.Rank(settings.ToDifficultyLevel()), StringComparison.Ordinal);
        }

        if (mode == GameMode.Friend)
        {
            return Mode == GameMode.Friend && BoardSize == settings.ToBoardSize().Value;
        }

        return false;
    }

    /// <summary>Записывает снимок в JSON.</summary>
    /// <returns>Текст файла снимка.</returns>
    public string ToJson()
    {
        var document = new ActiveGameSnapshotDocument
        {
            Mode = Mode.Name,
            BoardSize = BoardSize,
            Difficulty = Difficulty,
            Komi = Komi,
            ScoringRule = ScoringRule,
            PlayerColor = PlayerColor.Name,
            Moves = [.. Moves],
            ElapsedSeconds = ElapsedSeconds,
            SavedAt = SavedAt
        };

        return JsonSerializer.Serialize(document, WriteOptions);
    }

    /// <summary>Переводит ход партии в устойчивую строку для снимка.</summary>
    /// <param name="move">Ход партии.</param>
    /// <returns>Две буквы SGF-координат; пас — пустая строка.</returns>
    internal static string EncodeMove(Move move)
    {
        if (move.Type != MoveType.Play)
        {
            return string.Empty;
        }

        return string.Create(
            2,
            move.Point,
            static (span, point) =>
            {
                span[0] = (char)(FirstCoordinateLetter + point.X);
                span[1] = (char)(FirstCoordinateLetter + point.Y);
            });
    }

    /// <summary>Разбирает строку хода снимка в ход партии.</summary>
    /// <param name="encoded">Две буквы координат SGF или пустая строка (пас).</param>
    /// <param name="size">Размер доски: координаты обязаны лежать на ней.</param>
    /// <param name="color">Цвет хода.</param>
    /// <param name="move">Разобранный ход.</param>
    /// <returns><c>true</c>, если строка пригодна для этой доски.</returns>
    internal static bool TryDecodeMove(string? encoded, BoardSize size, StoneColor color, out Move move)
    {
        ArgumentNullException.ThrowIfNull(color);

        move = Move.None;

        if (encoded is null)
        {
            return false;
        }

        if (encoded.Length == 0)
        {
            move = Move.Pass(color);

            return true;
        }

        if (encoded.Length != 2)
        {
            return false;
        }

        var x = encoded[0] - FirstCoordinateLetter;
        var y = encoded[1] - FirstCoordinateLetter;

        if (x < 0 || y < 0 || x >= size.Value || y >= size.Value)
        {
            return false;
        }

        move = Move.Play(new Point((byte)x, (byte)y), color);

        return true;
    }

    /// <summary>Возвращает допустимый размер доски по числу из файла.</summary>
    /// <param name="value">Сторона доски.</param>
    /// <returns>Размер доски или <c>null</c>, если число недопустимо.</returns>
    internal static BoardSize? BoardSizeOf(int value)
    {
        if (value == GoEngine.Core.BoardSize.Size9.Value)
        {
            return GoEngine.Core.BoardSize.Size9;
        }

        if (value == GoEngine.Core.BoardSize.Size13.Value)
        {
            return GoEngine.Core.BoardSize.Size13;
        }

        return value == GoEngine.Core.BoardSize.Size19.Value ? GoEngine.Core.BoardSize.Size19 : null;
    }

    /// <summary>Разбирает снимок из JSON и сообщает, пригоден ли файл.</summary>
    /// <param name="json">Содержимое файла.</param>
    /// <param name="snapshot">Разобранный снимок или <c>null!</c>, если файл испорчен.</param>
    /// <returns><c>true</c>, если JSON разобран и поля согласованы; иначе <c>false</c>.</returns>
    /// <remarks>
    /// Отдельный результат нужен хранилищу: испорченный файл обязан сохраниться копией
    /// <c>.corrupt</c>, а не быть молча затёртым следующей записью.
    /// </remarks>
    internal static bool TryParse(string? json, out ActiveGameSnapshot snapshot)
    {
        snapshot = null!;

        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            var document = JsonSerializer.Deserialize<ActiveGameSnapshotDocument>(json);

            if (document is null)
            {
                return false;
            }

            var mode = GameMode.TryFromName<GameMode>(document.Mode);

            if (mode is null || (mode != GameMode.AI && mode != GameMode.Friend))
            {
                return false;
            }

            var size = document.BoardSize is { } boardSize ? BoardSizeOf(boardSize) : null;

            if (size is null
                || document.Komi is not { } komi
                || !double.IsFinite(komi)
                || komi < 0
                || document.ElapsedSeconds is not { } elapsed
                || elapsed < 0
                || document.SavedAt is not { } savedAt)
            {
                return false;
            }

            var rule = Enumeration.TryFromName<ScoringRule>(document.ScoringRule);
            var color = Enumeration.TryFromName<StoneColor>(document.PlayerColor);

            if (rule is null || color is null || color == StoneColor.Empty)
            {
                return false;
            }

            string? difficulty = null;

            if (mode == GameMode.AI)
            {
                if (LevelChooser.TryParseRank(document.Difficulty) is null)
                {
                    return false;
                }

                difficulty = document.Difficulty!.Trim();
            }

            if (document.Moves is not { } rawMoves)
            {
                return false;
            }

            List<string> moves = [];

            foreach (var raw in rawMoves)
            {
                if (raw is null || !TryDecodeMove(raw, size.Value, StoneColor.Black, out _))
                {
                    return false;
                }

                moves.Add(raw);
            }

            snapshot = new ActiveGameSnapshot
            {
                Mode = mode,
                BoardSize = size.Value.Value,
                Difficulty = difficulty,
                Komi = komi,
                ScoringRule = rule.Name,
                PlayerColor = color,
                Moves = moves.AsReadOnly(),
                ElapsedSeconds = elapsed,
                SavedAt = savedAt
            };

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Форма снимка в файле: перечисления и цвет — именами, ходы — строками.</summary>
    private sealed class ActiveGameSnapshotDocument
    {
        /// <summary>Режим: <c>AI</c> или <c>Friend</c>.</summary>
        [JsonPropertyName("mode")]
        public string? Mode { get; init; }

        /// <summary>Сторона доски.</summary>
        [JsonPropertyName("boardSize")]
        public int? BoardSize { get; init; }

        /// <summary>Ранг уровня ИИ словами или <c>null</c> для друга.</summary>
        [JsonPropertyName("difficulty")]
        public string? Difficulty { get; init; }

        /// <summary>Коми партии.</summary>
        [JsonPropertyName("komi")]
        public double? Komi { get; init; }

        /// <summary>Система подсчёта: <c>Japanese</c> или <c>Chinese</c>.</summary>
        [JsonPropertyName("scoringRule")]
        public string? ScoringRule { get; init; }

        /// <summary>Фактический цвет игрока: <c>Black</c> или <c>White</c>.</summary>
        [JsonPropertyName("playerColor")]
        public string? PlayerColor { get; init; }

        /// <summary>Ходы партии в порядке игры.</summary>
        [JsonPropertyName("moves")]
        public List<string?>? Moves { get; init; }

        /// <summary>Накопленные секунды партии.</summary>
        [JsonPropertyName("elapsedSeconds")]
        public int? ElapsedSeconds { get; init; }

        /// <summary>Момент сохранения.</summary>
        [JsonPropertyName("savedAt")]
        public DateTimeOffset? SavedAt { get; init; }
    }
}

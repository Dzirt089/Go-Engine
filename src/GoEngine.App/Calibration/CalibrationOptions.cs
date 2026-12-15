using System.Globalization;
using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.App.Calibration;

/// <summary>Какие пары уровней играть в калибровке.</summary>
public enum CalibrationPairMode
{
    /// <summary>Все пары уровней лестницы.</summary>
    All,

    /// <summary>Только соседние уровни лестницы.</summary>
    Adjacent
}

/// <summary>Настройки ручного режима калибровки <c>--calibrate</c>.</summary>
/// <remarks>
/// Режим играет матрицу «уровень против уровня» с фиксированным seed. Значения по умолчанию
/// рассчитаны на 9×9: это полная матрица из задачи T-086. Разбор аргументов живёт здесь, а не
/// в голове Desktop, чтобы его можно было проверить тестами без запуска окна.
/// </remarks>
public sealed record CalibrationOptions
{
    /// <summary>Число партий на пару по умолчанию.</summary>
    public const int DefaultGames = 10;

    /// <summary>Верхняя граница числа партий на пару: прогон сверх неё — почти сутки self-play.</summary>
    /// <remarks>
    /// Полная матрица из 45 пар на 9×9 при бюджетах нейроуровней идёт часами, поэтому опечатка
    /// вроде <c>--games 1000000</c> должна останавливать прогон до старта, а не после суток.
    /// </remarks>
    public const int MaxGames = 100_000;

    /// <summary>Базовый seed по умолчанию: дата выдачи задачи T-086.</summary>
    public const int DefaultSeed = 20261213;

    /// <summary>Размер доски.</summary>
    public BoardSize Size { get; init; } = BoardSize.Size9;

    /// <summary>Число партий на каждую пару уровней.</summary>
    public int Games { get; init; } = DefaultGames;

    /// <summary>Какие пары уровней играть.</summary>
    public CalibrationPairMode Pairs { get; init; } = CalibrationPairMode.All;

    /// <summary>Базовый seed прогона: из него выводятся seed партий.</summary>
    public int Seed { get; init; } = DefaultSeed;

    /// <summary>Путь к CSV; <c>null</c> — путь по умолчанию <see cref="OutputPath"/>.</summary>
    public string? OutPath { get; init; }

    /// <summary>Загружена ли модель для выбранного размера доски.</summary>
    /// <remarks>
    /// Уровни с <see cref="DifficultyLevel.NeedsNetwork"/> без модели не создать: прогон
    /// помечает их «нет модели» и пропускает их пары, а не падает.
    /// </remarks>
    public bool NeuralModelAvailable { get; init; }

    /// <summary>Лестница уровней в порядке возрастания силы.</summary>
    /// <remarks>По умолчанию вся лестница; аргумент <c>--levels</c> сужает её до выбранных уровней.</remarks>
    public IReadOnlyList<DifficultyLevel> Levels { get; init; } = CalibrationLadder.All;

    /// <summary>Путь CSV с учётом значения по умолчанию.</summary>
    public string OutputPath =>
        OutPath ?? Path.Combine("artifacts", $"calibration-{Size.Value}x{Size.Value}.csv");

    /// <summary>Разбирает аргументы режима после ключа <c>--calibrate</c>.</summary>
    /// <param name="args">Аргументы без ключа режима.</param>
    /// <param name="options">Разобранные настройки при успехе.</param>
    /// <param name="error">Понятная причина отказа при ошибке; иначе пустая строка.</param>
    /// <returns><c>true</c>, если все аргументы распознаны и значения верны.</returns>
    /// <remarks>
    /// В отличие от проверочных режимов, здесь неизвестный аргумент — ошибка, а не повод молча
    /// открыть окно: калибровку запускают ради таблицы, и опечатка не должна стоить часов прогона.
    /// </remarks>
    public static bool TryParse(IReadOnlyList<string> args, out CalibrationOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(args);

        var size = BoardSize.Size9;
        var games = DefaultGames;
        var pairs = CalibrationPairMode.All;
        var seed = DefaultSeed;
        string? outPath = null;
        IReadOnlyList<DifficultyLevel> levels = CalibrationLadder.All;
        options = new CalibrationOptions();
        error = string.Empty;

        for (var index = 0; index < args.Count; index++)
        {
            var argument = args[index];

            switch (argument)
            {
                case "--size":
                    if (!TryTakeValue(args, ref index, argument, out var sizeText, out error))
                    {
                        return false;
                    }

                    if (!byte.TryParse(sizeText, NumberStyles.None, CultureInfo.InvariantCulture, out var sizeValue)
                        || sizeValue is not (9 or 13 or 19))
                    {
                        error = $"{argument}: ожидается 9, 13 или 19, получено «{sizeText}»";

                        return false;
                    }

                    size = new BoardSize(sizeValue);
                    break;

                case "--games":
                    if (!TryTakeValue(args, ref index, argument, out var gamesText, out error))
                    {
                        return false;
                    }

                    if (!int.TryParse(gamesText, NumberStyles.None, CultureInfo.InvariantCulture, out games)
                        || games <= 0
                        || games > MaxGames)
                    {
                        error = $"{argument}: ожидается число от 1 до {MaxGames}, получено «{gamesText}»";

                        return false;
                    }

                    break;

                case "--pairs":
                    if (!TryTakeValue(args, ref index, argument, out var pairsText, out error))
                    {
                        return false;
                    }

                    if (string.Equals(pairsText, "all", StringComparison.OrdinalIgnoreCase))
                    {
                        pairs = CalibrationPairMode.All;
                    }
                    else if (string.Equals(pairsText, "adjacent", StringComparison.OrdinalIgnoreCase))
                    {
                        pairs = CalibrationPairMode.Adjacent;
                    }
                    else
                    {
                        error = $"{argument}: ожидается all или adjacent, получено «{pairsText}»";

                        return false;
                    }

                    break;

                case "--seed":
                    if (!TryTakeValue(args, ref index, argument, out var seedText, out error))
                    {
                        return false;
                    }

                    if (!int.TryParse(seedText, NumberStyles.None, CultureInfo.InvariantCulture, out seed))
                    {
                        error = $"{argument}: ожидается целое неотрицательное число, получено «{seedText}»";

                        return false;
                    }

                    break;

                case "--out":
                    if (!TryTakeValue(args, ref index, argument, out var pathText, out error))
                    {
                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(pathText))
                    {
                        error = $"{argument}: ожидается путь к файлу";

                        return false;
                    }

                    outPath = pathText;
                    break;

                case "--levels":
                    if (!TryTakeValue(args, ref index, argument, out var levelsText, out error))
                    {
                        return false;
                    }

                    if (!TryParseLevels(levelsText, out levels, out error))
                    {
                        return false;
                    }

                    break;

                default:
                    error = $"неизвестный аргумент «{argument}»";

                    return false;
            }
        }

        options = new CalibrationOptions
        {
            Size = size,
            Games = games,
            Pairs = pairs,
            Seed = seed,
            OutPath = outPath,
            Levels = levels
        };

        return true;
    }

    /// <summary>Разбирает список уровней через запятую.</summary>
    /// <param name="text">Имена уровней, например <c>Kyu30,Kyu25</c>.</param>
    /// <param name="levels">Уровни при успехе.</param>
    /// <param name="error">Причина отказа; иначе пустая строка.</param>
    /// <returns><c>true</c>, если все имена известны и уровней не меньше двух.</returns>
    /// <remarks>
    /// Фильтр не входит в обязательный набор аргументов: он нужен, чтобы прогнать одну пару
    /// вместо всей лестницы (короткий смоук и точечные замеры B2). Имена сравниваются без учёта
    /// регистра, повтор не создаёт пару уровня с самим собой.
    /// </remarks>
    private static bool TryParseLevels(
        string text,
        out IReadOnlyList<DifficultyLevel> levels,
        out string error)
    {
        var parsed = new List<DifficultyLevel>();

        foreach (var name in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var level = CalibrationLadder.All.FirstOrDefault(
                candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));

            if (level is null)
            {
                levels = CalibrationLadder.All;
                error = $"--levels: неизвестный уровень «{name}»; известны: "
                    + string.Join(", ", CalibrationLadder.All.Select(candidate => candidate.Name));

                return false;
            }

            if (!parsed.Contains(level))
            {
                parsed.Add(level);
            }
        }

        if (parsed.Count < 2)
        {
            levels = CalibrationLadder.All;
            error = "--levels: нужно хотя бы два разных уровня";

            return false;
        }

        levels = parsed.AsReadOnly();
        error = string.Empty;

        return true;
    }

    /// <summary>Берёт значение аргумента, стоящее следующим в списке.</summary>
    /// <param name="args">Аргументы режима.</param>
    /// <param name="index">Индекс аргумента; при успехе сдвигается на значение.</param>
    /// <param name="option">Имя аргумента для сообщения об ошибке.</param>
    /// <param name="value">Значение аргумента при успехе.</param>
    /// <param name="error">Причина отказа при ошибке; иначе пустая строка.</param>
    /// <returns><c>true</c>, если значение найдено.</returns>
    /// <remarks>
    /// Значение, начинающееся с <c>--</c>, считается пропущенным: иначе `--out --games`
    /// записало бы таблицу в файл с именем «--games», а ошибку увидели бы только после прогона.
    /// </remarks>
    private static bool TryTakeValue(
        IReadOnlyList<string> args,
        ref int index,
        string option,
        out string value,
        out string error)
    {
        if (index + 1 >= args.Count || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            value = string.Empty;
            error = $"для аргумента «{option}» нужно значение";

            return false;
        }

        index++;
        value = args[index];
        error = string.Empty;

        return true;
    }
}

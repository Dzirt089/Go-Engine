using System.Globalization;
using GoEngine.AI;
using GoEngine.App.Calibration;
using GoEngine.Core;

namespace GoEngine.App.Strength;

/// <summary>Настройки ручного режима замера силы <c>--strength</c>.</summary>
/// <remarks>
/// Режим играет партии уровня приложения против внешнего эталона (KataGo Human SL) с
/// фиксированными seed, правилами и параметрами поиска. Значения по умолчанию заданы так,
/// чтобы команда без аргументов давала осмысленный короткий замер 13×13: 15 кю против
/// профиля <c>rank_15k</c>, две партии с чередованием цвета.
/// </remarks>
public sealed record StrengthOptions
{
    /// <summary>Число партий по умолчанию.</summary>
    public const int DefaultGames = 2;

    /// <summary>Верхняя граница числа партий: защита от опечатки перед долгим прогоном.</summary>
    public const int MaxGames = 1_000;

    /// <summary>Базовый seed по умолчанию: дата проверки 2026-12-18.</summary>
    public const int DefaultSeed = 20261218;

    /// <summary>Число визитов KataGo на ход по умолчанию: имитация ранга без глубокого поиска.</summary>
    public const int DefaultMaxVisits = 1;

    /// <summary>Верхняя граница числа визитов на ход.</summary>
    public const int MaxVisitsLimit = 1_000;

    /// <summary>Число потоков Eigen для KataGo по умолчанию.</summary>
    /// <remarks>
    /// Один поток выбран ради повторяемости: при нескольких потоках Eigen порядок сложений
    /// может меняться, и тот же seed даёт другую партию. Скорость на эталонных моделях
    /// приемлемая; <c>--eigen-threads</c> позволяет ускорить замер ценой детерминизма.
    /// </remarks>
    public const int DefaultEigenThreads = 1;

    /// <summary>Верхняя граница числа потоков Eigen.</summary>
    public const int MaxEigenThreads = 64;

    /// <summary>Профиль Human SL по умолчанию.</summary>
    public const string DefaultProfile = "rank_15k";

    /// <summary>Каталог отчётов по умолчанию (в git не входит).</summary>
    public static string DefaultOutputDirectory => Path.Combine("artifacts", "strength");

    /// <summary>Размер доски.</summary>
    public BoardSize Size { get; init; } = BoardSize.Size13;

    /// <summary>Уровень сложности приложения.</summary>
    public DifficultyLevel Level { get; init; } = DifficultyLevel.Kyu15;

    /// <summary>Профиль ранга KataGo Human SL, например <c>rank_15k</c>.</summary>
    public string Profile { get; init; } = DefaultProfile;

    /// <summary>Число партий.</summary>
    public int Games { get; init; } = DefaultGames;

    /// <summary>Базовый seed прогона: из него выводятся seed партий.</summary>
    public int Seed { get; init; } = DefaultSeed;

    /// <summary>Число визитов KataGo на ход.</summary>
    public int MaxVisits { get; init; } = DefaultMaxVisits;

    /// <summary>Число потоков Eigen для модели KataGo.</summary>
    public int EigenThreads { get; init; } = DefaultEigenThreads;

    /// <summary>Путь к CSV; <c>null</c> — путь по умолчанию <see cref="OutputPath"/>.</summary>
    public string? OutPath { get; init; }

    /// <summary>Путь к исполняемому файлу KataGo; <c>null</c> — взять из эталонного zip.</summary>
    public string? KataGoExecutable { get; init; }

    /// <summary>Путь к конфигу GTP; <c>null</c> — эталонный конфиг из репозитория.</summary>
    public string? KataGoConfig { get; init; }

    /// <summary>Путь к Human SL модели; <c>null</c> — эталонный файл из репозитория.</summary>
    public string? HumanModel { get; init; }

    /// <summary>Путь к обычной модели KataGo; <c>null</c> — эталонный файл из репозитория.</summary>
    public string? NormalModel { get; init; }

    /// <summary>Путь CSV с учётом значения по умолчанию.</summary>
    public string OutputPath =>
        OutPath ?? Path.Combine(
            DefaultOutputDirectory,
            $"strength-{Size.Value}x{Size.Value}-{Level.Name}-{Profile}.csv");

    /// <summary>Разбирает аргументы режима после ключа <c>--strength</c>.</summary>
    /// <param name="args">Аргументы без ключа режима.</param>
    /// <param name="options">Разобранные настройки при успехе.</param>
    /// <param name="error">Понятная причина отказа при ошибке; иначе пустая строка.</param>
    /// <returns><c>true</c>, если все аргументы распознаны и значения верны.</returns>
    /// <remarks>
    /// Разбор строгий: неизвестный аргумент — ошибка и код 1, чтобы опечатка не запускала
    /// длинный прогон и не открывала окно вместо таблицы.
    /// </remarks>
    public static bool TryParse(IReadOnlyList<string> args, out StrengthOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(args);

        var size = BoardSize.Size13;
        var level = DifficultyLevel.Kyu15;
        var profile = DefaultProfile;
        var games = DefaultGames;
        var seed = DefaultSeed;
        var maxVisits = DefaultMaxVisits;
        var eigenThreads = DefaultEigenThreads;
        string? outPath = null;
        string? kataGoExecutable = null;
        string? kataGoConfig = null;
        string? humanModel = null;
        string? normalModel = null;
        options = new StrengthOptions();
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

                case "--level":
                    if (!TryTakeValue(args, ref index, argument, out var levelText, out error))
                    {
                        return false;
                    }

                    var foundLevel = CalibrationLadder.All.FirstOrDefault(
                        candidate => string.Equals(candidate.Name, levelText, StringComparison.OrdinalIgnoreCase));

                    if (foundLevel is null)
                    {
                        error = $"{argument}: неизвестный уровень «{levelText}»; известны: "
                            + string.Join(", ", CalibrationLadder.All.Select(candidate => candidate.Name));

                        return false;
                    }

                    level = foundLevel;
                    break;

                case "--profile":
                    if (!TryTakeValue(args, ref index, argument, out var profileText, out error))
                    {
                        return false;
                    }

                    if (!IsValidProfile(profileText))
                    {
                        error = $"{argument}: ожидается профиль rank_*, preaz_* или proyear_*, получено «{profileText}»";

                        return false;
                    }

                    profile = profileText;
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

                case "--max-visits":
                    if (!TryTakeValue(args, ref index, argument, out var visitsText, out error))
                    {
                        return false;
                    }

                    if (!int.TryParse(visitsText, NumberStyles.None, CultureInfo.InvariantCulture, out maxVisits)
                        || maxVisits <= 0
                        || maxVisits > MaxVisitsLimit)
                    {
                        error = $"{argument}: ожидается число от 1 до {MaxVisitsLimit}, получено «{visitsText}»";

                        return false;
                    }

                    break;

                case "--eigen-threads":
                    if (!TryTakeValue(args, ref index, argument, out var threadsText, out error))
                    {
                        return false;
                    }

                    if (!int.TryParse(threadsText, NumberStyles.None, CultureInfo.InvariantCulture, out eigenThreads)
                        || eigenThreads <= 0
                        || eigenThreads > MaxEigenThreads)
                    {
                        error = $"{argument}: ожидается число от 1 до {MaxEigenThreads}, получено «{threadsText}»";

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

                case "--katago":
                    if (!TryTakeValue(args, ref index, argument, out var kataGoText, out error))
                    {
                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(kataGoText))
                    {
                        error = $"{argument}: ожидается путь к исполняемому файлу KataGo";

                        return false;
                    }

                    kataGoExecutable = kataGoText;
                    break;

                case "--katago-config":
                    if (!TryTakeValue(args, ref index, argument, out var configText, out error))
                    {
                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(configText))
                    {
                        error = $"{argument}: ожидается путь к конфигу GTP";

                        return false;
                    }

                    kataGoConfig = configText;
                    break;

                case "--human-model":
                    if (!TryTakeValue(args, ref index, argument, out var humanText, out error))
                    {
                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(humanText))
                    {
                        error = $"{argument}: ожидается путь к Human SL модели";

                        return false;
                    }

                    humanModel = humanText;
                    break;

                case "--normal-model":
                    if (!TryTakeValue(args, ref index, argument, out var normalText, out error))
                    {
                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(normalText))
                    {
                        error = $"{argument}: ожидается путь к обычной модели KataGo";

                        return false;
                    }

                    normalModel = normalText;
                    break;

                default:
                    error = $"неизвестный аргумент «{argument}»";

                    return false;
            }
        }

        options = new StrengthOptions
        {
            Size = size,
            Level = level,
            Profile = profile,
            Games = games,
            Seed = seed,
            MaxVisits = maxVisits,
            EigenThreads = eigenThreads,
            OutPath = outPath,
            KataGoExecutable = kataGoExecutable,
            KataGoConfig = kataGoConfig,
            HumanModel = humanModel,
            NormalModel = normalModel
        };

        return true;
    }

    /// <summary>Проверяет имя профиля Human SL.</summary>
    /// <param name="profile">Имя профиля.</param>
    /// <returns><c>true</c>, если профиль похож на допустимый профиль KataGo.</returns>
    private static bool IsValidProfile(string profile)
    {
        if (string.IsNullOrWhiteSpace(profile) || profile.Contains(',')
            || profile.Contains(' '))
        {
            return false;
        }

        foreach (var prefix in new[] { "rank_", "preaz_", "proyear_" })
        {
            if (profile.StartsWith(prefix, StringComparison.Ordinal) && profile.Length > prefix.Length)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Берёт значение аргумента, стоящее следующим в списке.</summary>
    /// <param name="args">Аргументы режима.</param>
    /// <param name="index">Индекс аргумента; при успехе сдвигается на значение.</param>
    /// <param name="option">Имя аргумента для сообщения об ошибке.</param>
    /// <param name="value">Значение аргумента при успехе.</param>
    /// <param name="error">Причина отказа при ошибке; иначе пустая строка.</param>
    /// <returns><c>true</c>, если значение найдено.</returns>
    /// <remarks>
    /// Значение, начинающееся с <c>--</c>, считается пропущенным: иначе <c>--out --games</c>
    /// записало бы таблицу в файл с именем «--games».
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

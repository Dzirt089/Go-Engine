using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.App.Calibration;

/// <summary>Лестница уровней сложности в порядке возрастания силы.</summary>
/// <remarks>
/// У <see cref="DifficultyLevel"/> нет публичного перечислителя: реестр <c>Enumeration</c>
/// закрыт. Поэтому лестница объявлена здесь явно — в том же порядке, в каком её предлагает
/// <c>LevelChooser</c> (T-034). Расхождение с реальным составом уровней поймает тест плана.
/// </remarks>
public static class CalibrationLadder
{
    /// <summary>Все уровни от слабейшего к сильнейшему.</summary>
    public static IReadOnlyList<DifficultyLevel> All { get; } =
    [
        DifficultyLevel.Kyu30,
        DifficultyLevel.Kyu25,
        DifficultyLevel.Kyu20,
        DifficultyLevel.Kyu15,
        DifficultyLevel.Kyu10,
        DifficultyLevel.Kyu8,
        DifficultyLevel.Kyu5,
        DifficultyLevel.Kyu1,
        DifficultyLevel.Dan1,
        DifficultyLevel.Dan5
    ];
}

/// <summary>Пара уровней для калибровочной партии.</summary>
/// <param name="Weaker">Слабейший уровень пары.</param>
/// <param name="Stronger">Сильнейший уровень пары.</param>
public sealed record CalibrationPair(DifficultyLevel Weaker, DifficultyLevel Stronger)
{
    /// <summary>Подпись пары для таблицы и CSV: слабейший-сильнейший.</summary>
    public string Label => $"{Weaker.Name}-{Stronger.Name}";
}

/// <summary>Одна партия плана калибровки.</summary>
/// <param name="Pair">Пара уровней.</param>
/// <param name="Index">Номер партии в паре, начиная с нуля.</param>
/// <param name="Seed">Seed партии, выведенный из базового seed.</param>
/// <param name="Black">Уровень, играющий чёрными.</param>
/// <param name="White">Уровень, играющий белыми.</param>
public sealed record CalibrationGame(
    CalibrationPair Pair,
    int Index,
    int Seed,
    DifficultyLevel Black,
    DifficultyLevel White)
{
    /// <summary>Цвет, которым играет сильнейший уровень пары.</summary>
    public StoneColor StrongerColor => Black == Pair.Stronger ? StoneColor.Black : StoneColor.White;

    /// <summary>Запас в очках с точки зрения сильнейшего уровня пары.</summary>
    /// <param name="score">Счёт партии; <c>null</c>, если партия закончилась сдачей.</param>
    /// <returns>
    /// Разница очков со знаком сильнейшего; <c>null</c>, если счёта нет.
    /// </returns>
    /// <remarks>
    /// Сильный чёрными получает <c>Black - White</c>, белыми — <c>White - Black</c>.
    /// Победа сильного всегда даёт плюс, поражение — минус, независимо от того,
    /// кому достался первый ход. Винрейт этого перекоса не различает, поэтому вторая
    /// метрика калибровки считается в очках.
    /// </remarks>
    public double? StrongerMargin(Score? score)
    {
        if (score is not { } value)
        {
            return null;
        }

        var blackMargin = value.Black - value.White;

        return StrongerColor == StoneColor.Black ? blackMargin : -blackMargin;
    }
}

/// <summary>План калибровки: пары уровней, партии, seed и чередование цветов.</summary>
/// <remarks>
/// План чистый и детерминированный: тот же список уровней, режим пар, число партий и базовый
/// seed дают тот же список партий. Время и случайные числа сюда не попадают, поэтому план
/// проверяется тестами без единой сыгранной партии.
/// </remarks>
public static class CalibrationPlan
{
    /// <summary>Строит пары уровней в порядке силы.</summary>
    /// <param name="levels">Уровни; порядок во входе не важен.</param>
    /// <param name="mode">Все пары или только соседние.</param>
    /// <returns>Пары от слабейшего уровня к сильнейшему.</returns>
    public static IReadOnlyList<CalibrationPair> Pairs(
        IReadOnlyList<DifficultyLevel> levels,
        CalibrationPairMode mode)
    {
        ArgumentNullException.ThrowIfNull(levels);

        var ladder = levels
            .OrderByDescending(level => level.RankKyu)
            .ThenBy(level => level.Id)
            .ToArray();
        var pairs = new List<CalibrationPair>();

        for (var weakerIndex = 0; weakerIndex < ladder.Length; weakerIndex++)
        {
            var lastStronger = mode == CalibrationPairMode.Adjacent
                ? Math.Min(weakerIndex + 1, ladder.Length - 1)
                : ladder.Length - 1;

            for (var strongerIndex = weakerIndex + 1; strongerIndex <= lastStronger; strongerIndex++)
            {
                pairs.Add(new CalibrationPair(ladder[weakerIndex], ladder[strongerIndex]));
            }
        }

        return pairs.AsReadOnly();
    }

    /// <summary>Строит партии всех пар с seed и чередованием цветов.</summary>
    /// <param name="levels">Уровни; порядок во входе не важен.</param>
    /// <param name="mode">Все пары или только соседние.</param>
    /// <param name="gamesPerPair">Число партий на каждую пару.</param>
    /// <param name="baseSeed">Базовый seed прогона.</param>
    /// <returns>Партии в порядке пар и номеров внутри пары.</returns>
    public static IReadOnlyList<CalibrationGame> Games(
        IReadOnlyList<DifficultyLevel> levels,
        CalibrationPairMode mode,
        int gamesPerPair,
        int baseSeed)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gamesPerPair);
        ArgumentOutOfRangeException.ThrowIfNegative(baseSeed);

        var games = new List<CalibrationGame>();

        foreach (var pair in Pairs(levels, mode))
        {
            for (var index = 0; index < gamesPerPair; index++)
            {
                games.Add(CreateGame(pair, index, baseSeed));
            }
        }

        return games.AsReadOnly();
    }

    /// <summary>Строит одну партию пары: seed и цвет сильнейшего зависят от номера.</summary>
    /// <param name="pair">Пара уровней.</param>
    /// <param name="index">Номер партии в паре, начиная с нуля.</param>
    /// <param name="baseSeed">Базовый seed прогона.</param>
    /// <returns>Партия с детерминированным seed и чередованием цветов.</returns>
    /// <remarks>
    /// Чётные партии сильнейший играет чёрными, нечётные — белыми: перекос первого хода
    /// не превращается в перекос винрейта. Seed смешивает базовый seed, ранги обоих уровней
    /// и номер партии, поэтому он не зависит от порядка перебора пар.
    /// </remarks>
    public static CalibrationGame CreateGame(CalibrationPair pair, int index, int baseSeed)
    {
        ArgumentNullException.ThrowIfNull(pair);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfNegative(baseSeed);

        var strongerIsBlack = index % 2 == 0;

        return new CalibrationGame(
            pair,
            index,
            DeriveSeed(baseSeed, pair, index),
            strongerIsBlack ? pair.Stronger : pair.Weaker,
            strongerIsBlack ? pair.Weaker : pair.Stronger);
    }

    /// <summary>Смешивает базовый seed с парой и номером партии.</summary>
    /// <param name="baseSeed">Базовый seed прогона.</param>
    /// <param name="pair">Пара уровней.</param>
    /// <param name="index">Номер партии в паре.</param>
    /// <returns>Неотрицательный seed для <see cref="Random"/> и <c>SelfPlayHarness</c>.</returns>
    /// <remarks>
    /// <c>string.GetHashCode</c> здесь не годится: он рандомизирован между процессами, и прогон
    /// перестал бы быть воспроизводимым. FNV-подобное смешивание даёт одно и то же число
    /// на одной версии кода.
    /// </remarks>
    private static int DeriveSeed(int baseSeed, CalibrationPair pair, int index)
    {
        unchecked
        {
            var state = (uint)baseSeed;
            state = Mix(state, (uint)pair.Stronger.Id);
            state = Mix(state, (uint)pair.Weaker.Id);
            state = Mix(state, (uint)index);

            return (int)(state & 0x7FFF_FFFF);
        }
    }

    /// <summary>Один шаг смешивания: XOR и умножение на простое число FNV-1a.</summary>
    /// <param name="state">Текущее состояние.</param>
    /// <param name="value">Добавляемое значение.</param>
    /// <returns>Новое состояние.</returns>
    private static uint Mix(uint state, uint value) => (state ^ value) * 16777619u;
}

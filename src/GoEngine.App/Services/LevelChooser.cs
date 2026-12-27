using System.Globalization;
using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.App.Services;

/// <summary>Какие уровни AI предлагать для выбранной доски и что делать с выбором, ставшим недоступным.</summary>
/// <remarks>
/// Ступени с обязательной сетью (1 и 5 кю, 5 дан) показываются только тогда, когда для выбранной
/// доски есть модель (<c>DECISIONS.md</c>, D-039): основная сеть годится для 13×13 и 19×19,
/// для 9×9 нужна специализированная. 1 дан сети не требует: он доступен на любой доске и без
/// модели играет перебором три секунды. Что именно доступно, решает голова — она знает каталог
/// и профили, а сюда передаётся готовый ответ «есть ли модель для этого размера».
/// Логика вынесена из диалога настроек: у окна её не проверить тестами, а здесь — можно.
/// <para>
/// Подписи уровней собраны для игрока, а не для разработчика: ранг и одно понятное слово
/// о движке. Аббревиатуры и числа итераций из подписей убраны по жалобе пользователя:
/// «Соперник 25 кю · MCTS с сетью 13×13 · 2 итерации» ничего не объясняет и переносится
/// на две строки. Честность при этом не теряется: ранги откалиброваны под выбранную доску
/// и модель (T-088, D-163), а подпись называет движок фактический — тот, который действительно
/// сядет играть (D-048). Без модели ранги остаются номинальными: уровень играет перебором.
/// </para>
/// </remarks>
public static class LevelChooser
{
    /// <summary>Уровни кю без обязательной сети: доступны на любой доске, играют сетью, когда она есть.</summary>
    private static readonly DifficultyLevel[] BaseKyuLevels =
    [
        DifficultyLevel.Kyu30,
        DifficultyLevel.Kyu25,
        DifficultyLevel.Kyu20,
        DifficultyLevel.Kyu15,
        DifficultyLevel.Kyu10,
        DifficultyLevel.Kyu8
    ];

    /// <summary>Ступени кю, которым нужна модель: 5 кю и 1 кю.</summary>
    private static readonly DifficultyLevel[] NeuralKyuLevels =
    [
        DifficultyLevel.Kyu5,
        DifficultyLevel.Kyu1
    ];

    /// <summary>Уровень, на который сбрасывается выбор, ставший недоступным.</summary>
    public static DifficultyLevel Fallback => DifficultyLevel.Kyu10;

    /// <summary>Перечисляет уровни, доступные для доски.</summary>
    /// <param name="size">Размер доски.</param>
    /// <param name="modelAvailableForSize">Нашлась ли модель для этого размера доски.</param>
    /// <returns>Уровни в порядке списка выбора.</returns>
    public static IReadOnlyList<DifficultyLevel> Available(BoardSize size, bool modelAvailableForSize)
    {
        ArgumentNullException.ThrowIfNull(size);

        // Ступени с обязательной сетью скрываются, если для этой доски нет модели: без неё
        // уровень не создать. 1 дан — MCTS: без модели он думает три секунды, поэтому доступен
        // всегда. Список идёт по рангам: кю, затем 1 дан и 5 дан.
        return modelAvailableForSize
            ? [.. BaseKyuLevels, .. NeuralKyuLevels, DifficultyLevel.Dan1, DifficultyLevel.Dan5]
            : [.. BaseKyuLevels, DifficultyLevel.Dan1];
    }

    /// <summary>Проверяет, доступен ли уровень для доски.</summary>
    /// <param name="level">Уровень.</param>
    /// <param name="size">Размер доски.</param>
    /// <param name="modelAvailableForSize">Нашлась ли модель для этого размера доски.</param>
    /// <returns><c>true</c>, если уровень можно предложить игроку.</returns>
    public static bool IsAvailable(DifficultyLevel level, BoardSize size, bool modelAvailableForSize)
    {
        ArgumentNullException.ThrowIfNull(level);

        return Available(size, modelAvailableForSize).Contains(level);
    }

    /// <summary>Возвращает уровень, если он доступен, иначе уровень сброса.</summary>
    /// <param name="selected">Выбранный уровень.</param>
    /// <param name="size">Размер доски.</param>
    /// <param name="modelAvailableForSize">Нашлась ли модель для этого размера доски.</param>
    /// <returns>Уровень, который можно использовать для этой доски.</returns>
    public static DifficultyLevel Resolve(DifficultyLevel selected, BoardSize size, bool modelAvailableForSize) =>
        IsAvailable(selected, size, modelAvailableForSize) ? selected : Fallback;

    /// <summary>Собирает подпись уровня без контекста доски: ранг и понятное имя движка.</summary>
    /// <param name="level">Уровень.</param>
    /// <returns>Например, «5 дан · нейросеть» или «10 кю · нейросеть или перебор».</returns>
    /// <remarks>
    /// Доски здесь нет, поэтому у уровней кю названы оба возможных движка: без контекста подпись
    /// не имеет права обещать сеть, которой может и не оказаться (D-048). Там, где доска известна
    /// (список уровней, панель партии), подпись собирает <see cref="Describe"/> — и называет один
    /// движок, который сядет играть.
    /// </remarks>
    public static string Label(DifficultyLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);

        return $"{Rank(level)} · {Engine(level)}";
    }

    /// <summary>Собирает подпись уровня для выбранной доски: ранг и движок, который сядет играть.</summary>
    /// <param name="level">Уровень.</param>
    /// <param name="size">Размер доски партии.</param>
    /// <param name="modelAvailableForSize">Есть ли модель для этого размера.</param>
    /// <returns>Например, «5 дан · нейросеть 13×13» или «20 кю · перебор».</returns>
    /// <remarks>
    /// Одна короткая строка: ранг, движок и — у сети — доска, под которую обучена модель (D-039).
    /// Прежняя подпись («MCTS с сетью 13×13 · 2 итерации») называла сокращение и служебное число
    /// и переносилась на две строки в узкой панели; игроку это ничего не объясняло. Бюджет поиска
    /// из подписи убран и по другой причине: силу ступени он не измеряет (D-043), поэтому для
    /// служебных нужд остался отдельный <see cref="Budget"/>. Движок назван фактический,
    /// а не предпочтительный: уровни кю играют сетью, когда модель для доски есть, и перебором,
    /// когда её нет (D-045, D-048).
    /// </remarks>
    public static string Describe(DifficultyLevel level, BoardSize size, bool modelAvailableForSize)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(size);

        return $"{Rank(level)} · {GameEngine(level, size, modelAvailableForSize)}";
    }

    /// <summary>Называет движок, который действительно сядет играть на этой доске.</summary>
    /// <param name="level">Уровень.</param>
    /// <param name="size">Размер доски партии.</param>
    /// <param name="modelAvailableForSize">Нашлась ли модель для этого размера.</param>
    /// <returns>«нейросеть 13×13», «перебор», «нейросеть недоступна» или имя движка уровня.</returns>
    /// <remarks>
    /// Ступеням с обязательной сетью (1 и 5 кю, 5 дан) модель нужна всегда: без неё уровень
    /// не создать, и подпись говорит это прямо. Остальные кю играют сетью лишь там, где модель
    /// нашлась, и перебором — где нет (D-045); 1 дан без модели думает перебором по времени.
    /// Подпись обязана называть фактический движок (D-048).
    /// </remarks>
    private static string GameEngine(DifficultyLevel level, BoardSize size, bool modelAvailableForSize)
    {
        if (level.NeedsNetwork)
        {
            return modelAvailableForSize ? Neural(size) : "нейросеть недоступна";
        }

        return modelAvailableForSize ? Neural(size) : "перебор";
    }

    /// <summary>Имя сетевого движка вместе с доской: модель обучена под конкретный размер (D-039).</summary>
    /// <param name="size">Размер доски партии.</param>
    /// <returns>Например, «нейросеть 13×13».</returns>
    private static string Neural(BoardSize size) => $"нейросеть {BoardSizes.Label(size)}";

    /// <summary>Число пробных партий словами: «1 доигрывание», «3 доигрывания», «25 доигрываний».</summary>
    /// <param name="count">Сколько партий доигрывает поиск на ход.</param>
    /// <returns>Подпись с правильным падежом.</returns>
    /// <remarks>
    /// Имя метода английское, как везде в коде движка, а текст — русский: заимствованное «playout»
    /// в подписи не попадает, потому что игроку оно ничего не говорит.
    /// </remarks>
    private static string PlayedOutGames(int count) =>
        $"{count} {Plural(count, "доигрывание", "доигрывания", "доигрываний")}";

    /// <summary>Выбирает форму слова по числу: 1 — «доигрывание», 2–4 — «доигрывания», иначе «доигрываний».</summary>
    /// <param name="count">Число.</param>
    /// <param name="one">Форма для одного.</param>
    /// <param name="few">Форма для двух–четырёх.</param>
    /// <param name="many">Форма для остальных.</param>
    /// <returns>Нужная форма слова.</returns>
    private static string Plural(int count, string one, string few, string many)
    {
        if (count % 100 is >= 11 and <= 14)
        {
            return many;
        }

        return (count % 10) switch
        {
            1 => one,
            >= 2 and <= 4 => few,
            _ => many
        };
    }

    /// <summary>Ранг уровня словами.</summary>
    /// <param name="level">Уровень.</param>
    /// <returns>Например, «10 кю» или «5 дан».</returns>
    public static string Rank(DifficultyLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);

        return level.RankKyu < 0 ? $"{-level.RankKyu} дан" : $"{level.RankKyu} кю";
    }

    /// <summary>Возвращает уровень по подписи ранга.</summary>
    /// <param name="rank">Например, «10 кю» или «5 дан».</param>
    /// <returns>Уровень или <c>null</c>, если подпись не распознана.</returns>
    /// <remarks>
    /// Нужно восстановлению снимка незавершённой партии: там ранг хранится той же подписью,
    /// что видит игрок в истории и в описании партии.
    /// </remarks>
    public static DifficultyLevel? TryParseRank(string? rank)
    {
        if (string.IsNullOrWhiteSpace(rank))
        {
            return null;
        }

        var parts = rank.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length != 2
            || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            || number <= 0)
        {
            return null;
        }

        int id;

        if (string.Equals(parts[1], "кю", StringComparison.Ordinal))
        {
            id = number;
        }
        else if (string.Equals(parts[1], "дан", StringComparison.Ordinal))
        {
            id = -number;
        }
        else
        {
            return null;
        }

        return Enumeration.TryFromId<DifficultyLevel>(id);
    }

    /// <summary>Чем играет уровень — понятными словами, без аббревиатур.</summary>
    /// <param name="level">Уровень.</param>
    /// <returns>«нейросеть» или «нейросеть или перебор».</returns>
    /// <remarks>
    /// Уровни кю играют сетью там, где для доски нашлась модель, а признака модели в этой
    /// подписи нет: поэтому у них названы оба движка. Обещать один из них значило бы повторить
    /// дефект D-048, когда подпись называла не тот движок, который садился играть. У ступеней
    /// с обязательной сетью подпись называет один фактический движок. Уровней без поиска
    /// в лестнице не осталось (D-056): без модели даже 1 дан думает перебором по времени.
    /// </remarks>
    public static string Engine(DifficultyLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);

        if (level.NeedsNetwork)
        {
            return "нейросеть";
        }

        return "нейросеть или перебор";
    }

    /// <summary>Чем ограничен поиск уровня: служебная подпись понятными словами.</summary>
    /// <param name="level">Уровень.</param>
    /// <returns>«2 с/ход», «12 доигрываний» или «по сети».</returns>
    /// <remarks>
    /// В интерфейс эта подпись не попадает: игроку число оценок или доигрываний ничего не говорит,
    /// а силу ступени оно не измеряет (D-043), поэтому в подписях уровня (<see cref="Label"/>,
    /// <see cref="Describe"/>) стоит только ранг и движок. Заимствованное «playout» заменено русским
    /// «доигрывание»: это и есть пробная партия, сыгранная до конца. У ступеней, которым сеть нужна
    /// всегда, бюджет — число её оценок на ход, но без доски оно бессмысленно, поэтому подпись
    /// называет только источник ограничения.
    /// </remarks>
    public static string Budget(DifficultyLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);

        if (level.TimeBudget is { } time)
        {
            return $"{time.TotalSeconds:0.#} с/ход";
        }

        if (level.PlayoutBudget > 0)
        {
            return PlayedOutGames(level.PlayoutBudget);
        }

        return "по сети";
    }
}

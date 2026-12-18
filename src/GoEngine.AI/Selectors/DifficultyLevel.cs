namespace GoEngine.AI;

using GoEngine.Core;

/// <summary>Уровень сложности AI: от 30 кю до 1 кю и ступени Дан; сильнейшие ступени играют с сетью.</summary>
/// <remarks>
/// <para>
/// Уровень задаёт вид селектора и его настройки. С загруженной моделью сила ступени берётся из
/// калиброванной таблицы <see cref="RankCalibration"/> по паре «ступень + размер доски»: число
/// итераций MCTS с сетью и доля случайности (T-088, D-163). Без модели уровни кю играют обычным
/// перебором по <see cref="PlayoutBudget"/> или <see cref="TimeBudget"/> и <see cref="RandomnessPercent"/>:
/// это аварийный путь, а не калиброванная сила.
/// </para>
/// <para>
/// <c>Id</c> уровня равен его рангу в кю, поэтому <c>Enumeration.FromId&lt;DifficultyLevel&gt;(15)</c>
/// даёт 15 кю. Чем больше кю, тем слабее игра. Все уровни кю играют поиском (MCTS): эвристики
/// и случайные ходы уступали поиску настолько, что слабые ступени выглядели «тупыми» рядом
/// с соседними (жалоба пользователя после живой игры). Ступени 1 и 5 кю требуют модель всегда;
/// остальные кю играют сетью, когда она есть для размера доски, и перебором, когда её нет.
/// 1 дан без модели думает три секунды, 5 дан играет только сетью.
/// </para>
/// </remarks>
public sealed class DifficultyLevel : Enumeration
{
    private DifficultyLevel(
        int id,
        string name,
        int rankKyu,
        SelectorKind kind,
        int playoutBudget,
        TimeSpan? timeBudget,
        double ucb1C,
        int randomnessPercent,
        PlayoutConfig playoutConfig)
        : base(id, name)
    {
        RankKyu = rankKyu;
        Kind = kind;
        PlayoutBudget = playoutBudget;
        TimeBudget = timeBudget;
        Ucb1C = ucb1C;
        RandomnessPercent = randomnessPercent;
        PlayoutConfig = playoutConfig;
    }

    /// <summary>Ранг в кю: больше — слабее. У уровней Дан ранг отрицательный.</summary>
    public int RankKyu { get; }

    /// <summary>Нужна ли уровню оценка нейросети.</summary>
    /// <remarks>
    /// Сеть обязательна для 1 и 5 кю и 5 дана: без модели такой уровень не создать. Для 13×13
    /// и 19×19 годится основная модель, для 9×9 — специализированная; нет модели под размер —
    /// отказ (<c>DECISIONS.md</c>, D-038, D-039). Остальные кю и 1 дан играют сетью, только
    /// когда модель для размера нашлась.
    /// </remarks>
    public bool NeedsNetwork => Kind == SelectorKind.Neural;

    /// <summary>Вид селектора уровня.</summary>
    public SelectorKind Kind { get; }

    /// <summary>Бюджет playout'ов MCTS без модели; 0 — уровень думает по времени или играет только сетью.</summary>
    /// <remarks>Это параметр аварийного перебора без модели, а не калиброванная сила (T-088).</remarks>
    public int PlayoutBudget { get; }

    /// <summary>Бюджет времени на ход у уровней, которые думают по времени без сети, или <c>null</c>.</summary>
    /// <remarks>Это параметр аварийного перебора без модели, а не калиброванная сила (T-088).</remarks>
    public TimeSpan? TimeBudget { get; }

    /// <summary>Коэффициент исследования UCB1 для уровня.</summary>
    public double Ucb1C { get; }

    /// <summary>Доля случайных ходов в процентах на аварийном пути без модели.</summary>
    /// <remarks>
    /// С загруженной моделью доля случайности берётся из <see cref="RankCalibration.For"/> по паре
    /// «ступень + доска» (T-088); это значение остаётся для перебора, когда модели нет.
    /// </remarks>
    public int RandomnessPercent { get; }

    /// <summary>Настройки playout'ов MCTS.</summary>
    public PlayoutConfig PlayoutConfig { get; }

    /// <summary>30 кю: две итерации поиска без модели; больше половины ходов — наугад.</summary>
    /// <remarks>
    /// Случайный ход здесь тоже проходит через тактический предохранитель и правила конца партии:
    /// уровень ошибается, но не подставляет группы и не доедает свою территорию. С моделью силу
    /// задаёт калибровка: слабее всех ступеней на каждой доске (T-088).
    /// </remarks>
    public static DifficultyLevel Kyu30 { get; } = new(
        30, nameof(Kyu30), 30, SelectorKind.Mcts, 2, null, MctsConfig.DefaultUcb1C, 60, PlayoutConfig.Default);

    /// <summary>25 кю: перебор чуть глубже, случайность заметно ниже; с моделью слабее 20 кю.</summary>
    public static DifficultyLevel Kyu25 { get; } = new(
        25, nameof(Kyu25), 25, SelectorKind.Mcts, 8, null, MctsConfig.DefaultUcb1C, 35, PlayoutConfig.Default);

    /// <summary>20 кю: перебор видит ближайшую тактику, случайность небольшая.</summary>
    public static DifficultyLevel Kyu20 { get; } = new(
        20, nameof(Kyu20), 20, SelectorKind.Mcts, 24, null, MctsConfig.DefaultUcb1C, 15, PlayoutConfig.Default);

    /// <summary>15 кю: короткий, но настоящий поиск; с моделью сила — из калиброванной таблицы.</summary>
    public static DifficultyLevel Kyu15 { get; } = new(
        15, nameof(Kyu15), 15, SelectorKind.Mcts, 48, null, MctsConfig.DefaultUcb1C, 8, PlayoutConfig.Default);

    /// <summary>10 кю: целевой уровень первой версии — секунда на ход без модели.</summary>
    public static DifficultyLevel Kyu10 { get; } = new(
        10, nameof(Kyu10), 10, SelectorKind.Mcts, 0, TimeSpan.FromMilliseconds(1000), MctsConfig.DefaultUcb1C, 8,
        PlayoutConfig.Default);

    /// <summary>8 кю: две секунды на ход без модели.</summary>
    public static DifficultyLevel Kyu8 { get; } = new(
        8, nameof(Kyu8), 8, SelectorKind.Mcts, 0, TimeSpan.FromMilliseconds(2000), MctsConfig.DefaultUcb1C, 3,
        PlayoutConfig.Default);

    /// <summary>5 кю: младшая ступень с обязательной сетью; сила с моделью — из калиброванной таблицы.</summary>
    /// <remarks>
    /// Сеть обязательна (D-038): без модели уровень не создать. Силу ступени на каждой доске задаёт
    /// <see cref="RankCalibration"/> (T-088); прежняя конфигурация 26/21/15 принадлежит истории
    /// и заменена калибровкой.
    /// </remarks>
    public static DifficultyLevel Kyu5 { get; } = new(
        5, nameof(Kyu5), 5, SelectorKind.Neural, 0, null, MctsConfig.DefaultUcb1C, 20, PlayoutConfig.Default);

    /// <summary>1 кю: старшая ступень кю с обязательной сетью; сила с моделью — из калиброванной таблицы.</summary>
    /// <remarks>
    /// Ступени с обязательной сетью — 1 кю, 5 кю и 5 дан — играют только с моделью под размер
    /// доски. Ранги откалиброваны под текущие модели и доски (T-088, D-163); без модели эти
    /// ступени не создаются (D-038, D-039). В интерфейсе рядом с рангом стоит движок — понятным
    /// словом, без числа итераций (жалоба 2026-09-30).
    /// </remarks>
    public static DifficultyLevel Kyu1 { get; } = new(
        1, nameof(Kyu1), 1, SelectorKind.Neural, 0, null, MctsConfig.DefaultUcb1C, 10, PlayoutConfig.Default);

    /// <summary>1 дан: три секунды без модели; с моделью сила — из калиброванной таблицы.</summary>
    /// <remarks>
    /// Сеть не обязательна: с моделью уровень играет по калиброванной силе, без неё — перебор
    /// три секунды на ход. Ранг и имя не менялись (T-086).
    /// </remarks>
    public static DifficultyLevel Dan1 { get; } = new(
        -1, nameof(Dan1), -1, SelectorKind.Mcts, 0, TimeSpan.FromMilliseconds(3000), MctsConfig.DefaultUcb1C, 0,
        PlayoutConfig.Default);

    /// <summary>5 дан: сильнейшая ступень; с моделью — самая сильная калиброванная конфигурация.</summary>
    public static DifficultyLevel Dan5 { get; } = new(
        -5, nameof(Dan5), -5, SelectorKind.Neural, 0, null, MctsConfig.DefaultUcb1C, 0, PlayoutConfig.Default);

    /// <summary>Создаёт селектор этого уровня.</summary>
    /// <param name="random">Источник случайности; в тестах — с фиксированным seed.</param>
    /// <param name="boardSize">Размер доски партии: от него зависит калиброванная сила и наличие модели.</param>
    /// <param name="evaluator">Оценка позиции нейросетью.</param>
    /// <param name="modelsDirectory">Каталог файлов моделей.</param>
    /// <returns>Селектор, играющий на уровне.</returns>
    /// <remarks>
    /// Единственная точка создания селектора — <see cref="AiFactory.Create"/>; уровень лишь
    /// передаёт ему свои настройки.
    /// </remarks>
    public IMoveSelector CreateSelector(
        Random random,
        BoardSize? boardSize = null,
        IPositionEvaluator? evaluator = null,
        string? modelsDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(random);

        return AiFactory.Create(this, random, boardSize, evaluator, modelsDirectory);
    }
}

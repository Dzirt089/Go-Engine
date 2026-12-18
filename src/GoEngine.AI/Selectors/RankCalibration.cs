namespace GoEngine.AI;

using GoEngine.Core;

/// <summary>Калиброванная сила ступеней по доскам: единая таблица для сетевого пути.</summary>
/// <remarks>
/// <para>
/// Таблица — единственная точка правды о силе нейросетевого уровня: <see cref="AiFactory"/>
/// берёт из неё итерации MCTS с сетью и долю случайности. Ключ — имя ступени и размер доски:
/// 9×9 калибруется под специализированную модель <c>kata9x9-finetuned</c>, 13×13 и 19×19 —
/// под основную <c>kata1-b28c512nbt</c> (D-039, D-163). 13×13 и 19×19 используют одну модель,
/// но калибруются отдельно: переносить числа между ними без замера нельзя.
/// </para>
/// <para>
/// Таблица откалибрована под текущие файлы моделей (T-088); при смене модели или появлении
/// второй модели на той же доске нужна перекалибровка и расширение ключа. Слой <c>AI</c>
/// не знает про ONNX и файлы: соответствие «размер → модель» проверяется тестом через
/// <c>ModelProfiles.FindForBoardSize</c>.
/// </para>
/// </remarks>
public static class RankCalibration
{
    /// <summary>Ступени лестницы в порядке возрастания силы: от 30 кю до 5 дана.</summary>
    public static IReadOnlyList<DifficultyLevel> Ladder { get; } =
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

    /// <summary>Стартовая таблица итераций MCTS с сетью по лестнице (в порядке <see cref="Ladder"/>).</summary>
    private static readonly int[] StartIterations = [1, 2, 3, 4, 6, 8, 12, 18, 24, 32];

    /// <summary>Стартовая таблица случайности по лестнице (в порядке <see cref="Ladder"/>).</summary>
    private static readonly int[] StartRandomness = [60, 35, 15, 10, 8, 4, 2, 1, 0, 0];

    /// <summary>Размеры доски приложения, для которых задана таблица.</summary>
    private static readonly int[] BoardSides = [9, 13, 19];

    /// <summary>Таблица «ступень + доска → сила».</summary>
    private static readonly Dictionary<(string Level, int Side), LevelStrength> Table = BuildTable();

    /// <summary>Возвращает калиброванную силу ступени на доске.</summary>
    /// <param name="level">Ступень лестницы.</param>
    /// <param name="size">Размер доски партии.</param>
    /// <returns>Итерации MCTS с сетью и доля случайности для пары.</returns>
    /// <exception cref="ArgumentNullException">Ступень или размер доски не заданы.</exception>
    /// <exception cref="DomainException">Для пары нет записи в таблице: инвариант таблицы нарушен.</exception>
    public static LevelStrength For(DifficultyLevel level, BoardSize size)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(size);

        return Table.TryGetValue((level.Name, size.Value), out var strength)
            ? strength
            : throw new DomainException($"Нет калиброванной силы для уровня {level.Name} на доске {size}.");
    }

    /// <summary>Собирает таблицу из стартовых лестниц для трёх досок.</summary>
    /// <returns>Таблица «имя ступени + сторона доски → сила».</returns>
    private static Dictionary<(string Level, int Side), LevelStrength> BuildTable()
    {
        var table = new Dictionary<(string Level, int Side), LevelStrength>();

        foreach (var side in BoardSides)
        {
            for (var index = 0; index < Ladder.Count; index++)
            {
                table[(Ladder[index].Name, side)] = new LevelStrength(StartIterations[index], StartRandomness[index]);
            }
        }

        return table;
    }
}

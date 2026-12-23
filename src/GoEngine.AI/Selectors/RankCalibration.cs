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
    public static IReadOnlyList<DifficultyLevel> Ladder { get; } = Array.AsReadOnly<DifficultyLevel>(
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
    ]);

    /// <summary>Таблица итераций MCTS с сетью для 9×9 (модель <c>Finetuned9x9</c>), в порядке <see cref="Ladder"/>.</summary>
    private static readonly int[] Iterations9x9 = [1, 1, 2, 3, 4, 6, 6, 10, 10, 12];

    /// <summary>Таблица случайности для 9×9, в порядке <see cref="Ladder"/>.</summary>
    private static readonly int[] Randomness9x9 = [85, 60, 40, 25, 15, 8, 6, 5, 2, 0];

    /// <summary>Таблица итераций для 13×13 (модель <c>Main19x19</c>), в порядке <see cref="Ladder"/>.</summary>
    private static readonly int[] Iterations13x13 = [1, 1, 2, 3, 4, 5, 6, 7, 10, 12];

    /// <summary>Таблица случайности для 13×13, в порядке <see cref="Ladder"/>.</summary>
    private static readonly int[] Randomness13x13 = [60, 45, 25, 10, 10, 8, 5, 4, 3, 2];

    /// <summary>Таблица итераций для 19×19 (модель <c>Main19x19</c>), в порядке <see cref="Ladder"/>.</summary>
    private static readonly int[] Iterations19x19 = [1, 1, 1, 1, 2, 2, 3, 4, 5, 7];

    /// <summary>Таблица случайности для 19×19, в порядке <see cref="Ladder"/>.</summary>
    private static readonly int[] Randomness19x19 = [70, 55, 35, 28, 22, 15, 9, 6, 6, 2];

    /// <summary>Таблица «ступень + доска → сила».</summary>
    private static readonly Dictionary<(string Level, int Side), LevelStrength> Table = BuildTable();

    /// <summary>Возвращает калиброванную силу ступени на доске.</summary>
    /// <param name="level">Ступень лестницы.</param>
    /// <param name="size">Размер доски партии.</param>
    /// <returns>Итерации MCTS с сетью и доля случайности для пары.</returns>
    /// <exception cref="ArgumentNullException">Ступень не задана.</exception>
    /// <exception cref="DomainException">Для пары нет записи в таблице: инвариант таблицы нарушен
    /// или размер доски недопустим.</exception>
    public static LevelStrength For(DifficultyLevel level, BoardSize size)
    {
        ArgumentNullException.ThrowIfNull(level);

        return Table.TryGetValue((level.Name, size.Value), out var strength)
            ? strength
            : throw new DomainException($"Нет калиброванной силы для уровня {level.Name} на доске {size}.");
    }

    /// <summary>Собирает таблицу из лестниц для трёх досок.</summary>
    /// <returns>Таблица «имя ступени + сторона доски → сила».</returns>
    private static Dictionary<(string Level, int Side), LevelStrength> BuildTable()
    {
        var table = new Dictionary<(string Level, int Side), LevelStrength>();

        AddBoard(table, BoardSize.Size9.Value, Iterations9x9, Randomness9x9);
        AddBoard(table, BoardSize.Size13.Value, Iterations13x13, Randomness13x13);
        AddBoard(table, BoardSize.Size19.Value, Iterations19x19, Randomness19x19);

        return table;
    }

    /// <summary>Добавляет в таблицу строки одной доски.</summary>
    /// <param name="table">Таблица «имя ступени + сторона доски → сила».</param>
    /// <param name="side">Сторона доски.</param>
    /// <param name="iterations">Итерации MCTS с сетью в порядке <see cref="Ladder"/>.</param>
    /// <param name="randomness">Доля случайности в порядке <see cref="Ladder"/>.</param>
    private static void AddBoard(
        Dictionary<(string Level, int Side), LevelStrength> table,
        int side,
        int[] iterations,
        int[] randomness)
    {
        if (iterations.Length != Ladder.Count || randomness.Length != Ladder.Count)
        {
            throw new DomainException(
                $"Таблицы для доски {side} должны совпадать с лестницей из {Ladder.Count} ступеней: "
                + $"итераций {iterations.Length}, случайности {randomness.Length}.");
        }

        for (var index = 0; index < Ladder.Count; index++)
        {
            table[(Ladder[index].Name, side)] = new LevelStrength(iterations[index], randomness[index]);
        }
    }
}

namespace GoEngine.AI;

using GoEngine.Core;

/// <summary>Единая точка входа: селектор по уровню сложности.</summary>
/// <remarks>
/// Вид селектора задаётся <see cref="DifficultyLevel.Kind"/>: поиск или поиск с сетью.
/// Магических строк нет — только элементы перечислений (<c>AGENTS.md</c>, п. 11).
/// </remarks>
public static class AiFactory
{
    /// <summary>Создаёт селектор для уровня.</summary>
    /// <param name="level">Уровень сложности.</param>
    /// <param name="random">Источник случайности; в тестах — с фиксированным seed.</param>
    /// <param name="boardSize">Размер доски партии: от него зависят калиброванная сила и наличие модели.</param>
    /// <param name="evaluator">Оценка позиции нейросетью: нужна ступеням с обязательной сетью.</param>
    /// <param name="modelsDirectory">Каталог с файлами моделей: из него оценщик берёт модель для доски.</param>
    /// <returns>Селектор, играющий на уровне.</returns>
    /// <exception cref="ArgumentNullException">Уровень или источник случайности не задан.</exception>
    /// <exception cref="ArgumentException">Каталог моделей задан пустой строкой или пробелами.</exception>
    /// <exception cref="AiException">У уровня неизвестный вид селектора.</exception>
    /// <exception cref="DomainException">Ступени нужна модель, но размер доски, оценщик или каталог
    /// не переданы либо модели под этот размер нет.</exception>
    /// <remarks>
    /// Модель обязательна для 5 дана, 1 и 5 кю: без неё селектор не создать, и это ожидаемый отказ
    /// (D-038, D-039). 1 дан сети не требует — с моделью он играет по калиброванной силе, без неё
    /// перебирает три секунды. Остальные кю играют сетью, когда модель для размера доски нашлась,
    /// и обычным MCTS, когда её нет. С моделью итерации и доля случайности берутся из
    /// <see cref="RankCalibration"/> для пары «ступень + доска» (T-088, D-163).
    /// </remarks>
    public static IMoveSelector Create(
        DifficultyLevel level,
        Random random,
        BoardSize? boardSize = null,
        IPositionEvaluator? evaluator = null,
        string? modelsDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(random);

        if (modelsDirectory is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(modelsDirectory);
        }

        if (level.NeedsNetwork)
        {
            return CreateNeural(level, random, boardSize, evaluator, modelsDirectory);
        }

        if (level.Kind == SelectorKind.Mcts)
        {
            var policy = new PlayoutPolicy(level.PlayoutConfig);

            // Уровни кю играют сетью, когда для размера доски есть модель: случайные доигрывания
            // при малом бюджете не видят тактику и подставляют группы (жалоба пользователя),
            // а сеть даёт и приоритеты, и оценку. Нет модели — MCTS по playout'ам или по времени.
            // Сила с сетью — из калиброванной таблицы по паре «ступень + доска» (T-088, D-163):
            // итерации в итерациях, поэтому партия детерминирована, а время хода зависит от доски.
            if (evaluator is not null
                && modelsDirectory is not null
                && boardSize is not null
                && evaluator.LoadModelForBoardSize(boardSize.Value.Value, modelsDirectory))
            {
                var strength = RankCalibration.For(level, boardSize.Value);

                return new MctsMoveSelector(
                    random,
                    policy,
                    new MctsConfig(strength.NeuralIterations, level.Ucb1C),
                    strength.RandomnessPercent,
                    evaluator: evaluator);
            }

            var config = level.TimeBudget is { } time
                ? new MctsConfig(time, level.Ucb1C)
                : new MctsConfig(level.PlayoutBudget, level.Ucb1C);

            return new MctsMoveSelector(random, policy, config, level.RandomnessPercent);
        }

        throw new AiException($"Уровень {level.Name} ссылается на неизвестный вид селектора {level.Kind.Name}.");
    }

    /// <summary>Создаёт селектор уровня, который играет с нейросетью.</summary>
    /// <param name="level">Уровень сложности.</param>
    /// <param name="random">Источник случайности.</param>
    /// <param name="boardSize">Размер доски партии.</param>
    /// <param name="evaluator">Оценка позиции нейросетью.</param>
    /// <param name="modelsDirectory">Каталог с файлами моделей.</param>
    /// <returns>Селектор MCTS с оценкой сети.</returns>
    /// <exception cref="DomainException">Размер доски или каталог не указаны, оценка не передана
    /// либо для размера нет модели.</exception>
    /// <remarks>
    /// Какую модель брать для какого размера, решает таблица профилей (D-039): основная сеть
    /// годится для 13×13 и 19×19, для 9×9 нужна специализированная. Нет модели под размер —
    /// уровень с сетью недоступен, и это ожидаемый отказ, а не ошибка программиста (D-038).
    /// </remarks>
    private static IMoveSelector CreateNeural(
        DifficultyLevel level,
        Random random,
        BoardSize? boardSize,
        IPositionEvaluator? evaluator,
        string? modelsDirectory)
    {
        if (boardSize is null)
        {
            throw new DomainException($"Уровень {level.Name} играет с сетью: нужен размер доски партии (D-038).");
        }

        if (evaluator is null)
        {
            throw new DomainException($"Уровню {level.Name} нужна загруженная модель нейросети.");
        }

        if (modelsDirectory is null)
        {
            throw new DomainException($"Уровню {level.Name} нужен каталог моделей нейросети.");
        }

        var size = boardSize.Value;

        if (!evaluator.LoadModelForBoardSize(size.Value, modelsDirectory))
        {
            throw new DomainException($"Нет модели нейросети для доски {size}: выберите другую доску или уровень кю (D-039).");
        }

        // Сила ступени с сетью — из калиброванной таблицы по паре «ступень + доска» (T-088, D-163):
        // один вызов сети на итерацию, поэтому время хода зависит от доски, а сила — нет.
        var strength = RankCalibration.For(level, size);

        return new MctsMoveSelector(
            random,
            new PlayoutPolicy(level.PlayoutConfig),
            new MctsConfig(strength.NeuralIterations, level.Ucb1C),
            strength.RandomnessPercent,
            evaluator: evaluator);
    }
}
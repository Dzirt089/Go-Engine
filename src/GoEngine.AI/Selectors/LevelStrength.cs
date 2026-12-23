namespace GoEngine.AI;

/// <summary>Калиброванная сила ступени на доске: итерации MCTS с сетью и доля случайных ходов.</summary>
/// <remarks>
/// Пара значений — единственное, чем отличаются ступени на сетевом пути: сеть одна, а число
/// просмотренных вариантов и намеренных ошибок задают силу ступени. Значения привязаны к доске
/// и к текущим файлам моделей: при смене модели нужна перекалибровка (T-088, D-163).
/// </remarks>
public readonly record struct LevelStrength
{
    /// <summary>Шкала процентов: доля случайности задаётся в процентах.</summary>
    private const int PercentScale = 100;

    /// <summary>Создаёт калиброванную силу ступени.</summary>
    /// <param name="neuralIterations">Число итераций MCTS с сетью на ход; положительное.</param>
    /// <param name="randomnessPercent">Доля случайных ходов до поиска, 0…100 процентов.</param>
    /// <exception cref="ArgumentOutOfRangeException">Итераций не положительное число или доля
    /// случайности вне диапазона 0…100.</exception>
    public LevelStrength(int neuralIterations, int randomnessPercent)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(neuralIterations);
        ArgumentOutOfRangeException.ThrowIfNegative(randomnessPercent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(randomnessPercent, PercentScale);

        NeuralIterations = neuralIterations;
        RandomnessPercent = randomnessPercent;
    }

    /// <summary>Число итераций MCTS с сетью на ход.</summary>
    public int NeuralIterations { get; }

    /// <summary>Доля случайных ходов до поиска в процентах, 0…100.</summary>
    public int RandomnessPercent { get; }
}

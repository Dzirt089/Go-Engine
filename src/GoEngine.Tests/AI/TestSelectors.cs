using GoEngine.AI;

namespace GoEngine.Tests;

/// <summary>Селекторы для проверок: поиск с предельно малым бюджетом и случайным выбором.</summary>
/// <remarks>
/// Нужны там, где раньше стоял удалённый эвристический селектор (D-088): проверкам важен не поиск,
/// а то, что ход проходит через политики движка — конец партии и пленных. Случайность 100 %
/// означает «выбирай из разрешённого наугад», а предохранитель включается флагом.
/// </remarks>
internal static class TestSelectors
{
    /// <summary>Доля случайности, при которой выбор полностью случаен.</summary>
    private const int FullRandomness = 100;

    /// <summary>Создаёт поиск с одной итерацией и полностью случайным выбором хода.</summary>
    /// <param name="seed">Зерно случайности.</param>
    /// <param name="guard">Включён ли тактический предохранитель.</param>
    /// <returns>Селектор для проверок политик.</returns>
    public static MctsMoveSelector GuardedRandom(int seed, bool guard) =>
        new MctsMoveSelector(
            new Random(seed),
            new PlayoutPolicy(),
            new MctsConfig(1, MctsConfig.DefaultUcb1C) { TacticalGuard = guard },
            FullRandomness);
}

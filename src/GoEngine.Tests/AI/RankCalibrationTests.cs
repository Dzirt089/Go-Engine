using GoEngine.AI;
using GoEngine.AI.Onnx;
using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Тесты таблицы калиброванной силы уровней по доскам (T-088, D-163).</summary>
/// <remarks>
/// Таблица — единственный источник силы нейросетевого пути: <c>AiFactory</c> берёт из неё
/// число итераций и долю случайности. Монотонность по параметрам обязательна на каждой доске,
/// иначе лестница рангов снова начинает обещать не то, что играет.
/// </remarks>
public sealed class RankCalibrationTests
{
    /// <summary>Все размеры доски приложения.</summary>
    private static readonly BoardSize[] Sizes = [BoardSize.Size9, BoardSize.Size13, BoardSize.Size19];

    [Fact]
    public void Таблица_Покрывает_Все_Ступени_И_Доски()
    {
        Assert.Equal(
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
            ],
            RankCalibration.Ladder);

        Assert.All(
            RankCalibration.Ladder,
            level => Assert.All(Sizes, size =>
            {
                var strength = RankCalibration.For(level, size);

                Assert.True(strength.NeuralIterations > 0, $"{level.Name} {size}: итераций {strength.NeuralIterations}");
                Assert.InRange(strength.RandomnessPercent, 0, 100);
            }));
    }

    [Fact]
    public void Лестница_Монотонна_На_Каждой_Доске()
    {
        foreach (var size in Sizes)
        {
            var strengths = RankCalibration.Ladder
                .Select(level => RankCalibration.For(level, size))
                .ToList();

            for (var index = 1; index < strengths.Count; index++)
            {
                var weaker = strengths[index - 1];
                var stronger = strengths[index];
                var pair = $"{RankCalibration.Ladder[index - 1].Name}–{RankCalibration.Ladder[index].Name} на {size}";

                Assert.True(
                    stronger.NeuralIterations >= weaker.NeuralIterations,
                    $"{pair}: итерации убывают ({weaker.NeuralIterations} → {stronger.NeuralIterations})");
                Assert.True(
                    stronger.RandomnessPercent <= weaker.RandomnessPercent,
                    $"{pair}: случайность растёт ({weaker.RandomnessPercent}% → {stronger.RandomnessPercent}%)");
                Assert.True(
                    stronger != weaker,
                    $"{pair}: соседние ступени совпали ({weaker.NeuralIterations}/{weaker.RandomnessPercent}%)");
            }
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(1, -1)]
    [InlineData(1, 101)]
    public void LevelStrength_Отклоняет_Недопустимые_Значения(int iterations, int randomness)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LevelStrength(iterations, randomness));
    }

    [Fact]
    public void For_Отклоняет_Неизвестный_Уровень()
    {
        Assert.Throws<ArgumentNullException>(() => RankCalibration.For(null!, BoardSize.Size9));
    }

    [Fact]
    public void Доски_Соответствуют_Профилям_Моделей()
    {
        Assert.Same(ModelProfiles.Finetuned9x9, ModelProfiles.FindForBoardSize(9));
        Assert.Same(ModelProfiles.Main19x19, ModelProfiles.FindForBoardSize(13));
        Assert.Same(ModelProfiles.Main19x19, ModelProfiles.FindForBoardSize(19));
    }
}

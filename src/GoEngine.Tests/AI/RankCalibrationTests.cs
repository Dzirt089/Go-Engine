using System.Collections.ObjectModel;
using System.Reflection;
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
    public void Итерации_Не_Растут_С_Размером_Доски()
    {
        foreach (var level in RankCalibration.Ladder)
        {
            var small = RankCalibration.For(level, BoardSize.Size9).NeuralIterations;
            var medium = RankCalibration.For(level, BoardSize.Size13).NeuralIterations;
            var large = RankCalibration.For(level, BoardSize.Size19).NeuralIterations;

            Assert.True(
                large <= medium,
                $"{level.Name}: на 19×19 итераций {large} больше, чем на 13×13 ({medium})");
            Assert.True(
                medium <= small,
                $"{level.Name}: на 13×13 итераций {medium} больше, чем на 9×9 ({small})");
        }
    }

    [Theory]
    [InlineData("Kyu30", 9, 1, 85)]
    [InlineData("Kyu25", 9, 1, 60)]
    [InlineData("Kyu20", 9, 2, 40)]
    [InlineData("Kyu15", 9, 3, 25)]
    [InlineData("Kyu10", 9, 4, 15)]
    [InlineData("Kyu8", 9, 6, 8)]
    [InlineData("Kyu5", 9, 6, 6)]
    [InlineData("Kyu1", 9, 10, 5)]
    [InlineData("Dan1", 9, 10, 2)]
    [InlineData("Dan5", 9, 12, 0)]
    [InlineData("Kyu30", 13, 1, 60)]
    [InlineData("Kyu25", 13, 1, 45)]
    [InlineData("Kyu20", 13, 2, 25)]
    [InlineData("Kyu15", 13, 3, 10)]
    [InlineData("Kyu10", 13, 4, 10)]
    [InlineData("Kyu8", 13, 5, 8)]
    [InlineData("Kyu5", 13, 6, 5)]
    [InlineData("Kyu1", 13, 7, 4)]
    [InlineData("Dan1", 13, 10, 3)]
    [InlineData("Dan5", 13, 12, 2)]
    [InlineData("Kyu30", 19, 1, 70)]
    [InlineData("Kyu25", 19, 1, 55)]
    [InlineData("Kyu20", 19, 1, 35)]
    [InlineData("Kyu15", 19, 1, 28)]
    [InlineData("Kyu10", 19, 2, 22)]
    [InlineData("Kyu8", 19, 2, 15)]
    [InlineData("Kyu5", 19, 3, 9)]
    [InlineData("Kyu1", 19, 4, 6)]
    [InlineData("Dan1", 19, 5, 6)]
    [InlineData("Dan5", 19, 7, 2)]
    public void Значения_Таблицы_Зафиксированы(string levelName, int side, int iterations, int randomness)
    {
        // Значения сверены с отчётом калибровки T-088 (docs/tasks/T-088-rank-calibration.md).
        var level = DifficultyLevel.FromName<DifficultyLevel>(levelName);

        Assert.Equal(
            new LevelStrength(iterations, randomness),
            RankCalibration.For(level, new BoardSize((byte)side)));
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
    public void Ladder_Наружу_Только_Для_Чтения()
    {
        var ladder = RankCalibration.Ladder;

        Assert.IsType<ReadOnlyCollection<DifficultyLevel>>(ladder);
        Assert.Throws<NotSupportedException>(
            () => ((IList<DifficultyLevel>)ladder)[0] = DifficultyLevel.Dan5);
    }

    [Fact]
    public void For_На_Неинициализированной_Доске_Бросает_Доменное_Исключение()
    {
        Assert.Throws<DomainException>(() => RankCalibration.For(DifficultyLevel.Kyu30, default));
    }

    [Fact]
    public void AddBoard_Отклоняет_Таблицу_Не_Длины_Лестницы()
    {
        var addBoard = typeof(RankCalibration).GetMethod("AddBoard", BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(addBoard);

        var table = new Dictionary<(string Level, int Side), LevelStrength>();
        var side = (int)BoardSize.Size9.Value;
        var full = Enumerable.Repeat(1, RankCalibration.Ladder.Count).ToArray();
        int[] tooShort = [1];

        var shortIterations = Assert.Throws<TargetInvocationException>(() =>
            addBoard.Invoke(null, [table, side, tooShort, full]));
        var shortRandomness = Assert.Throws<TargetInvocationException>(() =>
            addBoard.Invoke(null, [table, side, full, tooShort]));

        Assert.IsType<DomainException>(shortIterations.InnerException);
        Assert.IsType<DomainException>(shortRandomness.InnerException);
    }

    [Fact]
    public void Доски_Соответствуют_Профилям_Моделей()
    {
        Assert.Same(ModelProfiles.Finetuned9x9, ModelProfiles.FindForBoardSize(9));
        Assert.Same(ModelProfiles.Main19x19, ModelProfiles.FindForBoardSize(13));
        Assert.Same(ModelProfiles.Main19x19, ModelProfiles.FindForBoardSize(19));
    }
}

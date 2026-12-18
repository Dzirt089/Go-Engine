using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты выбора уровней AI для доски — T-034, T-035 (D-038, D-039).</summary>
/// <remarks>
/// Ступени с обязательной сетью (1 и 5 кю, 5 дан) предлагаются тогда и только тогда, когда
/// для выбранной доски есть модель: основная сеть годится для 13×13 и 19×19, для 9×9 нужна
/// специализированная. 1 дан сети не требует и доступен без модели. Проверяется именно это
/// правило, а не конкретный размер доски.
/// </remarks>
public sealed class LevelChooserTests
{
    [Fact]
    public void Уровень_Дан_Доступен_Когда_Для_Размера_Есть_Модель()
    {
        Assert.Contains(DifficultyLevel.Dan5, LevelChooser.Available(BoardSize.Size19, true));
    }

    [Fact]
    public void Уровень_Дан_Доступен_И_На_9x9_Если_Модель_Есть()
    {
        // Специализированная модель делает 9×9 таким же полноправным размером (D-039).
        Assert.Contains(DifficultyLevel.Dan5, LevelChooser.Available(BoardSize.Size9, true));
    }

    [Fact]
    public void С_Моделью_Доступна_Вся_Лестница_Сети()
    {
        var options = LevelChooser.Available(BoardSize.Size13, true);

        Assert.Contains(DifficultyLevel.Kyu1, options);
        Assert.Contains(DifficultyLevel.Kyu5, options);
        Assert.Contains(DifficultyLevel.Dan5, options);
    }

    [Fact]
    public void Ступени_Лестницы_Различаются_Бюджетом_Итераций()
    {
        // Сила ступеней с сетью задаётся калиброванной таблицей: итерации растут от Kyu5 к Dan5
        // на каждой доске (T-088, D-163).
        foreach (var size in new[] { BoardSize.Size9, BoardSize.Size13, BoardSize.Size19 })
        {
            Assert.True(
                RankCalibration.For(DifficultyLevel.Dan5, size).NeuralIterations
                > RankCalibration.For(DifficultyLevel.Kyu1, size).NeuralIterations);
            Assert.True(
                RankCalibration.For(DifficultyLevel.Kyu1, size).NeuralIterations
                > RankCalibration.For(DifficultyLevel.Kyu5, size).NeuralIterations);
        }
    }

    [Fact]
    public void Без_Модели_Для_Размера_Ступени_С_Сетью_Скрыты()
    {
        var options = LevelChooser.Available(BoardSize.Size9, false);

        Assert.DoesNotContain(DifficultyLevel.Dan5, options);
        Assert.DoesNotContain(DifficultyLevel.Kyu5, options);
    }

    [Fact]
    public void Dan1_Доступен_Без_Модели()
    {
        Assert.Contains(DifficultyLevel.Dan1, LevelChooser.Available(BoardSize.Size9, false));
    }

    [Fact]
    public void Уровни_Кю_Без_Обязательной_Сети_Доступны_На_Любой_Доске()
    {
        Assert.Contains(DifficultyLevel.Kyu8, LevelChooser.Available(BoardSize.Size9, false));
    }

    [Fact]
    public void Недоступный_Уровень_Сбрасывается_На_10_Кю()
    {
        Assert.Equal(DifficultyLevel.Kyu10, LevelChooser.Resolve(DifficultyLevel.Dan5, BoardSize.Size9, false));
        Assert.Equal(DifficultyLevel.Kyu10, LevelChooser.Resolve(DifficultyLevel.Kyu5, BoardSize.Size9, false));
    }

    [Fact]
    public void Dan1_Остаётся_Выбранным_Без_Модели()
    {
        Assert.Equal(DifficultyLevel.Dan1, LevelChooser.Resolve(DifficultyLevel.Dan1, BoardSize.Size9, false));
    }

    [Fact]
    public void Доступный_Уровень_Остаётся_Выбранным()
    {
        Assert.Equal(DifficultyLevel.Kyu15, LevelChooser.Resolve(DifficultyLevel.Kyu15, BoardSize.Size9, false));
    }

    [Fact]
    public void Уровень_Дан_Остаётся_Выбранным_При_Наличии_Модели()
    {
        Assert.Equal(DifficultyLevel.Dan5, LevelChooser.Resolve(DifficultyLevel.Dan5, BoardSize.Size19, true));
    }

    [Fact]
    public void Подпись_Уровня_Дан_Не_Содержит_Зауми()
    {
        // Даны играют только сетью, поэтому второй движок в подписи не упоминается.
        // Жалоба 2026-09-30: игроку непонятны «MCTS» и число итераций — подпись называет
        // ранг и понятное слово «нейросеть».
        var label = LevelChooser.Label(DifficultyLevel.Dan5);

        Assert.StartsWith("5 дан", label, StringComparison.Ordinal);
        Assert.Contains("нейросеть", label, StringComparison.Ordinal);
    }

    [Fact]
    public void Подпись_Уровня_Кю_Называет_Оба_Движка()
    {
        // Без доски неизвестно, нашлась ли модель (D-045), поэтому названы оба движка:
        // обещать один значило бы повторить дефект D-048.
        var label = LevelChooser.Label(DifficultyLevel.Kyu10);

        Assert.StartsWith("10 кю", label, StringComparison.Ordinal);
        Assert.Contains("нейросеть или перебор", label, StringComparison.Ordinal);
    }

    [Fact]
    public void Точная_Подпись_Уровня_Кю_Без_Модели_Называет_Перебор()
    {
        // Доска известна и модели для неё нет: движок называется один — перебор.
        // Служебных чисел (итераций, playout'ов, секунд) в подписи нет: жалоба 2026-09-30.
        var label = LevelChooser.Describe(DifficultyLevel.Kyu10, BoardSize.Size9, false);

        Assert.Equal("10 кю · перебор", label);
    }

    [Fact]
    public void Точная_Подпись_Уровня_Кю_С_Моделью_Называет_Доску()
    {
        // Модель обучена под конкретный размер (D-039), поэтому у сети стоит доска.
        var label = LevelChooser.Describe(DifficultyLevel.Kyu25, BoardSize.Size13, true);

        Assert.Equal("25 кю · нейросеть 13×13", label);
    }

    [Fact]
    public void Подпись_Kyu5_Называет_Только_Сеть()
    {
        // 5 кю требует модель всегда: второго движка у ступени нет (T-086).
        Assert.Equal("5 кю · нейросеть", LevelChooser.Label(DifficultyLevel.Kyu5));
    }

    [Fact]
    public void Точная_Подпись_Dan1_Без_Модели_Называет_Перебор()
    {
        // 1 дан — MCTS: без модели он думает перебором три секунды (T-086).
        Assert.Equal("1 дан · перебор", LevelChooser.Describe(DifficultyLevel.Dan1, BoardSize.Size9, false));
    }
}

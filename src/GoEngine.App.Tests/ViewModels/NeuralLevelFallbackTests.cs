using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

using static GoEngine.App.Tests.TestViewModel;

namespace GoEngine.App.Tests;

/// <summary>Тесты уровней Дан в интерфейсе — T-034, D-038.</summary>
/// <remarks>
/// Интерфейс не должен срывать партию из-за настроек, которые сам же и не предлагает:
/// ступени с обязательной сетью (1 и 5 кю, 5 дан) без загруженной модели или на доске 9×9
/// заменяются на 10 кю. 1 дан сети не требует: без модели он играет перебором и остаётся
/// доступным (T-086).
/// </remarks>
public sealed class NeuralLevelFallbackTests
{
    [Fact]
    public void Белый_Игрок_Не_Ходит_До_Явного_Старта()
    {
        // Главный экран Home не должен показывать уже начатую партию, даже если сохранён
        // цвет «белые»: конструктор модели не имеет права запускать AI.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.White, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(Seed));

        Assert.Equal("0", model.MoveNumber);
        Assert.False(model.IsGameStarted);
        Assert.True(model.IsFirstMove);
    }

    [Fact]
    public void Уровень_Дан_Без_Модели_Не_Срывает_Партию()
    {
        // Игрок белыми: первый ход за AI, и без оценщика он обязан откатиться на уровень кю.
        var settings = AppSettings.From(BoardSize.Size19, DifficultyLevel.Dan5, StoneColor.White, Komi.For19x19);

        var model = new MainViewModel(settings, new Random(Seed));
        model.StartGame();

        Assert.Equal("1", model.MoveNumber);
    }

    [Fact]
    public void Уровень_Дан_На_Доске_9x9_Не_Срывает_Партию()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);

        var model = new MainViewModel(settings, new Random(Seed), new FakeEvaluator());
        model.StartGame();

        Assert.Equal("1", model.MoveNumber);
    }

    [Fact]
    public void Уровень_Дан_С_Моделью_Ходит_На_19x19()
    {
        var settings = AppSettings.From(BoardSize.Size19, DifficultyLevel.Dan5, StoneColor.White, Komi.For19x19);

        var model = new MainViewModel(settings, new Random(Seed), new FakeEvaluator());
        model.StartGame();

        Assert.Equal("1", model.MoveNumber);
    }

    [Fact]
    public void Kyu5_Без_Модели_Скрыт_В_Списке()
    {
        // 5 кю теперь нейроуровень: без модели он не создаётся и не предлагается (T-086).
        var settings = AppSettings.From(BoardSize.Size19, DifficultyLevel.Kyu5, StoneColor.White, Komi.For19x19);

        var model = new MainViewModel(settings, new Random(Seed));

        Assert.DoesNotContain(DifficultyLevel.Kyu5, model.LevelOptions);
    }

    [Fact]
    public void Kyu5_Без_Модели_Не_Срывает_Партию()
    {
        // Сохранённый выбор 5 кю без модели откатывается на 10 кю, как и другие ступени с сетью.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu5, StoneColor.White, Komi.For9x9);

        var model = new MainViewModel(settings, new Random(Seed));
        model.StartGame();

        Assert.Equal("1", model.MoveNumber);
    }

    [Fact]
    public void Dan1_Без_Модели_Доступен_В_Списке()
    {
        // 1 дан — MCTS: без модели он играет перебором, поэтому не скрывается (T-086).
        var settings = AppSettings.From(BoardSize.Size19, DifficultyLevel.Dan1, StoneColor.White, Komi.For19x19);

        var model = new MainViewModel(settings, new Random(Seed));

        Assert.Contains(DifficultyLevel.Dan1, model.LevelOptions);
    }
}

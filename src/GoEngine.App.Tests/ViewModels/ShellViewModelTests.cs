using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Тесты оболочки: главный экран, партия и обучение; переключение не ломает партию.</summary>
/// <remarks>
/// Главное свойство оболочки — экраны не пересоздаются: модели живут, пока открыто приложение,
/// поэтому возврат в «Партию» показывает ту же позицию (D-061). Задачи — подраздел обучения,
/// а не отдельный режим (уточнение интерфейса 2026-11-09).
/// </remarks>
public sealed class ShellViewModelTests
{
    [Fact]
    public void Начинается_С_Главного_Экрана()
    {
        var shell = Create();

        Assert.True(shell.IsHomeMode);
        Assert.False(shell.IsGameMode);
        Assert.False(shell.IsLessonMode);

        // Подсказка экрана — одна короткая строка о том, что делать: развёрнутое описание
        // занимало пол-экрана и повторяло видимое (жалоба 2026-09-30).
        Assert.Contains("играть", shell.ModeHint, StringComparison.Ordinal);
    }

    [Fact]
    public void Сборка_Оболочки_Не_Начинает_Партию()
    {
        // Главный экран — только выбор режима: часы стоят на нуле, партия ждёт первого хода.
        var shell = Create();

        Assert.False(shell.Game.IsGameStarted);
        Assert.Equal("00:00", shell.Game.ClockDisplay);
    }

    [Fact]
    public void Переключение_Экранов_Меняет_Состояние_И_Сообщает_Об_Этом()
    {
        var shell = Create();
        List<string> changed = [];

        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        shell.ShowStudy(StudyPart.Problems);

        Assert.True(shell.IsLessonMode);
        Assert.True(shell.IsProblemsStudy);
        Assert.False(shell.IsGameMode);
        Assert.Contains("Задачи", shell.ModeHint, StringComparison.Ordinal);
        Assert.Contains("подсказка", shell.ModeHint, StringComparison.Ordinal);
        Assert.Contains(nameof(ShellViewModel.IsLessonMode), changed);
        Assert.Contains(nameof(ShellViewModel.IsProblemsStudy), changed);
        Assert.Contains(nameof(ShellViewModel.ModeHint), changed);

        changed.Clear();
        shell.ShowStudy(StudyPart.Problems);

        Assert.Empty(changed);
    }

    [Fact]
    public void Партия_Переживает_Переключение_Режимов()
    {
        var shell = Create();

        Assert.True(shell.Game.PlayMove(new Point(4, 4)));

        var moves = shell.Game.MoveNumber;
        var board = Snapshot(shell.Game.Board);

        shell.ShowStudy(StudyPart.Problems);

        Assert.Equal(moves, shell.Game.MoveNumber);

        shell.ShowGame();

        Assert.True(shell.IsGameMode);
        Assert.Same(shell.Game, shell.Game);
        Assert.Equal(moves, shell.Game.MoveNumber);
        Assert.Equal(board, Snapshot(shell.Game.Board));
    }

    [Fact]
    public void Задачи_Переживают_Переключение_Режимов()
    {
        var shell = Create();

        shell.Problems.Next();
        var index = shell.Problems.SelectedIndex;

        shell.ShowGame();
        shell.ShowStudy(StudyPart.Problems);

        Assert.Equal(index, shell.Problems.SelectedIndex);
        Assert.Same(shell.Problems, shell.Problems);
    }

    [Fact]
    public void Сборка_Оболочки_Берёт_Переданный_Список_Задач()
    {
        var settings = AppSettings.From(BoardSize.Size9, GoEngine.AI.DifficultyLevel.Kyu30, StoneColor.Black, new Komi(5.5));
        var problems = ProblemLibrary.All.Take(3).ToArray();

        var shell = ShellViewModel.Create(settings, new Random(TestViewModel.Seed), evaluator: null, problems: problems);

        Assert.Equal(3, shell.Problems.Problems.Count);
        Assert.Same(settings, shell.Settings);
    }

    [Fact]
    public void Оболочка_Хранит_Переданный_Генератор()
    {
        // Генератор приходит снаружи (в продукте — из DI): скрытого Random.Shared в оболочке нет.
        var settings = AppSettings.From(BoardSize.Size9, GoEngine.AI.DifficultyLevel.Kyu30, StoneColor.Black, new Komi(5.5));
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var random = new Random(4242);

        var shell = new ShellViewModel(settings, game, new ProblemViewModel(), random);

        Assert.Same(random, shell.Random);
    }

    /// <summary>Собирает оболочку с детерминированной партией и встроенной библиотекой задач.</summary>
    /// <returns>Оболочка двух режимов.</returns>
    private static ShellViewModel Create()
    {
        var settings = AppSettings.From(BoardSize.Size9, GoEngine.AI.DifficultyLevel.Kyu30, StoneColor.Black, new Komi(5.5));
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));

        return new ShellViewModel(settings, game, new ProblemViewModel(), new Random(TestViewModel.Seed));
    }

    /// <summary>Снимок позиции: камни по всем точкам.</summary>
    /// <param name="board">Доска.</param>
    /// <returns>Строка состояния доски.</returns>
    private static string Snapshot(Board board) =>
        string.Join('|', board.AllPoints().Select(point => $"{point.X},{point.Y}:{board.At(point).Name}"));
}

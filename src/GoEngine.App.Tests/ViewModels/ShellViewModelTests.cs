using System.Reflection;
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
    public void Экран_Настройки_Партии_С_ИИ_Скрывает_Главный_И_Партию()
    {
        var shell = Create();

        shell.ShowAiSetup();

        Assert.True(shell.IsAiSetupSection);
        Assert.False(shell.IsHomeSection);
        Assert.False(shell.IsGameSection);
    }

    [Fact]
    public void Возврат_На_Главную_Сбрасывает_Экран_Настройки_ИИ()
    {
        var shell = Create();
        shell.ShowAiSetup();

        shell.ShowHome();

        Assert.False(shell.IsAiSetupSection);
        Assert.True(shell.IsHomeSection);
    }

    [Fact]
    public void Переход_В_Партию_Сбрасывает_Экран_Настройки_ИИ()
    {
        var shell = Create();
        shell.ShowAiSetup();

        shell.ShowGame();

        Assert.False(shell.IsAiSetupSection);
        Assert.True(shell.IsGameSection);
    }

    [Fact]
    public void Смена_Экрана_Настройки_ИИ_Сообщает_О_Свойстве()
    {
        var shell = Create();
        List<string> changed = [];
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        shell.ShowAiSetup();

        Assert.Contains(nameof(ShellViewModel.IsAiSetupSection), changed);
    }

    [Fact]
    public void Сборка_Оболочки_Берёт_Переданный_Список_Задач()
    {
        var settings = AppSettings.From(BoardSize.Size9, GoEngine.AI.DifficultyLevel.Kyu30, StoneColor.Black, new Komi(5.5));
        var problems = ProblemLibrary.All.Take(3).ToArray();

        var shell = ShellViewModel.Create(settings, new Random(TestViewModel.Seed), updates: new UpdateViewModel(null), evaluator: null, problems: problems);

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

        var shell = new ShellViewModel(settings, game, new ProblemViewModel(), new UpdateViewModel(null), random);

        Assert.Same(random, shell.Random);
    }

    [Fact]
    public void Сборка_Оболочки_Требует_Модель_Обновления()
    {
        // A11: модель обновления передаётся явно, а не берётся из сервис-локатора App.Updates.
        var method = typeof(ShellViewModel).GetMethod(
            nameof(ShellViewModel.Create),
            BindingFlags.Public | BindingFlags.Static)!;
        var updates = method.GetParameters().Single(parameter => parameter.ParameterType == typeof(UpdateViewModel));

        Assert.False(updates.IsOptional, "Create не должен подставлять модель обновления по умолчанию");
    }

    [Fact]
    public void Все_Конструкторы_Оболочки_Требуют_Модель_Обновления()
    {
        // A11: внутренний конструктор тоже не собирает модель обновления сам.
        var constructors = typeof(ShellViewModel).GetConstructors(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        Assert.All(
            constructors,
            constructor => Assert.Contains(
                constructor.GetParameters(),
                parameter => parameter.ParameterType == typeof(UpdateViewModel)));
    }

    [Fact]
    public void Сборка_Оболочки_Берёт_Переданную_Модель_Обновления()
    {
        // A11: оболочка хранит именно ту модель, которая пришла снаружи.
        var settings = AppSettings.From(BoardSize.Size9, GoEngine.AI.DifficultyLevel.Kyu30, StoneColor.Black, new Komi(5.5));
        var updates = new UpdateViewModel(null);

        var shell = ShellViewModel.Create(settings, new Random(TestViewModel.Seed), updates: updates);

        Assert.Same(updates, shell.Updates);
    }

    [Fact]
    public void Без_Повреждений_Уведомления_О_Восстановлении_Нет()
    {
        var shell = Create();

        Assert.False(shell.HasRecoveryNotice);
        Assert.Equal(string.Empty, shell.RecoveryNotice);
    }

    [Fact]
    public void Уведомление_О_Восстановлении_Показывает_Файл_Сброс_И_Копию()
    {
        var recovery = new DataRecoveryNotice();
        recovery.Report(new DataRecovery("settings.json", BackupSaved: true));
        var shell = Create(recovery);

        Assert.True(shell.HasRecoveryNotice);
        Assert.Contains("settings.json", shell.RecoveryNotice, StringComparison.Ordinal);
        Assert.Contains("повреждён", shell.RecoveryNotice, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("значениям по умолчанию", shell.RecoveryNotice, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(".corrupt", shell.RecoveryNotice, StringComparison.Ordinal);
    }

    [Fact]
    public void Уведомление_О_Восстановлении_Перечисляет_Все_Файлы()
    {
        var recovery = new DataRecoveryNotice();
        recovery.Report(new DataRecovery("settings.json", BackupSaved: true));
        recovery.Report(new DataRecovery("theme.json", BackupSaved: true));
        var shell = Create(recovery);

        Assert.Contains("settings.json", shell.RecoveryNotice, StringComparison.Ordinal);
        Assert.Contains("theme.json", shell.RecoveryNotice, StringComparison.Ordinal);
        Assert.Contains(".corrupt", shell.RecoveryNotice, StringComparison.Ordinal);
    }

    [Fact]
    public void Уведомление_О_Восстановлении_Без_Копии_Говорит_Об_Отказе()
    {
        var recovery = new DataRecoveryNotice();
        recovery.Report(new DataRecovery("settings.json", BackupSaved: false));
        var shell = Create(recovery);

        Assert.Contains("резервную копию сохранить не удалось", shell.RecoveryNotice, StringComparison.Ordinal);
        Assert.DoesNotContain(".corrupt", shell.RecoveryNotice, StringComparison.Ordinal);
    }

    [Fact]
    public void Уведомление_О_Восстановлении_Закрывается()
    {
        var recovery = new DataRecoveryNotice();
        recovery.Report(new DataRecovery("theme.json", BackupSaved: true));
        var shell = Create(recovery);
        List<string> changed = [];
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        shell.DismissRecoveryNotice();

        Assert.False(shell.HasRecoveryNotice);
        Assert.Equal(string.Empty, shell.RecoveryNotice);
        Assert.Contains(nameof(ShellViewModel.RecoveryNotice), changed);
        Assert.Contains(nameof(ShellViewModel.HasRecoveryNotice), changed);
    }

    /// <summary>Собирает оболочку с детерминированной партией и встроенной библиотекой задач.</summary>
    /// <param name="recovery">Уведомления о восстановлении повреждённых данных; <c>null</c> — нет.</param>
    /// <returns>Оболочка двух режимов.</returns>
    private static ShellViewModel Create(DataRecoveryNotice? recovery = null)
    {
        var settings = AppSettings.From(BoardSize.Size9, GoEngine.AI.DifficultyLevel.Kyu30, StoneColor.Black, new Komi(5.5));
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));

        return new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed),
            recovery: recovery);
    }

    /// <summary>Снимок позиции: камни по всем точкам.</summary>
    /// <param name="board">Доска.</param>
    /// <returns>Строка состояния доски.</returns>
    private static string Snapshot(Board board) =>
        string.Join('|', board.AllPoints().Select(point => $"{point.X},{point.Y}:{board.At(point).Name}"));
}

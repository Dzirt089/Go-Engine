using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Multiplayer;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Tests;

/// <summary>Тесты оценщика хода, цены хода и подсказки в партии с ИИ.</summary>
/// <remarks>
/// Модель представления создаётся с подставным оценщиком и временным каталогом моделей:
/// фоновая оценка идёт через тот же путь, что в приложении, но без ONNX Runtime и файла модели.
/// Контекст синхронизации в проверках пустой, поэтому публикация результата из фоновой задачи
/// выполняется сразу и проверки не ждут диспетчер.
/// </remarks>
public sealed class GameEvaluationTests : IDisposable
{
    private readonly string? _previousModelsDirectory;
    private readonly SynchronizationContext? _previousContext;

    /// <summary>Готовит окружение: каталог моделей задан, контекст синхронизации пуст.</summary>
    public GameEvaluationTests()
    {
        _previousModelsDirectory = global::GoEngine.App.App.ModelsDirectory;
        _previousContext = SynchronizationContext.Current;
        global::GoEngine.App.App.ModelsDirectory = "models";
        SynchronizationContext.SetSynchronizationContext(null);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        global::GoEngine.App.App.ModelsDirectory = _previousModelsDirectory;
        SynchronizationContext.SetSynchronizationContext(_previousContext);
    }

    [Fact]
    public async Task Оценка_и_лучший_ход_появляются_после_старта_партии_с_ИИ()
    {
        var evaluator = new FixedEvaluator(win: 0.54, bestIndex: 40);
        var model = CreateModel(evaluator);

        model.StartGame();
        await AwaitEvaluationAsync(model);

        Assert.Equal("Оценка: 54% за чёрных · лучший ход E5", model.GameEvaluationText);
        Assert.Equal("54% за чёрных", model.DetailsEvaluationText);
        Assert.Equal("E5", model.DetailsBestMoveText);
        Assert.Equal("—", model.DetailsMoveCostText);
        Assert.True(model.IsGameEvaluationVisible);
        Assert.False(model.IsGameEvaluating);
        Assert.Equal(1, evaluator.Loads);
    }

    [Fact]
    public async Task Фоновая_публикация_и_уведомление_экрана_не_меняют_вид_одновременно()
    {
        using var evaluator = new GatedEvaluator();
        var model = CreateModel(evaluator);

        model.StartGame();
        await evaluator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var active = 0;
        var maxActive = 0;
        var calls = 0;
        using var backgroundEntered = new ManualResetEventSlim();

        model.StateChanged += (_, _) =>
        {
            var now = Interlocked.Increment(ref active);

            int current;
            while ((current = Volatile.Read(ref maxActive)) < now
                && Interlocked.CompareExchange(ref maxActive, now, current) != current)
            {
            }

            if (Interlocked.Increment(ref calls) == 1)
            {
                // Фоновая публикация держит подписчика, пока экран пробует уведомить вид сам.
                backgroundEntered.Set();
                Thread.Sleep(250);
            }

            Interlocked.Decrement(ref active);
        };

        evaluator.Release();

        Assert.True(backgroundEntered.Wait(TimeSpan.FromSeconds(10)), "публикация оценки не дошла до подписчика");

        model.ToggleHint();

        Assert.Equal(1, Volatile.Read(ref maxActive));
        Assert.True(Volatile.Read(ref calls) >= 2, "уведомление экрана не дошло до подписчика");
    }

    [Fact]
    public async Task Во_время_расчёта_показывается_Идёт_расчёт_без_ложных_значений()
    {
        using var evaluator = new GatedEvaluator();
        var model = CreateModel(evaluator);

        model.StartGame();
        await evaluator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(model.IsGameEvaluating);
        Assert.Equal("Идёт расчёт", model.GameEvaluationText);
        Assert.Equal("Идёт расчёт", model.DetailsEvaluationText);
        Assert.Equal("—", model.DetailsBestMoveText);

        evaluator.Release();
        await AwaitEvaluationAsync(model);

        Assert.False(model.IsGameEvaluating);
        Assert.Equal("Оценка: 50% за чёрных · лучший ход E5", model.GameEvaluationText);
        Assert.Equal("50% за чёрных", model.DetailsEvaluationText);
        Assert.Equal("E5", model.DetailsBestMoveText);
    }

    [Fact]
    public async Task Во_время_хода_ИИ_оценка_не_запускается_и_ждёт_очереди_игрока()
    {
        using var evaluator = new ControllableEvaluator();
        var model = CreateModel(evaluator, level: DifficultyLevel.Dan5);

        model.StartGame();
        await AwaitEvaluationAsync(model);
        evaluator.Hold();

        var turn = model.PlayMoveAsync(new Point(4, 4));
        await evaluator.Blocked.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(model.IsThinking, $"ИИ не думает: ход={model.MoveNumber}, очередь={model.ToMove}");
        Assert.False(model.IsGameEvaluating, "оценка идёт во время хода ИИ");
        Assert.Equal(string.Empty, model.GameEvaluationText);
        Assert.Null(model.ActiveGameEvaluationCancellation);

        evaluator.Release();
        Assert.True(await turn.WaitAsync(TimeSpan.FromSeconds(10)), "ход ИИ не завершился");
        await AwaitEvaluationAsync(model);

        Assert.StartsWith("Оценка: ", model.GameEvaluationText, StringComparison.Ordinal);
        Assert.StartsWith("Ваш ход E5:", model.MoveCostText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Устаревший_результат_не_заменяет_оценку_новой_партии()
    {
        using var evaluator = new StaleEvaluator();
        var model = CreateModel(evaluator);

        model.StartGame();
        await evaluator.FirstStarted.WaitAsync(TimeSpan.FromSeconds(10));
        var oldTask = model.ActiveGameEvaluationTask;
        Assert.NotNull(oldTask);

        model.StartGame();
        var currentTask = model.ActiveGameEvaluationTask;
        Assert.NotNull(currentTask);
        Assert.NotSame(oldTask, currentTask);
        await currentTask!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.StartsWith("Оценка: 80% за чёрных", model.GameEvaluationText, StringComparison.Ordinal);

        evaluator.ReleaseFirst();
        await oldTask!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.StartsWith("Оценка: 80% за чёрных", model.GameEvaluationText, StringComparison.Ordinal);
        Assert.DoesNotContain("20%", model.GameEvaluationText, StringComparison.Ordinal);
        Assert.Null(model.ActiveGameEvaluationCancellation);
    }

    [Fact]
    public async Task Устаревший_результат_цены_хода_не_попадает_в_новую_партию()
    {
        using var evaluator = new DelayedCostEvaluator();
        var model = CreateModel(evaluator);

        model.StartGame();
        await AwaitEvaluationAsync(model);
        Assert.True(model.PlayMove(new Point(4, 4)));
        await evaluator.Entered.WaitAsync(TimeSpan.FromSeconds(10));
        var oldTask = model.ActiveGameEvaluationTask;
        Assert.NotNull(oldTask);
        Assert.Equal(string.Empty, model.MoveCostText);
        Assert.Equal("Идёт расчёт", model.DetailsMoveCostText);

        model.StartGame();
        await AwaitEvaluationAsync(model);
        Assert.Equal(string.Empty, model.MoveCostText);
        Assert.Equal("—", model.DetailsMoveCostText);

        evaluator.Release();
        await oldTask!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(string.Empty, model.MoveCostText);
        Assert.Equal("—", model.DetailsMoveCostText);
        Assert.StartsWith("Оценка: 50% за чёрных", model.GameEvaluationText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Подсказка_во_время_хода_ИИ_ждёт_ответа_и_показывается_после_него()
    {
        using var evaluator = new ControllableEvaluator();
        var model = CreateModel(evaluator, level: DifficultyLevel.Dan5);

        model.StartGame();
        await AwaitEvaluationAsync(model);
        evaluator.Hold();

        var turn = model.PlayMoveAsync(new Point(4, 4));
        await evaluator.Blocked.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(model.IsThinking, "ИИ не думает во время проверки подсказки");
        var taskBeforeHint = model.ActiveGameEvaluationTask;
        model.ToggleHint();

        Assert.False(model.IsHintShown);
        Assert.Null(model.HintPoint);
        Assert.Equal("Идёт расчёт", model.HintText);
        Assert.Same(taskBeforeHint, model.ActiveGameEvaluationTask);

        evaluator.Release();
        Assert.True(await turn.WaitAsync(TimeSpan.FromSeconds(10)), "ход ИИ не завершился");
        await AwaitEvaluationAsync(model);

        Assert.True(model.IsHintShown, "подсказка не показалась после хода ИИ");
        Assert.NotNull(model.HintPoint);
        Assert.StartsWith("Подсказка: ", model.HintText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ошибка_подписчика_не_роняет_обновление_оценки()
    {
        using var evaluator = new GatedEvaluator();
        var logger = new RecordingLogger();
        var model = CreateModel(evaluator, logger: logger);

        model.StartGame();
        await evaluator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var armed = 0;
        var propertyFailures = 0;
        var stateFailures = 0;
        model.PropertyChanged += (_, args) =>
        {
            if (Volatile.Read(ref armed) == 1
                && args.PropertyName == nameof(MainViewModel.GameEvaluationText))
            {
                Interlocked.Increment(ref propertyFailures);
                throw new InvalidOperationException("сбой подписчика свойства");
            }
        };
        model.StateChanged += (_, _) =>
        {
            if (Volatile.Read(ref armed) == 1)
            {
                Interlocked.Increment(ref stateFailures);
                throw new InvalidOperationException("сбой подписчика состояния");
            }
        };

        Volatile.Write(ref armed, 1);
        evaluator.Release();
        await AwaitEvaluationAsync(model);

        Assert.True(propertyFailures > 0, "подписчик свойства не получил уведомление");
        Assert.True(stateFailures > 0, "подписчик состояния не получил уведомление");
        Assert.Equal("Оценка: 50% за чёрных · лучший ход E5", model.GameEvaluationText);
        Assert.True(
            logger.Entries.Count(entry => entry.Level == LogLevel.Warning
                && entry.Message.Contains("подписчика", StringComparison.Ordinal)
                && entry.Message.Contains(nameof(InvalidOperationException), StringComparison.Ordinal)) >= 2,
            "в логе нет предупреждений о сбоях подписчиков: "
            + string.Join(" | ", logger.Entries.Select(entry => $"{entry.Level}: {entry.Message}")));
    }

    [Fact]
    public async Task Уход_с_экрана_партии_отменяет_расчёт_и_освобождает_CTS()
    {
        using var evaluator = new GatedEvaluator();
        var model = CreateModel(evaluator);

        model.StartGame();
        await evaluator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var cancellation = model.ActiveGameEvaluationCancellation;
        var task = model.ActiveGameEvaluationTask;
        Assert.NotNull(cancellation);
        Assert.NotNull(task);

        model.SetGameScreenActive(false);

        Assert.False(model.IsGameEvaluationVisible);
        Assert.Equal(string.Empty, model.GameEvaluationText);
        Assert.False(model.IsGameEvaluating);
        Assert.False(model.IsHintShown);
        Assert.Null(model.HintPoint);
        Assert.Null(model.ActiveGameEvaluationCancellation);

        evaluator.Release();
        await task!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Throws<ObjectDisposedException>(() => _ = cancellation!.Token);
        Assert.Equal(string.Empty, model.GameEvaluationText);

        model.SetGameScreenActive(true);
        await AwaitEvaluationAsync(model);

        Assert.StartsWith("Оценка: 50% за чёрных", model.GameEvaluationText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Цена_хода_игрока_показывается_после_ответа_ИИ()
    {
        var evaluator = new CostEvaluator();
        var model = CreateModel(evaluator);

        model.StartGame();
        await AwaitEvaluationAsync(model);
        Assert.Equal("Оценка: 50% за чёрных · лучший ход J9", model.GameEvaluationText);

        Assert.True(model.PlayMove(new Point(4, 4)));
        await AwaitEvaluationAsync(model);

        Assert.Equal("Ваш ход E5: 40,0% — потеря шансов на победу", model.MoveCostText);
        Assert.Equal("40,0% — потеря шансов на победу", model.DetailsMoveCostText);
        Assert.StartsWith("Оценка: ", model.GameEvaluationText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Подсказка_показывает_лучший_ход_и_скрывается_повторно()
    {
        var model = CreateModel(new FixedEvaluator(win: 0.5, bestIndex: 40));
        model.StartGame();
        await AwaitEvaluationAsync(model);

        Assert.True(model.HintAvailable);
        Assert.False(model.IsHintShown);

        model.ToggleHint();

        Assert.True(model.IsHintShown);
        Assert.Equal(new Point(4, 4), model.HintPoint);
        Assert.Equal("Подсказка: E5", model.HintText);

        model.ToggleHint();

        Assert.False(model.IsHintShown);
        Assert.Null(model.HintPoint);
        Assert.Equal(string.Empty, model.HintText);
    }

    [Fact]
    public async Task Подсказка_сбрасывается_ходом_новой_партией_и_загрузкой()
    {
        var model = CreateModel(new FixedEvaluator(win: 0.5, bestIndex: 40));
        model.StartGame();
        await AwaitEvaluationAsync(model);
        model.ToggleHint();
        Assert.True(model.IsHintShown);

        Assert.True(model.PlayMove(new Point(4, 4)));
        await AwaitEvaluationAsync(model);

        Assert.False(model.IsHintShown);
        Assert.Null(model.HintPoint);
        Assert.Equal("Ваш ход E5: без потерь", model.MoveCostText);

        model.ToggleHint();
        Assert.True(model.IsHintShown);

        model.StartGame();
        Assert.False(model.IsHintShown);
        Assert.Null(model.HintPoint);

        await AwaitEvaluationAsync(model);
        model.ToggleHint();
        Assert.True(model.IsHintShown);

        var loaded = model.LoadGame(new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [
                Move.Play(new Point(2, 2), StoneColor.Black),
                Move.Play(new Point(6, 6), StoneColor.White)
            ],
            null));

        Assert.True(loaded.IsSuccess, loaded.Error);
        Assert.False(model.IsHintShown);
        Assert.Null(model.HintPoint);
        Assert.Equal(string.Empty, model.HintText);
    }

    [Fact]
    public async Task Отмена_партии_очищает_оценку_подсказку_и_цену()
    {
        var model = CreateModel(new FixedEvaluator(win: 0.5, bestIndex: 40));
        model.StartGame();
        await AwaitEvaluationAsync(model);
        model.ToggleHint();
        Assert.True(model.IsHintShown);

        model.AbortGame();

        Assert.False(model.IsHintShown);
        Assert.Null(model.HintPoint);
        Assert.Equal(string.Empty, model.GameEvaluationText);
        Assert.Equal(string.Empty, model.MoveCostText);
        Assert.False(model.IsGameEvaluationVisible);
        Assert.Equal("—", model.DetailsEvaluationText);
        Assert.Equal("—", model.DetailsBestMoveText);
        Assert.Equal("—", model.DetailsMoveCostText);
    }

    [Fact]
    public async Task Строки_оценки_в_Подробностях_есть_только_в_идущей_партии()
    {
        var model = CreateModel(new FixedEvaluator(win: 0.5, bestIndex: 40));
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key == "Оценка позиции");

        model.StartGame();
        await AwaitEvaluationAsync(model);
        Assert.Contains(model.DetailsFieldRows, row => row.Key == "Оценка позиции");

        model.AbortGame();
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key == "Оценка позиции");
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key == "Лучший ход");
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key == "Цена вашего хода");
    }

    [Fact]
    public void Без_модели_оценка_и_подсказка_честно_недоступны()
    {
        var model = CreateModel(null);

        model.StartGame();

        Assert.Equal("Оценка недоступна", model.GameEvaluationText);
        Assert.Equal("Оценка недоступна", model.DetailsEvaluationText);
        Assert.Equal("Недоступно", model.DetailsBestMoveText);
        Assert.Equal("Недоступно", model.DetailsMoveCostText);
        Assert.Null(model.ActiveGameEvaluationTask);

        model.ToggleHint();

        Assert.False(model.IsHintShown);
        Assert.Null(model.HintPoint);
        Assert.Equal("Подсказка недоступна", model.HintText);
    }

    [Fact]
    public async Task Ошибка_загрузки_модели_даёт_недоступность_и_запоминается()
    {
        var evaluator = new NoModelEvaluator();
        var model = CreateModel(evaluator);

        model.StartGame();
        await AwaitEvaluationAsync(model);

        Assert.Equal(1, evaluator.Loads);
        Assert.Equal("Оценка недоступна", model.GameEvaluationText);
        Assert.Equal("Оценка недоступна", model.DetailsEvaluationText);
        Assert.Equal("Недоступно", model.DetailsBestMoveText);

        model.ToggleHint();

        Assert.Equal("Подсказка недоступна", model.HintText);
        Assert.Null(model.HintPoint);
    }

    [Fact]
    public async Task Ошибка_оценщика_логируется_и_даёт_понятный_текст()
    {
        var logger = new RecordingLogger();
        var model = CreateModel(
            new ThrowingEvaluator(new AiException("Сеть не оценила позицию: сбой")),
            logger: logger);

        model.StartGame();
        await AwaitEvaluationAsync(model);

        Assert.Equal("Оценка недоступна", model.GameEvaluationText);
        Assert.Equal("Оценка недоступна", model.DetailsEvaluationText);
        Assert.True(
            logger.Entries.Any(entry => entry.Level == LogLevel.Warning
                && entry.Message.Contains("Сеть не оценила позицию", StringComparison.Ordinal)),
            "в логе нет предупреждения об ошибке оценщика: " + string.Join(" | ", logger.Entries.Select(entry => $"{entry.Level}: {entry.Message}")));

        model.ToggleHint();

        Assert.Equal("Подсказка недоступна", model.HintText);
    }

    [Fact]
    public void В_партии_с_другом_оценки_подсказки_и_строк_нет()
    {
        var model = CreateModel(new FixedEvaluator(win: 0.5, bestIndex: 40));

        model.StartFriendGame();

        Assert.False(model.IsGameEvaluationVisible);
        Assert.Equal(string.Empty, model.GameEvaluationText);
        Assert.Equal(string.Empty, model.MoveCostText);
        Assert.False(model.HintAvailable);
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key == "Оценка позиции");
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key == "Лучший ход");
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key == "Цена вашего хода");

        model.ToggleHint();

        Assert.False(model.IsHintShown);
        Assert.Equal(string.Empty, model.HintText);
    }

    [Fact]
    public async Task В_сетевой_партии_оценка_подсказка_и_строки_скрыты()
    {
        var model = CreateModel(new FixedEvaluator(win: 0.5, bestIndex: 40));
        model.StartGame();
        await AwaitEvaluationAsync(model);
        Assert.True(model.IsGameEvaluationVisible);

        var client = new FakeNetworkClient();
        var started = model.StartNetworkGuest(
            client,
            new GuestSessionStarted("0123456789abcdef0123456789abcdef", 9, 5.5, StoneColor.White, 1, 90_000));

        Assert.True(started.IsSuccess, started.Error);
        Assert.False(model.IsGameEvaluationVisible);
        Assert.Equal(string.Empty, model.GameEvaluationText);
        Assert.Equal(string.Empty, model.MoveCostText);
        Assert.False(model.HintAvailable);
        Assert.False(model.IsHintShown);
        Assert.Equal(string.Empty, model.HintText);
        Assert.DoesNotContain(model.DetailsFieldRows, row => row.Key == "Оценка позиции");
    }

    [Fact]
    public async Task Смена_размера_доски_9_13_9_загружает_модель_под_каждый_размер()
    {
        var evaluator = new SingleSessionEvaluator();
        var model = CreateModel(evaluator, modelSizes: new HashSet<int> { 9, 13 });

        model.StartGame();
        await AwaitEvaluationAsync(model);

        Assert.Equal(9, evaluator.ActiveBoardSize);
        Assert.StartsWith("Оценка: ", model.GameEvaluationText, StringComparison.Ordinal);
        Assert.DoesNotContain("недоступна", model.GameEvaluationText, StringComparison.OrdinalIgnoreCase);
        model.ToggleHint();
        Assert.True(model.IsHintShown, $"подсказка на 9×9 не показалась: {model.HintText}");
        Assert.StartsWith("Подсказка: ", model.HintText, StringComparison.Ordinal);
        Assert.NotNull(model.HintPoint);
        model.ToggleHint();

        model.ApplySettings(AppSettings.From(BoardSize.Size13, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For(BoardSize.Size13)));
        await AwaitEvaluationAsync(model);

        Assert.Equal(13, evaluator.ActiveBoardSize);
        Assert.Equal(13, evaluator.LoadedSizes[^1]);
        Assert.StartsWith("Оценка: ", model.GameEvaluationText, StringComparison.Ordinal);
        Assert.DoesNotContain("недоступна", model.GameEvaluationText, StringComparison.OrdinalIgnoreCase);
        model.ToggleHint();
        Assert.True(model.IsHintShown, $"подсказка на 13×13 не показалась: {model.HintText}");
        Assert.StartsWith("Подсказка: ", model.HintText, StringComparison.Ordinal);
        Assert.NotNull(model.HintPoint);
        model.ToggleHint();

        model.ApplySettings(AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9));
        await AwaitEvaluationAsync(model);

        Assert.Equal(9, evaluator.ActiveBoardSize);
        Assert.Equal(9, evaluator.LoadedSizes[^1]);
        Assert.StartsWith("Оценка: ", model.GameEvaluationText, StringComparison.Ordinal);
        Assert.DoesNotContain("недоступна", model.GameEvaluationText, StringComparison.OrdinalIgnoreCase);
        model.ToggleHint();
        Assert.True(model.IsHintShown, $"подсказка на 9×9 после возврата не показалась: {model.HintText}");
        Assert.StartsWith("Подсказка: ", model.HintText, StringComparison.Ordinal);
        Assert.Equal(new Point(4, 4), model.HintPoint);
    }

    [Fact]
    public async Task Загрузка_Sgf_другой_доски_загружает_модель_под_её_размер()
    {
        var evaluator = new SingleSessionEvaluator();
        var model = CreateModel(evaluator, modelSizes: new HashSet<int> { 9, 13 });

        model.StartGame();
        await AwaitEvaluationAsync(model);
        Assert.Equal(9, evaluator.ActiveBoardSize);

        var loaded13 = model.LoadGame(new SgfGame(
            BoardSize.Size13,
            Komi.For(BoardSize.Size13),
            [
                Move.Play(new Point(3, 3), StoneColor.Black),
                Move.Play(new Point(9, 9), StoneColor.White)
            ],
            null));

        Assert.True(loaded13.IsSuccess, loaded13.Error);
        await AwaitEvaluationAsync(model);
        Assert.Equal(13, evaluator.ActiveBoardSize);
        Assert.StartsWith("Оценка: ", model.GameEvaluationText, StringComparison.Ordinal);
        Assert.DoesNotContain("недоступна", model.GameEvaluationText, StringComparison.OrdinalIgnoreCase);

        var loaded9 = model.LoadGame(new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [
                Move.Play(new Point(2, 2), StoneColor.Black),
                Move.Play(new Point(6, 6), StoneColor.White)
            ],
            null));

        Assert.True(loaded9.IsSuccess, loaded9.Error);
        await AwaitEvaluationAsync(model);
        Assert.Equal(9, evaluator.ActiveBoardSize);
        Assert.StartsWith("Оценка: ", model.GameEvaluationText, StringComparison.Ordinal);
        Assert.DoesNotContain("недоступна", model.GameEvaluationText, StringComparison.OrdinalIgnoreCase);

        model.ToggleHint();
        Assert.True(model.IsHintShown, $"подсказка после SGF не показалась: {model.HintText}");
        Assert.StartsWith("Подсказка: ", model.HintText, StringComparison.Ordinal);
    }

    /// <summary>Создаёт модель партии 9×9 с подставным оценщиком и настройками по умолчанию.</summary>
    /// <param name="evaluator">Оценщик позиции; <c>null</c> — без модели.</param>
    /// <param name="color">Цвет игрока; по умолчанию чёрные.</param>
    /// <param name="logger">Логгер модели; <c>null</c> — логгер приложения.</param>
    /// <param name="level">Уровень соперника; по умолчанию 20 кю.</param>
    /// <param name="modelSizes">Размеры досок, для которых есть модель; по умолчанию 9×9.</param>
    /// <returns>Модель представления партии.</returns>
    private static MainViewModel CreateModel(
        IPositionEvaluator? evaluator,
        StoneColor? color = null,
        ILogger<MainViewModel>? logger = null,
        DifficultyLevel? level = null,
        IReadOnlySet<int>? modelSizes = null)
    {
        // xUnit выставляет свой контекст синхронизации уже после конструктора теста:
        // сбрасываем его перед созданием модели, чтобы публикация результата шла до завершения задачи.
        SynchronizationContext.SetSynchronizationContext(null);
        var settings = AppSettings.From(
            BoardSize.Size9,
            level ?? DifficultyLevel.Kyu30,
            color ?? StoneColor.Black,
            Komi.For9x9);

        return new MainViewModel(
            settings,
            new Random(TestViewModel.Seed),
            evaluator,
            evaluator is null ? null : modelSizes ?? new HashSet<int> { 9 },
            logger: logger);
    }

    /// <summary>Дожидается последней запущенной фоновой оценки и проверяет, что она была.</summary>
    /// <param name="model">Модель представления.</param>
    /// <returns>Задача ожидания.</returns>
    private static async Task AwaitEvaluationAsync(MainViewModel model)
    {
        var task = model.ActiveGameEvaluationTask;
        Assert.NotNull(task);
        await task!.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>Собирает оценку с политикой в одной свободной точке.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="win">Вероятность победы ходящего.</param>
    /// <param name="bestIndex">Желаемый индекс точки с вероятностью 1.</param>
    /// <param name="scoreLead">Перевес ходящего или <c>null</c>.</param>
    /// <returns>Оценка позиции.</returns>
    /// <remarks>
    /// Если желаемая точка уже занята, вероятность ставится на первую свободную: поиск ИИ
    /// не должен получить политику, целиком указывающую на занятую точку.
    /// </remarks>
    private static PositionEvaluation Evaluation(Board board, double win, int bestIndex, double? scoreLead = null)
    {
        var area = board.Size.Area;
        var policy = new double[area + 1];
        var index = FreeBestIndex(board, bestIndex);
        policy[index] = 1.0;

        return new PositionEvaluation(policy, win, area, scoreLead);
    }

    /// <summary>Ищет свободную точку для политики: желаемую или первую свободную.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="preferred">Желаемый индекс точки.</param>
    /// <returns>Индекс свободной точки или индекс паса, если свободных точек нет.</returns>
    private static int FreeBestIndex(Board board, int preferred)
    {
        var size = board.Size.Value;
        var area = board.Size.Area;

        if (preferred >= 0 && preferred < area)
        {
            var point = new Point((byte)(preferred % size), (byte)(preferred / size));

            if (board.IsEmpty(point))
            {
                return preferred;
            }
        }

        for (var index = 0; index < area; index++)
        {
            var point = new Point((byte)(index % size), (byte)(index / size));

            if (board.IsEmpty(point))
            {
                return index;
            }
        }

        return area;
    }

    /// <summary>Оценщик с постоянной оценкой и лучшим ходом в заданной точке.</summary>
    private sealed class FixedEvaluator : IPositionEvaluator
    {
        private readonly double _win;
        private readonly int _bestIndex;

        /// <summary>Создаёт оценщик с постоянной вероятностью победы и политикой в одной точке.</summary>
        /// <param name="win">Вероятность победы ходящего.</param>
        /// <param name="bestIndex">Индекс лучшей точки.</param>
        public FixedEvaluator(double win, int bestIndex)
        {
            _win = win;
            _bestIndex = bestIndex;
        }

        /// <summary>Сколько раз вызывалась оценка.</summary>
        public int Calls { get; private set; }

        /// <summary>Сколько раз запрашивалась загрузка модели.</summary>
        public int Loads { get; private set; }

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = toMove;
            _ = komi;
            _ = moves;
            Calls++;

            return Evaluation(board, _win, _bestIndex);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory)
        {
            _ = boardSize;
            _ = modelsDirectory;
            Loads++;

            return true;
        }
    }

    /// <summary>Оценщик с одной активной моделью, как <c>OnnxEvaluator</c>: оценка идёт только под загруженный размер.</summary>
    private sealed class SingleSessionEvaluator : IPositionEvaluator
    {
        private readonly object _gate = new();
        private readonly List<int> _loadedSizes = [];
        private int _activeBoardSize;

        /// <summary>Размер доски, под который загружена текущая модель (0 — ещё не загружена).</summary>
        public int ActiveBoardSize
        {
            get
            {
                lock (_gate)
                {
                    return _activeBoardSize;
                }
            }
        }

        /// <summary>Размеры, с которыми вызывалась загрузка модели, по порядку.</summary>
        public IReadOnlyList<int> LoadedSizes
        {
            get
            {
                lock (_gate)
                {
                    return _loadedSizes.ToArray();
                }
            }
        }

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = toMove;
            _ = komi;
            _ = moves;
            int active;

            lock (_gate)
            {
                active = _activeBoardSize;
            }

            if (active != board.Size.Value)
            {
                throw new AiException($"Модель загружена для доски {active}, а оценка просит {board.Size.Value}.");
            }

            return Evaluation(board, 0.5, 40);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory)
        {
            _ = modelsDirectory;

            lock (_gate)
            {
                _loadedSizes.Add(boardSize);
                _activeBoardSize = boardSize;
            }

            return true;
        }
    }

    /// <summary>Оценщик, у которого цена хода с камнем игрока в E5 ждёт разрешения.</summary>
    /// <remarks>
    /// Срабатывает только на дочерней позиции после сыгранного хода (белые ходят, на доске один
    /// чёрный камень в E5): корневая оценка старта и новой партии проходит без задержки.
    /// </remarks>
    private sealed class DelayedCostEvaluator : IPositionEvaluator, IDisposable
    {
        private readonly ManualResetEventSlim _release = new(false);
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Расчёт цены вошёл в ожидание.</summary>
        public Task Entered => _entered.Task;

        /// <summary>Разрешает расчёту цены завершиться.</summary>
        public void Release() => _release.Set();

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = komi;
            _ = moves;

            if (toMove == StoneColor.White && board.At(new Point(4, 4)) == StoneColor.Black)
            {
                _ = _entered.TrySetResult();
                _ = _release.Wait(TimeSpan.FromSeconds(10));
            }

            return Evaluation(board, 0.5, 80);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;

        /// <inheritdoc />
        public void Dispose() => _release.Dispose();
    }

    /// <summary>Оценщик, у которого первая оценка ждёт разрешения, а последующие отвечают сразу.</summary>
    private sealed class GatedEvaluator : IPositionEvaluator, IDisposable
    {
        private readonly ManualResetEventSlim _release = new(false);

        /// <summary>Первая оценка вошла в расчёт.</summary>
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Разрешает расчёту завершиться.</summary>
        public void Release() => _release.Set();

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = toMove;
            _ = komi;
            _ = moves;
            _ = Entered.TrySetResult();
            _ = _release.Wait(TimeSpan.FromSeconds(10));

            return Evaluation(board, 0.5, 40);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;

        /// <inheritdoc />
        public void Dispose() => _release.Dispose();
    }

    /// <summary>Оценщик, который можно задержать на время проверки хода ИИ.</summary>
    private sealed class ControllableEvaluator : IPositionEvaluator, IDisposable
    {
        private readonly ManualResetEventSlim _unblock = new(true);
        private readonly TaskCompletionSource _blocked = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Оценка вошла в расчёт во время удержания.</summary>
        public Task Blocked => _blocked.Task;

        /// <summary>Задерживает следующую оценку до <see cref="Release"/>.</summary>
        public void Hold() => _unblock.Reset();

        /// <summary>Освобождает задержанную оценку.</summary>
        public void Release() => _unblock.Set();

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = toMove;
            _ = komi;
            _ = moves;

            if (!_unblock.IsSet)
            {
                _ = _blocked.TrySetResult();
                _ = _unblock.Wait(TimeSpan.FromSeconds(10));
            }

            return Evaluation(board, 0.5, 40);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;

        /// <inheritdoc />
        public void Dispose() => _unblock.Dispose();
    }

    /// <summary>Оценщик, у которого первый ответ запаздывает и приходит после новой партии.</summary>
    private sealed class StaleEvaluator : IPositionEvaluator, IDisposable
    {
        private readonly ManualResetEventSlim _releaseFirst = new(false);
        private readonly TaskCompletionSource _firstStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;

        /// <summary>Первая оценка вошла в расчёт и ждёт разрешения.</summary>
        public Task FirstStarted => _firstStarted.Task;

        /// <summary>Разрешает первой оценке вернуть старое значение.</summary>
        public void ReleaseFirst() => _releaseFirst.Set();

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = toMove;
            _ = komi;
            _ = moves;
            var call = Interlocked.Increment(ref _calls);

            if (call == 1)
            {
                _ = _firstStarted.TrySetResult();
                _ = _releaseFirst.Wait(TimeSpan.FromSeconds(10));

                return Evaluation(board, 0.2, 40);
            }

            return Evaluation(board, 0.8, 40);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;

        /// <inheritdoc />
        public void Dispose() => _releaseFirst.Dispose();
    }

    /// <summary>Оценщик, у которого цена хода считается по вероятности победы.</summary>
    /// <remarks>
    /// Лучший ход политики — правый нижний угол (J9 на 9×9). После него у белых 0.2,
    /// после сыгранного (4,4) — 0.6; на пустой доске 0.5. Цена хода E5 — потеря 40,0%.
    /// </remarks>
    private sealed class CostEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = toMove;
            _ = komi;
            _ = moves;

            var corner = new Point(8, 8);
            var played = new Point(4, 4);
            var whiteWin = board.At(corner) == StoneColor.Black
                ? 0.2
                : board.At(played) == StoneColor.Black
                    ? 0.6
                    : board.At(corner) == StoneColor.White
                        ? 0.4
                        : 0.5;
            var win = toMove == StoneColor.White ? whiteWin : 1.0 - whiteWin;

            return Evaluation(board, win, 80);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик, у которого модель не загружается.</summary>
    private sealed class NoModelEvaluator : IPositionEvaluator
    {
        /// <summary>Сколько раз запрашивалась загрузка модели.</summary>
        public int Loads { get; private set; }

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = toMove;
            _ = komi;
            _ = moves;

            return Evaluation(board, 0.5, 40);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory)
        {
            _ = boardSize;
            _ = modelsDirectory;
            Loads++;

            return false;
        }
    }

    /// <summary>Оценщик, который всегда бросает заданное исключение.</summary>
    private sealed class ThrowingEvaluator : IPositionEvaluator
    {
        private readonly Exception _exception;

        /// <summary>Создаёт оценщик с исключением.</summary>
        /// <param name="exception">Исключение, которое бросает оценка.</param>
        public ThrowingEvaluator(Exception exception) => _exception = exception;

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves) =>
            throw _exception;

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Логгер, записывающий сообщения модели.</summary>
    private sealed class RecordingLogger : ILogger<MainViewModel>
    {
        private readonly List<(LogLevel Level, string Message)> _entries = [];

        /// <summary>Записанные сообщения в порядке поступления.</summary>
        public IReadOnlyList<(LogLevel Level, string Message)> Entries
        {
            get
            {
                lock (_entries)
                {
                    return [.. _entries];
                }
            }
        }

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            _ = eventId;
            _ = exception;
            ArgumentNullException.ThrowIfNull(formatter);

            lock (_entries)
            {
                _entries.Add((logLevel, formatter(state, exception)));
            }
        }
    }
}

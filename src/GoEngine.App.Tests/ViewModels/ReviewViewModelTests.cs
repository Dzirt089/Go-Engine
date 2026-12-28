using System.Collections.Concurrent;
using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Тесты модели разбора партий: ходы, вопросы, переходы и выбор партии.</summary>
/// <remarks>
/// Разбор — это практика после уроков: ход партии играет запись, а вопрос даёт игроку найти этот
/// ход самому. Здесь проверяется поведение модели, а не материал: материал проверяют тесты
/// <c>GoEngine.Tests</c> (партия обязана быть легальной и доигранной).
/// </remarks>
public sealed class ReviewViewModelTests
{
    [Fact]
    public void Партия_Начинается_С_Первой_Из_Библиотеки()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);

        Assert.Equal(0, model.SelectedIndex);
        Assert.Equal(0, model.MoveNumber);
        Assert.False(model.IsCompleted);
        Assert.True(model.MoveCount > 0);
    }

    [Fact]
    public void Счётчик_Ходов_Показывает_Номер_И_Всего()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);

        Assert.Equal($"Ход 0 из {model.MoveCount}", model.MoveCounter);
    }

    [Fact]
    public void Далее_Играет_Ход_Партии()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);
        Step(model);

        var before = model.Board;

        model.Next();

        Assert.Equal(2, model.MoveNumber);
        Assert.NotSame(before, model.Board);
        Assert.NotNull(model.LastMove);
    }

    [Fact]
    public void Партия_Проходится_До_Конца()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);
        var guard = 0;

        while (!model.IsCompleted && guard++ < model.MoveCount + 10)
        {
            if (model.IsQuiz)
            {
                model.Play(model.QuizPoints[0]);
            }

            model.Next();
        }

        Assert.True(model.IsCompleted);
        Assert.Equal(ReviewViewModel.CompletedText, model.MoveCounter);
    }

    [Fact]
    public void Вопрос_Принимает_Верный_Ход_И_Играет_Его()
    {
        var (model, game) = AtQuiz();
        var before = model.MoveNumber;

        model.Play(game.Moves[before].Point);

        Assert.True(model.IsMessageGood);
        Assert.Equal(before + 1, model.MoveNumber);
        Assert.NotNull(model.LastMove);
    }

    [Fact]
    public void Неверный_Ход_Не_Двигает_Партию()
    {
        var (model, _) = AtQuiz();
        var before = model.Board;
        var number = model.MoveNumber;
        var wrong = WrongPoint(model);

        if (wrong is null)
        {
            return;
        }

        model.Play(wrong.Value);

        Assert.False(model.IsMessageGood);
        Assert.Same(before, model.Board);
        Assert.Equal(number, model.MoveNumber);
        Assert.False(model.CanGoNext);
    }

    [Fact]
    public void Подсказка_Ведёт_К_Принимаемому_Ходу()
    {
        var (model, _) = AtQuiz();

        Assert.True(model.CanHint);

        model.ShowHint();

        Assert.NotNull(model.HintPoint);
        Assert.Contains(model.QuizPoints, point => point == model.HintPoint);
    }

    [Fact]
    public void Ход_Без_Вопроса_Не_Принимается()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);

        // Доходим до позиции без вопроса: вопрос сначала решается, иначе разбор не идёт дальше.
        while (model.IsQuiz && !model.IsCompleted)
        {
            model.Play(model.QuizPoints[0]);
        }

        if (model.IsCompleted)
        {
            // Разбор дошёл до конца: ходить некуда, и «нет хода» здесь проверять нечего.
            return;
        }

        var before = model.Board;

        model.Play(FreePoint(before));

        Assert.Same(before, model.Board);
        Assert.False(model.IsMessageGood);
    }

    [Fact]
    public void Назад_И_Заново_Возвращают_Партию()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);

        Step(model);
        Step(model);
        model.Back();

        Assert.Equal(1, model.MoveNumber);

        model.Restart();

        Assert.Equal(0, model.MoveNumber);
        Assert.False(model.IsCompleted);
        Assert.False(model.CanGoBack);
    }

    [Fact]
    public void Выбор_Партии_Начинает_Её_С_Начала()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);

        model.Next();
        model.SelectGame(1);

        Assert.Equal(1, model.SelectedIndex);
        Assert.Equal(0, model.MoveNumber);
        Assert.NotEqual(ReviewLibrary.All[0].Title, model.GameTitle);
    }

    [Fact]
    public void Повторный_Выбор_Партии_Ничего_Не_Меняет()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);

        Step(model);
        model.SelectGame(0);

        Assert.Equal(1, model.MoveNumber);
    }

    [Fact]
    public void Список_Партий_Содержит_Все()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);

        Assert.Equal(ReviewLibrary.Count, model.Labels.Count);
    }

    [Fact]
    public async Task Без_модели_честный_текст_без_падения()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);
        Step(model);

        var result = await model.EvaluateAsync();

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(ReviewViewModel.CostUnavailableText, model.CostText);
        Assert.False(model.HasCost);
    }

    /// <summary>Без оценщика после «Далее» строка цены видна с честным «Оценка недоступна».</summary>
    [Fact]
    public void После_Далее_без_оценщика_показывается_недоступность()
    {
        var model = new ReviewViewModel([TestGame()], null, null);

        model.Next();

        Assert.True(model.ShowsCost);
        Assert.Equal(ReviewViewModel.CostUnavailableText, model.CostText);
        Assert.False(model.HasCost);
        Assert.Equal(0, model.Cost?.MoveNumber);
    }

    /// <summary>Исключение оценщика не роняет разбор: строка цены показывает «Оценка недоступна».</summary>
    [Fact]
    public async Task Сбой_оценщика_показывает_оценку_недоступной()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, new ThrowingEvaluator());

            model.Next();

            await WaitAsync(
                () => model.Cost is not null && !model.IsEvaluating,
                "отказ оценщика не завершился");

            Assert.True(model.ShowsCost);
            Assert.Equal(ReviewViewModel.CostUnavailableText, model.CostText);
            Assert.False(model.HasCost);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>На 13×13 без ScoreLead цена показывается процентами вероятности победы.</summary>
    [Fact]
    public async Task После_Далее_цена_по_вероятности_победы_без_очков()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, new WinProbabilityEvaluator());

            model.Next();

            await WaitAsync(() => model.Cost is not null, "цена по вероятности победы не посчиталась");

            Assert.True(model.HasCost, model.CostText);
            Assert.Equal("Цена хода: 40,0% — потеря шансов на победу", model.CostText);
            Assert.DoesNotContain("очк", model.CostText, StringComparison.Ordinal);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>После «Назад» цена нового последнего хода считается так же, как после «Далее».</summary>
    [Fact]
    public async Task После_Назад_цена_нового_хода_считается()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, new LeadEvaluator());

            model.Next();
            await WaitAsync(() => model.Cost?.MoveNumber == 0, "цена первого хода не посчиталась");

            model.Next();
            await WaitAsync(() => model.Cost?.MoveNumber == 1, "цена второго хода не посчиталась");

            model.Back();
            await WaitAsync(
                () => model.Cost?.MoveNumber == 0 && !model.IsEvaluating,
                "цена хода после «Назад» не посчиталась");

            Assert.Equal(1, model.MoveNumber);
            Assert.True(model.ShowsCost);
            Assert.True(model.HasCost, model.CostText);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>После «Заново» партия на 0-м ходе: старой цены нет и строка цены скрыта.</summary>
    [Fact]
    public async Task После_Заново_цена_сброшена()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, new LeadEvaluator());

            model.Next();
            await WaitAsync(() => model.Cost is not null, "цена хода не посчиталась");

            model.Restart();

            Assert.Equal(0, model.MoveNumber);
            Assert.Null(model.Cost);
            Assert.False(model.ShowsCost);
            Assert.False(model.IsEvaluating);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Выбор другой партии сбрасывает цену прежней: новая открывается с 0-го хода.</summary>
    [Fact]
    public async Task Выбор_партии_сбрасывает_цену()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame(), TestGame9()], null, new LeadEvaluator());

            model.Next();
            await WaitAsync(() => model.Cost is not null, "цена хода не посчиталась");

            model.SelectGame(1);

            Assert.Equal(1, model.SelectedIndex);
            Assert.Equal(0, model.MoveNumber);
            Assert.Null(model.Cost);
            Assert.False(model.ShowsCost);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Восстановленный сохранённый ход без оценщика сразу показывает «Оценка недоступна».</summary>
    [Fact]
    public void Восстановленный_ход_показывает_недоступность_без_оценщика()
    {
        var progress = new StudyProgress();
        progress.SaveGame("test", 1, false);

        var model = new ReviewViewModel([TestGame()], progress, null);

        Assert.Equal(1, model.MoveNumber);
        Assert.True(model.ShowsCost);
        Assert.Equal(ReviewViewModel.CostUnavailableText, model.CostText);
        Assert.Equal(0, model.Cost?.MoveNumber);
        Assert.False(model.HasCost);
    }

    /// <summary>Восстановленный сохранённый ход с оценщиком сразу запускает расчёт цены.</summary>
    [Fact]
    public async Task Восстановленный_ход_считает_цену_с_оценщиком()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var progress = new StudyProgress();
            progress.SaveGame("test", 1, false);
            var model = new ReviewViewModel([TestGame()], progress, new LeadEvaluator());

            await WaitAsync(
                () => model.Cost?.MoveNumber == 0 && !model.IsEvaluating,
                "цена восстановленного хода не посчиталась");

            Assert.Equal(1, model.MoveNumber);
            Assert.True(model.HasCost, model.CostText);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>После «Далее» с оценщиком цена хода показывается числом.</summary>
    [Fact]
    public async Task После_Далее_цена_хода_содержит_число()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, new LeadEvaluator());

            model.Next();

            await WaitAsync(() => model.Cost is not null, "цена хода не посчиталась после «Далее»");

            Assert.True(model.HasCost, model.CostText);
            Assert.Equal("Цена хода: 18,0 очка", model.CostText);
            Assert.Contains("очк", model.CostText, StringComparison.Ordinal);
            Assert.True(model.HasPositionScore);
            Assert.Equal("Оценка хода 1 из 2 · 50% за чёрных", model.PositionAssessmentText);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Пас не показывается как лучший ход: строка лучшего хода скрывается.</summary>
    [Fact]
    public async Task Лучший_ход_пас_скрывает_строку()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, new LeadEvaluator(preferPass: true));

            model.Next();
            await WaitAsync(() => model.Cost is not null, "цена хода не посчиталась");

            Assert.Equal(string.Empty, model.BestMoveText);
            Assert.False(model.HasBestMove);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Без оценщика лучшего хода нет — строка лучшего хода пуста.</summary>
    [Fact]
    public async Task Без_лучшего_хода_строка_пуста()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, null);

            model.Next();
            await model.EvaluateAsync();

            Assert.Equal(string.Empty, model.BestMoveText);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Без оценщика лучшего хода нет — показывать нечего.</summary>
    [Fact]
    public async Task Без_лучшего_хода_показывать_нечего()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, null);

            model.Next();
            await model.EvaluateAsync();

            Assert.False(model.HasBestMove);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>На 9×9 с оценщиком цена хода скрыта, но оценка позиции и лучший ход показаны.</summary>
    [Fact]
    public async Task Девять_на_девять_с_оценщиком_показывает_оценку_позиции_без_цены_хода()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame9()], null, new LeadEvaluator());

            model.Next();

            await WaitAsync(
                () => model.Cost is not null && !model.IsEvaluating,
                "оценка на 9×9 не завершилась");

            Assert.False(model.ShowsCost);
            Assert.Equal(string.Empty, model.CostText);
            Assert.False(model.HasCost);
            Assert.True(model.HasPositionScore);
            Assert.Equal(50, model.PositionScorePercent);
            Assert.Equal("Оценка хода 1 из 2 · 50% за чёрных", model.PositionAssessmentText);
            Assert.True(model.HasBestMove);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Внешняя отмена во время оценки сбрасывает «идёт оценка» и не вешает экран.</summary>
    [Fact]
    public async Task Внешняя_отмена_сбрасывает_признак_оценки()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        using var gate = new ManualResetEventSlim(false);

        try
        {
            var evaluator = new BlockingEvaluator(gate);
            var model = new ReviewViewModel([TestGame9()], null, evaluator);
            using var cancellation = new CancellationTokenSource();

            model.Next();
            await WaitAsync(() => evaluator.Started >= 1, "оценка первого хода не началась");

            var evaluation = model.EvaluateAsync(cancellation.Token);
            await WaitAsync(() => evaluator.Started >= 2, "повторная оценка не началась");

            cancellation.Cancel();
            gate.Set();

            var result = await evaluation;

            Assert.False(result.IsSuccess);
            await WaitAsync(() => !model.IsEvaluating, "признак оценки не сбросился после внешней отмены");
        }
        finally
        {
            gate.Set();
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Отменённый при переходе расчёт не затирает цену новой позиции.</summary>
    [Fact]
    public async Task Отмена_при_переходе_не_затирает_новую_цену()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        using var gate = new ManualResetEventSlim(false);

        try
        {
            var evaluator = new GatedEvaluator(gate);
            var model = new ReviewViewModel([TestGame9()], null, evaluator);

            model.Next();
            await WaitAsync(() => evaluator.Started, "оценка первого хода не началась");

            // Переход вперёд: прежний расчёт отменяется, запускается новый — и оценивает
            // уже другой ход.
            model.Next();
            await WaitAsync(() => model.Cost?.MoveNumber == 1, "цена нового хода не пришла");

            gate.Set();

            // На 9×9 после правки оценки позиции после хода каждый расчёт делает два вызова
            // оценщика (корень и позиция после хода): у нового расчёта два вызова, у отменённого —
            // один, всего три завершения.
            await WaitAsync(() => evaluator.Finished >= 3, "оба расчёта оценки завершились");

            Assert.Equal(1, model.Cost?.MoveNumber);
            Assert.False(model.IsEvaluating);
        }
        finally
        {
            gate.Set();
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>События цены приходят в контекст интерфейса, а не с фонового потока.</summary>
    [Fact]
    public async Task События_цены_поднимаются_в_контексте_интерфейса()
    {
        using var context = new RecordingContext();
        var previous = SynchronizationContext.Current;
        var evaluator = new LeadEvaluator();
        var handlerThreads = new List<int>();
        var gate = new object();
        var testThreadId = Environment.CurrentManagedThreadId;

        try
        {
            SynchronizationContext.SetSynchronizationContext(context);

            var model = new ReviewViewModel([TestGame()], null, evaluator);
            model.PropertyChanged += (_, e) =>
            {
                // Next() поднимает NotifyAll синхронно в потоке теста; проверяется публикация
                // результата фонового расчёта через контекст. Фильтр по потоку, а не по флагу
                // оценщика: фон успевает войти в Evaluate до NotifyAll с CostText, и событие
                // тестового потока попало бы в проверку случайно.
                if (e.PropertyName != nameof(ReviewViewModel.CostText)
                    || Environment.CurrentManagedThreadId == testThreadId)
                {
                    return;
                }

                lock (gate)
                {
                    handlerThreads.Add(Environment.CurrentManagedThreadId);
                }
            };

            model.Next();

            // Убираем контекст с потока теста: продолжения ожидания не должны маскировать
            // публикацию — события модели обязаны идти через поток самого контекста.
            SynchronizationContext.SetSynchronizationContext(previous);

            await WaitAsync(
                () =>
                {
                    lock (gate)
                    {
                        return model.Cost is not null && handlerThreads.Count > 0;
                    }
                },
                "цена хода не посчиталась");

            Assert.True(context.Posts > 0, "PropertyChanged не прошёл через контекст интерфейса");

            int[] threads;
            lock (gate)
            {
                threads = [.. handlerThreads];
            }

            Assert.NotEmpty(threads);
            Assert.All(threads, thread => Assert.Equal(context.ThreadId, thread));
            Assert.DoesNotContain(evaluator.ThreadId, threads);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Дорогие ходы отбираются по порогу 5,0 очка: меньшая потеря в список не попадает.</summary>
    [Fact]
    public async Task Дорогие_ходы_отбираются_по_порогу_ExpensiveThresholdPoints()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var expensive = new ReviewViewModel([TestGame()], null, new LeadEvaluator());

            expensive.Next();
            await WaitAsync(() => expensive.Cost is not null, "цена хода не посчиталась");

            Assert.Equal(5.0, ReviewViewModel.ExpensiveThresholdPoints);
            Assert.Single(expensive.ExpensiveMoves);
            Assert.Equal(0, expensive.ExpensiveMoves[0].MoveNumber);
            Assert.True(expensive.ExpensiveMoves[0].LossPoints >= ReviewViewModel.ExpensiveThresholdPoints);
            Assert.Single(expensive.ExpensiveMoveLines);
            Assert.Equal("D4 (−18,0 очка)", expensive.ExpensiveMoveLines[0]);
            Assert.Equal("Дорогие ходы: D4 (−18,0 очка)", expensive.ExpensiveMovesText);
            Assert.Equal(50, expensive.PositionScorePercent);
            Assert.Equal("Оценка хода 1 из 2 · 50% за чёрных", expensive.PositionAssessmentText);

            var cheap = new ReviewViewModel([TestGame()], null, new FlatEvaluator());

            cheap.Next();
            await WaitAsync(() => cheap.Cost is not null, "цена хода без потери не посчиталась");

            Assert.True(cheap.HasCost);
            Assert.Equal("Цена хода: 0,0 очка — ход оптимален", cheap.CostText);
            Assert.DoesNotContain("0,0%", cheap.CostText, StringComparison.Ordinal);
            Assert.Empty(cheap.ExpensiveMoves);
            Assert.False(cheap.HasExpensiveMoves);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Без оценки полоса скрыта, процента нет и подписи пусты.</summary>
    [Fact]
    public void Начало_разбора_без_оценки_не_показывает_ноль_процентов()
    {
        var model = new ReviewViewModel([TestGame()], null, null);

        Assert.False(model.HasCost);
        Assert.False(model.HasPositionScore);
        Assert.Null(model.PositionScorePercent);
        Assert.False(model.ShowsCost);
        Assert.Equal(string.Empty, model.CostText);
        Assert.Equal(string.Empty, model.PositionAssessmentText);
        Assert.False(model.HasAssessmentText);
    }

    /// <summary>Оценка называет сторону и 1-базовый номер реально оценённого хода.</summary>
    [Fact]
    public async Task Оценка_хода_называет_сторону_и_номер_хода()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, new LeadEvaluator());

            model.Next();
            await WaitAsync(
                () => model.Cost is not null && !model.IsEvaluating,
                "оценка первого хода не завершилась");

            Assert.Equal("Оценка хода 1 из 2 · 50% за чёрных", model.PositionAssessmentText);
            Assert.Equal(0, model.Cost!.Value.MoveNumber);

            model.Next();
            await WaitAsync(
                () => model.Cost?.MoveNumber == 1 && !model.IsEvaluating,
                "оценка второго хода не завершилась");

            Assert.Equal("Оценка хода 2 из 2 · 50% за белых", model.PositionAssessmentText);
            Assert.Equal(1, model.Cost!.Value.MoveNumber);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Отрицательная потеря показывается как прирост со знаком плюс, а не «-6,0».</summary>
    [Fact]
    public async Task Отрицательная_потеря_очков_показывается_со_знаком_плюс()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, new FirstPointEvaluator());

            model.Next();
            await WaitAsync(() => model.Cost is not null, "цена хода не посчиталась");

            Assert.Equal(-6.0, model.Cost!.Value.LossPoints);
            Assert.True(model.HasCost);
            Assert.Equal("Цена хода: +6,0 очка", model.CostText);
            Assert.DoesNotContain("-6", model.CostText, StringComparison.Ordinal);
            Assert.DoesNotContain("-0,0", model.CostText, StringComparison.Ordinal);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Малая потеря шансов на победу не схлопывается в «0,0%».</summary>
    [Fact]
    public async Task Малая_потеря_вероятности_показывается_с_двумя_знаками()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, new TinyLossEvaluator());

            model.Next();
            await WaitAsync(() => model.Cost is not null, "цена хода не посчиталась");

            Assert.True(model.HasCost);
            Assert.Equal("Цена хода: 0,04% — потеря шансов на победу", model.CostText);
            Assert.DoesNotContain("0,0%", model.CostText, StringComparison.Ordinal);
            Assert.DoesNotContain("очк", model.CostText, StringComparison.Ordinal);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Нулевая потеря шансов на победу — «без потерь», а не «Цена хода 0,0%».</summary>
    [Fact]
    public async Task Нулевая_потеря_вероятности_показывается_без_потерь()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var model = new ReviewViewModel([TestGame()], null, new FlatWinProbabilityEvaluator());

            model.Next();
            await WaitAsync(() => model.Cost is not null, "цена хода не посчиталась");

            Assert.True(model.HasCost);
            Assert.Equal("Цена хода: без потерь", model.CostText);
            Assert.DoesNotContain("0,0%", model.CostText, StringComparison.Ordinal);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Поясняющие подписи к цене и оценке — короткие и на русском.</summary>
    [Fact]
    public void Подписи_поясняют_цену_хода_и_оценку()
    {
        var model = new ReviewViewModel([TestGame()], null, null);

        Assert.Contains("хуже лучшего", model.CostHintText, StringComparison.Ordinal);
        Assert.Contains("меньше — лучше", model.CostHintText, StringComparison.Ordinal);
        Assert.Contains("вероятность победы стороны, сделавшей ход", model.AssessmentHintText, StringComparison.Ordinal);
        Assert.DoesNotContain("победы хода", model.AssessmentHintText, StringComparison.Ordinal);
    }

    /// <summary>Ждёт выполнения условия, уступая планировщику; на загруженном раннере — до таймаута.</summary>
    /// <param name="condition">Условие готовности.</param>
    /// <param name="because">Что именно не дождались.</param>
    /// <returns>Задача ожидания.</returns>
    /// <remarks>
    /// G4#5: раньше ожидание опиралось на <c>Task.Delay(10)</c> и реальные миллисекунды, из-за
    /// чего на медленном раннере тест мог не успеть. Теперь продолжение уступает планировщику
    /// (<see cref="Task.Yield()"/>) и проверяет условие; ограничение — по времени, а не по числу
    /// попыток: на перегруженном раннере <c>Task.Yield()</c> может прокрутиться быстрее, чем фон
    /// получит процессор (падение «не дождались» на Windows-CI 2026-12-27). Периодический
    /// <c>Task.Delay(1)</c> отдаёт поток фоновым задачам и не даёт циклу выжечь квант.
    /// </remarks>
    private static async Task WaitAsync(Func<bool> condition, string because)
    {
        var startedAt = Environment.TickCount64;

        for (var attempt = 0; ; attempt++)
        {
            if (condition())
            {
                return;
            }

            if (attempt % 256 == 0 && Environment.TickCount64 - startedAt > 20_000)
            {
                Assert.Fail($"не дождались: {because}");
            }

            if (attempt % 64 == 63)
            {
                await Task.Delay(1);
            }
            else
            {
                await Task.Yield();
            }
        }
    }

    /// <summary>Партия 9×9 без заметок: один вызов оценщика на цену хода, числа в очках нет.</summary>
    /// <returns>Тестовая партия на два хода.</returns>
    private static ReviewGame TestGame9() => new(
        "test9",
        "Тестовая партия 9×9",
        "Проверка отмены",
        "движок",
        "вы и движок",
        "ничья",
        BoardSize.Size9,
        Komi.For(BoardSize.Size9),
        [
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White)
        ],
        []);

    /// <summary>Партия 13×13 без заметок: цена хода считается в очках (C1).</summary>
    /// <returns>Тестовая партия на два хода.</returns>
    private static ReviewGame TestGame() => new(
        "test",
        "Тестовая партия",
        "Проверка цены хода",
        "движок",
        "вы и движок",
        "ничья",
        BoardSize.Size13,
        Komi.For(BoardSize.Size13),
        [
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.White)
        ],
        []);

    /// <summary>Детерминированная оценка позиции: перевес зависит от занятых точек.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <returns>Оценка с перевесом в очках.</returns>
    private static PositionEvaluation EvaluateLead(Board board, StoneColor toMove)
    {
        var size = board.Size.Value;
        var area = board.Size.Area;
        var policy = new double[area + 1];
        policy[area - 1] = 1.0;

        var blackLead = 0.0;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var stone = board.At(new Point((byte)x, (byte)y));

                if (stone == StoneColor.Black)
                {
                    blackLead += x + y;
                }
                else if (stone == StoneColor.White)
                {
                    blackLead -= x + y;
                }
            }
        }

        var lead = toMove == StoneColor.White ? -blackLead : blackLead;

        return new PositionEvaluation(policy, 0.5, area, lead);
    }

    /// <summary>Оценщик со счётчиком вызовов и запоминанием потока: видно, что оценка идёт в фоне.</summary>
    private sealed class LeadEvaluator : IPositionEvaluator
    {
        private readonly bool _preferPass;
        private int _calls;
        private int _threadId;

        /// <summary>Создаёт оценщик; при <paramref name="preferPass"/> лучший ход политики — пас.</summary>
        /// <param name="preferPass">Ставить наибольшую вероятность пасу, а не точке.</param>
        public LeadEvaluator(bool preferPass = false) => _preferPass = preferPass;

        /// <summary>Сколько раз оценщик был вызван.</summary>
        public int Calls => Volatile.Read(ref _calls);

        /// <summary>Поток, в котором выполнялся <see cref="Evaluate"/>.</summary>
        public int ThreadId => Volatile.Read(ref _threadId);

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            Volatile.Write(ref _threadId, Environment.CurrentManagedThreadId);
            _ = Interlocked.Increment(ref _calls);

            var evaluation = EvaluateLead(board, toMove);

            if (!_preferPass)
            {
                return evaluation;
            }

            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[area] = 1.0;

            return new PositionEvaluation(policy, evaluation.WinProbability, area, evaluation.ScoreLead);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик, бросающий исключение: проверка честной недоступности цены (C2).</summary>
    private sealed class ThrowingEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves) =>
            throw new AiException("Сеть не оценила позицию: тестовый сбой.");

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик без ScoreLead: вероятность победы зависит от занятой точки.</summary>
    private sealed class WinProbabilityEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[area - 1] = 1.0;

            var win = 0.5;

            if (board.At(new Point(12, 12)) == StoneColor.Black)
            {
                win = 0.2;
            }
            else if (board.At(new Point(3, 3)) == StoneColor.Black)
            {
                win = 0.6;
            }

            return new PositionEvaluation(policy, win, area, null);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик без потери: перевес не зависит от хода, цена равна нулю.</summary>
    private sealed class FlatEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[area - 1] = 1.0;

            return new PositionEvaluation(policy, 0.5, area, 0.0);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик с политикой на (0,0): сыгранный ход лучше «лучшего» по политике, потеря отрицательна.</summary>
    private sealed class FirstPointEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[0] = 1.0;

            var blackLead = 0.0;

            for (var y = 0; y < board.Size.Value; y++)
            {
                for (var x = 0; x < board.Size.Value; x++)
                {
                    var stone = board.At(new Point((byte)x, (byte)y));

                    if (stone == StoneColor.Black)
                    {
                        blackLead += x + y;
                    }
                    else if (stone == StoneColor.White)
                    {
                        blackLead -= x + y;
                    }
                }
            }

            var lead = toMove == StoneColor.White ? -blackLead : blackLead;

            return new PositionEvaluation(policy, 0.5, area, lead);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик без ScoreLead: потеря вероятности 0,0004 доли (0,04 процентного пункта).</summary>
    private sealed class TinyLossEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[area - 1] = 1.0;

            var win = board.At(new Point(3, 3)) == StoneColor.Black ? 0.5004 : 0.5;

            return new PositionEvaluation(policy, win, area, null);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик без ScoreLead с постоянной вероятностью 0,5: потеря равна нулю.</summary>
    private sealed class FlatWinProbabilityEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[area - 1] = 1.0;

            return new PositionEvaluation(policy, 0.5, area, null);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик, задерживающий первый вызов: проверка отмены при переходе.</summary>
    private sealed class GatedEvaluator : IPositionEvaluator
    {
        private readonly ManualResetEventSlim _gate;
        private int _calls;
        private int _finished;
        private int _first = 1;
        private volatile bool _started;

        /// <summary>Создаёт оценщик, блокирующий первый вызов до открытия шлюза.</summary>
        /// <param name="gate">Шлюз, открывающий первый вызов.</param>
        public GatedEvaluator(ManualResetEventSlim gate) => _gate = gate;

        /// <summary>Первый вызов дошел до оценщика.</summary>
        public bool Started => _started;

        /// <summary>Сколько раз оценщик был вызван.</summary>
        public int Calls => Volatile.Read(ref _calls);

        /// <summary>Сколько вызовов оценщика завершилось.</summary>
        public int Finished => Volatile.Read(ref _finished);

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = Interlocked.Increment(ref _calls);

            if (Interlocked.Exchange(ref _first, 0) == 1)
            {
                _started = true;
                _ = _gate.Wait(TimeSpan.FromSeconds(5));
            }

            var evaluation = EvaluateLead(board, toMove);
            _ = Interlocked.Increment(ref _finished);

            return evaluation;
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик, задерживающий каждый вызов шлюзом: проверка внешней отмены.</summary>
    private sealed class BlockingEvaluator : IPositionEvaluator
    {
        private readonly ManualResetEventSlim _gate;
        private int _started;

        /// <summary>Создаёт оценщик, блокирующий каждый вызов до открытия шлюза.</summary>
        /// <param name="gate">Шлюз, открывающий вызовы.</param>
        public BlockingEvaluator(ManualResetEventSlim gate) => _gate = gate;

        /// <summary>Сколько вызовов оценщика началось.</summary>
        public int Started => Volatile.Read(ref _started);

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = Interlocked.Increment(ref _started);
            _ = _gate.Wait(TimeSpan.FromSeconds(5));

            return EvaluateLead(board, toMove);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Контекст синхронизации с отдельным «UI»-потоком: ловит публикацию с фона.</summary>
    /// <remarks>
    /// Прежняя версия выполняла <see cref="Post"/> синхронно в вызывающем потоке, поэтому
    /// проверка «событие пришло в UI-поток» проходила и без перекладывания. Теперь действия
    /// ставит в очередь и выполняет выделенный поток-владелец, как настоящий UI-поток.
    /// </remarks>
    private sealed class RecordingContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];
        private readonly object _queueGate = new();
        private readonly Thread _thread;
        private int _posts;
        private bool _disposed;

        /// <summary>Создаёт контекст и запускает поток-владелец очереди.</summary>
        public RecordingContext()
        {
            _thread = new Thread(Loop)
            {
                IsBackground = true,
                Name = "ReviewViewModelTests.UI"
            };
            _thread.Start();
        }

        /// <summary>Поток-владелец контекста: события из очереди выполняются только в нём.</summary>
        public int ThreadId => _thread.ManagedThreadId;

        /// <summary>Сколько действий было переложено через контекст.</summary>
        public int Posts => Volatile.Read(ref _posts);

        /// <inheritdoc />
        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_queueGate)
            {
                if (_disposed)
                {
                    return;
                }

                _ = Interlocked.Increment(ref _posts);
                _queue.Add((d, state));
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            lock (_queueGate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _queue.CompleteAdding();
            }

            // Свой поток не ждём, иначе Dispose из самого контекста заблокирует сам себя:
            // поток фоновый и завершится сразу после текущего действия.
            if (Environment.CurrentManagedThreadId != _thread.ManagedThreadId
                && _thread.Join(TimeSpan.FromSeconds(2)))
            {
                _queue.Dispose();
            }
        }

        /// <summary>Выполняет поставленные действия в потоке контекста.</summary>
        private void Loop()
        {
            SynchronizationContext.SetSynchronizationContext(this);

            foreach (var (callback, state) in _queue.GetConsumingEnumerable())
            {
                callback(state);
            }
        }
    }

    /// <summary>Делает один шаг разбора: отвечает на вопрос, если он есть, и играет ход партии.</summary>
    /// <param name="model">Модель разбора.</param>
    /// <remarks>
    /// Партия начинается с вопроса: первый ход ищет игрок, поэтому «Далее» без ответа не двигает
    /// разбор — он не идёт дальше нерешённого вопроса.
    /// </remarks>
    private static void Step(ReviewViewModel model)
    {
        if (model.IsQuiz)
        {
            model.Play(model.QuizPoints[0]);

            return;
        }

        model.Next();
    }

    /// <summary>Ставит модель на первую позицию с вопросом.</summary>
    private static (ReviewViewModel Model, ReviewGame Game) AtQuiz()
    {
        var model = new ReviewViewModel(ReviewLibrary.All, null, null);

        while (!model.IsQuiz && !model.IsCompleted)
        {
            model.Next();
        }

        return (model, ReviewLibrary.All[model.SelectedIndex]);
    }

    /// <summary>Ищет свободную точку, которая не принимается вопросом.</summary>
    private static Point? WrongPoint(ReviewViewModel model)
    {
        for (var x = 0; x < model.Board.Size.Value; x++)
        {
            for (var y = 0; y < model.Board.Size.Value; y++)
            {
                var point = new Point((byte)x, (byte)y);

                if (model.Board.IsEmpty(point) && !model.QuizPoints.Contains(point))
                {
                    return point;
                }
            }
        }

        return null;
    }

    /// <summary>Ищет любую свободную точку доски.</summary>
    private static Point FreePoint(Board board)
    {
        for (var x = 0; x < board.Size.Value; x++)
        {
            for (var y = 0; y < board.Size.Value; y++)
            {
                var point = new Point((byte)x, (byte)y);

                if (board.IsEmpty(point))
                {
                    return point;
                }
            }
        }

        return new Point(0, 0);
    }
}

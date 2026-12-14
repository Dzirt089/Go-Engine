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
            Assert.Contains("Цена хода:", model.CostText, StringComparison.Ordinal);
            Assert.Contains("очк", model.CostText, StringComparison.Ordinal);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>«Ещё раз» очищает кэш и вызывает оценщик заново.</summary>
    [Fact]
    public async Task Ещё_раз_пересчитывает_цену_и_повторяет_вызов_оценщика()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            var evaluator = new LeadEvaluator();
            var model = new ReviewViewModel([TestGame()], null, evaluator);

            model.Next();
            await WaitAsync(() => model.Cost is not null, "цена хода не посчиталась после «Далее»");

            var calls = evaluator.Calls;
            var result = await model.RetryAsync();

            Assert.True(result.IsSuccess, result.Error);
            Assert.True(evaluator.Calls > calls, $"оценщик вызван {evaluator.Calls} раз вместо {calls}+");
            Assert.True(model.HasCost, model.CostText);
        }
        finally
        {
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
            var model = new ReviewViewModel([TestGame()], null, evaluator);

            model.Next();
            await WaitAsync(() => evaluator.Started, "оценка первого хода не началась");

            // Переход вперёд: прежний расчёт отменяется, запускается новый — и оценивает
            // уже другой ход.
            model.Next();
            await WaitAsync(() => model.Cost?.MoveNumber == 1, "цена нового хода не пришла");

            gate.Set();

            await Task.Delay(50);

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
        var context = new RecordingContext();
        var previous = SynchronizationContext.Current;

        try
        {
            SynchronizationContext.SetSynchronizationContext(context);

            var model = new ReviewViewModel([TestGame()], null, new LeadEvaluator());
            var raised = 0;
            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ReviewViewModel.CostText))
                {
                    raised++;
                }
            };

            model.Next();
            await WaitAsync(() => model.Cost is not null, "цена хода не посчиталась");

            Assert.True(context.Posts > 0, "PropertyChanged не прошёл через контекст интерфейса");
            Assert.True(raised > 0, "CostText не уведомлён");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>Ждёт выполнения условия с конечным сроком: фоновая оценка приходит не сразу.</summary>
    /// <param name="condition">Условие готовности.</param>
    /// <param name="because">Что именно не дождались.</param>
    /// <returns>Задача ожидания.</returns>
    private static async Task WaitAsync(Func<bool> condition, string because)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail($"не дождались: {because}");
    }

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

    /// <summary>Оценщик со счётчиком вызовов: видно, что «Ещё раз» пересчитывает позицию.</summary>
    private sealed class LeadEvaluator : IPositionEvaluator
    {
        private int _calls;

        /// <summary>Сколько раз оценщик был вызван.</summary>
        public int Calls => Volatile.Read(ref _calls);

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = Interlocked.Increment(ref _calls);

            return EvaluateLead(board, toMove);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Оценщик, задерживающий первый вызов: проверка отмены при переходе.</summary>
    private sealed class GatedEvaluator : IPositionEvaluator
    {
        private readonly ManualResetEventSlim _gate;
        private int _calls;
        private int _first = 1;
        private volatile bool _started;

        /// <summary>Создаёт оценщик, блокирующий первый вызов до открытия шлюза.</summary>
        /// <param name="gate">Шлюз, открывающий первый вызов.</param>
        public GatedEvaluator(ManualResetEventSlim gate) => _gate = gate;

        /// <summary>Первый вызов дошел до оценщика.</summary>
        public bool Started => _started;

        /// <summary>Сколько раз оценщик был вызван.</summary>
        public int Calls => Volatile.Read(ref _calls);

        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = Interlocked.Increment(ref _calls);

            if (Interlocked.Exchange(ref _first, 0) == 1)
            {
                _started = true;
                _ = _gate.Wait(TimeSpan.FromSeconds(5));
            }

            return EvaluateLead(board, toMove);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }

    /// <summary>Контекст синхронизации с подсчётом перекладываний: след маршрута событий.</summary>
    private sealed class RecordingContext : SynchronizationContext
    {
        private int _posts;

        /// <summary>Сколько действий было переложено через контекст.</summary>
        public int Posts => Volatile.Read(ref _posts);

        /// <inheritdoc />
        public override void Post(SendOrPostCallback d, object? state)
        {
            _ = Interlocked.Increment(ref _posts);
            d(state);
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

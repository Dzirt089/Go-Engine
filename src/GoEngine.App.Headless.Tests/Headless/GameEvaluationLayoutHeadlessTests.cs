using Avalonia;
using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Место оценки хода с подсказкой в партии с ИИ не двигает доску при смене строк.</summary>
/// <remarks>
/// Жалоба пользователя: на телефоне во время расчёта оценки форма меняет размер и доска «пляшет».
/// Причина — карточка статуса в Auto-строке мобильной сетки: появление и перенос строк оценки,
/// цены хода и подсказки меняли её высоту, а по ней пересчитывалась сторона и место доски.
/// Решение — постоянный блок оценки и подсказки: он виден всю партию и держит высоту, поэтому
/// ожидание, результат и подсказка не меняют ни высоту карточки, ни границы доски.
/// </remarks>
public sealed class GameEvaluationLayoutHeadlessTests
{
    [Fact]
    public void На_Телефоне_Ожидание_Результат_И_Подсказка_Не_Меняют_Высоту_Карточки_И_Положение_Доски()
    {
        WithModelsDirectory(() =>
        {
            using var session = HeadlessSession.Start();

            session.Run(async () =>
            {
                using var evaluator = new GatedEvaluator();
                var (model, settings) = CreateModel(evaluator);
                var view = new BoardView(settings, model);
                var window = HeadlessScreen.Show(view, 360, 796);

                try
                {
                    model.StartGame();
                    await evaluator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                    Collect(window);

                    var card = view.FindControl<Border>("MobileStatusCard")!;
                    var host = view.FindControl<Border>("MobileBoardHost")!;
                    var board = view.FindControl<BoardControl>("Board")!;
                    var block = view.FindControl<Border>("MobileEvaluationBlock");
                    var evaluation = view.FindControl<TextBlock>("MobileEvaluationText")!;

                    Assert.NotNull(block);
                    Assert.True(block!.IsVisible, "блок оценки скрыт во время расчёта");
                    Assert.Equal("Идёт расчёт", evaluation.Text);
                    Assert.True(evaluation.IsVisible, "строка «Идёт расчёт» скрыта");

                    var cardHeight = card.Bounds.Height;
                    var hostBounds = host.Bounds;
                    var boardBounds = board.Bounds;

                    Assert.True(cardHeight > 0, "карточка статуса не разложена");
                    Assert.True(block.Bounds.Height > 0, "блок оценки не занимает места");

                    evaluator.Release();
                    await HeadlessScreen.WaitAsync(
                        () => model.GameEvaluationText.StartsWith("Оценка: ", StringComparison.Ordinal),
                        "оценка позиции не появилась");
                    Collect(window);

                    Assert.Equal("Оценка: 54% за чёрных · лучший ход E5", evaluation.Text);
                    AssertSameHeight(cardHeight, card.Bounds.Height, "карточка статуса после результата оценки");
                    AssertSameRect(hostBounds, host.Bounds, "место доски после результата оценки");
                    AssertSameRect(boardBounds, board.Bounds, "доска после результата оценки");

                    var hintButton = view.FindControl<Button>("MobileHintButton")!;
                    HeadlessScreen.Click(window, hintButton);
                    Collect(window);

                    var hintText = view.FindControl<TextBlock>("MobileHintText")!;

                    Assert.True(model.IsHintShown, "подсказка не показалась");
                    Assert.True(hintText.IsVisible, "строка подсказки скрыта");
                    Assert.Equal("Подсказка: E5", hintText.Text);
                    AssertSameHeight(cardHeight, card.Bounds.Height, "карточка статуса после показа подсказки");
                    AssertSameRect(hostBounds, host.Bounds, "место доски после показа подсказки");
                    AssertSameRect(boardBounds, board.Bounds, "доска после показа подсказки");
                }
                finally
                {
                    window.Close();
                }
            });
        });
    }

    [Fact]
    public void На_Телефоне_Длинная_Цена_Хода_Помещается_В_Тот_Же_Блок_И_Не_Двигает_Доску()
    {
        WithModelsDirectory(() =>
        {
            using var session = HeadlessSession.Start();

            session.Run(async () =>
            {
                using var evaluator = new GatedEvaluator();
                var (model, settings) = CreateModel(evaluator);
                var view = new BoardView(settings, model);
                var window = HeadlessScreen.Show(view, 320, 700);

                try
                {
                    model.StartGame();
                    await evaluator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                    evaluator.Release();
                    await HeadlessScreen.WaitAsync(
                        () => model.GameEvaluationText.StartsWith("Оценка: ", StringComparison.Ordinal),
                        "оценка позиции не появилась");
                    Collect(window);

                    var card = view.FindControl<Border>("MobileStatusCard")!;
                    var host = view.FindControl<Border>("MobileBoardHost")!;
                    var board = view.FindControl<BoardControl>("Board")!;
                    var evaluation = view.FindControl<TextBlock>("MobileEvaluationText")!;
                    var moveCost = view.FindControl<TextBlock>("MobileMoveCostText")!;
                    var hintText = view.FindControl<TextBlock>("MobileHintText")!;
                    var block = view.FindControl<Border>("MobileEvaluationBlock");
                    var cardHeight = card.Bounds.Height;
                    var hostBounds = host.Bounds;
                    var boardBounds = board.Bounds;

                    // Самые длинные строки карточки при узком экране: они переносятся на две строки,
                    // но блок держит высоту, рассчитанную на такой запас.
                    evaluation.Text = "Оценка: 54% за чёрных · лучший ход: пас";
                    moveCost.Text = "Ваш ход E5: 40,0% — потеря шансов на победу";
                    hintText.Text = "Подсказка: пас";
                    moveCost.IsVisible = true;
                    hintText.IsVisible = true;
                    Collect(window);

                    Assert.NotNull(block);
                    AssertSameHeight(cardHeight, card.Bounds.Height, "карточка статуса после длинных строк");
                    AssertSameRect(hostBounds, host.Bounds, "место доски после длинных строк");
                    AssertSameRect(boardBounds, board.Bounds, "доска после длинных строк");
                }
                finally
                {
                    window.Close();
                }
            });
        });
    }

    [Fact]
    public void На_Столе_Блок_Оценки_Держит_Высоту_От_Результата_До_Подсказки()
    {
        WithModelsDirectory(() =>
        {
            using var session = HeadlessSession.Start();

            session.Run(async () =>
            {
                using var evaluator = new GatedEvaluator();
                var (model, settings) = CreateModel(evaluator);
                var view = new BoardView(settings, model);
                var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

                try
                {
                    model.StartGame();
                    await evaluator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                    evaluator.Release();
                    await HeadlessScreen.WaitAsync(
                        () => model.GameEvaluationText.StartsWith("Оценка: ", StringComparison.Ordinal),
                        "оценка позиции не появилась");
                    Collect(window);

                    var block = view.FindControl<Border>("EvaluationBlock");
                    var hintText = view.FindControl<TextBlock>("TurnHintText")!;

                    Assert.NotNull(block);
                    Assert.True(block!.IsVisible, "блок оценки скрыт на столе");
                    var blockHeight = block.Bounds.Height;

                    Assert.True(blockHeight > 0, "блок оценки не занимает места на столе");

                    var hintButton = view.FindControl<Button>("HintButton")!;
                    HeadlessScreen.Click(window, hintButton);
                    Collect(window);

                    Assert.True(model.IsHintShown, "подсказка не показалась на столе");
                    Assert.True(hintText.IsVisible, "строка подсказки скрыта на столе");
                    AssertSameHeight(blockHeight, block.Bounds.Height, "блок оценки на столе после подсказки");
                }
                finally
                {
                    window.Close();
                }
            });
        });
    }

    /// <summary>Доводит раскладку и очередь диспетчера до готовности после смены состояния.</summary>
    /// <param name="window">Верхний уровень теста.</param>
    private static void Collect(Window window)
    {
        window.UpdateLayout();
        HeadlessScreen.Pump();
        window.UpdateLayout();
        HeadlessScreen.Pump();
    }

    /// <summary>Сверяет высоты с допуском на дробную укладку.</summary>
    /// <param name="expected">Ожидаемая высота.</param>
    /// <param name="actual">Полученная высота.</param>
    /// <param name="because">Что проверяется.</param>
    private static void AssertSameHeight(double expected, double actual, string because) =>
        Assert.True(
            Math.Abs(expected - actual) <= 0.5,
            $"{because}: высота была {expected:F1}, стала {actual:F1}");

    /// <summary>Сверяет границы с допуском на дробную укладку.</summary>
    /// <param name="expected">Ожидаемые границы.</param>
    /// <param name="actual">Полученные границы.</param>
    /// <param name="because">Что проверяется.</param>
    private static void AssertSameRect(Rect expected, Rect actual, string because) =>
        Assert.True(
            Math.Abs(expected.X - actual.X) <= 0.5
            && Math.Abs(expected.Y - actual.Y) <= 0.5
            && Math.Abs(expected.Width - actual.Width) <= 0.5
            && Math.Abs(expected.Height - actual.Height) <= 0.5,
            $"{because}: было {expected}, стало {actual}");

    /// <summary>Создаёт модель 9×9 с задерживаемым оценщиком: 54% за чёрных, лучший ход E5.</summary>
    /// <param name="evaluator">Оценщик позиции.</param>
    /// <returns>Модель и её настройки.</returns>
    private static (MainViewModel Model, AppSettings Settings) CreateModel(IPositionEvaluator evaluator)
    {
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu30,
            StoneColor.Black,
            Komi.For9x9);
        var model = new MainViewModel(
            settings,
            new Random(20260926),
            evaluator,
            new HashSet<int> { 9 });

        return (model, settings);
    }

    /// <summary>Временно задаёт каталог моделей и восстанавливает прежний.</summary>
    /// <param name="test">Проверка, которой нужен каталог.</param>
    private static void WithModelsDirectory(Action test)
    {
        var previous = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = "models";

        try
        {
            test();
        }
        finally
        {
            global::GoEngine.App.App.ModelsDirectory = previous;
        }
    }

    /// <summary>Оценщик, у которого первый проход сети ждёт разрешения: 54%, политика в E5.</summary>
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
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[40] = 1.0;

            return new PositionEvaluation(policy, 0.54, area);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;

        /// <inheritdoc />
        public void Dispose() => _release.Dispose();
    }
}

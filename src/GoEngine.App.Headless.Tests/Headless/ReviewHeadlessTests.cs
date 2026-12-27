using Avalonia.Controls;
using Avalonia.VisualTree;
using GoEngine.AI;
using GoEngine.App.ViewModels;
using GoEngine.App.Tests;
using GoEngine.App.Views;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Headless.Tests;

/// <summary>Экран разбора в настоящем дереве вида: цена хода, прогресс и навигация по ходам.</summary>
/// <remarks>
/// Проверяется проводка, а не правило: модель уже умеет считать цену (это проверяют тесты
/// модели), а здесь важно, что вид показывает строку цены, что кнопка «Далее» запускает
/// фоновую оценку и результат доходит до надписи. Кнопок «Ещё раз» и «Экспорт SGF» больше нет
/// (задача 2).
/// </remarks>
public sealed class ReviewHeadlessTests
{
    [Fact]
    public void Экран_Разбора_Показывает_Цену_По_Далее_И_Не_Показывает_Удалённые_Блоки()
    {
        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var model = new ReviewViewModel([TestGame()], null, new LeadEvaluator());
            var view = new ReviewView(model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var costText = view.FindControl<TextBlock>("CostTextBlock");
                var next = view.FindControl<Button>("NextButton");

                Assert.NotNull(costText);
                Assert.NotNull(next);
                Assert.Null(view.FindControl<Button>("RetryButton"));
                Assert.Null(view.FindControl<Button>("ExportSgfButton"));
                Assert.Null(view.FindControl<TextBlock>("ReviewEyebrowText"));
                Assert.Null(view.FindControl<TextBlock>("Heading"));

                // До первого расчёта строка цены скрыта: «оценка недоступна» до хода
                // читалась бы как поломка.
                Assert.False(costText!.IsVisible, "строка цены видна до расчёта");

                HeadlessScreen.Click(window, next!);

                await HeadlessScreen.WaitAsync(
                    () => model.Cost is not null,
                    "цена хода не посчиталась после «Далее»");
                HeadlessScreen.Pump();

                Assert.True(costText.IsVisible, "строка цены не видна после расчёта");
                Assert.Equal(model.CostText, costText.Text);
                Assert.StartsWith("Цена хода: ", costText.Text ?? string.Empty, StringComparison.Ordinal);
                Assert.Equal(model.PositionAssessmentText, view.FindControl<TextBlock>("AssessmentText")!.Text);
                Assert.True(view.FindControl<ProgressBar>("CostProgress")!.IsVisible, "полоса оценки скрыта при живой оценке");
                Assert.True(view.FindControl<TextBlock>("CostHintText")!.IsVisible, "пояснение к цене скрыто");
                Assert.True(view.FindControl<TextBlock>("AssessmentHintText")!.IsVisible, "пояснение к оценке скрыто");
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>При наличии цены видны лучший ход и хотя бы один элемент списка дорогих ходов.</summary>
    [Fact]
    public void Экран_Разбора_Показывает_Лучший_Ход_И_Дорогие_Ходы()
    {
        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var model = new ReviewViewModel([TestGame()], null, new LeadEvaluator());
            var view = new ReviewView(model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var next = view.FindControl<Button>("NextButton");
                var bestMove = view.FindControl<TextBlock>("BestMoveText");
                var expensiveText = view.FindControl<TextBlock>("ExpensiveMovesText");

                Assert.NotNull(next);
                Assert.NotNull(bestMove);
                Assert.NotNull(expensiveText);
                Assert.False(bestMove!.IsVisible, "строка лучшего хода видна до расчёта");

                HeadlessScreen.Click(window, next!);

                await HeadlessScreen.WaitAsync(
                    () => model.Cost is not null && model.HasExpensiveMoves,
                    "цена хода с дорогим ходом не посчиталась");
                window.UpdateLayout();
                HeadlessScreen.Pump();

                Assert.True(bestMove.IsVisible, "строка лучшего хода не видна после расчёта");
                Assert.StartsWith("Лучший ход ", bestMove.Text ?? string.Empty, StringComparison.Ordinal);
                Assert.True(expensiveText!.IsVisible, "строка дорогих ходов не видна");
                Assert.StartsWith("Дорогие ходы: ", expensiveText.Text ?? string.Empty, StringComparison.Ordinal);
                Assert.Contains("(−", expensiveText.Text ?? string.Empty, StringComparison.Ordinal);
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Без модели экран показывает видимую строку «Оценка недоступна» после «Далее».</summary>
    [Fact]
    public void Экран_Разбора_Без_Модели_Показывает_Недоступность()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var model = new ReviewViewModel([TestGame()], null, null);
            var view = new ReviewView(model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var costText = view.FindControl<TextBlock>("CostTextBlock");
                var next = view.FindControl<Button>("NextButton");

                Assert.NotNull(costText);
                Assert.NotNull(next);
                Assert.False(costText!.IsVisible, "строка цены видна до хода");

                HeadlessScreen.Click(window, next!);
                window.UpdateLayout();
                HeadlessScreen.Pump();

                Assert.True(costText.IsVisible, "строка цены не видна без модели после «Далее»");
                Assert.Equal(ReviewViewModel.CostUnavailableText, costText.Text);
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Партия 13×13 без заметок: цена хода считается числом (C1).</summary>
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
            Move.Play(new GoEngine.Core.Point(3, 3), StoneColor.Black),
            Move.Play(new GoEngine.Core.Point(4, 4), StoneColor.White)
        ],
        []);

    /// <summary>Оценщик с перевесом в очках: цена хода даёт потерю выше порога дорогого хода.</summary>
    private sealed class LeadEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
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
                    var stone = board.At(new GoEngine.Core.Point((byte)x, (byte)y));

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
}

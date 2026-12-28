using Avalonia.Controls;
using Avalonia.LogicalTree;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Оценщик хода и подсказка в настоящем дереве вида партии.</summary>
/// <remarks>
/// Проверяется проводка, а не правило: модель уже умеет оценивать позицию (это проверяют тесты
/// модели), а здесь важно, что строки оценки видны в карточке хода и на телефоне, кнопка
/// и пункт меню «Подсказка» переключают подсказку, а кольцо на доске стоит в точке лучшего хода.
/// </remarks>
public sealed class GameEvaluationHeadlessTests
{
    [Fact]
    public void В_партии_с_ИИ_Видны_Оценка_Лучший_Ход_И_Подсказка_На_Доске()
    {
        WithModelsDirectory(() =>
        {
            using var session = HeadlessSession.Start();

            session.Run(async () =>
            {
                var (model, settings) = CreateModel();
                var view = new BoardView(settings, model);
                var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

                try
                {
                    model.StartGame();

                    await HeadlessScreen.WaitAsync(
                        () => model.GameEvaluationText.StartsWith("Оценка: ", StringComparison.Ordinal),
                        "оценка позиции не появилась");
                    HeadlessScreen.Pump();

                    var evaluation = view.FindControl<TextBlock>("TurnEvaluationText");
                    var hintText = view.FindControl<TextBlock>("TurnHintText");
                    var hintButton = view.FindControl<Button>("HintButton");
                    var menuButton = view.FindControl<Button>("MenuHintButton");
                    var board = view.FindControl<BoardControl>("Board");

                    Assert.NotNull(evaluation);
                    Assert.NotNull(hintText);
                    Assert.NotNull(hintButton);
                    Assert.NotNull(menuButton);
                    Assert.NotNull(board);
                    Assert.True(evaluation!.IsVisible, "строка оценки скрыта в партии с ИИ");
                    Assert.Equal("Оценка: 54% за чёрных · лучший ход E5", evaluation.Text);
                    Assert.True(hintButton!.IsVisible, "кнопка «Подсказка» скрыта в партии с ИИ");
                    Assert.True(hintButton.Bounds.Height >= 48, "кнопка «Подсказка» ниже 48 DIP");
                    Assert.True(menuButton!.IsVisible, "пункт «Подсказка» скрыт в меню партии");
                    Assert.False(hintText!.IsVisible, "текст подсказки виден до нажатия");

                    view.ShowDetails();
                    HeadlessScreen.Pump();

                    var detailsRows = view.FindControl<StackPanel>("DetailsRows")!;
                    var texts = detailsRows.GetLogicalDescendants()
                        .OfType<TextBlock>()
                        .Select(block => block.Text ?? string.Empty)
                        .ToList();

                    Assert.Contains("Оценка позиции", texts);
                    Assert.Contains("54% за чёрных", texts);
                    Assert.Contains("Лучший ход", texts);
                    Assert.Contains("E5", texts);
                    Assert.Contains("Цена вашего хода", texts);

                    view.HideDetails();
                    HeadlessScreen.Pump();
                    HeadlessScreen.Click(window, hintButton);

                    Assert.True(model.IsHintShown, "подсказка не показалась по кнопке");
                    Assert.Equal(new Point(4, 4), model.HintPoint);
                    Assert.Equal(model.HintPoint, board!.HintPoint);
                    Assert.True(hintText.IsVisible, "текст подсказки скрыт после показа");
                    Assert.Equal("Подсказка: E5", hintText.Text);

                    HeadlessScreen.Click(window, hintButton);

                    Assert.False(model.IsHintShown, "повторное нажатие не скрыло подсказку");
                    Assert.Null(board.HintPoint);
                    HeadlessScreen.Pump();
                    Assert.False(hintText.IsVisible, "текст подсказки остался после скрытия");

                    view.ShowMenu();
                    HeadlessScreen.Pump();

                    // В тестах без окна таймер выезда шторки не тикает: доводим анимацию и
                    // укладку до конца, иначе клик может прийтись мимо сдвинутой карточки меню.
                    view.FinishSheetSlideForTests();
                    window.UpdateLayout();
                    HeadlessScreen.Pump();

                    HeadlessScreen.Click(window, menuButton);

                    Assert.True(model.IsHintShown, "пункт меню «Подсказка» не показал подсказку");
                    Assert.Equal(new Point(4, 4), board.HintPoint);
                }
                finally
                {
                    window.Close();
                }
            });
        });
    }

    [Fact]
    public void На_Телефоне_Оценка_И_Кнопка_Подсказки_Видны_И_Подсказка_Показывается()
    {
        WithModelsDirectory(() =>
        {
            using var session = HeadlessSession.Start();

            session.Run(async () =>
            {
                var (model, settings) = CreateModel();
                var view = new BoardView(settings, model);
                var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

                try
                {
                    model.StartGame();

                    await HeadlessScreen.WaitAsync(
                        () => model.GameEvaluationText.StartsWith("Оценка: ", StringComparison.Ordinal),
                        "оценка позиции не появилась на телефоне");
                    window.UpdateLayout();
                    HeadlessScreen.Pump();

                    var evaluation = view.FindControl<TextBlock>("MobileEvaluationText");
                    var hintText = view.FindControl<TextBlock>("MobileHintText");
                    var hintButton = view.FindControl<Button>("MobileHintButton");

                    Assert.NotNull(evaluation);
                    Assert.NotNull(hintText);
                    Assert.NotNull(hintButton);
                    Assert.True(evaluation!.IsVisible, "строка оценки скрыта в мобильной карточке статуса");
                    Assert.Equal(model.GameEvaluationText, evaluation.Text);
                    Assert.True(evaluation.Bounds.Width > 0 && evaluation.Bounds.Height > 0, "строка оценки не помещается");
                    Assert.Contains("· лучший ход E5", evaluation.Text ?? string.Empty, StringComparison.Ordinal);
                    Assert.True(hintButton!.IsVisible, "кнопка «Подсказка» скрыта на телефоне");
                    Assert.True(hintButton.Bounds.Height >= 48, "мобильная кнопка «Подсказка» ниже 48 DIP");
                    Assert.True(hintButton.Bounds.Right <= view.Bounds.Width + 0.5, "кнопка «Подсказка» вылезает за экран");

                    HeadlessScreen.Click(window, hintButton);

                    Assert.True(model.IsHintShown, "подсказка не показалась на телефоне");
                    HeadlessScreen.Pump();
                    Assert.True(hintText!.IsVisible, "текст подсказки скрыт в мобильной карточке");
                    Assert.Equal("Подсказка: E5", hintText.Text);
                    Assert.True(hintText.Bounds.Height > 0, "текст подсказки не помещается");
                }
                finally
                {
                    window.Close();
                }
            });
        });
    }

    [Fact]
    public void В_партии_С_Другом_Строк_Оценки_Кнопки_И_Пункта_Меню_Нет()
    {
        WithModelsDirectory(() =>
        {
            using var session = HeadlessSession.Start();

            session.Run(() =>
            {
                var (model, settings) = CreateModel();
                model.StartFriendGame();
                var view = new BoardView(settings, model);
                var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

                try
                {
                    HeadlessScreen.Pump();

                    Assert.False(view.FindControl<TextBlock>("TurnEvaluationText")!.IsVisible, "оценка видна в партии с другом");
                    Assert.False(view.FindControl<Button>("HintButton")!.IsVisible, "кнопка «Подсказка» видна в партии с другом");
                    Assert.False(view.FindControl<Button>("MobileHintButton")!.IsVisible, "мобильная «Подсказка» видна в партии с другом");

                    view.ShowMenu();
                    HeadlessScreen.Pump();

                    Assert.False(view.FindControl<Button>("MenuHintButton")!.IsVisible, "пункт «Подсказка» виден в партии с другом");
                }
                finally
                {
                    window.Close();
                }
            });
        });
    }

    /// <summary>Создаёт модель 9×9 с подставным оценщиком: 54% за чёрных, лучший ход E5.</summary>
    /// <returns>Модель и её настройки.</returns>
    private static (MainViewModel Model, AppSettings Settings) CreateModel()
    {
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu30,
            StoneColor.Black,
            Komi.For9x9);
        var model = new MainViewModel(
            settings,
            new Random(20260926),
            new FixedEvaluator(),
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

    /// <summary>Оценщик с постоянной вероятностью 54% и политикой в точке E5.</summary>
    private sealed class FixedEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            _ = toMove;
            _ = komi;
            _ = moves;
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[40] = 1.0;

            return new PositionEvaluation(policy, 0.54, area);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }
}

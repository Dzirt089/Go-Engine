using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Проверки обратной связи видов при отказах сохранения и хода соперника.</summary>
/// <remarks>
/// G1#2: ошибка записи настроек и оформления раньше молча терялась, и игрок узнавал о ней
/// только после перезапуска. Вид обязан показать причину словами. G1#1/G3#3: отказ нейросети
/// в ходе AI обязан дойти до игрока подсказкой, а не оставить партию молча на ходе соперника.
/// </remarks>
public sealed class SaveFeedbackViewTests
{
    [Fact]
    public void Ошибка_Сохранения_Настроек_Показывается_Игроку()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var view = new BoardView(settings, viewModel: model);
        view.SaveSettings = _ => Result.Fail("Не удалось сохранить настройки: нет доступа к файлу");

        view.FindControl<SettingsView>("SettingsArea")!.Accept();

        var hint = view.FindControl<TextBlock>("Hint")!;
        Assert.True(hint.IsVisible, "ошибка сохранения не показана игроку");
        Assert.Contains("Не удалось сохранить настройки", hint.Text ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Отказ_Нейросети_В_Ходе_AI_Показывается_Подсказкой()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);
        var previous = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = "models";

        try
        {
            var model = new MainViewModel(
                settings,
                new Random(TestViewModel.Seed),
                new ThrowingEvaluator(),
                new HashSet<int> { 9 });
            var view = new BoardView(settings, viewModel: model);

            await model.StartGameAsync();

            var hint = view.FindControl<TextBlock>("Hint")!;
            Assert.True(hint.IsVisible, "отказ сети не показан игроку");
            Assert.Contains("Соперник не смог сделать ход", hint.Text ?? string.Empty, StringComparison.Ordinal);
        }
        finally
        {
            global::GoEngine.App.App.ModelsDirectory = previous;
        }
    }

    [Fact]
    public async Task Фоновое_действие_Вида_Не_Роняет_Обработчик()
    {
        // G3#3: задача вида из обработчика не должна оставлять необработанное исключение.
        var exception = await Record.ExceptionAsync(() => ViewTasks.RunAsync(
            () => Task.FromException(new InvalidOperationException("сбой вида")),
            AppLog.For<SaveFeedbackViewTests>(),
            "Проверка"));

        Assert.Null(exception);
    }

    /// <summary>Оценщик, который отказывает при каждом обращении, как сеть при сбое.</summary>
    private sealed class ThrowingEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves) =>
            throw new AiException("Сеть не оценила позицию: тестовый отказ");

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }
}

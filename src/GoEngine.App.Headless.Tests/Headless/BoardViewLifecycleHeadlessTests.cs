using Avalonia.Controls;
using Avalonia.VisualTree;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Tests;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Жизненный цикл вида партии в настоящем дереве: отсоединение и повторное подключение.</summary>
/// <remarks>
/// Регрессия Task 5: таймеры и подписки вида обязаны сниматься при отсоединении и возвращаться
/// при подключении без дублей — иначе пересоздание активности Android копит обработчики
/// и тикающие таймеры.
/// </remarks>
public sealed class BoardViewLifecycleHeadlessTests
{
    [Fact]
    public void Повторное_Отсоединение_И_Подключение_Не_Дублирует_Подписки()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                for (var cycle = 0; cycle < 2; cycle++)
                {
                    Detach(window, view);
                    Assert.False(view.IsLifecycleSubscribed, "подписки остались после отсоединения");

                    var detachedBefore = view.RefreshSummaryCount;
                    model.ShowTerritory = true;
                    Assert.Equal(0, view.RefreshSummaryCount - detachedBefore);
                    model.ShowTerritory = false;

                    Attach(window, view);
                    Assert.True(view.IsLifecycleSubscribed, "подписки не восстановились");

                    var attachedBefore = view.RefreshSummaryCount;
                    model.ShowTerritory = true;
                    Assert.Equal(1, view.RefreshSummaryCount - attachedBefore);
                    model.ShowTerritory = false;
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Отсоединение_Останавливает_Таймеры_А_Подключение_Возвращает_Часы_И_Подсказку()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                model.StartGame();
                view.ShowHint("сообщение");
                view.ShowMenu();
                HeadlessScreen.Pump();

                Assert.True(view.HasRunningTimers, "перед отсоединением таймеры должны идти");
                Assert.Equal(1, view.HintTimerHandlerCount);
                Assert.Equal(1, view.SheetTimerHandlerCount);

                Detach(window, view);
                Assert.False(view.HasRunningTimers, "таймеры продолжили идти после отсоединения");

                Attach(window, view);
                Assert.True(view.HasRunningTimers, "часы и подсказка не восстановили таймеры");
                Assert.Equal(1, view.HintTimerHandlerCount);
                Assert.Equal(1, view.SheetTimerHandlerCount);

                view.CloseMenu();
                view.ShowMenu();
                Assert.Equal(1, view.SheetTimerHandlerCount);
            }
            finally
            {
                model.CancelThinking();
                window.Close();
            }
        });
    }

    [Fact]
    public void Отсоединение_Вида_Оболочки_Снимает_Подписку_На_Модель()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                Assert.True(view.IsLifecycleSubscribed);
                Assert.True(view.HomeArea!.IsVisible);

                Detach(window, view);
                Assert.False(view.IsLifecycleSubscribed, "подписки оболочки остались после отсоединения");

                // Пока оболочка отсоединена, переключение раздела её не обновляет.
                shell.ShowMenu();
                Assert.False(view.MenuArea!.IsVisible);

                Attach(window, view);
                Assert.True(view.IsLifecycleSubscribed, "подписки оболочки не восстановились");
                Assert.True(view.MenuArea!.IsVisible, "оболочка не догнала состояние модели после подключения");

                shell.ShowHome();
                Assert.True(view.HomeArea.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Отсоединение_Экрана_Настройки_Снимает_Подписку_На_Модель()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var model = new AiSetupViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new AiSetupView(model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);
            var backRequests = 0;
            view.BackRequested += (_, _) => backRequests++;

            try
            {
                Assert.True(view.IsLifecycleSubscribed);

                Detach(window, view);
                Assert.False(view.IsLifecycleSubscribed, "подписки экрана остались после отсоединения");

                model.Back();
                Assert.Equal(0, backRequests);

                Attach(window, view);
                Assert.True(view.IsLifecycleSubscribed, "подписки экрана не восстановились");

                model.Back();
                Assert.Equal(1, backRequests);
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Отсоединяет вид от окна и доводит раскладку.</summary>
    /// <param name="window">Верхний уровень с видом.</param>
    /// <param name="view">Отсоединяемый вид.</param>
    private static void Detach(Window window, Control view)
    {
        Assert.Same(view, window.Content);

        window.Content = null;
        window.UpdateLayout();
        HeadlessScreen.Pump();

        Assert.Null(view.GetVisualRoot());
    }

    /// <summary>Возвращает вид в окно и доводит раскладку.</summary>
    /// <param name="window">Верхний уровень.</param>
    /// <param name="view">Подключаемый вид.</param>
    private static void Attach(Window window, Control view)
    {
        window.Content = view;
        window.UpdateLayout();
        HeadlessScreen.Pump();

        Assert.NotNull(view.GetVisualRoot());
    }
}

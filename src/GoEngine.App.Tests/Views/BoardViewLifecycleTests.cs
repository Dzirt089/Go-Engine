using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты жизненного цикла вида партии: таймеры и подписки не плодятся.</summary>
/// <remarks>
/// Регрессия Task 5: раньше таймер подсказки подписывался на тик при каждом планировании
/// после срабатывания, а отсоединённый вид продолжал держать подписки модели и таймеры.
/// </remarks>
public sealed class BoardViewLifecycleTests
{
    [Fact]
    public void Повторное_планирование_подсказки_не_добавляет_обработчик_таймера()
    {
        var (view, _) = Create();

        view.ShowHint("первое сообщение");
        view.ExpireHintForTests();
        view.ShowHint("второе сообщение");
        view.ExpireHintForTests();
        view.ShowHint("третье сообщение");

        Assert.Equal(1, view.HintTimerHandlerCount);
        Assert.True(view.FindControl<Border>("MobileHintPill")!.IsVisible);
    }

    [Fact]
    public void Таймер_подсказки_прячет_сообщение_по_срабатыванию()
    {
        var (view, _) = Create();

        view.ShowHint("Партия сохранена: game.sgf");
        view.ExpireHintForTests();

        Assert.False(view.FindControl<Border>("MobileHintPill")!.IsVisible);
        Assert.False(view.FindControl<TextBlock>("Hint")!.IsVisible);
        Assert.False(view.FindControl<TextBlock>("MobileHint")!.IsVisible);
    }

    [Fact]
    public void Повторный_выезд_шторки_не_добавляет_обработчик_таймера()
    {
        var (view, _) = Create();

        view.ShowMenu();
        view.CloseMenu();
        view.ShowMenu();

        Assert.Equal(1, view.SheetTimerHandlerCount);
    }

    /// <summary>Создаёт вид и модель партии 9×9 без окна.</summary>
    /// <returns>Вид и его модель.</returns>
    private static (BoardView View, MainViewModel Model) Create()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        return (new BoardView(settings, model), model);
    }
}

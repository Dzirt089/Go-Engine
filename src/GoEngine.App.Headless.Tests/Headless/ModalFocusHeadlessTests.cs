using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Модальные подтверждения забирают фокус, изолируют фон и возвращают фокус.</summary>
/// <remarks>
/// G1#6: подтверждения отмены, конца партии, выхода и выхода из сети только показывали оверлей:
/// Tab продолжал обходить фоновые кнопки, а после закрытия фокус терялся.
/// </remarks>
public sealed class ModalFocusHeadlessTests
{
    [Fact]
    public void Подтверждение_Отмены_Партии_Захватывает_Фокус_И_Возвращает_Его()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var overlay = view.FindControl<Border>("AbortOverlay")!;
                var cancel = view.FindControl<Button>("AbortCancelButton")!;
                var confirm = view.FindControl<Button>("AbortConfirmButton")!;
                var initiator = view.FindControl<Button>("DetailsButton")!;
                var layout = view.FindControl<Grid>("Layout")!;

                model.StartGame();
                HeadlessScreen.Pump();

                initiator.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();
                Assert.True(initiator.IsFocused, "кнопка-инициатор не получила фокус");

                view.ShowAbortConfirm();
                HeadlessScreen.Pump();

                Assert.True(overlay.IsVisible);
                Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(overlay));
                Assert.True(cancel.IsFocused, "фокус не перешёл на первую кнопку подтверждения");
                Assert.False(layout.IsEnabled, "фон остался активным при открытом подтверждении");

                Press(window, Key.Tab, PhysicalKey.Tab);
                Assert.True(confirm.IsFocused, "Tab не дошёл до второй кнопки подтверждения");
                Press(window, Key.Tab, PhysicalKey.Tab);
                Assert.True(cancel.IsFocused, "Tab вышел за пределы подтверждения");

                view.HideAbortConfirm();
                HeadlessScreen.Pump();

                Assert.False(overlay.IsVisible);
                Assert.True(layout.IsEnabled, "фон не вернулся после закрытия подтверждения");
                Assert.True(initiator.IsFocused, "фокус не вернулся к кнопке, открывшей вопрос");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Окно_Подробностей_Захватывает_Фокус_И_Возвращает_Его()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var overlay = view.FindControl<Border>("DetailsOverlay")!;
                var close = view.FindControl<Button>("DetailsCloseIconButton")!;
                var initiator = view.FindControl<Button>("DetailsButton")!;
                var layout = view.FindControl<Grid>("Layout")!;

                model.StartGame();
                HeadlessScreen.Pump();
                initiator.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();
                Assert.True(initiator.IsFocused, "кнопка-инициатор не получила фокус");

                view.ShowDetails();
                HeadlessScreen.Pump();

                Assert.True(overlay.IsVisible);
                Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(overlay));
                Assert.True(close.IsFocused, "фокус не перешёл на крестик подробностей");
                Assert.False(layout.IsEnabled, "фон остался активным при открытых подробностях");

                view.HideDetails();
                HeadlessScreen.Pump();

                Assert.False(overlay.IsVisible);
                Assert.True(layout.IsEnabled, "фон не вернулся после закрытия подробностей");
                Assert.True(initiator.IsFocused, "фокус не вернулся к кнопке, открывшей подробности");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Escape_Закрывает_Подробности_И_Возвращает_Фокус()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var overlay = view.FindControl<Border>("DetailsOverlay")!;
                var initiator = view.FindControl<Button>("DetailsButton")!;

                model.StartGame();
                HeadlessScreen.Pump();
                initiator.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                view.ShowDetails();
                HeadlessScreen.Pump();
                Assert.True(overlay.IsVisible);
                Assert.True(view.IsDetailsShown);

                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                HeadlessScreen.Pump();

                Assert.False(overlay.IsVisible, "Esc не закрыл подробности");
                Assert.False(view.IsDetailsShown);
                Assert.True(initiator.IsFocused, "фокус не вернулся к кнопке, открывшей подробности");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Подтверждение_Конца_Партии_Захватывает_Фокус_И_Возвращает_Его()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var overlay = view.FindControl<Border>("FinishOverlay")!;
                var cancel = view.FindControl<Button>("FinishCancelButton")!;
                var initiator = view.FindControl<Button>("DetailsButton")!;

                model.StartGame();
                HeadlessScreen.Pump();
                initiator.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                view.ShowFinishConfirm();
                HeadlessScreen.Pump();

                Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(overlay));
                Assert.True(cancel.IsFocused, "фокус не перешёл на первую кнопку подтверждения");

                view.HideFinishConfirm();
                HeadlessScreen.Pump();

                Assert.True(initiator.IsFocused, "фокус не вернулся к инициатору");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Подтверждение_Выхода_Захватывает_Фокус_И_Возвращает_Его()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var shell = CreateShell(settings);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            shell.ShowMenu();
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var overlay = view.FindControl<Border>("ExitOverlay")!;
                var cancel = view.FindControl<Button>("ExitCancelButton")!;
                var initiator = view.MenuArea!.FindControl<Button>("ExitRow")!;
                var content = view.FindControl<Panel>("ModeContent")!;

                initiator.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();
                Assert.True(initiator.IsFocused, "строка «Выход» не получила фокус");

                view.ShowExitConfirm();
                HeadlessScreen.Pump();

                Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(overlay));
                Assert.True(cancel.IsFocused, "фокус не перешёл на «Остаться»");
                Assert.False(content.IsEnabled, "содержимое оболочки осталось активным");

                view.HideExitConfirm();
                HeadlessScreen.Pump();

                Assert.True(content.IsEnabled, "содержимое оболочки не вернулось");
                Assert.True(initiator.IsFocused, "фокус не вернулся к строке «Выход»");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Окно_О_Программе_Захватывает_Фокус_На_Крестике_И_Возвращает_Его()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var shell = CreateShell(settings);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            shell.ShowMenu();
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var close = view.FindControl<AboutView>("AboutArea")!.FindControl<Button>("AboutCloseIconButton")!;
                var initiator = view.MenuArea!.FindControl<Button>("AboutRow")!;

                initiator.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();
                Assert.True(initiator.IsFocused, "строка «О программе» не получила фокус");

                view.ShowAbout();
                HeadlessScreen.Pump();

                Assert.True(view.IsAboutShown, "«О программе» не открылось");
                Assert.True(close.IsFocused, "фокус не перешёл на крестик «О программе»");

                view.HideAbout();
                HeadlessScreen.Pump();

                Assert.False(view.IsAboutShown, "«О программе» не закрылось");
                Assert.True(initiator.IsFocused, "фокус не вернулся к строке «О программе»");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Подтверждение_Выхода_Из_Сети_Захватывает_Фокус_И_Возвращает_Его()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var shell = CreateShell(settings);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var overlay = view.FindControl<Border>("NetworkLeaveConfirmOverlay")!;
                var cancel = view.FindControl<Button>("NetworkLeaveCancelButton")!;
                var initiator = view.HomeArea!.FindControl<Button>("AiCard")!;

                initiator.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                view.ShowNetworkLeaveConfirm();
                HeadlessScreen.Pump();

                Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(overlay));
                Assert.True(cancel.IsFocused, "фокус не перешёл на «Остаться»");

                view.HideNetworkLeaveConfirm();
                HeadlessScreen.Pump();

                Assert.True(initiator.IsFocused, "фокус не вернулся на карточку главного экрана");
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Собирает модель оболочки с детерминированной партией.</summary>
    /// <param name="settings">Настройки партии.</param>
    /// <returns>Модель оболочки.</returns>
    private static ShellViewModel CreateShell(AppSettings settings) =>
        new(
            settings,
            new MainViewModel(settings, new Random(TestViewModel.Seed)),
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));

    /// <summary>Нажимает и отпускает клавишу через headless-ввод.</summary>
    /// <param name="window">Верхний уровень теста.</param>
    /// <param name="key">Логическая клавиша.</param>
    /// <param name="physical">Физическая клавиша.</param>
    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, "\t");
        window.KeyRelease(key, RawInputModifiers.None, physical, "\t");
        HeadlessScreen.Pump();
    }
}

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

/// <summary>Escape в оболочке работает как системная «Назад»: закрывает слой и возвращает из обучения.</summary>
/// <remarks>
/// Регрессия аудита режимов обучения: у оболочки был только <c>TopLevel.BackRequested</c>
/// (системная кнопка Android), а на настольном компьютере Esc не закрывал словарь и подтверждение
/// и не возвращал из уроков, разбора и задач.
/// </remarks>
public sealed class ShellEscapeHeadlessTests
{
    [Fact]
    public void Escape_Закрывает_Словарь_Подтверждение_И_Возвращает_Из_Обучения_И_Задач()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var shell = new ShellViewModel(
            settings,
            new MainViewModel(settings, new Random(TestViewModel.Seed)),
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
                // Экран урока: Esc возвращает на главную.
                HeadlessScreen.Click(window, Card(view, "LessonCard"));
                Assert.True(shell.IsLessonSection, "карточка не открыла обучение");
                PressEscape(window, view.FindControl<Button>("StudyBackButton")!);
                Assert.True(shell.IsHomeSection, "Esc не вернул из урока");

                // Экран разбора: Esc возвращает на главную.
                HeadlessScreen.Click(window, Card(view, "LessonCard"));
                HeadlessScreen.Click(window, view.FindControl<Button>("ReviewsTab")!);
                Assert.True(shell.IsReviewsStudy, "вкладка не открыла разбор");
                PressEscape(window, view.FindControl<Button>("ReviewsTab")!);
                Assert.True(shell.IsHomeSection, "Esc не вернул из разбора");

                // Экран задач: Esc возвращает на главную.
                HeadlessScreen.Click(window, Card(view, "LessonCard"));
                HeadlessScreen.Click(window, view.FindControl<Button>("ProblemsTab")!);
                Assert.True(shell.IsProblemsStudy, "вкладка не открыла задачи");
                PressEscape(window, view.FindControl<Button>("ProblemsTab")!);
                Assert.True(shell.IsHomeSection, "Esc не вернул из задач");

                // Словарь: открывается кнопкой в шапке обучения, Esc закрывает оверлей
                // и оставляет игрока в обучении, а не отправляет на главную.
                HeadlessScreen.Click(window, Card(view, "LessonCard"));
                HeadlessScreen.Click(window, view.FindControl<Button>("GlossaryButton")!);
                Assert.True(view.IsGlossaryShown, "словарь не открылся");
                PressEscape(window, view.FindControl<Button>("GlossaryBackButton")!);
                Assert.False(view.IsGlossaryShown, "Esc не закрыл словарь");
                Assert.True(shell.IsLessonSection, "Esc из словаря увёл из обучения");

                // Подтверждение выхода: Esc закрывает, как «Остаться».
                view.ShowExitConfirm();
                HeadlessScreen.Pump();
                Assert.True(view.IsExitConfirmShown, "подтверждение выхода не открылось");
                PressEscape(window, view.FindControl<Button>("ExitCancelButton")!);
                Assert.False(view.IsExitConfirmShown, "Esc не закрыл подтверждение выхода");
            }
            finally
            {
                global::GoEngine.App.App.KeepScreenOn = false;
                window.Close();
            }
        });
    }

    [Fact]
    public void Escape_Сразу_Закрывает_О_Программе_Из_Меню()
    {
        // Регрессия UI/UX задачи 4: после клика по строке «О программе» фокус терялся на окне,
        // и Esc не доходил до ShellView.OnKeyDown — карточка закрывалась только после Tab.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var shell = new ShellViewModel(
            settings,
            new MainViewModel(settings, new Random(TestViewModel.Seed)),
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            shell.ShowMenu();
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var aboutRow = view.MenuArea!.FindControl<Button>("AboutRow")!;
                HeadlessScreen.Click(window, aboutRow);
                HeadlessScreen.Pump();

                Assert.True(view.IsAboutShown, "«О программе» не открылось кликом по строке меню");

                var close = view.FindControl<AboutView>("AboutArea")!.FindControl<Button>("AboutCloseIconButton")!;
                Assert.True(close.IsFocused, "фокус не встал на крестик «О программе» сразу после открытия");

                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
                window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
                HeadlessScreen.Pump();

                Assert.False(view.IsAboutShown, "Esc сразу после открытия не закрыл «О программе»");
                Assert.True(aboutRow.IsFocused, "фокус не вернулся на строку «О программе»");
            }
            finally
            {
                global::GoEngine.App.App.KeepScreenOn = false;
                window.Close();
            }
        });
    }

    /// <summary>Карточка главного экрана по имени из разметки.</summary>
    private static Button Card(ShellView view, string name)
    {
        var button = view.HomeArea!.FindControl<Button>(name);

        Assert.NotNull(button);

        return button!;
    }

    /// <summary>Даёт фокус элементу внутри оболочки и нажимает Escape настоящим вводом.</summary>
    private static void PressEscape(Window window, Control focus)
    {
        _ = focus.Focus(NavigationMethod.Tab);
        HeadlessScreen.Pump();
        Assert.True(focus.IsFocused, "элемент внутри оболочки не получил фокус");

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
        HeadlessScreen.Pump();
    }
}

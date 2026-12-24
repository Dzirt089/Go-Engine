using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Доступность учебных досок и объявление вердиктов экранным диктором.</summary>
/// <remarks>
/// G1#4: у досок задач, уроков и разбора не было доступного имени и подсказки, а вердикты
/// и ошибки не были живыми областями — диктор молчал при их смене. Проверяется настоящее
/// дерево вида в headless-окне: имя и подсказка доски, состояние курсора и разметка живых
/// областей.
/// </remarks>
public sealed class StudyAccessibilityHeadlessTests
{
    [Fact]
    public void Доска_Задачи_Названа_И_Объявляет_Курсор()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ProblemView(new ProblemViewModel());
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var board = view.FindControl<BoardControl>("Board")!;
                Assert.Equal("Доска задачи", AutomationProperties.GetName(board));
                Assert.Equal(BoardView.BoardHelpText, AutomationProperties.GetHelpText(board));

                board.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();
                Press(window, Key.Right, PhysicalKey.ArrowRight);
                Assert.StartsWith("Курсор:", AutomationProperties.GetItemStatus(board), StringComparison.Ordinal);

                AssertLive(view.FindControl<TextBlock>("Verdict")!);
                AssertLive(view.FindControl<TextBlock>("VerdictPinned")!);
                AssertLive(view.FindControl<TextBlock>("StatusText")!);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Доска_Урока_Названа_И_Сообщение_Объявляется()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new LessonView(new LessonViewModel());
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var board = view.FindControl<BoardControl>("Board")!;
                Assert.Equal("Доска урока", AutomationProperties.GetName(board));
                Assert.Equal(BoardView.BoardHelpText, AutomationProperties.GetHelpText(board));

                AssertLive(view.FindControl<TextBlock>("MessageText")!);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Доска_Разбора_Названа_И_Сообщения_Объявляются()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ReviewView(new ReviewViewModel());
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var board = view.FindControl<BoardControl>("Board")!;
                Assert.Equal("Доска разбора партии", AutomationProperties.GetName(board));
                Assert.Equal(BoardView.BoardHelpText, AutomationProperties.GetHelpText(board));

                AssertLive(view.FindControl<TextBlock>("MessageText")!);
                AssertLive(view.FindControl<TextBlock>("ExportMessageText")!);
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Проверяет, что текст объявляется экранному диктору как живая область.</summary>
    /// <param name="element">Текстовый элемент.</param>
    private static void AssertLive(TextBlock element)
    {
        Assert.NotNull(element);
        Assert.NotEqual(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(element));
    }

    /// <summary>Нажимает и отпускает клавишу через headless-ввод.</summary>
    /// <param name="window">Верхний уровень теста.</param>
    /// <param name="key">Логическая клавиша.</param>
    /// <param name="physical">Физическая клавиша.</param>
    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, string.Empty);
        window.KeyRelease(key, RawInputModifiers.None, physical, string.Empty);
        HeadlessScreen.Pump();
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Словарь терминов в шапке обучения: виден на вкладках и открывается на телефоне.</summary>
/// <remarks>
/// Задача 2: словарь вернули из общего меню в обучение. На экране 380×780 шапка не должна
/// ломаться — кнопка «Словарь терминов» целиком помещается рядом с заголовком «Обучение»
/// и не перекрывает вкладки «Уроки / Партии / Задачи»; закрытие возвращает на ту же вкладку.
/// </remarks>
public sealed class StudyGlossaryHeadlessTests
{
    private static readonly (string TabName, StudyPart Part)[] StudyTabs =
    [
        ("LessonsTab", StudyPart.Lessons),
        ("ReviewsTab", StudyPart.Reviews),
        ("ProblemsTab", StudyPart.Problems)
    ];

    [Fact]
    public void Кнопка_Словаря_И_Вкладки_На_380x780_Не_Перекрываются_И_Не_Обрезаются()
    {
        var shell = CreateShell();
        shell.ShowStudy(StudyPart.Lessons);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var glossary = view.FindControl<Button>("GlossaryButton")!;
                var title = view.FindControl<TextBlock>("StudyShellTitle")!;
                var tabs = view.FindControl<Border>("StudyTabs")!;
                var viewRect = new Rect(0, 0, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);
                var glossaryText = glossary
                    .GetVisualDescendants()
                    .OfType<TextBlock>()
                    .FirstOrDefault(text => text.Text == "Словарь терминов");

                Assert.NotNull(glossaryText);
                Assert.Equal("Словарь терминов", glossary.Content);

                foreach (var (tabName, _) in StudyTabs)
                {
                    HeadlessScreen.Click(window, view.FindControl<Button>(tabName)!);
                    HeadlessScreen.Pump();

                    var glossaryRect = BoundsIn(glossary, view);
                    var titleRect = BoundsIn(title, view);
                    var tabsRect = BoundsIn(tabs, view);

                    Assert.True(glossary.IsVisible, $"{tabName}: кнопка словаря не видна");
                    Assert.True(glossaryRect.Height >= 48, $"{tabName}: кнопка словаря {glossaryRect.Height:F1} ниже 48");
                    Assert.True(IsInside(glossaryRect, viewRect), $"{tabName}: кнопка словаря вышла за экран: {glossaryRect}");
                    Assert.True(
                        titleRect.Right <= glossaryRect.Left + 0.5,
                        $"{tabName}: заголовок заходит на кнопку словаря: {titleRect} и {glossaryRect}");
                    Assert.True(
                        glossaryRect.Bottom <= tabsRect.Top + 0.5,
                        $"{tabName}: кнопка словаря перекрывает вкладки: {glossaryRect} и {tabsRect}");

                    // Надпись кнопки измерена и помещается в саму кнопку: надпись читается целиком.
                    Assert.True(glossaryText!.Bounds.Width > 0 && glossaryText.Bounds.Height > 0, $"{tabName}: надпись кнопки не измерена");
                    Assert.True(
                        glossaryText.Bounds.Right <= glossary.Bounds.Width + 0.5
                        && glossaryText.Bounds.Bottom <= glossary.Bounds.Height + 0.5,
                        $"{tabName}: надпись «Словарь терминов» обрезана кнопкой: {glossaryText.Bounds}");

                    foreach (var (otherTab, _) in StudyTabs)
                    {
                        var tab = view.FindControl<Button>(otherTab)!;
                        var tabRect = BoundsIn(tab, view);

                        Assert.True(tab.IsVisible, $"{tabName}: вкладка {otherTab} не видна");
                        Assert.True(IsInside(tabRect, viewRect), $"{tabName}: вкладка {otherTab} вышла за экран: {tabRect}");
                        Assert.False(Overlaps(tabRect, glossaryRect), $"{tabName}: вкладка {otherTab} перекрывает кнопку словаря");
                    }
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Клик_По_Кнопке_Словаря_Открывает_Словарь_И_Назад_Возвращает_В_Ту_Же_Вкладку()
    {
        var shell = CreateShell();
        shell.ShowStudy(StudyPart.Lessons);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                foreach (var (tabName, part) in StudyTabs)
                {
                    HeadlessScreen.Click(window, view.FindControl<Button>(tabName)!);
                    HeadlessScreen.Pump();
                    Assert.Equal(part, shell.SelectedStudy);

                    HeadlessScreen.Click(window, view.FindControl<Button>("GlossaryButton")!);
                    Assert.True(view.IsGlossaryShown, $"{tabName}: словарь не открылся");
                    Assert.False(view.FindControl<Panel>("ModeContent")!.IsVisible, $"{tabName}: содержимое осталось в кадре");

                    HeadlessScreen.Click(window, view.FindControl<Button>("GlossaryBackButton")!);
                    Assert.False(view.IsGlossaryShown, $"{tabName}: словарь не закрылся");
                    Assert.True(shell.IsLessonSection, $"{tabName}: закрытие словаря увело из обучения");
                    Assert.Equal(part, shell.SelectedStudy);
                    Assert.True(view.FindControl<Panel>("ModeContent")!.IsVisible, $"{tabName}: содержимое не вернулось в кадр");
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Собирает модель оболочки на пустой партии с фиксированным зерном.</summary>
    /// <remarks>
    /// Только модель: вид создаётся внутри <c>session.Run(...)</c> после <c>HeadlessSession.Start()</c>.
    /// В конструкторе <c>ShellView</c> резолвится <c>Geometry.Parse</c> и другие объекты платформы —
    /// до старта headless-сессии это роняет тест на Linux (IPlatformRenderInterface не найден).
    /// </remarks>
    /// <returns>Модель оболочки.</returns>
    private static ShellViewModel CreateShell()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));
        return new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));
    }

    /// <summary>Прямоугольник элемента в координатах общего предка.</summary>
    /// <param name="control">Элемент.</param>
    /// <param name="relativeTo">Предок, в координатах которого нужен прямоугольник.</param>
    /// <returns>Границы элемента.</returns>
    private static Rect BoundsIn(Control control, Visual relativeTo)
    {
        var topLeft = control.TranslatePoint(new Avalonia.Point(0, 0), relativeTo)
            ?? throw new InvalidOperationException($"Элемент {control.Name} не попал в дерево вида.");

        return new Rect(topLeft, control.Bounds.Size);
    }

    /// <summary>Прямоугольник целиком внутри другого (с допуском на округление).</summary>
    /// <param name="inner">Проверяемый прямоугольник.</param>
    /// <param name="outer">Внешний прямоугольник.</param>
    /// <returns><c>true</c>, если inner не выходит за outer.</returns>
    private static bool IsInside(Rect inner, Rect outer) =>
        inner.Left >= outer.Left - 0.5
        && inner.Top >= outer.Top - 0.5
        && inner.Right <= outer.Right + 0.5
        && inner.Bottom <= outer.Bottom + 0.5;

    /// <summary>Прямоугольники пересекаются с заметной площадью (допуск на общую границу).</summary>
    /// <param name="first">Первый прямоугольник.</param>
    /// <param name="second">Второй прямоугольник.</param>
    /// <returns><c>true</c>, если прямоугольники перекрываются.</returns>
    private static bool Overlaps(Rect first, Rect second) =>
        first.Left < second.Right - 0.5
        && second.Left < first.Right - 0.5
        && first.Top < second.Bottom - 0.5
        && second.Top < first.Bottom - 0.5;
}

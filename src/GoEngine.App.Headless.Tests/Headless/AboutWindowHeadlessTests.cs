using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using GoEngine.AI;
using GoEngine.App.Composition;
using GoEngine.App.Services;
using GoEngine.App.Services.Reporting;
using GoEngine.App.Services.Updates;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using Microsoft.Extensions.DependencyInjection;

namespace GoEngine.App.Headless.Tests;

/// <summary>Окно «О программе» показывает модель обновления, переданную хозяином.</summary>
/// <remarks>
/// A11: вид не читает статический <c>App.Updates</c>; настольный диалог получает модель
/// из контейнера или из модели оболочки и показывает именно её состояние.
/// </remarks>
public sealed class AboutWindowHeadlessTests
{
    /// <summary>Кнопки отчёта, которые всегда видны на карточке «О программе».</summary>
    private static readonly string[] ReportButtons = ["SendReportButton", "CopyReportButton", "ShareLogButton"];

    [Fact]
    public async Task Окно_О_Программе_Из_Контейнера_Показывает_Модель_Обновления()
    {
        var custom = new UpdateViewModel(null);
        await custom.CheckAsync();
        Assert.NotEqual(string.Empty, custom.StatusText);

        AppComposition.Dispose();
        AppComposition.Configure(services => services.AddSingleton(_ => custom));

        try
        {
            using var session = HeadlessSession.Start();

            session.Run(() =>
            {
                var window = AppComposition.Resolve<AboutWindow>();

                try
                {
                    var about = window.FindControl<AboutView>("AboutArea");
                    Assert.NotNull(about);
                    var status = about!.FindControl<TextBlock>("UpdateStatusText");
                    Assert.NotNull(status);
                    Assert.Equal(custom.StatusText, status!.Text);
                }
                finally
                {
                    window.Close();
                }
            });
        }
        finally
        {
            AppComposition.Dispose();
            AppComposition.Configure(services =>
                services.AddSingleton(sp => new UpdateViewModel(sp.GetService<UpdateService>())));
        }
    }

    [Fact]
    public void Окно_О_Программе_Показывает_Карточку_460_И_Закрывается_Кнопкой()
    {
        var updates = new UpdateViewModel(null);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = new AboutWindow(updates);
            var closed = false;
            window.Closed += (_, _) => closed = true;

            try
            {
                window.Show();
                Assert.Equal(508, window.Width);

                var about = window.FindControl<AboutView>("AboutArea");
                Assert.NotNull(about);
                Assert.Equal(new Thickness(24), about!.Margin);
                var card = about.FindControl<Border>("AboutCard");
                Assert.NotNull(card);
                Assert.Contains("app-modal-card", card!.Classes);
                Assert.Equal(460, card.MaxWidth);

                var close = about.FindControl<Button>("CloseButton");
                Assert.NotNull(close);
                Assert.True(close!.IsCancel);
                Assert.True(close.IsDefault);
                close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                HeadlessScreen.Pump();
                Assert.True(closed);
            }
            finally
            {
                if (!closed)
                {
                    window.Close();
                }
            }
        });
    }

    [Fact]
    public void Окно_О_Программе_Закрывается_По_Esc()
    {
        // Регрессия ревью Task 11: раньше футерная «Закрыть» была IsCancel, и Esc закрывал окно.
        // Теперь кнопка внутри карточки, но окно-хозяин обязано вернуть клавиатурное закрытие.
        var updates = new UpdateViewModel(null);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = new AboutWindow(updates);
            var closed = false;
            window.Closed += (_, _) => closed = true;

            try
            {
                window.Show();

                // Отпускание не нужно: IsCancel закрывает окно уже на нажатии, а у закрытого
                // headless-окна больше нет платформенной реализации для KeyRelease.
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
                HeadlessScreen.Pump();
                Assert.True(closed);
            }
            finally
            {
                if (!closed)
                {
                    window.Close();
                }
            }
        });
    }

    [Fact]
    public void Окно_О_Программе_Ставит_Фокус_На_Крестик_При_Открытии()
    {
        var updates = new UpdateViewModel(null);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = new AboutWindow(updates);

            try
            {
                window.Show();
                HeadlessScreen.Pump();

                var close = window.FindControl<AboutView>("AboutArea")!.FindControl<Button>("AboutCloseIconButton")!;
                Assert.True(close.IsFocused, "при открытии окна фокус не встал на крестик «О программе»");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData(920, 720)]
    [InlineData(380, 780)]
    public void Заголовок_О_Программе_Не_Перекрывается_Крестиком_И_Виден_Целиком(double width, double height)
    {
        // Находка UI/UX 2026-12-26: длинное имя с версией уходило под кнопку «×» и обрезалось.
        // Заголовок обязан переноситься внутри своей колонки и оставаться в границах карточки.
        var updates = new UpdateViewModel(null);

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new AboutView();
            view.Attach(updates);
            view.ApplyLayout(width, height);
            var window = HeadlessScreen.Show(view, width, height);

            try
            {
                var title = view.FindControl<TextBlock>("AboutTitle")!;
                var close = view.FindControl<Button>("AboutCloseIconButton")!;
                var card = view.FindControl<Border>("AboutCard")!;
                var titleRect = ToWindow(title, window);
                var closeRect = ToWindow(close, window);
                var cardRect = ToWindow(card, window);

                Assert.StartsWith(AppIdentity.Name, title.Text ?? string.Empty, StringComparison.Ordinal);
                Assert.False(
                    titleRect.Intersects(closeRect),
                    $"заголовок {titleRect} перекрывает кнопку «Закрыть» {closeRect} на {width}×{height}");
                Assert.True(
                    titleRect.Left >= cardRect.Left - 0.5
                    && titleRect.Right <= cardRect.Right + 0.5
                    && titleRect.Top >= cardRect.Top - 0.5
                    && titleRect.Bottom <= cardRect.Bottom + 0.5,
                    $"заголовок {titleRect} выходит за карточку {cardRect} на {width}×{height}");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Кнопки_Отчёта_И_Статус_Видны_И_Кликабельны_На_380x780()
    {
        // Задача 3: на узком экране все три кнопки отчёта и статус под ними видны целиком,
        // не обрезаны и нажимаются; статус обновляется после действия.
        var directory = Path.Combine(Path.GetTempPath(), "goengine-headless-report", Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var logPath = Path.Combine(directory, "goengine-20261227.log");
        File.WriteAllText(logPath, "строка лога");
        ProblemReportChannel.Register(null, null);

        try
        {
            using var session = HeadlessSession.Start();

            session.Run(async () =>
            {
                var view = new AboutView
                {
                    ReportBuilder = new ProblemReportBuilder(
                        context: new ProblemReportContext
                        {
                            LogDirectory = directory,
                            CurrentLogFile = logPath,
                            Settings = AppSettings.Default,
                            Theme = "светлая"
                        })
                };
                view.ClipboardWriter = _ => Task.CompletedTask;
                view.Attach(new UpdateViewModel(null));
                view.ApplyLayout(380, 780);
                var window = HeadlessScreen.Show(view, 380, 780);

                try
                {
                    var card = view.FindControl<Border>("AboutCard")!;
                    var cardRect = ToWindow(card, window);

                    foreach (var name in ReportButtons)
                    {
                        var button = view.FindControl<Button>(name)!;
                        var rect = ToWindow(button, window);

                        Assert.True(button.IsVisible, name);
                        Assert.True(button.IsEffectivelyEnabled, name);
                        Assert.True(button.Bounds.Height >= 47.5, $"{name}: высота {button.Bounds.Height} меньше 48");
                        Assert.True(
                            rect.Left >= cardRect.Left - 0.5
                            && rect.Right <= cardRect.Right + 0.5
                            && rect.Top >= cardRect.Top - 0.5
                            && rect.Bottom <= cardRect.Bottom + 0.5,
                            $"{name} {rect} вне карточки {cardRect}");
                        Assert.True(
                            rect.Left >= -0.5 && rect.Right <= 380.5 && rect.Top >= -0.5 && rect.Bottom <= 780.5,
                            $"{name} {rect} вне экрана 380×780");
                    }

                    var copy = view.FindControl<Button>("CopyReportButton")!;
                    copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                    var status = view.FindControl<TextBlock>("ReportStatusText")!;
                    await HeadlessScreen.WaitAsync(
                        () => status.IsVisible && status.Text == ProblemReportTexts.CopyStatus,
                        "статус копирования отчёта не появился");
                    var statusRect = ToWindow(status, window);

                    Assert.True(status.IsVisible);
                    Assert.Equal(ProblemReportTexts.CopyStatus, status.Text);
                    Assert.True(status.Bounds.Width > 0 && status.Bounds.Height > 0, "статус не измерен");
                    Assert.True(
                        statusRect.Left >= cardRect.Left - 0.5
                        && statusRect.Right <= cardRect.Right + 0.5
                        && statusRect.Top >= cardRect.Top - 0.5
                        && statusRect.Bottom <= cardRect.Bottom + 0.5,
                        $"статус {statusRect} вне карточки {cardRect}");
                    Assert.True(
                        statusRect.Left >= -0.5 && statusRect.Right <= 380.5
                        && statusRect.Top >= -0.5 && statusRect.Bottom <= 780.5,
                        $"статус {statusRect} вне экрана 380×780");
                }
                finally
                {
                    window.Close();
                }
            });
        }
        finally
        {
            ProblemReportChannel.Register(null, null);

            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // Временный каталог мог остаться занятым: уборка теста не влияет на результат.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>Границы элемента в координатах окна.</summary>
    /// <param name="control">Элемент в дереве вида.</param>
    /// <param name="window">Окно-верхний уровень.</param>
    /// <returns>Прямоугольник элемента в координатах окна.</returns>
    private static Rect ToWindow(Control control, Window window)
    {
        var origin = control.TranslatePoint(default, window)
            ?? throw new InvalidOperationException("элемент не попал в дерево вида");

        return new Rect(origin, control.Bounds.Size);
    }

    [Fact]
    public async Task Общее_Меню_Открывает_О_Программе_С_Моделью_Оболочки()
    {
        var custom = new UpdateViewModel(null);
        await custom.CheckAsync();
        Assert.NotEqual(string.Empty, custom.StatusText);
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var shell = ShellViewModel.Create(settings, new Random(TestViewModel.Seed), updates: custom);
        shell.ShowMenu();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = new MainWindow(shell);

            try
            {
                window.Show();
                Assert.Null(window.FindControl<MenuItem>("AboutItem"));

                var host = window.FindControl<ContentControl>("ModeShellHost");
                Assert.NotNull(host);
                var shellView = Assert.IsType<ShellView>(host!.Content);
                var aboutRow = shellView.MenuArea!.FindControl<Button>("AboutRow");
                Assert.NotNull(aboutRow);

                aboutRow!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                HeadlessScreen.Pump();

                Assert.True(shellView.IsAboutShown, "«О программе» не открылось поверх оболочки");
                Assert.False(
                    window.OwnedWindows.OfType<AboutWindow>().Any(),
                    "окно не должно открывать «О программе» отдельным диалогом");
                var about = shellView.FindControl<AboutView>("AboutArea");
                Assert.NotNull(about);
                var status = about!.FindControl<TextBlock>("UpdateStatusText");
                Assert.NotNull(status);
                Assert.Equal(custom.StatusText, status!.Text);

                shellView.HideAbout();
                HeadlessScreen.Pump();
                Assert.False(shellView.IsAboutShown);
            }
            finally
            {
                window.Close();
                global::GoEngine.App.App.KeepScreenOn = false;
            }
        });
    }
}

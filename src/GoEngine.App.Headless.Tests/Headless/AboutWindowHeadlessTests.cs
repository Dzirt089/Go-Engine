using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using GoEngine.AI;
using GoEngine.App.Composition;
using GoEngine.App.Services;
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

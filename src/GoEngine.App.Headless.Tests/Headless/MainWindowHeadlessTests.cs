using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Composition;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Главное окно собирает оболочку с явной моделью и показывает её в разметке.</summary>
/// <remarks>
/// Оболочка больше не создаётся runtime loader'ом из XAML: окно получает модель параметром
/// и кладёт вид в хост. Проверка держит эту проводку без живого окна и операционной системы.
/// </remarks>
public sealed class MainWindowHeadlessTests
{
    [Fact]
    public void Окно_Создаёт_Оболочку_С_Явной_Моделью()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var shell = new ShellViewModel(settings, game, new ProblemViewModel(), new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = new MainWindow(shell);

            try
            {
                window.Show();

                var host = window.FindControl<ContentControl>("ModeShellHost");

                Assert.NotNull(host);
                var view = Assert.IsType<ShellView>(host!.Content);
                Assert.Same(shell, view.Shell);
                Assert.NotNull(view.GameArea);
                Assert.Same(game, view.GameArea!.ViewModel);
            }
            finally
            {
                window.Close();
                global::GoEngine.App.App.KeepScreenOn = false;
            }
        });
    }

    [Fact]
    public void Окно_Резолвится_Из_Контейнера()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = AppComposition.Resolve<MainWindow>();

            try
            {
                window.Show();

                var host = window.FindControl<ContentControl>("ModeShellHost");

                Assert.NotNull(host);
                Assert.IsType<ShellView>(host!.Content);
            }
            finally
            {
                window.Close();
                global::GoEngine.App.App.KeepScreenOn = false;
            }
        });
    }
}

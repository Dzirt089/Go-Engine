using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Composition;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using Microsoft.Extensions.DependencyInjection;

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
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));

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
    public void Ошибка_Сохранения_Настроек_Показывается_Подсказкой_Партии()
    {
        // G1#2: настольное окно тоже хранит настройки в файл и раньше молча теряло отказ.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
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
            var window = new MainWindow(shell);

            try
            {
                window.Show();
                window.SaveSettings = _ => Result.Fail("Не удалось сохранить настройки: нет доступа к файлу");

                window.SaveChosenSettings(settings);

                var host = window.FindControl<ContentControl>("ModeShellHost");
                Assert.NotNull(host);
                var view = Assert.IsType<ShellView>(host!.Content);
                var hint = view.GameArea!.FindControl<TextBlock>("Hint");
                Assert.NotNull(hint);
                Assert.True(hint!.IsVisible, "ошибка сохранения настроек не показана");
                Assert.Contains("Не удалось сохранить настройки", hint.Text ?? string.Empty, StringComparison.Ordinal);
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
        // B8: контейнер изолирован от профиля пользователя временными файлами настроек,
        // тема и прогресс тоже читаются из временного каталога.
        var directory = Directory.CreateTempSubdirectory("goengine-headless-window");
        var settingsPath = Path.Combine(directory.FullName, "settings.json");
        var themePath = Path.Combine(directory.FullName, "theme.json");
        var progressPath = Path.Combine(directory.FullName, "progress.json");
        var saved = AppSettings.From(BoardSize.Size13, DifficultyLevel.Kyu20, StoneColor.White, Komi.For13x13);
        var previousModelsDirectory = global::GoEngine.App.App.ModelsDirectory;
        var previousEvaluator = global::GoEngine.App.App.Evaluator;

        global::GoEngine.App.App.ModelsDirectory = null;
        global::GoEngine.App.App.Evaluator = null;
        AppComposition.Dispose();

        try
        {
            var stored = SettingsStore.Save(saved, settingsPath);
            Assert.True(stored.IsSuccess, stored.Error);

            AppComposition.Configure(services =>
            {
                services.AddSingleton(_ => SettingsStore.Load(settingsPath));
                services.AddSingleton(_ => ThemeStore.Load(themePath));
                services.AddSingleton(_ => ProgressStore.Load(progressPath));
            });

            using var session = HeadlessSession.Start();

            session.Run(() =>
            {
                var window = AppComposition.Resolve<MainWindow>();

                try
                {
                    window.Show();

                    var host = window.FindControl<ContentControl>("ModeShellHost");
                    var shell = AppComposition.Resolve<ShellViewModel>();

                    Assert.NotNull(host);
                    var view = Assert.IsType<ShellView>(host!.Content);
                    Assert.Same(shell, view.Shell);
                    Assert.Equal(saved, shell.Settings);
                }
                finally
                {
                    window.Close();
                    global::GoEngine.App.App.KeepScreenOn = false;
                }
            });
        }
        finally
        {
            AppComposition.Dispose();
            AppComposition.Configure(services =>
            {
                services.AddSingleton(_ => SettingsStore.Load());
                services.AddSingleton(_ => ThemeStore.Load());
                services.AddSingleton(_ => ProgressStore.Load());
            });
            global::GoEngine.App.App.ModelsDirectory = previousModelsDirectory;
            global::GoEngine.App.App.Evaluator = previousEvaluator;
            directory.Delete(recursive: true);
        }
    }
}

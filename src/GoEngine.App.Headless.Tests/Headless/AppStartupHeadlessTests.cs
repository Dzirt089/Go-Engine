using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Отказ после подготовки при настольном запуске не оставляет экран загрузки навсегда.</summary>
/// <remarks>
/// G1#8/G3#1: исключение при создании или показе главного окна после <c>PrepareAsync</c>
/// раньше выходило из fire-and-forget задачи, и игрок навсегда оставался на «Готовлю нейросеть…».
/// Теперь причина пишется в отчёт о сбое, а экран загрузки говорит, что случилось.
/// </remarks>
public sealed class AppStartupHeadlessTests
{
    [Fact]
    public void Уведомление_О_Восстановлении_Видно_В_Оболочке_И_Закрывается()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
            var recovery = new DataRecoveryNotice();
            recovery.Report(new DataRecovery("progress.json", BackupSaved: true));
            var shell = new ShellViewModel(
                settings,
                new MainViewModel(settings, new Random(7)),
                new ProblemViewModel(),
                new UpdateViewModel(null),
                new Random(7),
                recovery: recovery);
            var view = new ShellView(shell);
            var banner = view.FindControl<Border>("RecoveryBanner");
            var text = view.FindControl<TextBlock>("RecoveryNoticeText");

            Assert.NotNull(banner);
            Assert.NotNull(text);
            Assert.True(banner!.IsVisible);
            Assert.Contains("progress.json", text!.Text ?? string.Empty, StringComparison.Ordinal);

            shell.DismissRecoveryNotice();

            Assert.False(banner.IsVisible);
        });
    }

    [Fact]
    public void Исключение_После_Подготовки_Показывается_На_Экране_Загрузки()
    {
        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new LoadingView();

            await App.OpenDesktopWindowCoreAsync(
                view,
                _ => throw new InvalidOperationException("главное окно не показалось"),
                () => throw new InvalidOperationException("композиция не собрала главное окно"));

            var status = view.FindControl<TextBlock>("StatusText")!;
            Assert.Equal("Не удалось открыть игру. Подробности — в логе.", status.Text);
        });
    }

    [Fact]
    public void Отказ_Показа_Окна_Показывается_На_Экране_Загрузки()
    {
        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new LoadingView();

            await App.OpenDesktopWindowCoreAsync(
                view,
                _ => throw new InvalidOperationException("главное окно не показалось"),
                () => null!);

            var status = view.FindControl<TextBlock>("StatusText")!;
            Assert.Equal("Не удалось открыть игру. Подробности — в логе.", status.Text);
        });
    }
}

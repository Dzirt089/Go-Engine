using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Разметка координат доски в партии на телефоне: видна и с ИИ, и с другом.</summary>
/// <remarks>
/// Жалоба пользователя: на Android в партии с ИИ и с другом координаты «то есть, то нет».
/// Решение: игровой экран показывает координаты всегда, как учебные экраны, независимо от
/// размера доски и стороны элемента — поэтому проверяется настоящая укладка на телефоне
/// для 19×19, где порог читаемости раньше скрывал подписи.
/// </remarks>
public sealed class GameCoordinatesHeadlessTests
{
    [Fact]
    public void На_Телефоне_В_Партии_С_ИИ_Координаты_Доски_19_На_19_Видны()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var settings = CreateSettings();
            var model = new MainViewModel(settings, new Random(20260926));
            var view = new BoardView(settings, model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                model.StartGame();
                window.UpdateLayout();
                HeadlessScreen.Pump();

                var board = view.FindControl<BoardControl>("Board");

                Assert.NotNull(board);
                Assert.True(board!.Bounds.Width > 0, "доска не разложена на телефоне");
                Assert.True(board.ShowCoordinates, "координаты доски 19×19 скрыты в партии с ИИ на телефоне");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void На_Телефоне_В_Партии_С_Другом_Координаты_Доски_19_На_19_Видны()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var settings = CreateSettings();
            var model = new MainViewModel(settings, new Random(20260926));
            var view = new BoardView(settings, model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                model.StartFriendGame();
                window.UpdateLayout();
                HeadlessScreen.Pump();

                var board = view.FindControl<BoardControl>("Board");

                Assert.NotNull(board);
                Assert.True(board!.Bounds.Width > 0, "доска не разложена на телефоне");
                Assert.True(board.ShowCoordinates, "координаты доски 19×19 скрыты в партии с другом на телефоне");
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Настройки партии 19×19: на телефоне её подписи прежний порог скрывал.</summary>
    /// <returns>Настройки партии.</returns>
    private static AppSettings CreateSettings() =>
        AppSettings.From(BoardSize.Size19, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For19x19);
}

using Avalonia;
using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Controls;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.App.Tests;
using GoEngine.Core;
using AvaloniaPoint = Avalonia.Point;
using GoPoint = GoEngine.Core.Point;

namespace GoEngine.App.Headless.Tests;

/// <summary>Навигация с карточек главного экрана и возврат стрелками в настоящем дереве вида.</summary>
/// <remarks>
/// <para>
/// Регрессия R-001: уход с экрана и возврат не должны пересоздавать модель партии — иначе
/// игрок теряет позицию. Виды разделов живут в оболочке одновременно и только меняют
/// видимость, поэтому проверяется именно проводка: карточка открывает раздел, стрелка «←»
/// возвращает на главную, а камень и счётчик ходов остаются на месте.
/// </para>
/// <para>
/// Дублирующих полос навигации (верхней строки режимов и нижней навигации телефона) и нативного
/// меню окна нет: на телефоне и на столе одна и та же навигация карточками и стрелками.
/// </para>
/// </remarks>
public sealed class ShellNavigationHeadlessTests
{
    /// <summary>Кнопки удалённой нижней навигации: их не должно быть в дереве.</summary>
    private static readonly string[] RemovedNavigationNames =
        ["NavGameButton", "NavNetworkButton", "NavLessonButton", "NavMenuButton"];

    [Fact]
    public void Карточки_Главной_Открывают_Экраны_А_Стрелки_Возвращают_На_Главную()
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

        session.Run(async () =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                Assert.True(shell.IsHomeSection, "оболочка открылась не на главной");
                Assert.Null(view.FindControl<Border>("DesktopBar"));
                Assert.Null(view.FindControl<Border>("MobileNav"));
                foreach (var name in RemovedNavigationNames)
                {
                    Assert.Null(view.FindControl<Button>(name));
                }

                HeadlessScreen.Click(window, Card(view, "LessonCard"));
                Assert.True(shell.IsLessonSection, "карточка обучения не открыла обучение");
                Assert.True(view.LessonArea!.IsVisible);

                HeadlessScreen.Click(window, view.FindControl<Button>("StudyBackButton")!);
                Assert.True(shell.IsHomeSection, "стрелка обучения не вернула на главную");
                Assert.True(view.HomeArea!.IsVisible);

                HeadlessScreen.Click(window, Card(view, "MenuCard"));
                Assert.True(shell.IsMenuSection, "карточка меню не открыла меню");

                HeadlessScreen.Click(window, view.MenuArea!.FindControl<Button>("MenuBackButton")!);
                Assert.True(shell.IsHomeSection, "стрелка меню не вернула на главную");

                HeadlessScreen.Click(window, Card(view, "NetworkCard"));
                Assert.True(view.FindControl<Border>("NetworkOverlay")!.IsVisible);
                HeadlessScreen.Click(window, view.NetworkArea!.FindControl<Button>("NetworkBackButton")!);
                Assert.False(view.FindControl<Border>("NetworkOverlay")!.IsVisible);
                Assert.True(shell.IsHomeSection, "стрелка лобби не вернула на главную");

                HeadlessScreen.Click(window, Card(view, "AiCard"));
                Assert.True(shell.IsAiSetupSection, "карточка партии с ИИ не открыла настройку");
                var setup = view.AiSetupArea!;
                Assert.Null(setup.FindControl<Button>("BackButton"));
                Assert.Null(setup.FindControl<TextBlock>("TitleText"));
                Assert.Null(setup.FindControl<TextBlock>("EyebrowText"));
                Assert.Null(setup.FindControl<TextBlock>("SizeValueText"));
                Assert.Null(setup.FindControl<TextBlock>("LevelValueText"));
                Assert.Null(setup.FindControl<TextBlock>("ColorValueText"));
                Assert.Null(setup.FindControl<TextBlock>("KomiValueLabel"));
                Assert.Null(setup.FindControl<TextBlock>("ScoringValueText"));
                Assert.NotNull(setup.FindControl<TextBlock>("KomiValueText"));
                HeadlessScreen.Click(window, setup.FindControl<Button>("AiSetupBackButton")!);
                Assert.True(shell.IsHomeSection, "стрелка настройки не вернула на главную");

                HeadlessScreen.Click(window, Card(view, "AiCard"));
                ClickInView(window, view.AiSetupArea!.FindControl<Button>("StartButton")!);
                await HeadlessScreen.WaitAsync(
                    () => shell.IsGameSection,
                    "начало партии не открыло доску");
                Assert.True(view.GameArea!.IsVisible);
            }
            finally
            {
                global::GoEngine.App.App.KeepScreenOn = false;
                window.Close();
            }
        });
    }

    [Fact]
    public void Настройка_ИИ_Применяет_Выбор_И_Повторный_Вход_Показывает_Его()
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

        session.Run(async () =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                HeadlessScreen.Click(window, Card(view, "AiCard"));
                var setup = view.AiSetupArea!;
                HeadlessScreen.Click(window, setup.FindControl<Button>("Size13Button")!);
                ClickInView(window, setup.FindControl<Button>("StartButton")!);
                await HeadlessScreen.WaitAsync(
                    () => shell.IsGameSection && shell.Game.Settings.BoardSize == 13,
                    "начало партии не применило выбранный размер доски");

                Assert.True(view.GameArea!.IsVisible);
                Assert.Equal(BoardSize.Size13, game.Board.Size);

                HeadlessScreen.Click(window, view.GameArea.FindControl<Button>("BackToHomeButton")!);
                Assert.True(view.IsGameExitConfirmShown, "подтверждение выхода из идущей партии не показано");
                HeadlessScreen.Click(window, view.FindControl<Button>("GameExitConfirmButton")!);
                Assert.True(shell.IsHomeSection, "стрелка партии не вернула на главную после подтверждения");

                HeadlessScreen.Click(window, Card(view, "AiCard"));
                HeadlessScreen.Pump();

                Assert.True(shell.IsAiSetupSection);
                Assert.Equal(BoardSize.Size13, setup.ViewModel.BoardSize);
                Assert.Equal("Предпросмотр · 13×13", setup.FindControl<TextBlock>("PreviewCaption")!.Text);
                Assert.Contains("selected", setup.FindControl<Button>("Size13Button")!.Classes);
            }
            finally
            {
                global::GoEngine.App.App.KeepScreenOn = false;
                window.Close();
            }
        });
    }

    [Fact]
    public void Уход_В_Обучение_И_Возврат_Сохраняют_Ход_И_Партию()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var game = new MainViewModel(settings, new Random(TestViewModel.Seed));
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new Random(TestViewModel.Seed));
        var point = new GoPoint(4, 4);

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                HeadlessScreen.Click(window, Card(view, "AiCard"));
                ClickInView(window, view.AiSetupArea!.FindControl<Button>("StartButton")!);
                await HeadlessScreen.WaitAsync(
                    () => shell.IsGameSection,
                    "начало партии не открыло раздел партии");

                var board = Board(view);

                HeadlessScreen.ClickAt(window, board, Pixel(board, point));
                await HeadlessScreen.WaitAsync(
                    () => !game.Board.IsEmpty(point),
                    "щелчок по доске не поставил камень");

                game.CancelThinking();
                await HeadlessScreen.WaitAsync(() => !game.IsThinking, "поиск хода соперника не остановился");

                var moves = game.MoveNumber;

                HeadlessScreen.Click(window, view.GameArea!.FindControl<Button>("BackToHomeButton")!);
                Assert.True(view.IsGameExitConfirmShown, "подтверждение выхода из идущей партии не показано");
                HeadlessScreen.Click(window, view.FindControl<Button>("GameExitConfirmButton")!);
                Assert.True(shell.IsHomeSection, "стрелка партии не вернула на главную после подтверждения");
                Assert.True(view.HomeArea!.IsVisible);
                Assert.False(view.GameArea!.IsVisible);

                HeadlessScreen.Click(window, Card(view, "LessonCard"));
                Assert.True(shell.IsLessonSection, "карточка обучения не открыла раздел обучения");
                Assert.False(view.GameArea!.IsVisible, "экран партии остался в кадре");

                HeadlessScreen.Click(window, view.FindControl<Button>("StudyBackButton")!);
                Assert.True(shell.IsHomeSection, "стрелка обучения не вернула на главную");

                shell.ShowGame();
                HeadlessScreen.Pump();

                Assert.True(shell.IsGameSection, "оболочка не вернула раздел партии");
                Assert.True(view.GameArea!.IsVisible, "экран партии не вернулся в кадр");
                Assert.Same(game, shell.Game);
                Assert.Equal(moves, game.MoveNumber);
                Assert.Equal(StoneColor.Black, game.Board.At(point));
                Assert.Equal(game.Board, Board(view).Board);
            }
            finally
            {
                // Флаг «экран не гаснет» — статический: раздел партии его поднимает, и он не должен
                // пережить проверку.
                global::GoEngine.App.App.KeepScreenOn = false;

                window.Close();
            }
        });
    }

    [Fact]
    public void Подтверждения_Выхода_На_Телефоне_Шторки_На_Общей_Карточке()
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
            var view = new ShellView(shell);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                view.ShowExitConfirm();
                HeadlessScreen.Pump();

                var exitDialog = view.FindControl<Border>("ExitDialog")!;
                Assert.Contains("app-modal-card", exitDialog.Classes);
                Assert.Contains("bottom-sheet", exitDialog.Classes);
                Assert.Equal(400, exitDialog.MaxWidth);

                HeadlessScreen.Click(window, view.FindControl<Button>("ExitCancelButton")!);
                Assert.False(view.IsExitConfirmShown, "«Остаться» не закрыло подтверждение выхода");

                view.ShowNetworkLeaveConfirm();
                HeadlessScreen.Pump();

                var networkDialog = view.FindControl<Border>("NetworkLeaveDialog")!;
                Assert.Contains("app-modal-card", networkDialog.Classes);
                Assert.Contains("bottom-sheet", networkDialog.Classes);

                HeadlessScreen.Click(window, view.FindControl<Button>("NetworkLeaveCancelButton")!);
                Assert.False(view.IsNetworkLeaveConfirmShown, "«Остаться» не закрыло подтверждение выхода из сети");
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Прокручивает кнопку в видимую область и щёлкает по ней, как игрок.</summary>
    /// <param name="window">Верхний уровень.</param>
    /// <param name="button">Кнопка в прокручиваемой карточке.</param>
    /// <remarks>
    /// Колесо уровня вытянуло карточку настройки ИИ: на телефоне без нейросети под ним есть
    /// подсказка об ограничении, и «Начать партию» уходит ниже первого экрана. Игрок сначала
    /// прокручивает страницу — тест прокручивает так же, прежде чем нажать.
    /// </remarks>
    private static void ClickInView(Window window, Button button)
    {
        button.BringIntoView();
        HeadlessScreen.Pump();
        HeadlessScreen.Click(window, button);
    }

    /// <summary>Карточка главного экрана по имени из разметки.</summary>
    /// <param name="view">Вид оболочки.</param>
    /// <param name="name">Имя карточки.</param>
    /// <returns>Кнопка-карточка.</returns>
    private static Button Card(ShellView view, string name)
    {
        var button = view.HomeArea!.FindControl<Button>(name);

        Assert.NotNull(button);

        return button!;
    }

    /// <summary>Доска партии внутри оболочки.</summary>
    /// <param name="view">Вид оболочки.</param>
    /// <returns>Элемент доски.</returns>
    private static BoardControl Board(ShellView view)
    {
        var board = view.GameArea!.FindControl<BoardControl>("Board");

        Assert.NotNull(board);

        return board!;
    }

    /// <summary>Пиксели пересечения линий внутри элемента доски.</summary>
    /// <param name="board">Элемент доски.</param>
    /// <param name="point">Точка доски.</param>
    /// <returns>Точка в координатах элемента.</returns>
    private static AvaloniaPoint Pixel(BoardControl board, GoPoint point)
    {
        var geometry = BoardGeometry.Fit(
            board.Board!.Size,
            (float)board.Bounds.Width,
            (float)board.Bounds.Height);

        var pixel = geometry.Pixel(point);

        return new AvaloniaPoint(pixel.X, pixel.Y);
    }
}

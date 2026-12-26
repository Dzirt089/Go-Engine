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
using GoPoint = GoEngine.Core.Point;

namespace GoEngine.App.Headless.Tests;

/// <summary>Доска партии с клавиатуры: фокус, курсор, ход, пас и отмена без мыши.</summary>
/// <remarks>
/// D1, T-086: доска получает фокус по Tab, стрелки двигают курсор в границах доски,
/// Enter/Space поднимают ход для точки курсора, а кнопки паса и отмены достижимы с клавиатуры.
/// Проверяется настоящий ввод headless-платформы через дерево вида, а не прямой вызов
/// обработчика: важно, что клавиша доходит до доски и не глотается до неё.
/// </remarks>
public sealed class BoardKeyboardHeadlessTests
{
    [Fact]
    public void Смена_Доски_Меньшего_Размера_Сбрасывает_Курсор_В_Границы()
    {
        // Регрессия ревью D1: курсор 19×19 (15,15) после загрузки партии 9×9 оставался вне доски
        // и Enter уходил с точкой, которой на новой доске нет.
        var settings = AppSettings.From(BoardSize.Size19, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For19x19);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);

                board.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                for (var step = 0; step < 6; step++)
                {
                    Press(window, Key.Right, PhysicalKey.ArrowRight, string.Empty);
                    Press(window, Key.Down, PhysicalKey.ArrowDown, string.Empty);
                }

                Assert.Equal(new GoPoint(15, 15), board.CursorPoint);

                var requested = new List<GoPoint>();
                board.MoveRequested += (_, e) => requested.Add(e.Point);

                var loaded = model.LoadGame(new SgfGame(
                    BoardSize.Size9,
                    Komi.For9x9,
                    [Move.Play(new GoPoint(0, 0), StoneColor.Black)],
                    null));

                Assert.True(loaded.IsSuccess, "партия 9×9 не загрузилась");

                await HeadlessScreen.WaitAsync(
                    () => board.Board is { } current && current.Size == BoardSize.Size9,
                    "доска вида не переключилась на 9×9");

                Assert.Equal(new GoPoint(4, 4), board.CursorPoint);
                Assert.StartsWith("Курсор:", AutomationProperties.GetItemStatus(board), StringComparison.Ordinal);

                Press(window, Key.Right, PhysicalKey.ArrowRight, string.Empty);
                Press(window, Key.Enter, PhysicalKey.Enter, "\r");

                Assert.NotEmpty(requested);
                Assert.All(
                    requested,
                    point => Assert.True(
                        point.X < 9 && point.Y < 9,
                        $"запрос хода с точкой вне доски 9×9: {point}"));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Доска_Получает_Фокус_И_Показывает_Курсор()
    {
        var (settings, model) = CreateModel();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);

                Assert.True(board.Focusable, "доска не принимает фокус");
                Assert.True(board.IsTabStop, "доска пропускается при обходе по Tab");

                board.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                Assert.True(board.IsFocused, "доска не получила фокус с клавиатуры");
                Assert.Equal(new GoPoint(4, 4), board.CursorPoint);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Стрелки_Двигают_Курсор_И_Не_Выходят_За_Границы()
    {
        var (settings, model) = CreateModel();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);

                board.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                Press(window, Key.Right, PhysicalKey.ArrowRight, string.Empty);
                Assert.Equal(new GoPoint(5, 4), board.CursorPoint);

                Press(window, Key.Up, PhysicalKey.ArrowUp, string.Empty);
                Assert.Equal(new GoPoint(5, 3), board.CursorPoint);

                for (var step = 0; step < 12; step++)
                {
                    Press(window, Key.Left, PhysicalKey.ArrowLeft, string.Empty);
                }

                Assert.Equal(new GoPoint(0, 3), board.CursorPoint);

                for (var step = 0; step < 12; step++)
                {
                    Press(window, Key.Up, PhysicalKey.ArrowUp, string.Empty);
                }

                // За левым верхним краем курсор остаётся на (0,0), а не уходит в отрицательные.
                Assert.Equal(new GoPoint(0, 0), board.CursorPoint);

                Press(window, Key.Left, PhysicalKey.ArrowLeft, string.Empty);
                Press(window, Key.Up, PhysicalKey.ArrowUp, string.Empty);
                Assert.Equal(new GoPoint(0, 0), board.CursorPoint);

                for (var step = 0; step < 12; step++)
                {
                    Press(window, Key.Right, PhysicalKey.ArrowRight, string.Empty);
                    Press(window, Key.Down, PhysicalKey.ArrowDown, string.Empty);
                }

                // За правым нижним краем — (8,8) для доски 9×9.
                Assert.Equal(new GoPoint(8, 8), board.CursorPoint);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void Enter_Или_Пробел_Ставят_Камень_В_Точку_Курсора(Key key)
    {
        var (settings, model) = CreateModel();
        var point = new GoPoint(4, 4);

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);

                board.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                var physical = key == Key.Enter ? PhysicalKey.Enter : PhysicalKey.Space;
                var symbol = key == Key.Enter ? "\r" : " ";

                Press(window, key, physical, symbol);

                await HeadlessScreen.WaitAsync(
                    () => !model.Board.IsEmpty(point),
                    "клавиша не поставила камень в точку курсора");

                Assert.Equal(StoneColor.Black, model.Board.At(point));
                Assert.True(model.IsGameStarted, "первый ход с клавиатуры обязан начать партию");

                // Состояние для диктора обязано назвать координату и камень в точке.
                Assert.Equal("Курсор: E5, чёрный камень", AutomationProperties.GetItemStatus(board));

                model.CancelThinking();
                await HeadlessScreen.WaitAsync(() => !model.IsThinking, "поиск хода соперника не остановился");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Состояние_Доски_Называет_Координату_И_Пустую_Точку()
    {
        var (settings, model) = CreateModel();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);

                board.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                Assert.Equal("Курсор: E5, пустая точка", AutomationProperties.GetItemStatus(board));

                Press(window, Key.Right, PhysicalKey.ArrowRight, string.Empty);

                Assert.Equal("Курсор: F5, пустая точка", AutomationProperties.GetItemStatus(board));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Пас_Доступен_С_Клавиатуры_Через_Tab_И_Enter()
    {
        var (settings, model) = CreateModel();

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);
                var pass = view.FindControl<Button>("PassButton");

                Assert.NotNull(pass);

                board.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                FocusByTab(window, pass!);

                Assert.True(pass!.IsFocused, "Tab не довёл фокус до кнопки «Пас»");
                Assert.True(pass.IsEnabled, "кнопка «Пас» выключена в начале партии");

                Press(window, Key.Enter, PhysicalKey.Enter, "\r");

                await HeadlessScreen.WaitAsync(
                    () => model.MoveNumber != "0",
                    "Enter на кнопке «Пас» не передал ход");

                Assert.True(model.IsGameStarted, "пас с клавиатуры обязан начать партию");

                model.CancelThinking();
                await HeadlessScreen.WaitAsync(() => !model.IsThinking, "поиск хода соперника не остановился");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Отмена_Доступна_С_Клавиатуры_Через_Tab_И_Пробел()
    {
        var (settings, model) = CreateModel();
        var point = new GoPoint(4, 4);

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);
                var undo = view.FindControl<Button>("UndoButton");

                Assert.NotNull(undo);

                board.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                Press(window, Key.Enter, PhysicalKey.Enter, "\r");

                await HeadlessScreen.WaitAsync(
                    () => !model.Board.IsEmpty(point) && model.CanUndo && !model.IsThinking,
                    "ход с клавиатуры или ответ соперника не завершились");

                FocusByTab(window, undo!);

                Assert.True(undo!.IsFocused, "Tab не довёл фокус до кнопки «Отменить»");
                Assert.True(undo.IsEnabled, "кнопка «Отменить» выключена после хода");

                Press(window, Key.Space, PhysicalKey.Space, " ");

                await HeadlessScreen.WaitAsync(
                    () => model.Board.IsEmpty(point) && model.MoveNumber == "0",
                    "Space на кнопке «Отменить» не отменил ход");

                Assert.True(model.Board.IsEmpty(point), "камень остался на доске после отмены");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Возврат_Доступен_С_Клавиатуры_Через_Tab_И_Пробел()
    {
        var (settings, model) = CreateModel();
        var point = new GoPoint(4, 4);

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var board = Board(view);
                var undo = view.FindControl<Button>("UndoButton")!;
                var redo = view.FindControl<Button>("RedoButton")!;

                board.Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();
                Press(window, Key.Enter, PhysicalKey.Enter, "\r");

                await HeadlessScreen.WaitAsync(
                    () => !model.Board.IsEmpty(point) && model.CanUndo && !model.IsThinking,
                    "ход с клавиатуры или ответ соперника не завершились");

                FocusByTab(window, undo);
                Assert.True(undo.IsFocused, "Tab не довёл фокус до кнопки «Отмена»");

                Press(window, Key.Space, PhysicalKey.Space, " ");

                await HeadlessScreen.WaitAsync(
                    () => model.Board.IsEmpty(point) && model.MoveNumber == "0" && model.CanRedo && redo.IsVisible,
                    "Space на кнопке «Отмена» не отменил ход");

                FocusByTab(window, redo);
                Assert.True(redo.IsFocused, "Tab не довёл фокус до кнопки «Вернуть»");
                Assert.True(redo.IsEnabled, "кнопка «Вернуть» выключена после отмены");

                Press(window, Key.Space, PhysicalKey.Space, " ");

                await HeadlessScreen.WaitAsync(
                    () => !model.Board.IsEmpty(point) && model.MoveNumber == "2" && !model.CanRedo && !redo.IsVisible,
                    "Space на кнопке «Вернуть» не вернул ходы");

                Assert.False(model.Board.IsEmpty(point), "камень не вернулся на доску после возврата");
            }
            finally
            {
                model.CancelThinking();
                window.Close();
            }
        });
    }

    /// <summary>Настройки и модель партии 9×9 для проверок ввода.</summary>
    /// <returns>Настройки и модель, связанная с видом партии.</returns>
    private static (AppSettings Settings, MainViewModel Model) CreateModel()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);

        return (settings, new MainViewModel(settings, new Random(TestViewModel.Seed)));
    }

    /// <summary>Доска вида партии.</summary>
    /// <param name="view">Вид партии.</param>
    /// <returns>Элемент доски.</returns>
    private static BoardControl Board(BoardView view)
    {
        var board = view.FindControl<BoardControl>("Board");

        Assert.NotNull(board);

        return board!;
    }

    /// <summary>Нажимает и отпускает клавишу через headless-ввод и доводит диспетчер до пустоты.</summary>
    /// <param name="window">Верхний уровень теста.</param>
    /// <param name="key">Логическая клавиша.</param>
    /// <param name="physical">Физическая клавиша.</param>
    /// <param name="symbol">Символ клавиши для текстового ввода.</param>
    /// <remarks>
    /// Отпускание обязательно: кнопка Avalonia в режиме щелчка по отпусканию срабатывает по
    /// <c>KeyUp</c> (пробел), а не по нажатию (Enter). Headless-ввод разделяет нажатие и отпускание.
    /// </remarks>
    private static void Press(Window window, Key key, PhysicalKey physical, string symbol)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, symbol);
        window.KeyRelease(key, RawInputModifiers.None, physical, symbol);
        HeadlessScreen.Pump();
    }

    /// <summary>Переходит по Tab, пока фокус не окажется на нужном элементе.</summary>
    /// <param name="window">Верхний уровень теста.</param>
    /// <param name="target">Элемент, до которого надо дойти.</param>
    /// <remarks>
    /// Порядок обхода зависит от того, какие кнопки включены в партии, поэтому число шагов
    /// ограничено с запасом, а не зашито точным: проверяется достижимость с клавиатуры.
    /// </remarks>
    private static void FocusByTab(Window window, Control target)
    {
        for (var step = 0; step < 40 && !target.IsFocused; step++)
        {
            Press(window, Key.Tab, PhysicalKey.Tab, "\t");
        }
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;
using GoEngine.Problems;
using Microsoft.Extensions.Time.Testing;
using AvaloniaPoint = Avalonia.Point;

namespace GoEngine.App.Headless.Tests;

/// <summary>Розыгрыш случайного цвета перед партией с ИИ в настоящем дереве вида.</summary>
public sealed class AiColorDrawHeadlessTests
{
    [Theory]
    [InlineData(HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight)]
    [InlineData(HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight)]
    public void Случайный_Старт_Показывает_Розыгрыш_И_Подписи_Цветов(double width, double height)
    {
        var seed = TestViewModel.Seed;
        var expected = new Random(seed).Next(2) == 0 ? StoneColor.Black : StoneColor.White;
        var expectedLine = MainViewModel.SidesColorLine(expected);
        var opposite = expected == StoneColor.Black ? StoneColor.White : StoneColor.Black;
        var time = new FakeTimeProvider();

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var (view, shell, game) = Create(time, seed);
            AppSettings? saved = null;
            view.SaveSettings = value =>
            {
                saved = value;
                return Result.Ok();
            };
            var window = HeadlessScreen.Show(view, width, height);

            try
            {
                HeadlessScreen.Click(window, view.HomeArea!.FindControl<Button>("AiCard")!);
                var setup = view.AiSetupArea!;
                HeadlessScreen.Click(window, setup.FindControl<Button>("RandomColorButton")!);
                var start = setup.FindControl<Button>("StartButton")!;
                start.BringIntoView();
                HeadlessScreen.Pump();
                HeadlessScreen.Click(window, start);
                HeadlessScreen.Pump();

                Assert.True(shell.IsGameSection, "розыгрыш не показал доску партии");
                Assert.True(view.GameArea!.IsVisible);
                Assert.NotNull(saved);
                Assert.True(saved!.IsRandomPlayerColor);

                var overlay = view.GameArea.FindControl<Border>("ColorDrawOverlay")!;
                Assert.True(overlay.IsVisible, "оверлей розыгрыша не показан");
                Assert.Equal("Розыгрыш цвета", view.GameArea.FindControl<TextBlock>("ColorDrawTitle")!.Text);
                Assert.Equal(MainViewModel.AiColorDrawSpinText, view.GameArea.FindControl<TextBlock>("ColorDrawState")!.Text);
                Assert.False(game.IsGameStarted, "партия началась до розыгрыша");

                // Пока идёт спин, цвет ещё не выпал: подписей сторон нет ни в шапке, ни в карточках,
                // ни в «Подробностях», а строк оценки до старта партии нет.
                var spinTurnColors = view.GameArea.FindControl<TextBlock>("TurnColorsText")!;
                var spinMobileColors = view.GameArea.FindControl<TextBlock>("MobileColorsText")!;
                var spinTopMeta = view.GameArea.FindControl<TextBlock>("TopMetaText")!;
                Assert.False(game.ShowsSideColors, "во время спина цвета сторон ещё не выпали");
                Assert.False(game.ShowsColorIndicators, "во время спина цветовые индикаторы ещё не показываются");
                Assert.False(game.HintAvailable);
                Assert.Equal(string.Empty, game.GameEvaluationText);
                Assert.Equal(string.Empty, game.MoveCostText);
                Assert.Equal(string.Empty, game.HintText);
                game.ToggleHint();
                Assert.False(game.IsHintShown);
                Assert.Null(game.HintPoint);
                Assert.Equal(string.Empty, game.HintText);
                Assert.Equal(string.Empty, spinTurnColors.Text);
                Assert.Equal(string.Empty, spinMobileColors.Text);
                Assert.DoesNotContain("Вы ", spinTopMeta.Text ?? string.Empty, StringComparison.Ordinal);
                Assert.DoesNotContain("Чёрные", spinTopMeta.Text ?? string.Empty, StringComparison.Ordinal);
                Assert.DoesNotContain("Белые", spinTopMeta.Text ?? string.Empty, StringComparison.Ordinal);
                Assert.Equal("Ход 0", view.GameArea.FindControl<TextBlock>("TurnPillText")!.Text);
                Assert.Equal("Розыгрыш цвета", view.GameArea.FindControl<TextBlock>("TurnLineText")!.Text);
                Assert.Equal(string.Empty, view.GameArea.FindControl<TextBlock>("BlackScoreText")!.Text);
                Assert.Equal(string.Empty, view.GameArea.FindControl<TextBlock>("WhiteScoreText")!.Text);
                Assert.Equal("Ход 0", view.GameArea.FindControl<TextBlock>("MobileStatusLine")!.Text);
                Assert.Equal("Коми 5,5 · 9×9", view.GameArea.FindControl<TextBlock>("MobileStatusSecondLine")!.Text);
                Assert.False(view.GameArea.FindControl<Border>("ScoreCard")!.IsVisible, "карточка счёта видна на спине");
                Assert.False(view.GameArea.FindControl<Control>("TurnPillDot")!.IsVisible, "камень пилюли виден на спине");
                Assert.False(((Control)view.GameArea.FindControl<Ellipse>("TurnPillBlack")!).IsVisible);
                Assert.False(((Control)view.GameArea.FindControl<Ellipse>("TurnPillWhite")!).IsVisible);
                AssertNoColorsInVisibleTexts(view.GameArea, "во время спина");

                view.GameArea.ShowDetails();
                HeadlessScreen.Pump();
                var spinDetailsStatus = view.GameArea.FindControl<TextBlock>("DetailsStatusLine")!;
                Assert.Equal("Розыгрыш цвета", spinDetailsStatus.Text);
                Assert.False(view.GameArea.FindControl<Ellipse>("DetailsStatusDot")!.IsVisible, "точка статуса видна на спине");
                Assert.False(view.GameArea.FindControl<Border>("DetailsScoreCard")!.IsVisible, "счёт «Подробностей» виден на спине");
                var spinDetailsRows = view.GameArea.FindControl<StackPanel>("DetailsScoreRows")!;
                Assert.Empty(spinDetailsRows.Children);
                AssertNoColorsInVisibleTexts(view.GameArea, "в «Подробностях» во время спина");
                var spinDetailsTexts = view.GameArea.FindControl<StackPanel>("DetailsRows")!
                    .GetLogicalDescendants()
                    .OfType<TextBlock>()
                    .Select(block => block.Text ?? string.Empty)
                    .ToList();
                Assert.DoesNotContain("Чёрные", spinDetailsTexts);
                Assert.DoesNotContain("Белые", spinDetailsTexts);
                Assert.DoesNotContain("Оценка позиции", spinDetailsTexts);
                Assert.Contains("Мой цвет", spinDetailsTexts);
                Assert.Contains("—", spinDetailsTexts);
                view.GameArea.HideDetails();
                HeadlessScreen.Pump();

                time.Advance(MainViewModel.AiColorDrawSpinDuration);
                HeadlessScreen.Pump();

                Assert.True(overlay.IsVisible);
                Assert.Equal(expectedLine, view.GameArea.FindControl<TextBlock>("ColorDrawState")!.Text);
                Assert.False(game.IsGameStarted);

                // На показе итога цвета сторон уже настоящие: в шапке и карточках они видны,
                // в «Подробностях» — реальные «Мой цвет»/«Цвет ИИ».
                Assert.True(game.ShowsSideColors);
                Assert.True(game.ShowsColorIndicators);
                AssertNoGlyphs(expectedLine);
                AssertNoGlyphs(game.SidesColorShortText);
                Assert.Equal(expectedLine, spinTurnColors.Text);
                Assert.Equal(expectedLine, spinMobileColors.Text);
                Assert.Contains(game.SidesColorShortText, spinTopMeta.Text ?? string.Empty, StringComparison.Ordinal);
                Assert.Equal("Ход 0 · Чёрные", game.TurnPillText);
                Assert.True(view.GameArea.FindControl<Border>("ScoreCard")!.IsVisible, "карточка счёта не вернулась на итоге");
                Assert.True(view.GameArea.FindControl<Control>("TurnPillDot")!.IsVisible);
                Assert.Contains("Чёрные", view.GameArea.FindControl<TextBlock>("BlackScoreText")!.Text ?? string.Empty, StringComparison.Ordinal);
                Assert.Contains("Белые", view.GameArea.FindControl<TextBlock>("WhiteScoreText")!.Text ?? string.Empty, StringComparison.Ordinal);
                view.GameArea.ShowDetails();
                HeadlessScreen.Pump();
                var resultDetailsStatus = view.GameArea.FindControl<TextBlock>("DetailsStatusLine")!;
                Assert.Equal("Партия идёт · Ход 0 · Чёрные ходят", resultDetailsStatus.Text);
                Assert.True(view.GameArea.FindControl<Ellipse>("DetailsStatusDot")!.IsVisible);
                Assert.True(view.GameArea.FindControl<Border>("DetailsScoreCard")!.IsVisible);
                var resultDetailsTexts = view.GameArea.FindControl<StackPanel>("DetailsRows")!
                    .GetLogicalDescendants()
                    .OfType<TextBlock>()
                    .Select(block => block.Text ?? string.Empty)
                    .ToList();
                Assert.Contains(StoneColorLabels.Label(expected), resultDetailsTexts);
                Assert.Contains(StoneColorLabels.Label(opposite), resultDetailsTexts);
                view.GameArea.HideDetails();
                HeadlessScreen.Pump();

                time.Advance(MainViewModel.AiColorDrawResultDuration);
                await HeadlessScreen.WaitAsync(
                    () => !game.IsColorDrawActive
                        && game.IsGameStarted
                        && game.MoveNumber == (expected == StoneColor.Black ? "0" : "1"),
                    "партия не началась после розыгрыша");
                HeadlessScreen.Pump();

                Assert.False(overlay.IsVisible, "оверлей розыгрыша не закрылся");
                Assert.Equal(expectedLine, game.SidesColorFullText);
                Assert.Equal(StoneColorLabels.Label(expected), game.PlayerColor);
                Assert.Equal(StoneColorLabels.Label(opposite), game.OpponentColor);
                Assert.True(game.ShowsColorIndicators);
                Assert.Equal($"Ход {game.MoveNumber} · {game.ToMove}", game.TurnPillText);
                Assert.Equal($"● {game.ToMove} ходят", game.TurnLineText);
                Assert.Equal($"Ход {game.MoveNumber} · {game.ToMove}", view.GameArea.FindControl<TextBlock>("TurnPillText")!.Text);
                Assert.Equal($"● {game.ToMove} ходят", view.GameArea.FindControl<TextBlock>("TurnLineText")!.Text);
                Assert.Contains($"Ход {game.MoveNumber} · {game.ToMove}", view.GameArea.FindControl<TextBlock>("MobileStatusLine")!.Text ?? string.Empty, StringComparison.Ordinal);
                Assert.Contains($"Партия идёт · Ход {game.MoveNumber} · {game.ToMove} ходят", view.GameArea.FindControl<TextBlock>("DetailsStatusLine")!.Text ?? string.Empty, StringComparison.Ordinal);
                Assert.True(view.GameArea.FindControl<Border>("ScoreCard")!.IsVisible);
                Assert.True(game.Settings.IsRandomPlayerColor, "выбор «Случайный» потерялся в настройках");

                if (width < 600)
                {
                    var mobileColors = view.GameArea.FindControl<TextBlock>("MobileColorsText")!;
                    Assert.True(mobileColors.IsEffectivelyVisible, "подпись цветов не видна на телефоне");
                    Assert.Equal(expectedLine, mobileColors.Text);
                    var topLeft = mobileColors.TranslatePoint(new AvaloniaPoint(0, 0), view)!.Value;
                    Assert.True(topLeft.X >= -0.5, $"подпись цветов левее экрана: {topLeft.X}");
                    Assert.True(
                        topLeft.X + mobileColors.Bounds.Width <= width + 0.5,
                        $"подпись цветов шире экрана 380: left={topLeft.X}, width={mobileColors.Bounds.Width}");
                    Assert.True(mobileColors.Bounds.Height >= mobileColors.FontSize, "подпись цветов обрезана по высоте");
                }
                else
                {
                    var turnColors = view.GameArea.FindControl<TextBlock>("TurnColorsText")!;
                    Assert.True(turnColors.IsEffectivelyVisible, "подпись цветов не видна в карточке хода");
                    Assert.Equal(expectedLine, turnColors.Text);
                    var topLeft = turnColors.TranslatePoint(new AvaloniaPoint(0, 0), view)!.Value;
                    Assert.True(topLeft.X >= -0.5, $"подпись цветов левее окна: {topLeft.X}");
                    Assert.True(
                        topLeft.X + turnColors.Bounds.Width <= width + 0.5,
                        $"подпись цветов вышла за окно: left={topLeft.X}, width={turnColors.Bounds.Width}");
                    Assert.True(turnColors.Bounds.Height >= turnColors.FontSize, "подпись цветов обрезана по высоте");

                    var topMeta = view.GameArea.FindControl<TextBlock>("TopMetaText")!;
                    Assert.Contains(game.SidesColorShortText, topMeta.Text ?? string.Empty, StringComparison.Ordinal);
                    var metaRight = topMeta.TranslatePoint(new AvaloniaPoint(topMeta.Bounds.Width, 0), view)!.Value.X;
                    Assert.True(metaRight <= width + 0.5, $"чип шапки выходит за окно: {metaRight} > {width}");
                }

                view.GameArea.ShowDetails();
                HeadlessScreen.Pump();

                var detailsRows = view.GameArea.FindControl<StackPanel>("DetailsRows")!;
                var texts = detailsRows.GetLogicalDescendants().OfType<TextBlock>()
                    .Select(block => block.Text ?? string.Empty)
                    .ToList();

                Assert.Contains("Мой цвет", texts);
                Assert.Contains("Цвет ИИ", texts);
                Assert.Contains(StoneColorLabels.Label(expected), texts);
                Assert.Contains(StoneColorLabels.Label(opposite), texts);
            }
            finally
            {
                global::GoEngine.App.App.KeepScreenOn = false;
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Escape_Во_Время_Розыгрыша_Закрывает_Оверлей_И_Не_Начинает_Партию()
    {
        var time = new FakeTimeProvider();

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var (view, shell, game) = Create(time, TestViewModel.Seed);
            view.SaveSettings = _ => Result.Ok();
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                OpenRandomStart(window, view);
                Assert.True(shell.IsGameSection);
                Assert.True(view.GameArea!.FindControl<Border>("ColorDrawOverlay")!.IsVisible);

                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
                window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
                HeadlessScreen.Pump();

                Assert.False(game.IsColorDrawActive, "Esc не закрыл розыгрыш");
                Assert.False(game.IsAiColorDrawActive, "Esc не снял жребий");
                Assert.Equal(string.Empty, game.ColorDrawStateText);
                Assert.True(game.ShowsColorIndicators);
                Assert.NotEqual("Розыгрыш цвета", game.TurnLineText);
                Assert.NotEqual("Розыгрыш цвета", game.DetailsStatusLine);
                Assert.False(game.IsGameStarted, "Esc начал партию");
                Assert.True(shell.IsHomeSection, "Esc не вернул на главный экран");
                Assert.False(
                    view.GameArea!.FindControl<Border>("ColorDrawOverlay")!.IsVisible,
                    "оверлей розыгрыша остался после Esc");

                time.Advance(TimeSpan.FromSeconds(10));
                HeadlessScreen.Pump();
                await HeadlessScreen.WaitAsync(() => view.AiSetupStartTask.IsCompleted, "задача старта не завершилась");
                await view.AiSetupStartTask;

                Assert.False(game.IsColorDrawActive);
                Assert.False(game.IsGameStarted, "отменённый розыгрыш начал партию позже");
                Assert.Equal("0", game.MoveNumber);
            }
            finally
            {
                global::GoEngine.App.App.KeepScreenOn = false;
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Системная_Назад_Во_Время_Розыгрыша_Закрывает_Оверлей_И_Не_Начинает_Партию()
    {
        var time = new FakeTimeProvider();

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var (view, shell, game) = Create(time, TestViewModel.Seed);
            view.SaveSettings = _ => Result.Ok();
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                OpenRandomStart(window, view);
                Assert.True(shell.IsGameSection);

                Assert.True(view.HandleBack(), "системная «Назад» не обработана во время розыгрыша");
                HeadlessScreen.Pump();

                Assert.False(game.IsColorDrawActive, "системная «Назад» не закрыла розыгрыш");
                Assert.True(game.ShowsColorIndicators);
                Assert.NotEqual("Розыгрыш цвета", game.TurnLineText);
                Assert.NotEqual("Розыгрыш цвета", game.DetailsStatusLine);
                Assert.False(game.IsGameStarted, "системная «Назад» начала партию");
                Assert.True(shell.IsHomeSection, "системная «Назад» не вернула на главный экран");

                time.Advance(TimeSpan.FromSeconds(10));
                HeadlessScreen.Pump();
                await HeadlessScreen.WaitAsync(() => view.AiSetupStartTask.IsCompleted, "задача старта не завершилась");
                await view.AiSetupStartTask;

                Assert.False(game.IsColorDrawActive);
                Assert.False(game.IsGameStarted, "отменённый розыгрыш начал партию позже");
                Assert.Equal("0", game.MoveNumber);
            }
            finally
            {
                global::GoEngine.App.App.KeepScreenOn = false;
                window.Close();
            }
        });
    }

    [Fact]
    public void Явный_Цвет_Сразу_Начинает_Партию_Без_Розыгрыша()
    {
        var time = new FakeTimeProvider();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var (view, shell, game) = Create(time, TestViewModel.Seed);
            view.SaveSettings = _ => Result.Ok();
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                HeadlessScreen.Click(window, view.HomeArea!.FindControl<Button>("AiCard")!);
                var setup = view.AiSetupArea!;
                HeadlessScreen.Click(window, setup.FindControl<Button>("BlackColorButton")!);
                var start = setup.FindControl<Button>("StartButton")!;
                start.BringIntoView();
                HeadlessScreen.Pump();
                HeadlessScreen.Click(window, start);
                HeadlessScreen.Pump();

                Assert.False(game.IsColorDrawActive, "при явном цвете показан розыгрыш");
                Assert.True(game.IsGameStarted);
                Assert.True(shell.IsGameSection);
                Assert.False(view.GameArea!.FindControl<Border>("ColorDrawOverlay")!.IsVisible);
            }
            finally
            {
                global::GoEngine.App.App.KeepScreenOn = false;
                window.Close();
            }
        });
    }

    private static void AssertNoColorsInVisibleTexts(Control root, string context)
    {
        var texts = root.GetLogicalDescendants()
            .OfType<TextBlock>()
            .Where(block => block.IsEffectivelyVisible)
            .Select(block => block.Text ?? string.Empty)
            .ToList();

        foreach (var text in texts)
        {
            Assert.True(
                !text.Contains("Чёрные", StringComparison.Ordinal)
                && !text.Contains("Белые", StringComparison.Ordinal)
                && !text.Contains('●')
                && !text.Contains('○'),
                $"{context}: виден цветовой индикатор «{text}»");
        }
    }

    private static void AssertNoGlyphs(string? text)
    {
        var value = text ?? string.Empty;

        Assert.DoesNotContain("●", value, StringComparison.Ordinal);
        Assert.DoesNotContain("○", value, StringComparison.Ordinal);
    }

    private static void OpenRandomStart(Window window, ShellView view)
    {
        HeadlessScreen.Click(window, view.HomeArea!.FindControl<Button>("AiCard")!);
        var setup = view.AiSetupArea!;
        HeadlessScreen.Click(window, setup.FindControl<Button>("RandomColorButton")!);
        var start = setup.FindControl<Button>("StartButton")!;
        start.BringIntoView();
        HeadlessScreen.Pump();
        HeadlessScreen.Click(window, start);
        HeadlessScreen.Pump();
    }

    private static (ShellView View, ShellViewModel Shell, MainViewModel Game) Create(FakeTimeProvider time, int seed)
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var progress = StudyProgress.Empty;
        var game = new MainViewModel(settings, new Random(seed), time: time);
        var shell = new ShellViewModel(
            settings,
            game,
            new ProblemViewModel(),
            new UpdateViewModel(null),
            new LessonViewModel(LessonLibrary.All, progress),
            new ReviewViewModel(ReviewLibrary.All, progress),
            new Random(seed),
            progress: progress);

        return (new ShellView(shell), shell, game);
    }
}

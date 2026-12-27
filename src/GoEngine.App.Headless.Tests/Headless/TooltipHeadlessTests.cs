using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.VisualTree;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Подсказка кнопки «Меню партии» читается целиком и не выходит за окно.</summary>
/// <remarks>
/// Регрессия UI/UX задачи 5: кнопка крайняя справа в шапке, и подсказка по умолчанию раскрывалась
/// вправо от неё — правый край окна обрезал текст «Меню партии: действия, файлы, пауза и отмена»
/// на 920, 380 и 360 ширины. Размещение <see cref="PlacementMode.BottomEdgeAlignedRight"/> кладёт
/// подсказку под кнопку с выравниванием по её правому краю: она уходит влево и вниз, оставаясь
/// внутри окна на всех размерах.
/// </remarks>
public sealed class TooltipHeadlessTests
{
    [Theory]
    [InlineData("Light", 920, 720)]
    [InlineData("Dark", 920, 720)]
    [InlineData("Light", 380, 780)]
    [InlineData("Dark", 380, 780)]
    [InlineData("Light", 360, 780)]
    [InlineData("Dark", 360, 780)]
    public void Подсказка_Кнопки_Меню_Помещается_В_Окно(string themeName, double width, double height)
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var application = Application.Current!;
            var previousTheme = application.RequestedThemeVariant;
            application.RequestedThemeVariant = themeName == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            HeadlessScreen.Pump();

            try
            {
                var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
                var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
                var view = new BoardView(settings, viewModel: model);
                var window = HeadlessScreen.Show(view, width, height);

                try
                {
                    var button = view.FindControl<Button>("GameMenuButton")!;

                    Assert.Equal(PlacementMode.BottomEdgeAlignedRight, ToolTip.GetPlacement(button));
                    Assert.Equal("Меню партии: действия, файлы, пауза и отмена", ToolTip.GetTip(button));

                    ToolTip.SetIsOpen(button, true);
                    HeadlessScreen.Pump();
                    window.UpdateLayout();
                    HeadlessScreen.Pump();

                    var tips = window.GetVisualDescendants().OfType<ToolTip>().ToArray();

                    Assert.True(tips.Length > 0, "подсказка не открылась в визуальном дереве окна");
                    var tip = tips[0];
                    var origin = tip.TranslatePoint(new Avalonia.Point(0, 0), window);
                    var rect = new Rect(origin ?? throw new InvalidOperationException("подсказка не попадает в окно"), tip.Bounds.Size);
                    var screen = new Rect(0, 0, width, height);

                    Assert.True(
                        rect.Width > 0 && rect.Height > 0,
                        $"подсказка пустая: {rect}");
                    Assert.True(screen.Contains(rect), $"подсказка ({rect}) вышла за окно ({screen})");
                }
                finally
                {
                    window.Close();
                }
            }
            finally
            {
                application.RequestedThemeVariant = previousTheme;
            }
        });
    }
}

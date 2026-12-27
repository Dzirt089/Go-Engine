using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Подписи кнопок «Задач» и сегментов «Настроек» не обрезаются на узких и настольных ширинах.</summary>
/// <remarks>
/// Регрессии брифа задачи B: «Отменить ход» обрезалась в узкой настольной панели «Задач»
/// (920×720, панель 300–320 DIP, четыре колонки), «Как в оформлении» — в сегменте материала
/// доски на 360 dp. Подписи обязаны переноситься целиком, кнопки — оставаться не ниже 48 DIP,
/// а три сегмента — идти одним рядом.
/// </remarks>
public sealed class MinorLayoutHeadlessTests
{
    /// <summary>Кнопки управления задачей в порядке макета.</summary>
    private static readonly string[] ProblemButtonNames =
        ["HintButton", "BackButton", "ResetButton", "NextProblemButton"];

    /// <summary>Кнопки материала доски в настройках.</summary>
    private static readonly string[] MaterialButtonNames =
        ["MaterialAutoButton", "MaterialCedarButton", "MaterialObsidianButton"];

    [Theory]
    [InlineData(920, 720)]
    [InlineData(380, 780)]
    public void Отменить_Ход_В_Задачах_Видна_Целиком(double width, double height)
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ProblemView(new ProblemViewModel());
            var window = HeadlessScreen.Show(view, width, height);

            try
            {
                var actions = view.FindControl<Grid>("PanelActions")!;
                var buttons = ProblemButtonNames
                    .Select(name => view.FindControl<Button>(name)!)
                    .ToArray();
                var back = view.FindControl<Button>("BackButton")!;

                Assert.Equal("Отменить ход", back.Content);
                Assert.True(actions.Bounds.Height <= 56, $"строка управления выше 56 DIP: {actions.Bounds.Height:0.#}");

                foreach (var button in buttons)
                {
                    Assert.True(button.Bounds.Height >= 48, $"{button.Name}: высота {button.Bounds.Height:0.#} меньше 48 DIP");
                    Assert.True(
                        button.Bounds.Right <= actions.Bounds.Width + 1,
                        $"{button.Name} вылезла за строку: {button.Bounds.Right:0.#} > {actions.Bounds.Width:0.#}");
                    AssertLabelFits(button, button.Content?.ToString() ?? string.Empty, $"{button.Name} ({width}×{height})");
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData(360, 780)]
    [InlineData(380, 780)]
    [InlineData(920, 720)]
    public void Как_В_Оформлении_В_Настройках_Видна_Целиком(double width, double height)
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
            var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, width, height);

            try
            {
                view.ShowSettingsModal();
                HeadlessScreen.Pump();

                var area = view.FindControl<SettingsView>("SettingsArea")!;
                var button = area.FindControl<Button>("MaterialAutoButton")!;
                var segments = area.FindControl<Border>("MaterialSegments")!;
                var buttons = MaterialButtonNames
                    .Select(name => area.FindControl<Button>(name)!)
                    .ToArray();

                Assert.Equal("Как в оформлении", button.Content);
                Assert.True(button.IsEffectivelyVisible, "кнопка «Как в оформлении» не видна");
                Assert.True(segments.IsEffectivelyVisible, "сегменты материала не видны");

                foreach (var segment in buttons)
                {
                    Assert.True(segment.Bounds.Height >= 48, $"{segment.Name}: высота {segment.Bounds.Height:0.#} меньше 48 DIP");
                    Assert.True(segment.Bounds.Width > 0, $"{segment.Name}: сегмент не измерен");
                }

                // Три сегмента остаются в один ряд: идут слева направо без наложения и с одинаковым верхом.
                Assert.True(buttons[0].Bounds.Right <= buttons[1].Bounds.Left + 0.5, "«Кедр» наезжает на «Как в оформлении»");
                Assert.True(buttons[1].Bounds.Right <= buttons[2].Bounds.Left + 0.5, "«Обсидиан» наезжает на «Кедр»");
                Assert.True(
                    Math.Abs(buttons[0].Bounds.Top - buttons[1].Bounds.Top) <= 0.5
                    && Math.Abs(buttons[1].Bounds.Top - buttons[2].Bounds.Top) <= 0.5,
                    "сегменты материала разъехались по разным строкам");

                AssertLabelFits(button, "Как в оформлении", $"MaterialAutoButton ({width}×{height})");
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Проверяет, что подпись кнопки переносится по словам и помещается в кнопку целиком.</summary>
    /// <param name="button">Кнопка с текстовой подписью.</param>
    /// <param name="expected">Ожидаемый текст подписи.</param>
    /// <param name="context">Подпись для сообщения об ошибке.</param>
    private static void AssertLabelFits(Button button, string expected, string context)
    {
        var labels = button.GetVisualDescendants()
            .OfType<TextBlock>()
            .Where(block => block.Text == expected)
            .ToArray();

        Assert.True(labels.Length == 1, $"{context}: не найдена подпись «{expected}» (найдено {labels.Length})");

        var label = labels[0];
        var presenter = button.GetVisualDescendants().OfType<ContentPresenter>().FirstOrDefault();

        Assert.NotNull(presenter);
        Assert.Equal(TextWrapping.Wrap, label.TextWrapping);
        Assert.True(label.Bounds.Width > 0 && label.Bounds.Height > 0, $"{context}: подпись не измерена");
        Assert.True(
            label.Bounds.Width <= presenter!.Bounds.Width + 0.5,
            $"{context}: подпись шире кнопки ({label.Bounds.Width:0.#} > {presenter.Bounds.Width:0.#})");
        Assert.True(
            label.Bounds.Height <= presenter.Bounds.Height + 0.5,
            $"{context}: подпись выше кнопки ({label.Bounds.Height:0.#} > {presenter.Bounds.Height:0.#})");

        // Требуемая высота с переносом по ширине подписи не больше фактической: низ не обрезан.
        var probe = new TextBlock
        {
            Text = expected,
            FontFamily = label.FontFamily,
            FontSize = label.FontSize,
            FontWeight = label.FontWeight,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center
        };
        probe.Measure(new Size(label.Bounds.Width, double.PositiveInfinity));
        Assert.True(
            probe.DesiredSize.Height <= label.Bounds.Height + 0.5,
            $"{context}: подпись обрезана по высоте (нужно {probe.DesiredSize.Height:0.#}, есть {label.Bounds.Height:0.#})");

        // Перенос идёт по словам: каждое слово целиком помещается в ширину подписи.
        foreach (var word in expected.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var wordProbe = new TextBlock
            {
                Text = word,
                FontFamily = label.FontFamily,
                FontSize = label.FontSize,
                FontWeight = label.FontWeight
            };
            wordProbe.Measure(Size.Infinity);
            Assert.True(
                wordProbe.DesiredSize.Width <= label.Bounds.Width + 0.5,
                $"{context}: слово «{word}» шире подписи ({wordProbe.DesiredSize.Width:0.#} > {label.Bounds.Width:0.#})");
        }

        // Если одна строка не помещается, подпись обязана быть выше одной строки.
        var singleLine = new TextBlock
        {
            Text = expected,
            FontFamily = label.FontFamily,
            FontSize = label.FontSize,
            FontWeight = label.FontWeight
        };
        singleLine.Measure(Size.Infinity);

        if (singleLine.DesiredSize.Width > label.Bounds.Width + 0.5)
        {
            Assert.True(
                label.Bounds.Height >= label.FontSize * 1.5,
                $"{context}: перенос не сработал, высота {label.Bounds.Height:0.#} при кегле {label.FontSize:0.#}");
        }
    }
}

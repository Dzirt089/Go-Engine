using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;
using GoEngine.App.Views;

namespace GoEngine.App.Headless.Tests;

/// <summary>Кнопки-чипы полосы форм в настоящем дереве вида: их ищут так же, как видит игрок.</summary>
/// <remarks>
/// Чипы строит шаблон данных, и имён у них нет — поэтому поиск идёт по классу <c>app-chip</c>,
/// который ставит сама разметка полосы. Помощник общий для проверок щелчка и клавиатуры:
/// две копии обхода дерева разошлись бы при первой правке шаблона.
/// </remarks>
internal static class ShapeChipStrip
{
    /// <summary>Кнопки-чипы полосы форм в порядке показа.</summary>
    /// <param name="view">Вид задач с полосой форм.</param>
    /// <returns>Кнопки чипов слева направо.</returns>
    internal static IReadOnlyList<Button> Chips(ProblemView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        var strip = view.FindControl<GoEngine.App.Controls.ShapeChipsControl>("ShapeChips");

        Assert.NotNull(strip);

        return [.. strip!.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("app-chip"))];
    }

    /// <summary>Часть шаблона, на которой нарисованы фон и рамка чипа.</summary>
    /// <param name="chip">Кнопка-чип.</param>
    /// <returns>ContentPresenter шаблона кнопки.</returns>
    /// <remarks>
    /// Шаблон Fluent рисует подложку и рамку на <c>PART_ContentPresenter</c>, а не на самой
    /// кнопке: стили чипа ставят цвет и толщину именно ему.
    /// </remarks>
    internal static ContentPresenter Face(Button chip)
    {
        ArgumentNullException.ThrowIfNull(chip);

        var face = chip.GetVisualDescendants()
            .OfType<ContentPresenter>()
            .FirstOrDefault(presenter => presenter.Name == "PART_ContentPresenter");

        Assert.NotNull(face);

        return face!;
    }
}

using Avalonia.Controls;
using Avalonia.VisualTree;
using GoEngine.App.Controls;
using GoEngine.App.Tests;
using GoEngine.App.Views;

namespace GoEngine.App.Headless.Tests;

/// <summary>Полоса форм в настоящем дереве вида: щелчок по чипу выбирает форму.</summary>
/// <remarks>
/// Проверяется проводка, а не правило: модель уже умеет менять выбранную форму (это проверяют
/// тесты модели), а здесь важно, что щелчок по кнопке-чипу доходит до <c>SelectedIndex</c>
/// полосы, уходит в модель двусторонней привязкой и возвращается классом <c>selected</c>
/// на выбранной кнопке. Ровно эту цепочку ломал дефект D-116: чипы были скопированы в три вида,
/// и правка в одном не доходила до остальных.
/// </remarks>
public sealed class ShapeChipHeadlessTests
{
    [Fact]
    public void Щелчок_По_Чипу_Выбирает_Форму_И_Помечает_Чип_Классом_Selected()
    {
        var model = ShapeScenarios.ProblemWithSeveralShapes();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ProblemView(model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var chips = Chips(view);

                Assert.True(chips.Count > 1, "в полосе форм должно быть больше одного чипа");
                Assert.Equal(0, model.SelectedShapeIndex);
                Assert.True(chips[0].Classes.Contains("selected"), "первый чип не выбран до щелчка");

                HeadlessScreen.Click(window, chips[1]);

                Assert.Equal(1, model.SelectedShapeIndex);
                Assert.True(chips[1].Classes.Contains("selected"), "выбранный чип не получил класс selected");
                Assert.False(chips[0].Classes.Contains("selected"), "прежний чип остался выбранным");
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Кнопки-чипы полосы форм в порядке показа.</summary>
    /// <param name="view">Вид задач с полосой форм.</param>
    /// <returns>Кнопки чипов слева направо.</returns>
    /// <remarks>
    /// Ищутся по дереву вида, а не по имени: чипы строит шаблон данных, и у них нет имён —
    /// так же их видит и игрок. Класс <c>app-chip</c> ставит сама разметка полосы.
    /// </remarks>
    private static IReadOnlyList<Button> Chips(ProblemView view)
    {
        var strip = view.FindControl<ShapeChipsControl>("ShapeChips");

        Assert.NotNull(strip);

        return [.. strip!.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("app-chip"))];
    }
}
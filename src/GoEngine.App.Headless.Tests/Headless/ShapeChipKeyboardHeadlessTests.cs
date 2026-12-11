using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Input;
using GoEngine.App.Tests;
using GoEngine.App.Views;

namespace GoEngine.App.Headless.Tests;

/// <summary>Клавиатура полосы форм: фокус виден, стрелки переключают выбор.</summary>
/// <remarks>
/// D-148: чип выбирался только щелчком, а фокус с клавиатуры не был виден — чип, до которого
/// дошли по Tab, ничем не отличался от соседних. Проверяется настоящий ввод headless-платформы,
/// а не прямой вызов обработчика: важно, что клавиша доходит до полосы через дерево вида.
/// </remarks>
public sealed class ShapeChipKeyboardHeadlessTests
{
    [Fact]
    public void Чип_Называет_Форму_И_Состояние_Выбора()
    {
        var model = ShapeScenarios.ProblemWithSeveralShapes();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ProblemView(model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var chips = ShapeChipStrip.Chips(view);
                var shape = model.Shapes[0];

                Assert.Equal($"Форма {shape.Number}: {shape.Name}", AutomationProperties.GetName(chips[0]));
                Assert.Equal(shape.Why, AutomationProperties.GetHelpText(chips[0]));
                Assert.Equal("выбрано", AutomationProperties.GetItemStatus(chips[0]));
                Assert.Equal("не выбрано", AutomationProperties.GetItemStatus(chips[1]));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Фокус_С_Клавиатуры_Виден_На_Чипе()
    {
        var model = ShapeScenarios.ProblemWithSeveralShapes();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ProblemView(model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var face = ShapeChipStrip.Face(ShapeChipStrip.Chips(view)[0]);

                Assert.Equal(1d, face.BorderThickness.Left);

                ShapeChipStrip.Chips(view)[0].Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                // Рамку чипа рисует ContentPresenter шаблона: стиль фокуса обязан её утолщить.
                Assert.Equal(2d, face.BorderThickness.Left);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Стрелки_Переключают_Форму_И_Переносят_Фокус()
    {
        var model = ShapeScenarios.ProblemWithSeveralShapes();

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var view = new ProblemView(model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                var chips = ShapeChipStrip.Chips(view);

                chips[0].Focus(NavigationMethod.Tab);
                HeadlessScreen.Pump();

                window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, string.Empty);
                HeadlessScreen.Pump();

                Assert.Equal(1, model.SelectedShapeIndex);
                Assert.True(chips[1].IsFocused, "фокус остался на прежнем чипе");
                Assert.Contains("selected", chips[1].Classes);

                window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, string.Empty);
                HeadlessScreen.Pump();

                Assert.Equal(0, model.SelectedShapeIndex);
                Assert.True(chips[0].IsFocused, "фокус не вернулся на первый чип");
            }
            finally
            {
                window.Close();
            }
        });
    }
}

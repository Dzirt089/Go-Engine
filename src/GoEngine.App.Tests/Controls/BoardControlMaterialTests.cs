using GoEngine.App.Controls;
using GoEngine.App.Rendering;

namespace GoEngine.App.Tests;

/// <summary>Материал доски в элементе управления: значение по умолчанию и перерисовка.</summary>
/// <remarks>
/// Материал — такое же свойство отрисовки, как позиция или последний ход: его смена обязана
/// запрашивать новый кадр, иначе выбор в настройках не дошёл бы до экрана до следующего хода.
/// Список <see cref="BoardControl.DrawingProperties"/> сверяется рефлексивным тестом
/// <see cref="BoardControlRenderRegistrationTests"/>, а здесь проверяется само значение
/// и счётчик вызовов.
/// </remarks>
public sealed class BoardControlMaterialTests
{
    [Fact]
    public void Материал_По_Умолчанию_Равен_Авто()
    {
        var control = new BoardControl();

        Assert.Equal(BoardMaterial.Auto, control.Material);
    }

    [Fact]
    public void Свойство_Материала_Входит_В_Список_Отрисовки()
    {
        Assert.Contains(BoardControl.MaterialProperty, BoardControl.DrawingProperties);
    }

    [Fact]
    public void Смена_Материала_Запрашивает_Перерисовку()
    {
        var control = new BoardControl();
        var before = control.RenderRequests;

        control.Material = BoardMaterial.Obsidian;
        control.Material = BoardMaterial.Cedar;

        Assert.Equal(before + 2, control.RenderRequests);
    }

    [Fact]
    public void Явный_Материал_Читается_Обратно()
    {
        var control = new BoardControl
        {
            Material = BoardMaterial.Obsidian
        };

        Assert.Equal(BoardMaterial.Obsidian, control.Material);
    }
}

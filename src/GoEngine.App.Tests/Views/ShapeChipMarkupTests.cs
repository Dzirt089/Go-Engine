namespace GoEngine.App.Tests;

/// <summary>Разметка выбранного чипа: связка класса с признаком выбора и сам стиль.</summary>
/// <remarks>
/// Без окна и темы кнопки-чипы не материализуются, поэтому проверяется исходная разметка:
/// если пропадёт привязка <c>Classes.selected</c> или стиль, тест упадёт до живой приёмки.
/// </remarks>
public sealed class ShapeChipMarkupTests
{
    [Fact]
    public void Выбранный_Чип_Связан_С_Признаком_Выбора()
    {
        var markup = File.ReadAllText(Markup("ShapeChipsControl.axaml"));

        Assert.Contains("Classes.selected=\"{Binding IsSelected}\"", markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Стиль_Выбранного_Чипа_Объявлен()
    {
        var styles = File.ReadAllText(Markup("UiStyles.Controls.axaml"));

        Assert.Contains("Button.app-chip.selected", styles, StringComparison.Ordinal);
    }

    [Fact]
    public void Чип_Назван_И_Объяснён_Для_Экранного_Диктора()
    {
        // Диктор читает не подпись кнопки, а её automation-имя: без него чип звучит как
        // «кнопка 1) пасть тигра» без номера формы, а объяснение формы пропадает совсем.
        var markup = File.ReadAllText(Markup("ShapeChipsControl.axaml"));

        Assert.Contains("AutomationProperties.Name=\"{Binding AutomationName}\"", markup, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.HelpText=\"{Binding Why}\"", markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Состояние_Выбора_Названо_Для_Экранного_Диктора()
    {
        // Подсветка выбранного чипа диктору не видна: состояние обязано быть словом.
        var markup = File.ReadAllText(Markup("ShapeChipsControl.axaml"));

        Assert.Contains("AutomationProperties.ItemStatus=\"{Binding Status}\"", markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Доска_Названа_Для_Экранного_Диктора()
    {
        // Камни диктор не читает: без имени доска для него — безымянный элемент.
        var markup = File.ReadAllText(Markup("BoardView.axaml"));
        var start = markup.IndexOf("<controls:BoardControl", StringComparison.Ordinal);

        Assert.True(start >= 0, "в разметке партии нет доски");

        var element = markup[start..markup.IndexOf("/>", start, StringComparison.Ordinal)];

        Assert.Contains("AutomationProperties.Name=", element, StringComparison.Ordinal);
    }

    /// <summary>Файл разметки, скопированный рядом с тестовой сборкой.</summary>
    /// <param name="name">Имя файла.</param>
    /// <returns>Полный путь к файлу.</returns>
    /// <remarks>
    /// Каталог берётся у самой тестовой сборки, а не у текущего процесса: тесты в этой среде
    /// запускает отдельная утилита TestRunner, и её рабочий каталог — не каталог тестов.
    /// </remarks>
    private static string Markup(string name) =>
        Path.Combine(Path.GetDirectoryName(typeof(ShapeChipMarkupTests).Assembly.Location)!, "Views", name);
}

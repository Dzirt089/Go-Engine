using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты вида словаря терминов.</summary>
/// <remarks>
/// Словарь — длинный список текста, поэтому он обязан быть виртуализованным: на телефоне
/// с экраном 120 Гц прокрутка невиртуализованного списка «фризила» (замечание пользователя
/// 2026-10-07). Тест сторожит это решение: панель списка — <see cref="VirtualizingStackPanel"/>.
/// </remarks>
public sealed class GlossaryViewTests
{
    [Fact]
    public void Словарь_Показывает_Все_Термины()
    {
        var view = new GlossaryView();
        var list = view.FindControl<ListBox>("TermsList")!;

        Assert.Equal(view.ViewModel.Count, (list.ItemsSource as IReadOnlyList<GlossaryLine>)!.Count);
    }

    [Fact]
    public void Словарь_Виртуализован()
    {
        var view = new GlossaryView();
        var list = view.FindControl<ListBox>("TermsList")!;

        Assert.IsType<VirtualizingStackPanel>(list.ItemsPanel.Build());
    }

    [Fact]
    public void Строка_Словаря_Не_Ловит_Нажатия()
    {
        // Строку не выбирают: жест прокрутки должен доходить до списка целиком.
        var view = new GlossaryView();
        var list = view.FindControl<ListBox>("TermsList")!;

        Assert.False(list.Focusable);

        var style = list.Styles.OfType<Avalonia.Styling.Style>()
            .FirstOrDefault(item => item.Selector?.ToString() == "ListBoxItem");

        Assert.NotNull(style);
    }

    [Fact]
    public void Поиск_Термина_Есть_С_Подсказкой()
    {
        var view = new GlossaryView();
        var box = view.FindControl<TextBox>("SearchBox");

        Assert.NotNull(box);
        Assert.Equal("Поиск термина", box!.Watermark);
        Assert.Equal("Поиск термина", AutomationProperties.GetName(box));
    }

    [Fact]
    public void Ввод_В_Поиск_Фильтрует_Список()
    {
        var view = new GlossaryView();
        var box = view.FindControl<TextBox>("SearchBox")!;
        var list = view.FindControl<ListBox>("TermsList")!;

        box.Text = "двойное";

        var visible = Assert.IsAssignableFrom<IReadOnlyList<GlossaryLine>>(list.ItemsSource);
        var line = Assert.Single(visible);
        Assert.Equal("Двойное атари", line.Name);
    }

    [Theory]
    [InlineData("сикацу", "Жизнь и смерть")]
    [InlineData("половина очка", "Коми")]
    [InlineData("ДВОЙНОЕ", "Двойное атари")]
    public void Поиск_Ищет_По_Термину_Оригиналу_И_Пояснению(string query, string expectedName)
    {
        var view = new GlossaryView();
        var box = view.FindControl<TextBox>("SearchBox")!;
        var list = view.FindControl<ListBox>("TermsList")!;

        box.Text = query;

        var visible = Assert.IsAssignableFrom<IReadOnlyList<GlossaryLine>>(list.ItemsSource);
        Assert.Contains(visible, line => line.Name == expectedName);
        Assert.All(
            visible,
            line => Assert.True(
                line.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || line.Original.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || line.Text.Contains(query, StringComparison.OrdinalIgnoreCase),
                $"строка «{line.Name}» не содержит «{query}»"));
    }

    [Fact]
    public void Пустой_Поиск_Возвращает_Все_Термины()
    {
        var view = new GlossaryView();
        var box = view.FindControl<TextBox>("SearchBox")!;
        var list = view.FindControl<ListBox>("TermsList")!;

        box.Text = "двойное";
        box.Text = string.Empty;

        Assert.Equal(view.ViewModel.Count, (list.ItemsSource as IReadOnlyList<GlossaryLine>)!.Count);
    }

    [Fact]
    public void Строка_Словаря_Показывает_Чип_Урока()
    {
        var view = new GlossaryView();
        var list = view.FindControl<ListBox>("TermsList")!;
        var line = view.ViewModel.Terms.First(term => term.Name == "Глаз");

        Assert.Contains("Урок 2", line.LessonChips);

        var root = list.ItemTemplate!.Build(line)!;
        root.DataContext = line;
        var chip = root.GetLogicalDescendants()
            .OfType<Border>()
            .FirstOrDefault(border => border.Classes.Contains("app-chip"));

        Assert.NotNull(chip);
        Assert.Contains(
            "Урок 2",
            chip!.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text));
    }

    [Fact]
    public void Шапка_Словаря_Показывает_Заголовок_И_Переключатель_Скина()
    {
        var (view, _) = CreateShell();
        var bar = view.FindControl<Border>("GlossaryTopBar");
        var title = view.FindControl<TextBlock>("GlossaryTitle");
        var back = view.FindControl<Button>("GlossaryBackButton");
        var cedar = view.FindControl<Button>("GlossaryThemeCedarButton");
        var obsidian = view.FindControl<Button>("GlossaryThemeObsidianButton");

        Assert.NotNull(bar);
        Assert.NotNull(title);
        Assert.NotNull(back);
        Assert.NotNull(cedar);
        Assert.NotNull(obsidian);
        Assert.Contains("glossary-topbar", bar!.Classes);
        Assert.Equal("Словарь терминов", title!.Text);
        Assert.Contains("app-title", title.Classes);
        Assert.Contains("glossary-title", title.Classes);
        Assert.Contains("app-icon", back!.Classes);
        Assert.Contains("app-icon-btn", back.Classes);
        Assert.Equal("Тёплый кедр", AutomationProperties.GetName(cedar!));
        Assert.Equal("Обсидиан и нефрит", AutomationProperties.GetName(obsidian!));
        Assert.All(new[] { cedar, obsidian }, button => Assert.Contains("glossary-swatch", button!.Classes));
        Assert.All(
            new[] { cedar, obsidian },
            button => Assert.Contains(
                button!.GetLogicalDescendants().OfType<Border>(),
                drop => drop.Classes.Contains("glossary-drop")));
    }

    [Fact]
    public void Капли_Скина_В_Шапке_Словаря_Меняют_Тему_И_Отмечают_Активную()
    {
        var (view, shell) = CreateShell();
        var cedar = view.FindControl<Button>("GlossaryThemeCedarButton")!;
        var obsidian = view.FindControl<Button>("GlossaryThemeObsidianButton")!;

        Click(obsidian);

        Assert.True(shell.IsDarkTheme);
        Assert.Contains("active", obsidian.Classes);
        Assert.DoesNotContain("active", cedar.Classes);
        Assert.Equal("выбрано", AutomationProperties.GetItemStatus(obsidian));
        Assert.Equal("не выбрано", AutomationProperties.GetItemStatus(cedar));

        Click(cedar);

        Assert.True(shell.IsLightTheme);
        Assert.Contains("active", cedar.Classes);
        Assert.DoesNotContain("active", obsidian.Classes);
        Assert.Equal("выбрано", AutomationProperties.GetItemStatus(cedar));
        Assert.Equal("не выбрано", AutomationProperties.GetItemStatus(obsidian));
    }

    [Fact]
    public void На_Телефоне_Шапка_Словаря_Компактная_А_Колонка_На_Всю_Ширину()
    {
        var (view, _) = CreateShell();

        Place(view, 380, 780);

        Assert.Contains("compact", view.FindControl<Border>("GlossaryTopBar")!.Classes);
        Assert.Contains("compact", view.FindControl<TextBlock>("GlossaryTitle")!.Classes);
        Assert.True(view.FindControl<GlossaryView>("GlossaryArea")!.IsCompactLayout);
    }

    [Fact]
    public void В_Настольном_Окне_Шапка_Словаря_Не_Компактная()
    {
        var (view, _) = CreateShell();

        Place(view, 920, 720);

        Assert.DoesNotContain("compact", view.FindControl<Border>("GlossaryTopBar")!.Classes);
        Assert.DoesNotContain("compact", view.FindControl<TextBlock>("GlossaryTitle")!.Classes);
        Assert.False(view.FindControl<GlossaryView>("GlossaryArea")!.IsCompactLayout);
    }

    [Fact]
    public void Строка_Словаря_Оформлена_С_Разделителем_В_Карточке()
    {
        var view = new GlossaryView();
        var card = view.FindControl<Border>("TermsCard")!;
        var list = view.FindControl<ListBox>("TermsList")!;
        var line = view.ViewModel.Terms[0];
        var root = list.ItemTemplate!.Build(line)!;
        root.DataContext = line;

        Assert.Contains("app-card", card.Classes);
        var row = Assert.IsType<Border>(root);
        Assert.Contains("term-row", row.Classes);
        Assert.Contains(
            view.Styles.OfType<Avalonia.Styling.Style>(),
            style => style.Selector?.ToString() == "Border.term-row");
        Assert.Contains(
            row.GetLogicalDescendants().OfType<Border>(),
            border => border.Classes.Contains("app-chip"));
    }

    [Fact]
    public void На_Телефоне_Колонка_На_Всю_Ширину()
    {
        var view = new GlossaryView();

        view.ApplyLayout(390);

        Assert.True(view.IsCompactLayout);
        var inner = view.FindControl<Grid>("GlossaryInner")!;
        Assert.True(double.IsNaN(inner.Width));
        Assert.Equal(HorizontalAlignment.Stretch, inner.HorizontalAlignment);
        Assert.Contains("compact", view.FindControl<TextBox>("SearchBox")!.Classes);
        Assert.Contains("compact", view.FindControl<Border>("TermsCard")!.Classes);
        Assert.Contains("compact", view.FindControl<Border>("GlossaryBody")!.Classes);
    }

    [Theory]
    [InlineData(600)]
    [InlineData(759)]
    public void На_Ширине_До_760_Раскладка_Телефонная(double width)
    {
        var view = new GlossaryView();

        view.ApplyLayout(width);

        Assert.True(view.IsCompactLayout);
        var inner = view.FindControl<Grid>("GlossaryInner")!;
        Assert.True(double.IsNaN(inner.Width));
        Assert.Equal(HorizontalAlignment.Stretch, inner.HorizontalAlignment);
        Assert.Equal(720, inner.MaxWidth);
        Assert.Contains("compact", view.FindControl<Border>("GlossaryBody")!.Classes);
        Assert.Contains("compact", view.FindControl<TextBox>("SearchBox")!.Classes);
        Assert.Contains("compact", view.FindControl<Border>("TermsCard")!.Classes);
    }

    [Theory]
    [InlineData(760, 692)]
    [InlineData(787, 719)]
    [InlineData(788, 720)]
    public void На_Промежуточной_Ширине_Колонка_Помещается(double width, double expectedWidth)
    {
        var view = new GlossaryView();

        view.ApplyLayout(width);

        Assert.False(view.IsCompactLayout);
        var inner = view.FindControl<Grid>("GlossaryInner")!;
        Assert.Equal(expectedWidth, inner.Width);
        Assert.True(inner.Width <= width - 68, $"колонка {inner.Width} не помещается в {width} с полями 34");
        Assert.Equal(720, inner.MaxWidth);
        Assert.Equal(HorizontalAlignment.Center, inner.HorizontalAlignment);
        Assert.DoesNotContain("compact", view.FindControl<Border>("GlossaryBody")!.Classes);
    }

    [Fact]
    public void На_Столе_Колонка_Словаря_Не_Шире_720()
    {
        var view = new GlossaryView();

        view.ApplyLayout(920);

        Assert.False(view.IsCompactLayout);
        var inner = view.FindControl<Grid>("GlossaryInner")!;
        Assert.Equal(720, inner.MaxWidth);
        Assert.Equal(720, inner.Width);
        Assert.Equal(HorizontalAlignment.Center, inner.HorizontalAlignment);
    }

    [Fact]
    public void Пустой_Поиск_Показывает_Надпись_Ничего_Не_Найдено()
    {
        var view = new GlossaryView();
        var box = view.FindControl<TextBox>("SearchBox")!;

        box.Text = "нет такого термина";

        Assert.True(view.ViewModel.IsEmptyResult);
        Assert.True(view.FindControl<TextBlock>("EmptyResultText")!.IsVisible);
    }

    private static (ShellView View, ShellViewModel Shell) CreateShell()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var shell = ShellViewModel.Create(settings, new Random(TestViewModel.Seed), new UpdateViewModel(null));
        var view = new ShellView(shell);
        view.SaveTheme = _ => Result.Ok();

        return (view, shell);
    }

    private static void Place(ShellView view, double width, double height)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}

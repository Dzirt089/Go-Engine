using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Тесты словаря терминов Го из обучения.</summary>
/// <remarks>
/// Обучение ведётся по-русски: объяснение термина обязано быть русским, а оригинальное название
/// (японское или китайское) стоит рядом как справка (замечание пользователя 2026-10-07).
/// </remarks>
public sealed class GlossaryViewModelTests
{
    [Fact]
    public void Словарь_Не_Пуст()
    {
        var model = new GlossaryViewModel();

        Assert.True(model.Count >= 10, $"терминов в словаре: {model.Count}");
    }

    [Fact]
    public void У_Каждого_Термина_Есть_Название_И_Объяснение()
    {
        var model = new GlossaryViewModel();

        Assert.All(
            model.Terms,
            term => Assert.False(
                string.IsNullOrWhiteSpace(term.Name) || string.IsNullOrWhiteSpace(term.Text),
                $"термин «{term.Name}» без названия или объяснения"));
    }

    [Fact]
    public void Объяснения_На_Русском()
    {
        var model = new GlossaryViewModel();

        Assert.All(
            model.Terms,
            term => Assert.True(
                term.Text.Any(ch => ch >= 'А' && ch <= 'я'),
                $"термин «{term.Name}»: объяснение без кириллицы"));
    }

    [Fact]
    public void Термины_Уроков_Ссылаются_На_Уроки_Чипами()
    {
        var model = new GlossaryViewModel();

        Assert.Contains(model.Terms, term => term.LessonChips.Count > 0);
        Assert.All(
            model.Terms.SelectMany(term => term.LessonChips),
            chip => Assert.Matches(@"^Урок \d+$", chip));
    }

    [Fact]
    public void Ссылка_Называет_Урок_Номером()
    {
        var model = new GlossaryViewModel();
        var atari = model.Terms.First(term => term.Name == "Атари");
        var eye = model.Terms.First(term => term.Name == "Глаз");

        Assert.Equal(["Урок 1", "Урок 3"], atari.LessonChips);
        Assert.Equal("Урок 1 · Урок 3", atari.LessonChip);
        Assert.Equal(["Урок 2"], eye.LessonChips);
        Assert.Equal("Урок 2", eye.LessonChip);
    }

    [Fact]
    public void Строка_Словаря_В_Текст_Отдаёт_Название()
    {
        var model = new GlossaryViewModel();

        Assert.All(model.Terms, term => Assert.Equal(term.Name, term.ToString()));
    }

    [Fact]
    public void У_Строки_Словаря_Нет_Старой_Строки_Уроков()
    {
        Assert.Null(typeof(GlossaryLine).GetProperty("Lessons"));
    }

    [Fact]
    public void Термины_Словаря_Идут_По_Алфавиту()
    {
        var model = new GlossaryViewModel();
        var names = model.Terms.Select(term => term.Name).ToArray();

        Assert.Equal(names.OrderBy(name => name, StringComparer.CurrentCulture), names);
    }
}

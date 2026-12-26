using System.IO;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using GoEngine.AI;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты вида «Настройки»: только «Звук ходов», «Материал доски» и кнопки выхода.</summary>
/// <remarks>
/// <para>
/// Поля настройки ИИ (доска, уровень, цвет, коми, система подсчёта) живут на экране настройки ИИ,
/// выбор оформления — только в общем меню. В настройках партии остались звук и материал доски:
/// вторые экземпляры тех же настроек сбивали игрока и расходились с моделью.
/// </para>
/// <para>
/// Проверки идут по разметке и логическому дереву: окно в этой среде не открывается
/// (<c>AGENTS.md</c>, п. 14).
/// </para>
/// </remarks>
public sealed class SettingsViewTests : IDisposable
{
    /// <summary>Значение общего переключателя звука на входе теста.</summary>
    /// <remarks>
    /// Вид меняет статический <see cref="StoneSoundPlayer.SoundEnabled"/> сразу при щелчке
    /// и при <c>Initialize</c>; без восстановления это гасит звук в соседних тестах
    /// <c>StoneSoundTests</c> («плавающее» падение из-за общего статического состояния).
    /// </remarks>
    private readonly bool _soundWasEnabled = StoneSoundPlayer.SoundEnabled;

    /// <summary>Возвращает общий переключатель звука в состояние на входе теста.</summary>
    public void Dispose() => StoneSoundPlayer.SoundEnabled = _soundWasEnabled;

    /// <summary>Заголовки секций настроек: осталась одна секция материала доски.</summary>
    private static readonly string[] SectionHeaders = ["МАТЕРИАЛ ДОСКИ"];

    /// <summary>Кнопки выбора материала доски.</summary>
    private static readonly string[] MaterialButtons =
        ["MaterialAutoButton", "MaterialCedarButton", "MaterialObsidianButton"];

    /// <summary>Подложки сегментированных переключателей.</summary>
    private static readonly string[] SegmentBorders = ["MaterialSegments"];

    /// <summary>Удалённые из настроек партии элементы: тема, поля ИИ, подсчёт и длинные подсказки.</summary>
    private static readonly string[] RemovedControls =
    [
        "ThemeSectionLabel", "ThemeSegments", "ThemeCaption",
        "ThemeSystemButton", "ThemeLightButton", "ThemeDarkButton",
        "GameSectionLabel", "SizeBox", "LevelBox", "ColorBox", "KomiBox",
        "LevelHintText", "ColorHintText", "KomiHintText", "NewGameHintText",
        "ScoringSectionLabel", "ScoringSegments", "ScoringJapaneseButton",
        "ScoringChineseButton", "ScoringHintText"
    ];

    [Fact]
    public void Настройки_Не_Содержат_Вкладок()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Null(view.FindControl<TabControl>("SettingsTabs"));
        Assert.DoesNotContain(view.GetLogicalDescendants().OfType<TabItem>(), _ => true);
    }

    [Fact]
    public void Секция_Называется_Материал_доски()
    {
        var view = new SettingsView(AppSettings.Default);
        var headings = view.GetLogicalDescendants()
            .OfType<TextBlock>()
            .Where(block => block.Classes.Contains("app-section"))
            .Select(block => block.Text)
            .ToArray();

        Assert.Equal(SectionHeaders, headings);
    }

    [Fact]
    public void В_Настройках_Остались_Только_Звук_Материал_И_Кнопки()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.NotNull(view.FindControl<ToggleButton>("SoundBox"));
        Assert.NotNull(view.FindControl<Border>("MaterialSegments"));
        Assert.All(
            MaterialButtons,
            name => Assert.NotNull(view.FindControl<Button>(name)));
        Assert.NotNull(view.FindControl<Button>("CancelButton"));
        Assert.NotNull(view.FindControl<Button>("SaveButton"));
    }

    [Fact]
    public void Удалённых_Полей_Настройки_И_Темы_Нет()
    {
        // Дубли выбора темы, полей ИИ, системы подсчёта и длинных подсказок убраны:
        // один экран — один предмет настройки.
        var view = new SettingsView(AppSettings.Default);

        Assert.All(
            RemovedControls,
            name => Assert.Null(view.FindControl<Control>(name)));
    }

    [Fact]
    public void Группа_Материала_Имеет_Доступное_Имя()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal("Материал доски", AutomationProperties.GetName(view.FindControl<Border>("MaterialSegments")!));
    }

    [Theory]
    [InlineData("MaterialAutoButton", "Материал доски: Как в оформлении")]
    [InlineData("MaterialCedarButton", "Материал доски: Кедр")]
    [InlineData("MaterialObsidianButton", "Материал доски: Обсидиан")]
    public void Кнопка_Сегмента_Имеет_Доступное_Имя_С_Группой(string buttonName, string expectedName)
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(expectedName, AutomationProperties.GetName(view.FindControl<Button>(buttonName)!));
    }

    [Theory]
    [InlineData("MaterialAutoButton", "Как в оформлении")]
    [InlineData("MaterialCedarButton", "Кедр")]
    [InlineData("MaterialObsidianButton", "Обсидиан")]
    public void Кнопка_Материала_Подписана_По_Макету(string buttonName, string expected)
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(expected, view.FindControl<Button>(buttonName)!.Content);
    }

    [Fact]
    public void Сегменты_Материала_Входят_В_Сегментированный_Переключатель()
    {
        var view = new SettingsView(AppSettings.Default);
        var block = view.FindControl<Border>("MaterialSegments")!;

        Assert.All(
            MaterialButtons,
            name =>
            {
                var button = view.FindControl<Button>(name)!;
                Assert.Contains("app-seg-btn", button.Classes);
                Assert.Contains(button, block.GetLogicalDescendants().OfType<Button>());
            });
    }

    [Fact]
    public void Выбор_Обсидиана_В_Сегменте_Материала_Попадает_В_Выбранные_Настройки()
    {
        var view = new SettingsView(AppSettings.Default);

        Click(view.FindControl<Button>("MaterialObsidianButton")!);

        Assert.Equal(BoardMaterial.Obsidian, view.Selected.ToBoardMaterial());
    }

    [Fact]
    public void Collect_Сохраняет_Выбранный_Материал()
    {
        var view = new SettingsView(AppSettings.Default);

        Click(view.FindControl<Button>("MaterialCedarButton")!);

        Assert.Equal(BoardMaterial.Cedar, view.Collect().ToBoardMaterial());
    }

    [Fact]
    public void Collect_Сохраняет_Остальные_Настройки_Партии()
    {
        // Вид настроек партии не редактирует поля ИИ и не должен затирать выбор экрана настройки:
        // доска, уровень, цвет, коми и система подсчёта остаются как были.
        var current = AppSettings.From(
            BoardSize.Size13,
            DifficultyLevel.Kyu20,
            StoneColor.White,
            Komi.For13x13,
            ScoringRule.Chinese,
            soundEnabled: true,
            material: BoardMaterial.Cedar);
        var view = new SettingsView(current);

        Click(view.FindControl<Button>("MaterialObsidianButton")!);
        view.FindControl<ToggleButton>("SoundBox")!.IsChecked = false;
        var chosen = view.Collect();

        Assert.Equal(current with
        {
            SoundEnabled = false,
            BoardMaterial = BoardMaterial.Obsidian.Name
        }, chosen);
    }

    [Fact]
    public void Согласие_Отдаёт_Выбранный_Материал()
    {
        var view = new SettingsView(AppSettings.Default);
        BoardMaterial? reported = null;
        Click(view.FindControl<Button>("MaterialObsidianButton")!);
        view.Accepted += (_, _) => reported = view.Selected.ToBoardMaterial();

        view.Accept();

        Assert.Equal(BoardMaterial.Obsidian, reported);
    }

    [Fact]
    public void Настройки_С_Материалом_Показывают_Выбранный_Вариант()
    {
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu20,
            StoneColor.Black,
            Komi.For9x9,
            material: BoardMaterial.Obsidian);

        var view = new SettingsView(settings);

        Assert.Contains("selected", view.FindControl<Button>("MaterialObsidianButton")!.Classes);
        Assert.DoesNotContain("selected", view.FindControl<Button>("MaterialAutoButton")!.Classes);
    }

    [Fact]
    public void SoundBox_ЭтоПереключатель_Пилюля()
    {
        var view = new SettingsView(AppSettings.Default);
        var sound = view.FindControl<ToggleButton>("SoundBox");

        Assert.NotNull(sound);
        Assert.Contains("app-switch", sound!.Classes);
    }

    [Fact]
    public void SoundBox_Не_Ниже_Цели_Нажатия_48()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.True(view.FindControl<ToggleButton>("SoundBox")!.MinHeight >= 48);
    }

    [Fact]
    public void SoundBox_Имеет_Доступное_Имя()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal("Звук ходов", AutomationProperties.GetName(view.FindControl<Control>("SoundBox")!));
    }

    [Fact]
    public void SoundBox_Показывает_Сохранённый_Выбор()
    {
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu20,
            StoneColor.Black,
            Komi.For9x9,
            soundEnabled: false);

        var view = new SettingsView(settings);

        Assert.False(view.FindControl<ToggleButton>("SoundBox")!.IsChecked);
    }

    [Fact]
    public void Collect_Учитывает_Выключенный_Звук()
    {
        var view = new SettingsView(AppSettings.Default);

        view.FindControl<ToggleButton>("SoundBox")!.IsChecked = false;

        Assert.False(view.Collect().SoundEnabled);
    }

    [Fact]
    public void Переключатель_Звука_Действует_Сразу()
    {
        // Звук — выбор игрока, а не свойство партии: щелчок обязан выключить звук немедленно,
        // не дожидаясь «Сохранить»; «Отмена» хозяина вида вернёт его по снимку.
        var view = new SettingsView(AppSettings.Default);

        view.FindControl<ToggleButton>("SoundBox")!.IsChecked = false;

        Assert.False(StoneSoundPlayer.SoundEnabled);
        Assert.False(view.Selected.SoundEnabled);
    }

    [Fact]
    public void Initialize_Показывает_Сохранённые_Значения()
    {
        var view = new SettingsView(AppSettings.Default);
        var saved = AppSettings.From(
            BoardSize.Size13,
            DifficultyLevel.Kyu20,
            StoneColor.Black,
            Komi.For13x13,
            soundEnabled: false,
            material: BoardMaterial.Obsidian);

        view.Initialize(saved);

        Assert.False(view.FindControl<ToggleButton>("SoundBox")!.IsChecked);
        Assert.Contains("selected", view.FindControl<Button>("MaterialObsidianButton")!.Classes);
    }

    [Fact]
    public void В_Настройках_Нет_Раздела_О_Программе()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.DoesNotContain(
            view.GetLogicalDescendants().OfType<TextBlock>(),
            block => string.Equals(block.Text, "О программе", StringComparison.Ordinal));
    }

    [Fact]
    public void В_Настройках_Нет_Кнопки_Начать_Партию()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.DoesNotContain(
            view.GetLogicalDescendants().OfType<Button>(),
            button => string.Equals(button.Content as string, "Начать партию", StringComparison.Ordinal));
    }

    [Fact]
    public void Collect_Возвращает_Выбранные_Настройки()
    {
        var current = AppSettings.From(BoardSize.Size13, DifficultyLevel.Kyu20, StoneColor.White, Komi.For13x13);
        var view = new SettingsView(current);

        Assert.Equal(current, view.Collect());
    }

    [Fact]
    public void Внизу_Экрана_Есть_Кнопка_Сохранить()
    {
        // Регрессия 2026-10-03: у экрана настроек не было ни сохранения, ни отмены.
        var view = new SettingsView(AppSettings.Default);
        var save = view.FindControl<Button>("SaveButton")!;

        Assert.Equal("Сохранить", save.Content);
        Assert.Contains("app-primary", save.Classes);
    }

    [Fact]
    public void Внизу_Экрана_Есть_Кнопка_Отмена()
    {
        var view = new SettingsView(AppSettings.Default);
        var cancel = view.FindControl<Button>("CancelButton")!;

        Assert.Equal("Отмена", cancel.Content);
        Assert.Contains("app-ghost", cancel.Classes);
    }

    [Fact]
    public void Кнопка_Сохранить_Сообщает_О_Согласии()
    {
        var view = new SettingsView(AppSettings.Default);
        var accepted = false;
        view.Accepted += (_, _) => accepted = true;

        Click(view.FindControl<Button>("SaveButton")!);

        Assert.True(accepted);
    }

    [Fact]
    public void Кнопка_Отмена_Сообщает_Об_Отказе()
    {
        var view = new SettingsView(AppSettings.Default);
        var cancelled = false;
        view.Cancelled += (_, _) => cancelled = true;

        Click(view.FindControl<Button>("CancelButton")!);

        Assert.True(cancelled);
    }

    [Fact]
    public void Accept_Сообщает_О_Согласии()
    {
        var view = new SettingsView(AppSettings.Default);
        var accepted = false;
        view.Accepted += (_, _) => accepted = true;

        view.Accept();

        Assert.True(accepted);
    }

    [Fact]
    public void Cancel_Сообщает_Об_Отказе()
    {
        var view = new SettingsView(AppSettings.Default);
        var cancelled = false;
        view.Cancelled += (_, _) => cancelled = true;

        view.Cancel();

        Assert.True(cancelled);
    }

    [Fact]
    public void На_Телефоне_Сегменты_Получают_Класс_Compact()
    {
        var view = new SettingsView(AppSettings.Default);

        view.ApplyLayout(360);

        Assert.All(
            SegmentBorders,
            name => Assert.Contains("compact", view.FindControl<Border>(name)!.Classes));
    }

    [Fact]
    public void На_Телефоне_Кнопки_Сегментов_Получают_Класс_Compact()
    {
        var view = new SettingsView(AppSettings.Default);

        view.ApplyLayout(360);

        Assert.All(
            MaterialButtons,
            name => Assert.Contains("compact", view.FindControl<Button>(name)!.Classes));
    }

    [Fact]
    public void На_Широком_Экране_Класс_Compact_Снимается()
    {
        var view = new SettingsView(AppSettings.Default);
        view.ApplyLayout(360);

        view.ApplyLayout(800);

        Assert.All(
            SegmentBorders,
            name => Assert.DoesNotContain("compact", view.FindControl<Border>(name)!.Classes));
        Assert.All(
            MaterialButtons,
            name => Assert.DoesNotContain("compact", view.FindControl<Button>(name)!.Classes));
    }

    [Fact]
    public void Кнопки_Низа_Экрана_Явно_Растянуты_И_Центрированы()
    {
        var directory = Path.GetDirectoryName(typeof(SettingsViewTests).Assembly.Location)!;
        var markup = File.ReadAllText(Path.Combine(directory, "Views", "SettingsView.axaml"));

        foreach (var name in new[] { "CancelButton", "SaveButton" })
        {
            var match = Regex.Match(
                markup,
                "<Button\\s+x:Name=\"" + Regex.Escape(name) + "\"[^>]*>",
                RegexOptions.Singleline,
                TimeSpan.FromSeconds(2));
            Assert.True(match.Success, $"в SettingsView.axaml нет кнопки {name}");
            Assert.Contains("HorizontalAlignment=\"Stretch\"", match.Value, StringComparison.Ordinal);
            Assert.Contains("HorizontalContentAlignment=\"Center\"", match.Value, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void На_Телефоне_Кнопки_Низ_Экрана_Делят_Ширину()
    {
        // Макет .modal-foot .btn { flex: 1 }: на телефоне «Отмена» и «Сохранить» равной ширины.
        var view = new SettingsView(AppSettings.Default);

        view.ApplyLayout(360);

        Assert.True(view.FindControl<Grid>("FooterButtons")!.ColumnDefinitions.All(column => column.Width.IsStar));
    }

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}

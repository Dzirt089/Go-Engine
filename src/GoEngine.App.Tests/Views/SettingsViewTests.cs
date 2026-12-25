using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using GoEngine.AI;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты вида «Настройки»: секции макета, сегменты и проводка темы.</summary>
/// <remarks>
/// <para>
/// Жалоба пользователя 2026-10-03: настройки были одним длинным списком, а кнопка «Начать партию»
/// внутри них означала «применить и начать». Значения применяются при закрытии экрана: начинает
/// партию тот, кто экран открыл.
/// </para>
/// <para>
/// Макет `design/game-redesign-prototype.html` (модальное окно `settings`) заменил вкладки
/// секциями «Оформление», «Партия» и «Материал доски» с сегментированными переключателями.
/// Проверки идут по разметке: окно в этой среде не открывается (<c>AGENTS.md</c>, п. 14).
/// </para>
/// </remarks>
public sealed class SettingsViewTests : IDisposable
{
    /// <summary>Значение общего переключателя звука на входе теста.</summary>
    /// <remarks>
    /// Вид меняет статический <see cref="StoneSoundPlayer.SoundEnabled"/> сразу при щелчке и при
    /// <c>Initialize</c> с выключенным звуком; без восстановления это гасит звук в соседних
    /// тестах <c>StoneSoundTests</c> («плавающее» падение из-за общего статического состояния).
    /// </remarks>
    private readonly bool _soundWasEnabled = StoneSoundPlayer.SoundEnabled;

    /// <summary>Возвращает общий переключатель звука в состояние на входе теста.</summary>
    public void Dispose() => StoneSoundPlayer.SoundEnabled = _soundWasEnabled;

    /// <summary>Заголовки секций настроек в порядке показа: по макету прописными.</summary>
    private static readonly string[] SectionHeaders =
        ["ОФОРМЛЕНИЕ", "ПАРТИЯ", "СИСТЕМА ПОДСЧЁТА", "МАТЕРИАЛ ДОСКИ"];

    /// <summary>Поля секции «Партия»: чем играем, как звучит ход и когда что вступает в силу.</summary>
    private static readonly string[] GameControls =
        ["SizeBox", "LevelBox", "ColorBox", "KomiBox", "SoundBox", "NewGameHintText"];

    /// <summary>Кнопки выбора темы.</summary>
    private static readonly string[] ThemeButtons = ["ThemeSystemButton", "ThemeLightButton", "ThemeDarkButton"];

    /// <summary>Кнопки выбора системы подсчёта.</summary>
    private static readonly string[] ScoringButtons = ["ScoringJapaneseButton", "ScoringChineseButton"];

    /// <summary>Кнопки выбора материала доски.</summary>
    private static readonly string[] MaterialButtons =
        ["MaterialAutoButton", "MaterialCedarButton", "MaterialObsidianButton"];

    /// <summary>Подложки сегментированных переключателей.</summary>
    private static readonly string[] SegmentBorders = ["ThemeSegments", "ScoringSegments", "MaterialSegments"];

    /// <summary>Все кнопки сегментов: на телефоне им нужен класс compact.</summary>
    private static readonly string[] AllSegmentButtons =
        [.. ThemeButtons, .. ScoringButtons, .. MaterialButtons];

    [Fact]
    public void Настройки_Не_Содержат_Вкладок()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Null(view.FindControl<TabControl>("SettingsTabs"));
        Assert.DoesNotContain(view.GetLogicalDescendants().OfType<TabItem>(), _ => true);
    }

    [Fact]
    public void Секции_Называются_Оформление_Партия_Материал_доски()
    {
        var view = new SettingsView(AppSettings.Default);
        var headings = view.GetLogicalDescendants()
            .OfType<TextBlock>()
            .Where(block => block.Classes.Contains("app-section"))
            .Select(block => block.Text)
            .ToArray();

        Assert.Equal(SectionHeaders, headings);
    }

    [Theory]
    [InlineData("ThemeSegments", "Оформление")]
    [InlineData("ScoringSegments", "Система подсчёта")]
    [InlineData("MaterialSegments", "Материал доски")]
    public void Группа_Сегментов_Имеет_Доступное_Имя(string groupName, string expectedName)
    {
        // В макете у групп есть aria-label: диктор должен называть, что именно выбирается.
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(expectedName, AutomationProperties.GetName(view.FindControl<Border>(groupName)!));
    }

    [Theory]
    [InlineData("ThemeSystemButton", "Оформление: Авто")]
    [InlineData("ThemeLightButton", "Оформление: Тёплый кедр")]
    [InlineData("ThemeDarkButton", "Оформление: Обсидиан")]
    [InlineData("ScoringJapaneseButton", "Система подсчёта: Японская")]
    [InlineData("ScoringChineseButton", "Система подсчёта: Китайская")]
    [InlineData("MaterialAutoButton", "Материал доски: Как в оформлении")]
    [InlineData("MaterialCedarButton", "Материал доски: Кедр")]
    [InlineData("MaterialObsidianButton", "Материал доски: Обсидиан")]
    public void Кнопка_Сегмента_Имеет_Доступное_Имя_С_Группой(string buttonName, string expectedName)
    {
        // Имя сегмента называет и группу: иначе «Кедр» или «Японская» звучат без контекста.
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(expectedName, AutomationProperties.GetName(view.FindControl<Button>(buttonName)!));
    }

    [Fact]
    public void В_Секции_Партия_Есть_Поля_Доски_Уровня_Цвета_Коми_И_Звука()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.All(
            GameControls,
            name => Assert.NotNull(view.FindControl<Control>(name)));
    }

    [Theory]
    [InlineData("ThemeSystemButton", "Авто")]
    [InlineData("ThemeLightButton", "Тёплый кедр")]
    [InlineData("ThemeDarkButton", "Обсидиан")]
    public void Кнопка_Темы_Подписана_По_Макету(string buttonName, string expected)
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(expected, view.FindControl<Button>(buttonName)!.Content);
    }

    [Fact]
    public void Все_Кнопки_Темы_Входят_В_Сегментированный_Переключатель()
    {
        var view = new SettingsView(AppSettings.Default);
        var block = view.FindControl<Border>("ThemeSegments")!;

        Assert.All(
            ThemeButtons,
            name =>
            {
                var button = view.FindControl<Button>(name)!;
                Assert.Contains("app-seg-btn", button.Classes);
                Assert.Contains(button, block.GetLogicalDescendants().OfType<Button>());
            });
    }

    [Fact]
    public void Тема_По_Умолчанию_Системная()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(ThemeChoice.System, view.ThemeChoice);
        Assert.Contains("selected", view.FindControl<Button>("ThemeSystemButton")!.Classes);
    }

    [Theory]
    [InlineData("ThemeSystemButton", "System")]
    [InlineData("ThemeLightButton", "Light")]
    [InlineData("ThemeDarkButton", "Dark")]
    public void Клик_По_Кнопке_Темы_Сообщает_Выбор(string buttonName, string expectedName)
    {
        // Намеренно проверяется и повторный клик по выбранной теме: событие обязано быть
        // на каждый клик, а оболочка сама решает, менять ли оформление.
        var view = new SettingsView(AppSettings.Default);
        ThemeChoice? reported = null;
        view.ThemeChanged += (_, theme) => reported = theme;

        Click(view.FindControl<Button>(buttonName)!);

        Assert.Equal(ThemeChoice.FromName<ThemeChoice>(expectedName), reported);
    }

    [Fact]
    public void Клик_По_Кнопке_Темы_Меняет_Выбранный_Сегмент()
    {
        var view = new SettingsView(AppSettings.Default);

        Click(view.FindControl<Button>("ThemeDarkButton")!);

        Assert.Equal(ThemeChoice.Dark, view.ThemeChoice);
        Assert.Contains("selected", view.FindControl<Button>("ThemeDarkButton")!.Classes);
        Assert.DoesNotContain("selected", view.FindControl<Button>("ThemeSystemButton")!.Classes);
    }

    [Fact]
    public void Подпись_Темы_Объясняет_Авто()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(
            "Авто: светлая тема — кедр, тёмная — обсидиан",
            view.FindControl<TextBlock>("ThemeCaption")!.Text);
    }

    [Fact]
    public void Инициализация_С_Темой_Показывает_Выбранный_Сегмент()
    {
        var view = new SettingsView(AppSettings.Default);

        view.Initialize(AppSettings.Default, theme: ThemeChoice.Dark);

        Assert.Equal(ThemeChoice.Dark, view.ThemeChoice);
        Assert.Contains("selected", view.FindControl<Button>("ThemeDarkButton")!.Classes);
    }

    [Fact]
    public void Подписка_Применяет_Смену_Темы_К_Оболочке()
    {
        var view = new SettingsView(AppSettings.Default);
        var shell = ShellViewModel.Create(
            AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9),
            new Random(TestViewModel.Seed),
            new UpdateViewModel(null));
        SettingsView.ApplyThemeOnChange(view, shell);

        Click(view.FindControl<Button>("ThemeDarkButton")!);

        Assert.True(shell.IsDarkTheme);
    }

    [Theory]
    [InlineData("ScoringJapaneseButton", "Японская")]
    [InlineData("ScoringChineseButton", "Китайская")]
    public void Кнопка_Подсчёта_Подписана_По_Макету(string buttonName, string expected)
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(expected, view.FindControl<Button>(buttonName)!.Content);
    }

    [Fact]
    public void Сегменты_Подсчёта_Входят_В_Сегментированный_Переключатель()
    {
        var view = new SettingsView(AppSettings.Default);
        var block = view.FindControl<Border>("ScoringSegments")!;

        Assert.All(
            ScoringButtons,
            name =>
            {
                var button = view.FindControl<Button>(name)!;
                Assert.Contains("app-seg-btn", button.Classes);
                Assert.Contains(button, block.GetLogicalDescendants().OfType<Button>());
            });
    }

    [Theory]
    [InlineData("ScoringJapaneseButton", "Japanese")]
    [InlineData("ScoringChineseButton", "Chinese")]
    public void Клик_По_Сегменту_Подсчёта_Меняет_Правило(string buttonName, string expectedName)
    {
        var view = new SettingsView(AppSettings.Default);

        Click(view.FindControl<Button>(buttonName)!);

        Assert.Equal(ScoringRule.FromName<ScoringRule>(expectedName), view.SelectedScoringRule);
    }

    [Theory]
    [InlineData("ScoringJapaneseButton", "Japanese", "Chinese")]
    [InlineData("ScoringChineseButton", "Chinese", "Japanese")]
    public void Сегмент_Подсчёта_Сообщает_О_Смене_Правила(
        string buttonName,
        string expectedName,
        string initialName)
    {
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu20,
            StoneColor.Black,
            Komi.For9x9,
            ScoringRule.FromName<ScoringRule>(initialName));
        var view = new SettingsView(settings);
        ScoringRule? reported = null;
        view.ScoringRuleChanged += (_, rule) => reported = rule;

        Click(view.FindControl<Button>(buttonName)!);

        Assert.Equal(ScoringRule.FromName<ScoringRule>(expectedName), reported);
    }

    [Fact]
    public void Повторный_Клик_По_Выбранному_Сегменту_Подсчёта_Не_Сообщает_О_Смене()
    {
        // Старый список в этом случае молчал; сегмент уже выбран, и событие не должно
        // дёргать хозяина вида лишний раз.
        var view = new SettingsView(AppSettings.Default);
        var changes = 0;
        view.ScoringRuleChanged += (_, _) => changes++;

        Click(view.FindControl<Button>("ScoringJapaneseButton")!);

        Assert.Equal(0, changes);
    }

    [Fact]
    public void Подсказка_Подсчёта_Меняется_Вместе_С_Сегментом()
    {
        var view = new SettingsView(AppSettings.Default);
        var hint = view.FindControl<TextBlock>("ScoringHintText")!;

        Click(view.FindControl<Button>("ScoringChineseButton")!);

        Assert.Equal(ScoringRule.Chinese.Descriptions, hint.Text);
    }

    [Fact]
    public void Настройки_С_Китайской_Системой_Показывают_Её_Сегмент()
    {
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu20,
            StoneColor.Black,
            Komi.For9x9,
            ScoringRule.Chinese);

        var view = new SettingsView(settings);

        Assert.Equal(ScoringRule.Chinese, view.SelectedScoringRule);
        Assert.Contains("selected", view.FindControl<Button>("ScoringChineseButton")!.Classes);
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
    public void Подсказка_Коми_Объясняет_Компенсацию_Белым()
    {
        // Находка QA L3: «коми 5.5» — первая цифра, которую видит новичок, и она необъяснима.
        var view = new SettingsView(AppSettings.Default);
        var hint = view.FindControl<TextBlock>("KomiHintText")!.Text ?? string.Empty;

        Assert.Contains("компенсация", hint, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("первыми", hint, StringComparison.Ordinal);
    }

    [Fact]
    public void Подсказка_Уровня_Объясняет_Кю_И_Дан()
    {
        // Находка QA L8: «30 кю … 5 дан · нейросеть» — ранги и техножаргон без объяснения.
        // С T-088 подсказка говорит о калибровке под доску и нейросеть (D-163).
        var view = new SettingsView(AppSettings.Default);
        var hint = view.FindControl<TextBlock>("LevelHintText")!.Text ?? string.Empty;

        Assert.Contains("30 кю", hint, StringComparison.Ordinal);
        Assert.Contains("дан", hint, StringComparison.Ordinal);
        Assert.Contains("сильнее", hint, StringComparison.Ordinal);
        Assert.Contains("Нейросеть", hint, StringComparison.Ordinal);
    }

    [Fact]
    public void Подсказка_Уровня_Говорит_О_Калибровке_Под_Доску_И_Нейросеть()
    {
        // Сила рангов откалибрована под доску и модель только с загруженной нейросетью (T-088,
        // D-163): без неё — перебор и номинальные ранги, и строка не должна обещать калибровку всегда.
        var view = new SettingsView(AppSettings.Default);
        var hint = view.FindControl<TextBlock>("LevelHintText")!.Text;

        Assert.Equal(
            "Кю и дан — сила соперника: с загруженной нейросетью ранги откалиброваны под выбранную доску, без неё — перебор и номинальные ранги. 30 кю — самый слабый, 1 кю сильнее 10 кю, дан сильнее любого кю. «Нейросеть» — соперник оценивает позицию обученной сетью, «перебор» — считает варианты ходы за ходом.",
            hint);
    }

    [Fact]
    public void Подсказка_Уровня_В_Подсказке_Мыши_Говорит_О_Калибровке()
    {
        // Та же честность в ToolTip: короткая формулировка тоже называет условие калибровки (T-088).
        var view = new SettingsView(AppSettings.Default);
        var tip = ToolTip.GetTip(view.FindControl<ComboBox>("LevelBox")!) as string;

        Assert.Equal(
            "Кю и дан — сила соперника: с загруженной нейросетью ранги откалиброваны под выбранную доску, без неё — перебор и номинальные ранги. Меньше кю — сильнее, 30 кю — самый слабый; 1 кю сильнее 10 кю, дан сильнее любого кю.",
            tip);
    }

    [Fact]
    public void Подсказка_Цвета_Говорит_Кем_Играет_Игрок()
    {
        // Находка QA L2: из панели не понять, каким цветом играет игрок.
        var view = new SettingsView(AppSettings.Default);
        var hint = view.FindControl<TextBlock>("ColorHintText")!.Text ?? string.Empty;

        Assert.Contains("Вы играете", hint, StringComparison.Ordinal);
        Assert.Contains("чёрные", hint, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("SizeBox", "Размер доски")]
    [InlineData("LevelBox", "Уровень AI")]
    [InlineData("ColorBox", "Мой цвет")]
    [InlineData("KomiBox", "Коми")]
    [InlineData("SoundBox", "Звук ходов")]
    public void Поле_Настроек_Имеет_Доступное_Имя(string controlName, string expectedName)
    {
        // G1#5: без доступного имени диктор называет только роль поля, а не «Размер доски»
        // или «Коми».
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(expectedName, AutomationProperties.GetName(view.FindControl<Control>(controlName)!));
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
    public void Пояснение_Подсчёта_Заполнено_Для_Обеих_Систем()
    {
        var view = new SettingsView(AppSettings.Default);
        var hint = view.FindControl<TextBlock>("ScoringHintText")!;

        Assert.False(string.IsNullOrWhiteSpace(hint.Text));
        Click(view.FindControl<Button>("ScoringChineseButton")!);
        Assert.False(string.IsNullOrWhiteSpace(hint.Text));
    }

    [Fact]
    public void Collect_Возвращает_Выбранные_Настройки()
    {
        var current = AppSettings.From(BoardSize.Size13, DifficultyLevel.Kyu20, StoneColor.White, Komi.For13x13);
        var view = new SettingsView(current);

        Assert.Equal(current, view.Collect());
    }

    [Fact]
    public void Без_Каталога_Моделей_Настройки_Откатывают_Уровень_Дан()
    {
        // A10: запасной предикат вида согласован с MainViewModel.HasModelFor — наличие модели
        // требуют оценщик, размер и каталог; без каталога уровни Дан недоступны.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.Black, Komi.For9x9);
        var previousEvaluator = global::GoEngine.App.App.Evaluator;
        var previousModelSizes = global::GoEngine.App.App.ModelSizes;
        var previousModelsDirectory = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.Evaluator = new FakeEvaluator();
        global::GoEngine.App.App.ModelSizes = new HashSet<int> { 9 };
        global::GoEngine.App.App.ModelsDirectory = null;

        try
        {
            var view = new SettingsView(settings);

            Assert.Equal(DifficultyLevel.Kyu10, view.Collect().ToDifficultyLevel());
        }
        finally
        {
            global::GoEngine.App.App.Evaluator = previousEvaluator;
            global::GoEngine.App.App.ModelSizes = previousModelSizes;
            global::GoEngine.App.App.ModelsDirectory = previousModelsDirectory;
        }
    }

    [Fact]
    public void Смена_Системы_Подсчёта_Сообщается_Сразу()
    {
        // Правило подсчёта — не свойство партии: оно действует немедленно, поэтому о смене
        // узнаёт хозяин вида, а не только файл настроек (жалоба пользователя 2026-10-03).
        var view = new SettingsView(AppSettings.Default);
        var changes = 0;
        view.ScoringRuleChanged += (_, _) => changes++;

        Click(view.FindControl<Button>("ScoringChineseButton")!);

        Assert.Equal(1, changes);
    }

    [Fact]
    public void Смена_Системы_Подсчёта_Попадает_В_Выбранные_Настройки()
    {
        var view = new SettingsView(AppSettings.Default);

        Click(view.FindControl<Button>("ScoringChineseButton")!);

        Assert.Equal(ScoringRule.Chinese, view.Selected.ToScoringRule());
    }

    [Fact]
    public void Секция_Партия_Подсказывает_Когда_Настройки_Вступают_В_Силу()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Contains(
            "Сохранить",
            view.FindControl<TextBlock>("NewGameHintText")!.Text ?? string.Empty,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Подсказка_Отмены_Называет_Тему_Подсчёт_И_Звук()
    {
        // Подсказка обязана говорить правду: оформление, правило подсчёта и звук действуют
        // сразу, а «Отмена» возвращает их к прежним значениям.
        var view = new SettingsView(AppSettings.Default);
        var text = view.FindControl<TextBlock>("NewGameHintText")!.Text ?? string.Empty;

        Assert.Contains("Система подсчёта, звук и оформление действуют сразу", text, StringComparison.Ordinal);
        Assert.Contains("возвращает их к прежним значениям", text, StringComparison.Ordinal);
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
    public void Подписка_Применяет_Смену_Системы_К_Партии()
    {
        // Общий шов обоих хозяев настроек: и вид партии на телефоне, и настольное окно применяют
        // выбранное правило через него (H1). Само окно в тестах не построить — оконной платформы
        // нет, — поэтому проверяется тот же шов на виде настроек.
        var view = new SettingsView(AppSettings.Default);
        var game = new MainViewModel(
            AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9),
            new Random(TestViewModel.Seed));
        SettingsView.ApplyScoringRuleOnChange(view, game);

        Click(view.FindControl<Button>("ScoringChineseButton")!);

        Assert.Equal(ScoringRule.Chinese, game.ScoringRule);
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
            AllSegmentButtons,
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
            AllSegmentButtons,
            name => Assert.DoesNotContain("compact", view.FindControl<Button>(name)!.Classes));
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

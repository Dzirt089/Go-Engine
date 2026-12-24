using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты вида «Настройка партии»: два подраздела и никакой кнопки «Начать партию».</summary>
/// <remarks>
/// <para>
/// Жалоба пользователя 2026-10-03: настройки были одним длинным списком, а кнопка «Начать партию»
/// внутри них означала «применить и начать». Значения применяются при закрытии экрана: начинает
/// партию тот, кто экран открыл.
/// </para>
/// <para>
/// Подразделов теперь два — «Партия» и «Подсчёт»: «О программе» — не настройка партии, и сведения
/// о сборке переехали на отдельный экран <see cref="AboutView"/> (замечание пользователя
/// 2026-10-06). Проверки идут по разметке: окно в этой среде не открывается
/// (<c>AGENTS.md</c>, п. 14).
/// </para>
/// </remarks>
public sealed class SettingsViewTests
{
    /// <summary>Заголовки подразделов настроек в порядке показа.</summary>
    private static readonly string[] SectionHeaders = ["Партия", "Подсчёт"];

    /// <summary>Строки пояснений по системам подсчёта: обе системы и разница между ними.</summary>
    private static readonly string[] ScoringTexts = ["JapaneseText", "ChineseText", "DifferenceText"];

    /// <summary>Поля подраздела «Партия»: чем играем, как звучит ход и когда что вступает в силу.</summary>
    private static readonly string[] GameControls =
        ["SizeBox", "LevelBox", "ColorBox", "KomiBox", "SoundBox", "NewGameHintText"];

    /// <summary>Поля подраздела «Подсчёт»: выбор системы и пояснения к обеим.</summary>
    private static readonly string[] ScoringControls =
        ["ScoringBox", "ScoringHintText", "JapaneseText", "ChineseText", "DifferenceText"];

    [Fact]
    public void Настройки_Состоят_Из_Двух_Подразделов()
    {
        // «О программе» в настройках больше нет: сведения о сборке — не настройка партии.
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(2, Tabs(view).Items.Count);
    }

    [Fact]
    public void Подразделы_Называются_Партия_И_Подсчёт()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(
            SectionHeaders,
            Tabs(view).Items.OfType<TabItem>().Select(item => item.Header as string).ToArray());
    }

    [Fact]
    public void Подраздел_Партия_Содержит_Доску_Уровень_Цвет_Коми_И_Звук()
    {
        var view = new SettingsView(AppSettings.Default);

        AssertInTab(view, 0, GameControls);
    }

    [Fact]
    public void Подраздел_Подсчёт_Содержит_Системы_И_Пояснения()
    {
        var view = new SettingsView(AppSettings.Default);

        AssertInTab(view, 1, ScoringControls);
    }

    [Fact]
    public void Нажатие_На_Вкладку_Подсчёт_Показывает_Её_Содержимое()
    {
        // Блокер B2 отчёта QA 2026-10-17: нажатие на «Подсчёт» ничего не меняло, и содержимое
        // подраздела было недоступно вовсе. Проверяется именно нажатие: событие отпускания
        // указателя на заголовке выбирает вкладку, и её содержимое становится выбранным.
        var view = new SettingsView(AppSettings.Default);
        var tabs = Tabs(view);
        var scoring = tabs.Items.OfType<TabItem>().ElementAt(1);
        SelectTab(view, scoring);
        Assert.Equal(1, tabs.SelectedIndex);
        Assert.Same(scoring, tabs.SelectedItem);
        Assert.Contains(
            view.FindControl<ComboBox>("ScoringBox")!,
            scoring.GetLogicalDescendants().OfType<ComboBox>());
    }

    [Fact]
    public void Возврат_С_Подсчёта_На_Вкладку_Партия_Работает()
    {
        var view = new SettingsView(AppSettings.Default);
        var tabs = Tabs(view);
        var game = tabs.Items.OfType<TabItem>().ElementAt(0);
        SelectTab(view, tabs.Items.OfType<TabItem>().ElementAt(1));
        SelectTab(view, game);
        Assert.Equal(0, tabs.SelectedIndex);
        Assert.Same(game, tabs.SelectedItem);
    }

    [Fact]
    public void Заголовки_Вкладок_Не_Ниже_Запаса_На_Смещение_Касаний()
    {
        // Высота 64, а не 48: на Android координаты касаний расходятся с картинкой на высоту
        // статус-бара (D-107), и тап по видимому центру подписи высотой 48 приходился на нижнюю
        // границу вкладки — «Подсчёт» не открывался (блокер B2). Меньшая высота вернёт дефект.
        var view = new SettingsView(AppSettings.Default);

        Assert.All(
            Tabs(view).Items.OfType<TabItem>(),
            tab => Assert.True(tab.MinHeight >= 64, $"{tab.Header}: высота {tab.MinHeight}"));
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
    [InlineData("ScoringBox", "Система подсчёта")]
    public void Поле_Настроек_Имеет_Доступное_Имя(string controlName, string expectedName)
    {
        // G1#5: без доступного имени диктор называет только роль поля, а не «Размер доски»,
        // «Коми» или «Система подсчёта».
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(expectedName, AutomationProperties.GetName(view.FindControl<Control>(controlName)!));
    }

    [Fact]
    public void В_Настройках_Нет_Раздела_О_Программе()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.DoesNotContain(
            Tabs(view).Items.OfType<TabItem>(),
            item => string.Equals(item.Header as string, "О программе", StringComparison.Ordinal));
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
    public void Пояснения_По_Системам_Подсчёта_Заполнены()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal(
            [false, false, false],
            ScoringTexts.Select(name => string.IsNullOrWhiteSpace(view.FindControl<TextBlock>(name)!.Text)));
    }

    [Fact]
    public void Поле_Материала_Есть_В_Подразделе_Партия()
    {
        var view = new SettingsView(AppSettings.Default);

        AssertInTab(view, 0, ["BoardMaterialBox"]);
    }

    [Fact]
    public void Поле_Материала_Имеет_Доступное_Имя()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal("Материал доски", AutomationProperties.GetName(view.FindControl<Control>("BoardMaterialBox")!));
    }

    [Fact]
    public void Поле_Материала_Предлагает_Три_Варианта()
    {
        var view = new SettingsView(AppSettings.Default);
        var box = view.FindControl<ComboBox>("BoardMaterialBox")!;

        Assert.Equal(
            ["Авто (по теме)", "Тёплый кедр", "Обсидиан и нефрит"],
            box.ItemsSource!.Cast<string>().ToArray());
    }

    [Fact]
    public void Выбор_Обсидиана_В_Списке_Материалов_Попадает_В_Выбранные_Настройки()
    {
        var view = new SettingsView(AppSettings.Default);

        view.FindControl<ComboBox>("BoardMaterialBox")!.SelectedIndex = 2;

        Assert.Equal(GoEngine.App.Rendering.BoardMaterial.Obsidian, view.Selected.ToBoardMaterial());
    }

    [Fact]
    public void Согласие_Отдаёт_Выбранный_Материал()
    {
        var view = new SettingsView(AppSettings.Default);
        GoEngine.App.Rendering.BoardMaterial? reported = null;
        view.FindControl<ComboBox>("BoardMaterialBox")!.SelectedIndex = 2;
        view.Accepted += (_, _) => reported = view.Selected.ToBoardMaterial();

        view.Accept();

        Assert.Equal(GoEngine.App.Rendering.BoardMaterial.Obsidian, reported);
    }

    [Fact]
    public void Настройки_С_Материалом_Показывают_Выбранный_Вариант()
    {
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu20,
            StoneColor.Black,
            Komi.For9x9,
            material: GoEngine.App.Rendering.BoardMaterial.Obsidian);

        var view = new SettingsView(settings);

        Assert.Equal(2, view.FindControl<ComboBox>("BoardMaterialBox")!.SelectedIndex);
    }

    [Fact]
    public void Collect_Возвращает_Выбранные_Настройки()
    {
        var current = AppSettings.From(BoardSize.Size13, GoEngine.AI.DifficultyLevel.Kyu20, StoneColor.White, Komi.For13x13);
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

        view.FindControl<ComboBox>("ScoringBox")!.SelectedIndex = 1;

        Assert.Equal(1, changes);
    }

    [Fact]
    public void Событие_Смены_Системы_Несёт_Выбранное_Правило()
    {
        // Правило идёт в самом событии: у выбора одна точка правды, и хозяин вида не читает
        // список повторно (H1: настольное окно показывает свой экземпляр вида).
        var view = new SettingsView(AppSettings.Default);
        ScoringRule? reported = null;
        view.ScoringRuleChanged += (_, rule) => reported = rule;

        view.FindControl<ComboBox>("ScoringBox")!.SelectedIndex = 1;

        Assert.Equal(ScoringRule.Chinese, reported);
    }

    [Fact]
    public void Смена_Системы_Подсчёта_Попадает_В_Выбранные_Настройки()
    {
        var view = new SettingsView(AppSettings.Default);

        view.FindControl<ComboBox>("ScoringBox")!.SelectedIndex = 1;

        Assert.Equal(ScoringRule.Chinese, view.Selected.ToScoringRule());
    }

    [Fact]
    public void Подраздел_Партия_Подсказывает_Когда_Настройки_Вступают_В_Силу()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Contains(
            "Сохранить",
            view.FindControl<TextBlock>("NewGameHintText")!.Text ?? string.Empty,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Внизу_Экрана_Есть_Кнопка_Сохранить()
    {
        // Регрессия 2026-10-03: у экрана настроек не было ни сохранения, ни отмены.
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal("Сохранить", view.FindControl<Button>("SaveButton")!.Content);
    }

    [Fact]
    public void Внизу_Экрана_Есть_Кнопка_Отмена()
    {
        var view = new SettingsView(AppSettings.Default);

        Assert.Equal("Отмена", view.FindControl<Button>("CancelButton")!.Content);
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

        view.FindControl<ComboBox>("ScoringBox")!.SelectedIndex = 1;

        Assert.Equal(ScoringRule.Chinese, game.ScoringRule);
    }

    [Fact]
    public void Вкладка_Подсчёт_Показывает_Своё_Содержимое()
    {
        // Находка QA-новичка 2026-10-17: вкладка «Подсчёт» не открывалась. Проверяем сам выбор
        // вкладки и её содержимое (события указателя в тестах без платформы не поднять).
        var view = new SettingsView(AppSettings.Default);
        var tabs = view.FindControl<TabControl>("SettingsTabs");

        Assert.NotNull(tabs);
        tabs!.SelectedIndex = 1;

        var selected = tabs.SelectedItem as TabItem;
        Assert.NotNull(selected);
        Assert.True(
            selected!.GetLogicalDescendants().OfType<Control>().Any(control => control.Name == "ScoringBox"),
            "на вкладке «Подсчёт» нет выбора системы счёта");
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

    /// <summary>Выбирает вкладку настроек так же, как это делает вид при нажатии.</summary>
    /// <param name="view">Вид настроек.</param>
    /// <param name="tab">Вкладка.</param>
    /// <remarks>
    /// Указатель в тестах без платформы не поднять (у IPointer есть внутренний член), поэтому
    /// проверяется сам выбор вкладки и её содержимое, а обработчик нажатия — общим тестом выше.
    /// </remarks>
    private static void SelectTab(SettingsView view, TabItem tab) =>
        view.FindControl<TabControl>("SettingsTabs")!.SelectedItem = tab;

    /// <summary>Проверяет, что все названные поля лежат в указанном подразделе.</summary>
    /// <param name="view">Вид настроек.</param>
    /// <param name="index">Номер подраздела.</param>
    /// <param name="names">Имена полей подраздела.</param>
    /// <remarks>Имя поля идёт сообщением проверки: по нему сразу видно, что потерялось.</remarks>
    private static void AssertInTab(SettingsView view, int index, string[] names)
    {
        var tab = TabAt(view, index);
        var inside = tab.GetLogicalDescendants().ToHashSet();

        Assert.All(
            names,
            name => Assert.True(
                view.FindControl<Control>(name) is { } control && inside.Contains(control),
                name));
    }

    /// <summary>Возвращает подраздел настроек по номеру.</summary>
    /// <param name="view">Вид настроек.</param>
    /// <param name="index">Номер подраздела.</param>
    /// <returns>Вкладка настроек.</returns>
    private static TabItem TabAt(SettingsView view, int index) => Tabs(view).Items.OfType<TabItem>().ElementAt(index);

    /// <summary>Список подразделов настроек.</summary>
    /// <param name="view">Вид настроек.</param>
    /// <returns>Переключатель подразделов.</returns>
    private static TabControl Tabs(SettingsView view) => view.FindControl<TabControl>("SettingsTabs")!;

    /// <summary>Нажимает кнопку так же, как её нажимает игрок.</summary>
    /// <param name="button">Кнопка разметки.</param>
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Находит элемент управления настроек по имени.</summary>
    /// <param name="view">Вид настроек.</param>
    /// <param name="name">Имя элемента.</param>
    /// <returns>Элемент разметки; отсутствие элемента — сломанная разметка, а не сценарий теста.</returns>
    private static Control Control(SettingsView view, string name) => view.FindControl<Control>(name)!;
}

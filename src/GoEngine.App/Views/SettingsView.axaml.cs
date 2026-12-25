using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using GoEngine.AI;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using ThemeOption = GoEngine.App.Services.ThemeChoice;

namespace GoEngine.App.Views;

/// <summary>Настройки по макету: секции «Оформление», «Партия» и «Материал доски».</summary>
/// <remarks>
/// <para>
/// Вид не хранит настройки сам: он собирает их из полей (<see cref="Collect"/>) и сообщает
/// о согласии событием <see cref="Accepted"/>. Кто показывает этот вид — решает вызывающий:
/// настольное окно <see cref="SettingsWindow"/> или модальная карточка партии
/// (<see cref="BoardView"/>). Логика выбора доски и уровня одна на всех.
/// </para>
/// <para>
/// Тема, система подсчёта и звук действуют сразу: их изменение вид сообщает событиями
/// <see cref="ThemeChanged"/>, <see cref="ScoringRuleChanged"/> и меняет звук. Откат к снимку
/// на входе по «Отмене» делает хозяин вида — он один знает, что применять.
/// </para>
/// <para>
/// Подраздела «О программе» здесь нет: сведения о программе — не настройка партии, и они
/// переехали на отдельный экран <see cref="AboutView"/>, который на телефоне открывается
/// из общего меню, а в окне — пунктом «Справка» (замечание пользователя 2026-10-06, D-075).
/// </para>
/// </remarks>
public sealed partial class SettingsView : UserControl
{
    /// <summary>Системы подсчёта в порядке показа: основная (японская) и китайская.</summary>
    /// <remarks>
    /// Список явный: элементы <see cref="Enumeration"/> публично не перечисляются, а порядок
    /// показа должен быть задан здесь, а не зависеть от порядка свойств в типе.
    /// </remarks>
    private static readonly ScoringRule[] ScoringRules = [ScoringRule.Japanese, ScoringRule.Chinese];

    /// <summary>Материалы доски в порядке показа: авто по теме, тёплый кедр, обсидиан и нефрит.</summary>
    private static readonly BoardMaterial[] BoardMaterials = [.. BoardMaterial.All];

    /// <summary>Кнопки темы для сегментированного переключателя.</summary>
    private static readonly string[] ThemeButtons = ["ThemeSystemButton", "ThemeLightButton", "ThemeDarkButton"];

    /// <summary>Кнопки системы подсчёта.</summary>
    private static readonly string[] ScoringButtons = ["ScoringJapaneseButton", "ScoringChineseButton"];

    /// <summary>Кнопки материала доски.</summary>
    private static readonly string[] MaterialButtons =
        ["MaterialAutoButton", "MaterialCedarButton", "MaterialObsidianButton"];

    /// <summary>Подложки сегментированных переключателей.</summary>
    private static readonly string[] SegmentBorders = ["ThemeSegments", "ScoringSegments", "MaterialSegments"];

    /// <summary>Ширина, ниже которой сегменты получают телефонные размеры макета.</summary>
    /// <remarks>
    /// Настольная карточка настроек — 440 DIP, телефонная — уже 400: порог разделяет их по факту
    /// ширины вида, как у <see cref="HomeView"/>, а не по платформе.
    /// </remarks>
    private const double CompactWidth = 400;

    /// <summary>Уровни, показанные сейчас: зависят от доски и наличия модели (D-038).</summary>
    private LevelListView _levels = LevelListView.ForSettings(BoardSize.Size9, false);

    /// <summary>Ответ на вопрос «есть ли модель для доски»: его даёт вызывающий.</summary>
    /// <remarks>
    /// По умолчанию читаются статические <c>App.Evaluator</c>/<c>App.ModelSizes</c> и каталог
    /// моделей — так вид работает, когда его создал XAML. Настольное окно и мобильный вид передают
    /// ответ модели представления, чтобы наличие модели считалось в одном месте.
    /// </remarks>
    private Func<BoardSize, bool> _modelAvailable = DefaultModelAvailable;

    /// <summary>Выбранная система подсчёта: сегменты вместо выпадающего списка.</summary>
    private ScoringRule _scoringRule = ScoringRule.Japanese;

    /// <summary>Выбранный материал доски.</summary>
    private BoardMaterial _material = BoardMaterial.Auto;

    /// <summary>Сегменты показаны в телефонном размере.</summary>
    private bool _compact;

    /// <summary>Создаёт вид настроек со значениями по умолчанию.</summary>
    public SettingsView() : this(AppSettings.Default)
    {
    }

    /// <summary>Создаёт вид настроек с текущими значениями.</summary>
    /// <param name="current">Текущие настройки партии.</param>
    public SettingsView(AppSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);

        AvaloniaXamlLoader.Load(this);

        if (this.FindControl<ComboBox>("SizeBox") is { } sizeBox)
        {
            sizeBox.SelectionChanged += OnSizeChanged;
        }

        WireButton("ThemeSystemButton", OnThemeSystemClick);
        WireButton("ThemeLightButton", OnThemeLightClick);
        WireButton("ThemeDarkButton", OnThemeDarkClick);
        WireButton("ScoringJapaneseButton", OnScoringJapaneseClick);
        WireButton("ScoringChineseButton", OnScoringChineseClick);
        WireButton("MaterialAutoButton", OnMaterialAutoClick);
        WireButton("MaterialCedarButton", OnMaterialCedarClick);
        WireButton("MaterialObsidianButton", OnMaterialObsidianClick);

        if (this.FindControl<ToggleButton>("SoundBox") is { } soundBox)
        {
            soundBox.IsCheckedChanged += OnSoundChanged;
        }

        // Низ экрана: «Сохранить» применяет выбор, «Отмена» закрывает настройки без изменений.
        // Решение принимает хозяин вида — он один знает, начинать ли партию (жалоба 2026-10-03).
        if (this.FindControl<Button>("SaveButton") is { } saveButton)
        {
            saveButton.Click += OnSaveClick;
        }

        if (this.FindControl<Button>("CancelButton") is { } cancelButton)
        {
            cancelButton.Click += OnCancelClick;
        }

        SizeChanged += OnViewSizeChanged;
        Initialize(current);
        ApplyLayout(0);
    }

    /// <summary>Настройки, выбранные в виде.</summary>
    public AppSettings Selected { get; private set; } = AppSettings.Default;

    /// <summary>Выбранное оформление; по умолчанию системное.</summary>
    public ThemeOption ThemeChoice { get; private set; } = ThemeOption.System;

    /// <summary>Игрок выбрал другую тему: скин применяется сразу.</summary>
    /// <remarks>
    /// Событие несёт выбор в себе, как и <see cref="ScoringRuleChanged"/>: у выбора одна точка
    /// правды, и хозяин вида не читает сегменты повторно.
    /// </remarks>
    public event EventHandler<ThemeOption>? ThemeChanged;

    /// <summary>Игрок закончил настройку: значения собраны, о согласии сообщено.</summary>
    /// <remarks>
    /// Событие поднимает <see cref="Accept"/> — его зовут хозяева вида: мобильный экран по кнопке
    /// «Готово» и настольное окно при закрытии. Своей кнопки у вида нет: одно место решения,
    /// а не две кнопки в разных углах экрана.
    /// </remarks>
    public event EventHandler? Accepted;

    /// <summary>Игрок отказался от изменений: экран закрывается, ничего не применяя.</summary>
    /// <remarks>
    /// Нужен ровно затем, чтобы у «Сохранить» была пара: без второго выхода игрок либо применял
    /// случайный выбор, либо не мог закрыть экран (жалоба пользователя 2026-10-03).
    /// </remarks>
    public event EventHandler? Cancelled;

    /// <summary>Игрок сменил систему подсчёта: счёт и победителя называет она.</summary>
    /// <remarks>
    /// <para>
    /// Отдельное событие, а не молчаливое изменение <see cref="Selected"/>: правило — не свойство
    /// партии, оно действует сразу, и хозяин вида обязан применить его к текущей партии
    /// (жалоба пользователя 2026-10-03). Звук вид применяет сам: он тоже не свойство партии.
    /// </para>
    /// <para>
    /// Выбранное правило идёт в самом событии, а не читается хозяином из вида повторно: так
    /// у правила одна точка правды — список, из которого его выбрал игрок (H1: настольное окно
    /// показывает свой экземпляр вида, и до этой правки выбор до партии не доходил).
    /// </para>
    /// </remarks>
    public event EventHandler<ScoringRule>? ScoringRuleChanged;

    /// <summary>Подписывает смену системы подсчёта на партию: одно место для обоих хозяев вида.</summary>
    /// <param name="settings">Вид настроек: источник выбора.</param>
    /// <param name="game">Партия: правило применяется к ней сразу.</param>
    /// <remarks>
    /// Хозяев двое — мобильный вид партии и настольное окно, — и оба обязаны применить правило
    /// к текущей партии одинаково (H1: до этой правки настольное окно показывало свой экземпляр
    /// вида, и выбор до партии не доходил). Логика применения живёт здесь одна, а не строкой
    /// в каждом хозяине; тест проверяет её на виде настроек, потому что окно без оконной платформы
    /// в тестах не построить, а живьём его смотрит независимая проверка.
    /// </remarks>
    public static void ApplyScoringRuleOnChange(SettingsView settings, MainViewModel game)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(game);

        settings.ScoringRuleChanged += (_, rule) => game.ScoringRule = rule;
    }

    /// <summary>Подписывает смену темы на оболочку: одно место для обоих хозяев вида.</summary>
    /// <param name="settings">Вид настроек: источник выбора темы.</param>
    /// <param name="shell">Оболочка: смена темы применяется ею сразу и запоминается.</param>
    /// <remarks>
    /// Оболочка сама применяет скин и пишет файл оформления, поэтому виду не нужно знать ни
    /// о хранилище темы, ни об <c>App.ApplyTheme</c>: он лишь сообщает выбор.
    /// </remarks>
    public static void ApplyThemeOnChange(SettingsView settings, ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(shell);

        settings.ThemeChanged += (_, theme) => shell.SelectTheme(theme);
    }

    /// <summary>Правило подсчёта, выбранное сейчас в сегментах.</summary>
    /// <remarks>
    /// Нужно тому, кто показывает вид: правило вступает в силу сразу, а не с новой партией,
    /// поэтому о смене сообщается событием <see cref="ScoringRuleChanged"/>.
    /// </remarks>
    public ScoringRule SelectedScoringRule => _scoringRule;

    /// <summary>Признак телефонной раскладки: сегменты получили класс <c>compact</c>.</summary>
    public bool IsCompactLayout => _compact;

    /// <summary>Заполняет поля значениями настроек.</summary>
    /// <param name="current">Настройки партии.</param>
    /// <param name="modelAvailable">
    /// Ответ на вопрос «есть ли модель для доски»; <c>null</c> — оставить прежний источник.
    /// </param>
    /// <param name="theme">
    /// Текущее оформление; <c>null</c> — оставить выбранным то, что уже стоит в виде
    /// (при первом открытии — системное).
    /// </param>
    /// <remarks>
    /// Нужен и конструктору, и тому, кто показывает уже созданный вид повторно: XAML создаёт
    /// <see cref="SettingsView"/> без аргументов, поэтому настройки передаются отдельно.
    /// </remarks>
    public void Initialize(
        AppSettings current,
        Func<BoardSize, bool>? modelAvailable = null,
        ThemeOption? theme = null)
    {
        ArgumentNullException.ThrowIfNull(current);

        _modelAvailable = modelAvailable ?? _modelAvailable;
        Selected = current;

        if (theme is not null)
        {
            ThemeChoice = theme;
        }

        UpdateThemeSelection();

        if (this.FindControl<ComboBox>("SizeBox") is { } sizeBox)
        {
            sizeBox.ItemsSource = BoardSizes.Labels;
            sizeBox.SelectedIndex = Math.Max(0, BoardSizes.IndexOf(current.ToBoardSize()));
        }

        FillLevels(current.ToBoardSize(), current.ToDifficultyLevel());

        if (this.FindControl<ComboBox>("ColorBox") is { } colorBox)
        {
            colorBox.ItemsSource = StoneColorLabels.All;
            colorBox.SelectedIndex = StoneColorLabels.IndexOf(current.ToPlayerColor());
        }

        if (this.FindControl<NumericUpDown>("KomiBox") is { } komiBox)
        {
            komiBox.Value = (decimal)current.Komi;
        }

        var rule = current.ToScoringRule();
        _scoringRule = Array.IndexOf(ScoringRules, rule) >= 0 ? rule : ScoringRules[0];
        UpdateScoringSelection();
        ShowScoringHint();

        var material = current.ToBoardMaterial();
        _material = Array.IndexOf(BoardMaterials, material) >= 0 ? material : BoardMaterial.Auto;
        UpdateMaterialSelection();

        if (this.FindControl<ToggleButton>("SoundBox") is { } soundBox)
        {
            soundBox.IsChecked = current.SoundEnabled;
        }
    }

    /// <summary>Применяет телефонные размеры сегментов по ширине вида.</summary>
    /// <param name="width">Ширина вида; 0 — размер ещё не известен.</param>
    /// <remarks>
    /// Класс <c>compact</c> включает телефонные значения UiStyles.Mobile.axaml: радиус 12,
    /// отступ 3 и кегль 12. Порог — по ширине карточки настроек, а не по платформе.
    /// </remarks>
    public void ApplyLayout(double width)
    {
        var compact = width > 0 && width < CompactWidth;

        if (compact == _compact && width > 0)
        {
            return;
        }

        _compact = compact;

        foreach (var name in SegmentBorders)
        {
            this.FindControl<Border>(name)?.Classes.Set("compact", compact);
        }

        foreach (var name in ThemeButtons.Concat(ScoringButtons).Concat(MaterialButtons))
        {
            this.FindControl<Button>(name)?.Classes.Set("compact", compact);
        }

        // На телефоне кнопки низа делят ширину, как .modal-foot .btn { flex: 1 } в макете;
        // на настольной карточке они прижаты вправо и занимают ширину подписи.
        if (this.FindControl<Grid>("FooterButtons") is { } footer)
        {
            footer.HorizontalAlignment = compact ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
            var columnWidth = compact ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            footer.ColumnDefinitions[0].Width = columnWidth;
            footer.ColumnDefinitions[1].Width = columnWidth;
        }
    }

    /// <summary>Применяет выбор звука сразу: игрок щёлкает переключатель, чтобы стало тихо.</summary>
    /// <param name="sender">Переключатель «Звук ходов».</param>
    /// <param name="e">Событие смены состояния.</param>
    /// <remarks>
    /// Звук — не свойство партии, а выбор игрока, и действует он сразу, не дожидаясь «Сохранить».
    /// В файл выбор попадает при сохранении настроек, а «Отмена» возвращает прежний.
    /// </remarks>
    private void OnSoundChanged(object? sender, RoutedEventArgs e)
    {
        var enabled = this.FindControl<ToggleButton>("SoundBox")?.IsChecked != false;

        Selected = Selected with { SoundEnabled = enabled };
        StoneSoundPlayer.SoundEnabled = enabled;
    }

    /// <summary>Показывает пояснение к выбранной системе подсчёта.</summary>
    private void ShowScoringHint()
    {
        if (this.FindControl<TextBlock>("ScoringHintText") is { } hint)
        {
            hint.Text = _scoringRule.Descriptions ?? string.Empty;
        }
    }

    /// <summary>Выбирает системную тему.</summary>
    /// <param name="sender">Кнопка «Авто».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnThemeSystemClick(object? sender, RoutedEventArgs e) => SelectTheme(ThemeOption.System);

    /// <summary>Выбирает светлую тему.</summary>
    /// <param name="sender">Кнопка «Тёплый кедр».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnThemeLightClick(object? sender, RoutedEventArgs e) => SelectTheme(ThemeOption.Light);

    /// <summary>Выбирает тёмную тему.</summary>
    /// <param name="sender">Кнопка «Обсидиан».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnThemeDarkClick(object? sender, RoutedEventArgs e) => SelectTheme(ThemeOption.Dark);

    /// <summary>Запоминает выбранную тему и сообщает её хозяину вида.</summary>
    /// <param name="theme">Новое оформление.</param>
    /// <remarks>
    /// Событие поднимается и при клике по уже выбранному сегменту: бриф требует событие
    /// «при клике по сегменту», а <see cref="ShellViewModel.SelectTheme"/> повторный выбор
    /// сам игнорирует и файл не переписывает.
    /// </remarks>
    private void SelectTheme(ThemeOption theme)
    {
        ThemeChoice = theme;
        UpdateThemeSelection();
        ThemeChanged?.Invoke(this, theme);
    }

    /// <summary>Отмечает выбранную кнопку темы.</summary>
    private void UpdateThemeSelection()
    {
        SetSelected("ThemeSystemButton", ThemeChoice == ThemeOption.System);
        SetSelected("ThemeLightButton", ThemeChoice == ThemeOption.Light);
        SetSelected("ThemeDarkButton", ThemeChoice == ThemeOption.Dark);
    }

    /// <summary>Выбирает японскую систему подсчёта.</summary>
    /// <param name="sender">Кнопка «Японская».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnScoringJapaneseClick(object? sender, RoutedEventArgs e) => SelectScoringRule(ScoringRule.Japanese);

    /// <summary>Выбирает китайскую систему подсчёта.</summary>
    /// <param name="sender">Кнопка «Китайская».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnScoringChineseClick(object? sender, RoutedEventArgs e) => SelectScoringRule(ScoringRule.Chinese);

    /// <summary>Запоминает систему подсчёта, показывает подсказку и сообщает о смене.</summary>
    /// <param name="rule">Выбранное правило.</param>
    /// <remarks>
    /// Правило подсчёта действует немедленно: игрок переключает сегмент и ждёт, что счёт
    /// и победитель назовутся по новой. В файл выбор попадёт при закрытии экрана: там его
    /// сохраняют и остальные настройки, а тест не должен переписывать настройки игрока.
    /// </remarks>
    private void SelectScoringRule(ScoringRule rule)
    {
        var changed = rule != Selected.ToScoringRule();

        _scoringRule = rule;
        UpdateScoringSelection();
        ShowScoringHint();

        if (!changed)
        {
            return;
        }

        Selected = Selected with { ScoringRule = rule.Name };
        ScoringRuleChanged?.Invoke(this, rule);
    }

    /// <summary>Отмечает выбранную кнопку системы подсчёта.</summary>
    private void UpdateScoringSelection()
    {
        SetSelected("ScoringJapaneseButton", _scoringRule == ScoringRule.Japanese);
        SetSelected("ScoringChineseButton", _scoringRule == ScoringRule.Chinese);
    }

    /// <summary>Выбирает материал «как в оформлении».</summary>
    /// <param name="sender">Кнопка «Как в оформлении».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMaterialAutoClick(object? sender, RoutedEventArgs e) => SelectMaterial(BoardMaterial.Auto);

    /// <summary>Выбирает кедровый материал доски.</summary>
    /// <param name="sender">Кнопка «Кедр».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMaterialCedarClick(object? sender, RoutedEventArgs e) => SelectMaterial(BoardMaterial.Cedar);

    /// <summary>Выбирает обсидиановый материал доски.</summary>
    /// <param name="sender">Кнопка «Обсидиан».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnMaterialObsidianClick(object? sender, RoutedEventArgs e) => SelectMaterial(BoardMaterial.Obsidian);

    /// <summary>Запоминает выбранный материал доски в собранных настройках.</summary>
    /// <param name="material">Выбранный материал.</param>
    /// <remarks>
    /// Материал — оформление доски: он не действует, пока игрок не нажал «Сохранить», в отличие
    /// от правила подсчёта и звука. Поэтому вид лишь запоминает выбор, а партия и доска не меняются.
    /// </remarks>
    private void SelectMaterial(BoardMaterial material)
    {
        _material = material;
        Selected = Selected with { BoardMaterial = material.Name };
        UpdateMaterialSelection();
    }

    /// <summary>Отмечает выбранную кнопку материала доски.</summary>
    private void UpdateMaterialSelection()
    {
        SetSelected("MaterialAutoButton", _material == BoardMaterial.Auto);
        SetSelected("MaterialCedarButton", _material == BoardMaterial.Cedar);
        SetSelected("MaterialObsidianButton", _material == BoardMaterial.Obsidian);
    }

    /// <summary>Ставит или снимает отметку выбранного сегмента.</summary>
    /// <param name="name">Имя кнопки-сегмента.</param>
    /// <param name="selected">Сегмент выбран.</param>
    private void SetSelected(string name, bool selected) =>
        this.FindControl<Button>(name)?.Classes.Set("selected", selected);

    /// <summary>Подписывает кнопку разметки на нажатие.</summary>
    /// <param name="name">Имя кнопки.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void WireButton(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click += handler;
        }
    }

    /// <summary>Нажимает «Сохранить»: значения собраны, о согласии сообщено.</summary>
    /// <param name="sender">Кнопка «Сохранить».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnSaveClick(object? sender, RoutedEventArgs e) => Accept();

    /// <summary>Нажимает «Отмена»: экран закрывается, ничего не применяя.</summary>
    /// <param name="sender">Кнопка «Отмена».</param>
    /// <param name="e">Событие нажатия.</param>
    private void OnCancelClick(object? sender, RoutedEventArgs e) => Cancel();

    /// <summary>Пересчитывает телефонную раскладку при изменении ширины вида.</summary>
    /// <param name="sender">Вид настроек.</param>
    /// <param name="e">Новый размер вида.</param>
    private void OnViewSizeChanged(object? sender, SizeChangedEventArgs e) => ApplyLayout(e.NewSize.Width);

    /// <summary>Наличие модели по статическим данным приложения: запасной источник ответа.</summary>
    /// <param name="size">Размер доски.</param>
    /// <returns>
    /// <c>true</c>, если сеть загружена, каталог моделей задан и для этого размера нашлась модель.
    /// </returns>
    private static bool DefaultModelAvailable(BoardSize size) =>
        global::GoEngine.App.App.Evaluator is not null
        && global::GoEngine.App.App.ModelSizes.Contains(size.Value)
        && global::GoEngine.App.App.ModelsDirectory is not null;

    /// <summary>Перестраивает список уровней и подставляет правило коми при смене размера доски.</summary>
    /// <param name="sender">Список размеров.</param>
    /// <param name="e">Событие смены выбора.</param>
    /// <remarks>
    /// Если выбранный уровень для новой доски недоступен (уровень Дан без модели), выбор
    /// сбрасывается на 10 кю: партия не должна начинаться с уровня, который не сможет играть.
    /// Коми пересчитывается по правилу для новой доски: раньше смена размера его не трогала,
    /// и в настройки уезжала пара «9×9 + 7.5» от 19×19 (D-051).
    /// </remarks>
    private void OnSizeChanged(object? sender, SelectionChangedEventArgs e)
    {
        var size = SelectedSize();

        FillLevels(size, CurrentLevel());
        ApplyKomiRule(size);
    }

    /// <summary>Подставляет правило коми для выбранного размера доски.</summary>
    /// <param name="size">Размер доски.</param>
    /// <remarks>
    /// Вызывается только на смену размера игроком. При открытии окна поле коми заполняется
    /// из сохранённых настроек (см. <see cref="Initialize"/>) — иначе осознанно выставленное
    /// игроком значение затиралось бы правилом.
    /// </remarks>
    private void ApplyKomiRule(BoardSize size)
    {
        if (this.FindControl<NumericUpDown>("KomiBox") is { } komiBox)
        {
            komiBox.Value = (decimal)BoardSizes.KomiFor(size).Value;
        }
    }

    /// <summary>Заполняет список уровней для доски.</summary>
    /// <param name="size">Размер доски.</param>
    /// <param name="preferred">Желаемый уровень; недоступный заменяется на уровень сброса.</param>
    private void FillLevels(BoardSize size, DifficultyLevel preferred)
    {
        _levels = LevelListView.ForSettings(size, _modelAvailable(size));

        if (this.FindControl<ComboBox>("LevelBox") is not { } levelBox)
        {
            return;
        }

        levelBox.ItemsSource = _levels.Labels;
        levelBox.SelectedIndex = _levels.IndexOfAvailable(preferred);
    }

    /// <summary>Возвращает выбранный сейчас уровень.</summary>
    /// <returns>Уровень из списка или уровень сброса.</returns>
    private DifficultyLevel CurrentLevel() => _levels.At(SelectedIndex("LevelBox"));

    /// <summary>Возвращает выбранный размер доски.</summary>
    /// <returns>Размер доски.</returns>
    private BoardSize SelectedSize() => BoardSizes.At(SelectedIndex("SizeBox"));

    /// <summary>Собирает настройки из полей вида.</summary>
    /// <returns>Настройки, выбранные сейчас.</returns>
    /// <remarks>
    /// Отдельно от <see cref="Accept"/>: мобильный экран, открытый из раздела «Настройки»,
    /// сохраняет выбор, но не пересоздаёт партию, — ему нужны значения без согласия.
    /// </remarks>
    public AppSettings Collect()
    {
        var size = SelectedSize();
        var level = LevelChooser.Resolve(CurrentLevel(), size, _modelAvailable(size));
        var color = StoneColorLabels.At(SelectedIndex("ColorBox"));
        var komi = this.FindControl<NumericUpDown>("KomiBox")?.Value ?? (decimal)Selected.Komi;
        var sound = this.FindControl<ToggleButton>("SoundBox")?.IsChecked != false;

        Selected = AppSettings.From(
            size,
            level,
            color,
            new Komi((double)komi),
            SelectedScoringRule,
            sound,
            _material);

        return Selected;
    }

    /// <summary>Собирает настройки и сообщает о согласии: так работает кнопка «Сохранить».</summary>
    public void Accept()
    {
        _ = Collect();
        Accepted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Сообщает об отказе: так работает кнопка «Отмена».</summary>
    public void Cancel() => Cancelled?.Invoke(this, EventArgs.Empty);

    /// <summary>Возвращает выбранный индекс списка.</summary>
    /// <param name="name">Имя элемента управления.</param>
    /// <returns>Индекс выбранного элемента или 0.</returns>
    private int SelectedIndex(string name) => this.FindControl<ComboBox>(name)?.SelectedIndex ?? 0;
}

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using GoEngine.App.Rendering;
using GoEngine.App.Services;

namespace GoEngine.App.Views;

/// <summary>Короткие настройки партии: «Звук ходов» и «Материал доски».</summary>
/// <remarks>
/// <para>
/// Вид не хранит настройки партии целиком: он получает текущие значения (<see cref="Initialize"/>),
/// меняет только звук и материал доски и сообщает о согласии событием <see cref="Accepted"/>.
/// Поля настройки ИИ (доска, уровень, цвет, коми, подсчёт) сюда не входят: они живут на экране
/// настройки ИИ, а выбор оформления — только в общем меню.
/// </para>
/// <para>
/// Кто показывает этот вид — решает вызывающий: настольное окно <see cref="SettingsWindow"/>
/// или оверлей партии (<see cref="BoardView"/>). Звук действует сразу, поэтому его откат по снимку
/// на входе делает хозяин вида — он один знает, что применять.
/// </para>
/// </remarks>
public sealed partial class SettingsView : UserControl
{
    /// <summary>Материалы доски в порядке показа: авто по теме, тёплый кедр, обсидиан и нефрит.</summary>
    private static readonly BoardMaterial[] BoardMaterials = [.. BoardMaterial.All];

    /// <summary>Кнопки материала доски.</summary>
    private static readonly string[] MaterialButtons =
        ["MaterialAutoButton", "MaterialCedarButton", "MaterialObsidianButton"];

    /// <summary>Подложки сегментированных переключателей.</summary>
    private static readonly string[] SegmentBorders = ["MaterialSegments"];

    /// <summary>Ширина, ниже которой сегменты получают телефонные размеры макета.</summary>
    /// <remarks>
    /// Настольная карточка настроек — 440 DIP, телефонная — уже 400: порог разделяет их по факту
    /// ширины вида, как у <see cref="HomeView"/>, а не по платформе.
    /// </remarks>
    private const double CompactWidth = 400;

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

        WireButton("MaterialAutoButton", OnMaterialAutoClick);
        WireButton("MaterialCedarButton", OnMaterialCedarClick);
        WireButton("MaterialObsidianButton", OnMaterialObsidianClick);

        if (this.FindControl<ToggleButton>("SoundBox") is { } soundBox)
        {
            soundBox.IsCheckedChanged += OnSoundChanged;
        }

        // Низ экрана: «Сохранить» применяет выбор, «Отмена» закрывает настройки без изменений.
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

    /// <summary>Игрок закончил настройку: значения собраны, о согласии сообщено.</summary>
    public event EventHandler? Accepted;

    /// <summary>Игрок отказался от изменений: экран закрывается, ничего не применяя.</summary>
    public event EventHandler? Cancelled;

    /// <summary>Признак телефонной раскладки: сегменты получили класс <c>compact</c>.</summary>
    public bool IsCompactLayout => _compact;

    /// <summary>Заполняет поля значениями настроек.</summary>
    /// <param name="current">Текущие настройки партии.</param>
    /// <remarks>
    /// Остальные поля настроек партии (доска, уровень, цвет, коми, система подсчёта) сохраняются
    /// в <see cref="Selected"/> без изменений: вид их не редактирует и не должен затирать выбор
    /// экрана настройки ИИ.
    /// </remarks>
    public void Initialize(AppSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);

        Selected = current;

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
    /// Класс <c>compact</c> включает телефонные значения UiStyles.Mobile.axaml: радиус контейнера
    /// 12, отступ 3, радиус сегмента 9 и кегль 12. Порог — по ширине карточки настроек, а не по платформе.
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

        foreach (var name in MaterialButtons)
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
    /// Материал — оформление доски: он не действует, пока игрок не нажал «Сохранить». Поэтому вид
    /// лишь запоминает выбор, а партия и доска не меняются.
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

    /// <summary>Собирает настройки из полей вида.</summary>
    /// <returns>Настройки, выбранные сейчас.</returns>
    public AppSettings Collect()
    {
        var sound = this.FindControl<ToggleButton>("SoundBox")?.IsChecked != false;
        Selected = Selected with { SoundEnabled = sound, BoardMaterial = _material.Name };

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
}

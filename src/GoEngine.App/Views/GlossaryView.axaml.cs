using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;

namespace GoEngine.App.Views;

/// <summary>Экран словаря терминов Го из обучения.</summary>
/// <remarks>
/// Вид один на всех, кто его показывает: оболочка открывает словарь из раздела «Обучение»
/// (<see cref="ShellView"/>). Термины — данные (<c>GlossaryLibrary</c>), поэтому вид не хранит
/// ни одного объяснения: он показывает то, что собрала модель. Поиск тоже считает модель:
/// вид передаёт ей введённый текст и показывает готовый отфильтрованный список.
/// </remarks>
public sealed partial class GlossaryView : UserControl
{
    /// <summary>Ширина колонки словаря на столе по макету.</summary>
    private const double MaximumInnerWidth = 720;

    /// <summary>Поля тела на столе по макету.</summary>
    private const double PageMargin = 34;

    /// <summary>Поля тела на телефоне по макету.</summary>
    private const double CompactPageMargin = 14;

    private readonly Border? _body;
    private readonly Grid? _inner;
    private readonly TextBox? _searchBox;
    private readonly Border? _card;
    private bool _compact;

    /// <summary>Создаёт словарь терминов библиотеки.</summary>
    public GlossaryView()
        : this(new GlossaryViewModel())
    {
    }

    /// <summary>Создаёт словарь с готовой моделью.</summary>
    /// <param name="viewModel">Модель представления словаря.</param>
    public GlossaryView(GlossaryViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        ViewModel = viewModel;

        AvaloniaXamlLoader.Load(this);

        DataContext = viewModel;

        _body = this.FindControl<Border>("GlossaryBody");
        _inner = this.FindControl<Grid>("GlossaryInner");
        _searchBox = this.FindControl<TextBox>("SearchBox");
        _card = this.FindControl<Border>("TermsCard");

        ApplyLayout(0);
    }

    /// <summary>Модель представления словаря.</summary>
    public GlossaryViewModel ViewModel { get; }

    /// <summary>Включена телефонная раскладка: колонка на всю ширину, поля и кегль меньше.</summary>
    public bool IsCompactLayout => _compact;

    /// <summary>Раскладывает словарь по ширине вида: колонка не шире 720, на всю ширину на телефоне.</summary>
    /// <param name="width">Ширина вида; 0 — размер ещё не известен.</param>
    /// <remarks>
    /// Решение принимает оболочка по ширине вида и передаёт сюда — так же устроены главный экран,
    /// настройка партии, меню и лобби. Порог телефонной раскладки — тот же
    /// <see cref="BoardLayoutRules.NarrowWidth"/>, что у оболочки: иначе на ширине 600–759
    /// получались бы мобильная шапка и настольная колонка с полями 34, не помещающаяся в окно.
    /// На столе колонка ограничена и шириной вида за вычетом полей (как max-width: 100% макета).
    /// </remarks>
    public void ApplyLayout(double width)
    {
        var widthKnown = width > 0;
        var compact = widthKnown && width < BoardLayoutRules.NarrowWidth;

        _compact = compact;

        _body?.Classes.Set("compact", compact);
        _searchBox?.Classes.Set("compact", compact);
        _card?.Classes.Set("compact", compact);

        if (_inner is null)
        {
            return;
        }

        if (compact)
        {
            _inner.Width = double.NaN;
            _inner.HorizontalAlignment = HorizontalAlignment.Stretch;
            return;
        }

        _inner.HorizontalAlignment = HorizontalAlignment.Center;
        _inner.Width = widthKnown
            ? Math.Min(MaximumInnerWidth, Math.Max(width - (2 * PageMargin), 0))
            : MaximumInnerWidth;
    }
}

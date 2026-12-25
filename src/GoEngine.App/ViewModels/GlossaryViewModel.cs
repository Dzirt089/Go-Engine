using System.ComponentModel;
using System.Runtime.CompilerServices;
using GoEngine.Problems;

namespace GoEngine.App.ViewModels;

/// <summary>Строка словаря терминов: название, оригинал, объяснение и где разбирается.</summary>
/// <param name="Name">Название термина по-русски.</param>
/// <param name="Original">Оригинал: японское или китайское слово; пусто — оригинала нет.</param>
/// <param name="Text">Объяснение по-русски.</param>
/// <param name="Lessons">Где термин разбирается: «Уроки: …» или пусто.</param>
public readonly record struct GlossaryLine(string Name, string Original, string Text, string Lessons)
{
    /// <summary>Чипы уроков по макету: «Урок 1», «Урок 3»; пусто — термин вне уроков.</summary>
    public IReadOnlyList<string> LessonChips { get; init; } = [];

    /// <summary>Текст чипа урока в строке: «Урок 2» или «Урок 1 · Урок 3»; пусто — термин вне уроков.</summary>
    public string LessonChip => LessonChips.Count == 0 ? string.Empty : string.Join(" · ", LessonChips);
}

/// <summary>Модель представления словаря терминов Го.</summary>
/// <remarks>
/// Словарь — это данные (<see cref="GlossaryLibrary"/>), а здесь только то, что нужно виду:
/// строки списка на русском и ссылки на уроки, где термин встречается. Обучение ведётся
/// по-русски, поэтому объяснение стоит первым, а оригинал — справкой рядом
/// (замечание пользователя 2026-10-07). Поиск — часть модели: вид только передаёт запрос
/// и показывает уже отфильтрованный список.
/// </remarks>
public sealed class GlossaryViewModel : INotifyPropertyChanged
{
    /// <summary>Номера встроенных уроков по их идентификаторам: «go-03» → 3.</summary>
    private static readonly IReadOnlyDictionary<string, int> LessonNumbers =
        LessonLibrary.All
            .Select((lesson, index) => (lesson.Id, Number: index + 1))
            .ToDictionary(item => item.Id, item => item.Number, StringComparer.Ordinal);

    private IReadOnlyList<GlossaryLine> _visibleTerms;
    private string _searchText = string.Empty;

    /// <summary>Создаёт словарь с терминами библиотеки.</summary>
    public GlossaryViewModel()
        : this(GlossaryLibrary.All)
    {
    }

    /// <summary>Создаёт словарь с готовым набором терминов.</summary>
    /// <param name="terms">Термины словаря.</param>
    public GlossaryViewModel(IReadOnlyList<GoTerm> terms)
    {
        ArgumentNullException.ThrowIfNull(terms);

        Terms = terms.Select(ToLine).ToList().AsReadOnly();
        _visibleTerms = Terms;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Строки словаря в порядке названий.</summary>
    public IReadOnlyList<GlossaryLine> Terms { get; }

    /// <summary>Строки словаря, прошедшие поиск; при пустом запросе — все термины.</summary>
    public IReadOnlyList<GlossaryLine> VisibleTerms => _visibleTerms;

    /// <summary>Поиск ничего не нашёл: список пуст.</summary>
    public bool IsEmptyResult => _visibleTerms.Count == 0;

    /// <summary>Число терминов.</summary>
    public int Count => Terms.Count;

    /// <summary>Текст поиска: пустой запрос показывает весь словарь.</summary>
    /// <remarks>
    /// Ищет по русскому названию, оригиналу и объяснению без учёта регистра. Регистр и пробелы
    /// запроса не важны: игрок вводит «атари» или «Атари» — список одинаков.
    /// </remarks>
    public string SearchText
    {
        get => _searchText;
        set
        {
            var normalized = value ?? string.Empty;

            if (string.Equals(_searchText, normalized, StringComparison.Ordinal))
            {
                return;
            }

            _searchText = normalized;
            OnPropertyChanged();
            UpdateVisibleTerms();
        }
    }

    /// <summary>Превращает термин в строку списка.</summary>
    /// <param name="term">Термин словаря.</param>
    /// <returns>Строка для вида.</returns>
    private static GlossaryLine ToLine(GoTerm term)
    {
        var titles = term.Lessons
            .Select(id => LessonLibrary.ById(id)?.Title)
            .Where(title => !string.IsNullOrWhiteSpace(title))
            .ToArray();

        var where = titles.Length > 0
            ? "Уроки: " + string.Join(", ", titles)
            : string.Empty;

        var chips = term.Lessons
            .Where(LessonNumbers.ContainsKey)
            .Select(id => $"Урок {LessonNumbers[id]}")
            .ToList()
            .AsReadOnly();

        return new GlossaryLine(term.Name, term.Original, term.Text, where)
        {
            LessonChips = chips
        };
    }

    /// <summary>Проверяет, подходит ли строка под запрос поиска.</summary>
    /// <param name="line">Строка словаря.</param>
    /// <param name="query">Запрос без крайних пробелов.</param>
    /// <returns><c>true</c>, если запрос встречается в названии, оригинале или объяснении.</returns>
    private static bool Matches(GlossaryLine line, string query) =>
        line.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
            || line.Original.Contains(query, StringComparison.OrdinalIgnoreCase)
            || line.Text.Contains(query, StringComparison.OrdinalIgnoreCase);

    /// <summary>Пересчитывает видимые строки по текущему запросу.</summary>
    private void UpdateVisibleTerms()
    {
        var query = _searchText.Trim();

        var filtered = query.Length == 0
            ? Terms
            : Terms.Where(line => Matches(line, query)).ToList().AsReadOnly();

        if (ReferenceEquals(_visibleTerms, filtered))
        {
            return;
        }

        _visibleTerms = filtered;
        OnPropertyChanged(nameof(VisibleTerms));
        OnPropertyChanged(nameof(IsEmptyResult));
    }

    /// <summary>Сообщает об изменении свойства модели.</summary>
    /// <param name="propertyName">Имя свойства; по умолчанию — имя вызывающего члена.</param>
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

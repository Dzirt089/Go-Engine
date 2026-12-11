using System.ComponentModel;

namespace GoEngine.App.Controls;

/// <summary>Чип формы в полосе форм: номер, подпись, объяснение и признак выбора.</summary>
/// <remarks>
/// Отдельный тип, а не <c>ShapeItem</c>: признак выбора — дело полосы форм, а не модели.
/// Номер тот же, что на доске и в строке разбора, поэтому форма узнаётся без объяснений.
/// Признак выбора меняется на месте и уведомляет привязку: пересоздавать список чипов
/// на каждый клик нельзя — кнопка, по которой нажали, исчезала бы из визуального дерева
/// вместе с фокусом (находка ревью D-116).
/// </remarks>
public sealed class ShapeChip : INotifyPropertyChanged
{
    /// <summary>Слово состояния для экранного диктора: форма выбрана.</summary>
    private const string SelectedStatus = "выбрано";

    /// <summary>Слово состояния для экранного диктора: форма не выбрана.</summary>
    private const string NotSelectedStatus = "не выбрано";

    private bool _isSelected;

    /// <summary>Создаёт чип формы.</summary>
    /// <param name="number">Номер формы с единицы: по нему приходит выбор.</param>
    /// <param name="label">Подпись «1) пасть тигра».</param>
    /// <param name="name">Название формы без номера: «пасть тигра».</param>
    /// <param name="why">Чем форма хороша или плоха: подсказка чипа.</param>
    public ShapeChip(int number, string label, string name, string why)
    {
        Number = number;
        Label = label;
        Name = name;
        Why = why;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Номер формы с единицы: по нему приходит выбор.</summary>
    public int Number { get; }

    /// <summary>Подпись «1) пасть тигра».</summary>
    public string Label { get; }

    /// <summary>Название формы без номера: «пасть тигра».</summary>
    public string Name { get; }

    /// <summary>Чем форма хороша или плоха: подсказка чипа.</summary>
    public string Why { get; }

    /// <summary>Имя чипа для экранного диктора: «Форма 1: пасть тигра».</summary>
    /// <remarks>
    /// Подпись кнопки — «1) пасть тигра»: диктор прочитал бы её как реплику без слова «форма».
    /// Номер назван словом, чтобы форма находилась на слух так же, как глазами по номеру на доске.
    /// </remarks>
    public string AutomationName => $"Форма {Number}: {(Name.Length > 0 ? Name : Label)}";

    /// <summary>Состояние выбора словами: «выбрано» или «не выбрано».</summary>
    /// <remarks>
    /// Диктору подсветка не видна, поэтому состояние называется словом. Выбрано это, а не
    /// переключатель (<c>ToggleButton</c>): чип — кнопка с классом <c>app-chip</c>, и смена типа
    /// сломала бы и стиль выбранного чипа, и обработчик нажатия ради того же самого состояния.
    /// </remarks>
    public string Status => IsSelected ? SelectedStatus : NotSelectedStatus;

    /// <summary>Выбрана ли форма: выбранный чип подсвечивается.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
            {
                return;
            }

            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            // Состояние для диктора меняется вместе с признаком: без второго уведомления
            // привязка оставила бы «не выбрано» на выбранном чипе.
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        }
    }
}

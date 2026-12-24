namespace GoEngine.Core;

/// <summary>Размер доски. Допустимы только 9×9, 13×13 и 19×19.</summary>
/// <remarks>
/// Позиционная запись не может валидировать значение, поэтому конструктор объявлен явно,
/// а <see cref="Value"/> доступно только для чтения: недопустимый размер нельзя получить
/// ни через <c>new</c>, ни через <c>with</c>. Исключение — <c>default(BoardSize)</c>:
/// у неинициализированной структуры <see cref="Value"/> равно 0, и этот размер недопустим;
/// потребители размера обязаны отклонять его (например, <c>RankCalibration.For</c> бросает
/// <see cref="DomainException"/>).
/// </remarks>
public readonly record struct BoardSize
{
    /// <summary>Допустимая сторона 9.</summary>
    private const byte SmallValue = 9;

    /// <summary>Допустимая сторона 13.</summary>
    private const byte MediumValue = 13;

    /// <summary>Допустимая сторона 19.</summary>
    private const byte LargeValue = 19;

    /// <summary>Создаёт размер доски.</summary>
    /// <param name="value">Сторона доски: 9, 13 или 19.</param>
    /// <exception cref="DomainException">Размер не входит в набор допустимых.</exception>
    public BoardSize(byte value)
    {
        if (value != SmallValue && value != MediumValue && value != LargeValue)
        {
            throw new DomainException(
                $"Недопустимый размер доски: {value}. Разрешены только {SmallValue}, {MediumValue} и {LargeValue}.");
        }

        Value = value;
    }

    /// <summary>Сторона доски.</summary>
    public byte Value { get; }

    /// <summary>Проверяет, что размер доски инициализирован и допустим.</summary>
    /// <param name="size">Размер доски.</param>
    /// <exception cref="DomainException">Размер не входит в набор допустимых (включая <c>default</c>).</exception>
    internal static void EnsureValid(BoardSize size)
    {
        if (size.Value != SmallValue && size.Value != MediumValue && size.Value != LargeValue)
        {
            throw new DomainException(
                $"Размер доски не задан или недопустим: {size.Value}. Разрешены только {SmallValue}, {MediumValue} и {LargeValue}.");
        }
    }

    /// <summary>Размер 9×9.</summary>
    public static BoardSize Size9 { get; } = new(SmallValue);

    /// <summary>Размер 13×13.</summary>
    public static BoardSize Size13 { get; } = new(MediumValue);

    /// <summary>Размер 19×19.</summary>
    public static BoardSize Size19 { get; } = new(LargeValue);

    /// <summary>Количество точек на доске.</summary>
    public int Area => Value * Value;

    /// <summary>Лимит ходов партии по умолчанию: четыре хода на каждую точку (по два на игрока).</summary>
    /// <remarks>
    /// Ограничение из <c>GO_RULES.md</c>, п. 8: для партий AI — <c>2 × size × size</c> ходов
    /// на игрока, то есть <c>4 × Area</c> на партию. Для доски 9×9 это 324 хода.
    /// </remarks>
    public int DefaultMoveLimit => 4 * Area;

    /// <summary>Возвращает размер в виде «9×9».</summary>
    /// <returns>Сторона доски, повторённая дважды через знак умножения.</returns>
    public override string ToString() => $"{Value}×{Value}";
}

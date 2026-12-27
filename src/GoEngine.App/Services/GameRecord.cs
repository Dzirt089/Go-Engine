namespace GoEngine.App.Services;

using GoEngine.Core;

/// <summary>Одна сыгранная партия в истории игрока.</summary>
/// <remarks>
/// <para>
/// Запись неизменяема: история партий — журнал фактов, и правка старой партии запутала бы
/// статистику. Исход хранится с точки зрения игрока (<see cref="PlayerColor"/>): для партии с ИИ
/// и по сети это цвет самого игрока, для партии с другом за одним устройством — чёрные
/// (у локальной партии двоих игроков один общий журнал).
/// </para>
/// <para>
/// Поля — простые значения, чтобы файл <c>games.json</c> читался человеком; перечисления
/// <see cref="Mode"/> и <see cref="Outcome"/> пишутся именами (<see cref="GameMode"/>,
/// <see cref="GameOutcome"/>), а цвет — именем <see cref="StoneColor"/>.
/// </para>
/// </remarks>
public sealed record GameRecord
{
    /// <summary>Идентификатор записи: уникален в пределах истории.</summary>
    public required string Id { get; init; }

    /// <summary>Когда партия завершилась (UTC).</summary>
    public required DateTimeOffset PlayedAt { get; init; }

    /// <summary>Режим партии: с ИИ, с другом за одним устройством или по сети.</summary>
    public required GameMode Mode { get; init; }

    /// <summary>Сторона доски: 9, 13 или 19.</summary>
    public required int BoardSize { get; init; }

    /// <summary>Коми партии.</summary>
    public double Komi { get; init; }

    /// <summary>Цвет игрока, с точки зрения которого записан <see cref="Outcome"/>.</summary>
    public required StoneColor PlayerColor { get; init; }

    /// <summary>Исход партии с точки зрения игрока.</summary>
    public required GameOutcome Outcome { get; init; }

    /// <summary>Число сделанных ходов (включая пасы).</summary>
    public int MoveCount { get; init; }

    /// <summary>Длительность партии в секундах; 0 — время не учитывалось (сетевая партия).</summary>
    public int DurationSeconds { get; init; }

    /// <summary>Уровень ИИ словами («20 кю», «5 дан») для партии с ИИ; иначе <c>null</c>.</summary>
    public string? Difficulty { get; init; }

    /// <summary>Необязательная заметка к партии.</summary>
    public string? Notes { get; init; }

    /// <summary>Партия личная: в ней есть «я», поэтому она входит в винрейт.</summary>
    public bool IsPersonal => Mode == GameMode.AI || Mode == GameMode.Network;
}

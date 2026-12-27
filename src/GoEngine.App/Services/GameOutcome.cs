namespace GoEngine.App.Services;

using GoEngine.Core;

/// <summary>Исход партии с точки зрения игрока.</summary>
public sealed class GameOutcome : Enumeration
{
    /// <summary>Игрок выиграл.</summary>
    public static GameOutcome Win { get; } = new(1, nameof(Win), "победа");

    /// <summary>Игрок проиграл.</summary>
    public static GameOutcome Loss { get; } = new(2, nameof(Loss), "поражение");

    /// <summary>Ничья.</summary>
    public static GameOutcome Draw { get; } = new(3, nameof(Draw), "ничья");

    /// <summary>Все исходы в порядке показа.</summary>
    public static IReadOnlyList<GameOutcome> All { get; } = [Win, Loss, Draw];

    private GameOutcome(int id, string name, string description)
        : base(id, name, description)
    {
    }
}

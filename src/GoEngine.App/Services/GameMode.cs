namespace GoEngine.App.Services;

using GoEngine.Core;

/// <summary>Режим, в котором сыграна партия.</summary>
/// <remarks>
/// Хранится именем, а не числом: файл истории читается человеком, и перестановка значений
/// не должна менять смысл старых записей (то же правило, что у оформления и системы подсчёта).
/// </remarks>
public sealed class GameMode : Enumeration
{
    /// <summary>Партия с ИИ.</summary>
    public static GameMode AI { get; } = new(1, "AI", "с ИИ");

    /// <summary>Партия с другом за одним устройством.</summary>
    public static GameMode Friend { get; } = new(2, nameof(Friend), "с другом");

    /// <summary>Партия с другом по локальной сети.</summary>
    public static GameMode Network { get; } = new(3, nameof(Network), "по сети");

    /// <summary>Все режимы в порядке показа.</summary>
    public static IReadOnlyList<GameMode> All { get; } = [AI, Friend, Network];

    private GameMode(int id, string name, string description)
        : base(id, name, description)
    {
    }
}

namespace GoEngine.App.Rendering;

using GoEngine.Core;

/// <summary>Материал доски: авто по теме интерфейса или явный выбор.</summary>
/// <remarks>
/// Хранится именем, а не числом: файл настроек читается человеком, и перестановка значений
/// не должна менять смысл уже сохранённого выбора (то же правило, что у <see cref="Services.ThemeChoice"/>).
/// </remarks>
public sealed class BoardMaterial : Enumeration
{
    /// <summary>Авто: светлая тема — тёплый кедр, тёмная — обсидиан и нефрит.</summary>
    public static BoardMaterial Auto { get; } = new(1, nameof(Auto), "как в теме");

    /// <summary>Тёплый кедр — светлый материал доски.</summary>
    public static BoardMaterial Cedar { get; } = new(2, nameof(Cedar), "тёплый кедр");

    /// <summary>Обсидиан и нефрит — тёмный материал доски.</summary>
    public static BoardMaterial Obsidian { get; } = new(3, nameof(Obsidian), "обсидиан и нефрит");

    /// <summary>Все материалы в порядке показа: авто, кедр, обсидиан.</summary>
    public static IReadOnlyList<BoardMaterial> All { get; } = [Auto, Cedar, Obsidian];

    private BoardMaterial(int id, string name, string descriptions)
        : base(id, name, descriptions)
    {
    }
}

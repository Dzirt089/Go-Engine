namespace GoEngine.App.ViewModels;

/// <summary>Восемь зверей-аватаров сетевого лобби.</summary>
/// <remarks>
/// Имя и значок — только для интерфейса; в сеть уходит номер аватара. Ребёнок выбирает
/// картинку, а не печатает имя, поэтому персональных данных в объявлении комнаты нет.
/// Набор и порядок — по макету network: Лисица, Енот, Волк, Заяц, Сова, Барс, Медведь, Выдра.
/// </remarks>
public static class NetworkAvatars
{
    /// <summary>Все доступные аватары.</summary>
    public static IReadOnlyList<AvatarChoice> All { get; } =
    [
        new(0, "Лисица", "🦊"),
        new(1, "Енот", "🦝"),
        new(2, "Волк", "🐺"),
        new(3, "Заяц", "🐰"),
        new(4, "Сова", "🦉"),
        new(5, "Барс", "🐆"),
        new(6, "Медведь", "🐻"),
        new(7, "Выдра", "🦦")
    ];

    /// <summary>Имя аватара по номеру; неизвестный номер — первый аватар.</summary>
    /// <param name="id">Номер аватара.</param>
    /// <returns>Короткое имя, например «Лисица».</returns>
    public static string NameOf(int id) => IsKnown(id) ? All[id].Name : All[0].Name;

    /// <summary>Значок аватара по номеру; неизвестный номер — первый аватар.</summary>
    /// <param name="id">Номер аватара.</param>
    /// <returns>Крупный значок.</returns>
    public static string GlyphOf(int id) => IsKnown(id) ? All[id].Glyph : All[0].Glyph;

    /// <summary>Проверяет, что номер аватара есть в наборе.</summary>
    /// <param name="id">Номер аватара.</param>
    /// <returns><c>true</c>, если аватар с таким номером есть.</returns>
    private static bool IsKnown(int id) => id >= 0 && id < All.Count;
}

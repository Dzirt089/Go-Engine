using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.App.Strength;

/// <summary>Одна партия плана замера силы.</summary>
/// <param name="Index">Номер партии, начиная с нуля.</param>
/// <param name="Seed">Seed партии для Random приложения и KataGo.</param>
/// <param name="Size">Размер доски.</param>
/// <param name="Level">Уровень сложности приложения.</param>
/// <param name="Profile">Профиль Human SL у соперника.</param>
/// <param name="AppIsBlack">Играет ли приложение чёрными.</param>
public sealed record StrengthGame(
    int Index,
    int Seed,
    BoardSize Size,
    DifficultyLevel Level,
    string Profile,
    bool AppIsBlack)
{
    /// <summary>Цвет, которым играет приложение.</summary>
    public StoneColor AppColor => AppIsBlack ? StoneColor.Black : StoneColor.White;
}

/// <summary>План замера: детерминированные партии с чередованием цвета.</summary>
/// <remarks>
/// План чистый и детерминированный: одинаковые настройки дают одинаковые seed и цвета,
/// поэтому повторный запуск той же команды создаёт те же партии. Цвет приложения чередуется:
/// перекос первого хода не превращается в перекос винрейта.
/// </remarks>
public static class StrengthPlan
{
    /// <summary>Строит партии плана.</summary>
    /// <param name="options">Настройки замера.</param>
    /// <returns>Партии в порядке номеров, с чередованием цвета приложения.</returns>
    public static IReadOnlyList<StrengthGame> Create(StrengthOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var games = new List<StrengthGame>(options.Games);

        for (var index = 0; index < options.Games; index++)
        {
            games.Add(new StrengthGame(
                index,
                DeriveSeed(options.Seed, index),
                options.Size,
                options.Level,
                options.Profile,
                index % 2 == 0));
        }

        return games.AsReadOnly();
    }

    /// <summary>Смешивает базовый seed с номером партии.</summary>
    /// <param name="baseSeed">Базовый seed прогона.</param>
    /// <param name="index">Номер партии.</param>
    /// <returns>Неотрицательный seed партии.</returns>
    /// <remarks>
    /// FNV-подобное смешивание вместо <c>GetHashCode</c>: хеш строк рандомизирован между
    /// процессами, а план обязан повторяться. К seed добавляется константа, чтобы партия 0
    /// не совпадала с базовым seed при простом смешивании.
    /// </remarks>
    private static int DeriveSeed(int baseSeed, int index)
    {
        unchecked
        {
            var state = (uint)baseSeed;
            state = Mix(state, 0x9E37_79B9u);
            state = Mix(state, (uint)index);

            return (int)(state & 0x7FFF_FFFF);
        }
    }

    /// <summary>Один шаг смешивания: XOR и умножение на простое число FNV-1a.</summary>
    /// <param name="state">Текущее состояние.</param>
    /// <param name="value">Добавляемое значение.</param>
    /// <returns>Новое состояние.</returns>
    private static uint Mix(uint state, uint value) => (state ^ value) * 16777619u;
}

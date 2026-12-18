using GoEngine.Core;

namespace GoEngine.App.Strength;

/// <summary>Играет одну партию плана замера силы.</summary>
/// <remarks>
/// Интерфейс отделён от настоящего исполнителя с KataGo, чтобы тесты проверяли план,
/// подсчёт и отчёт без запуска внешнего процесса и без многоминутных партий.
/// </remarks>
public interface IStrengthGameRunner
{
    /// <summary>Играет партию плана.</summary>
    /// <param name="game">Партия: размер, уровень, профиль, seed и цвет.</param>
    /// <returns>Итог партии или причина аборта.</returns>
    StrengthGameOutcome Play(StrengthGame game);
}

/// <summary>Результат партии плана: сама партия и её исход.</summary>
/// <param name="Game">Партия плана.</param>
/// <param name="Outcome">Итог партии.</param>
public sealed record StrengthGameResult(StrengthGame Game, StrengthGameOutcome Outcome);

/// <summary>Проводит партии плана и собирает отчёт.</summary>
public sealed class StrengthRunner
{
    private readonly TimeProvider _time;

    /// <summary>Создаёт прогон с часами.</summary>
    /// <param name="timeProvider">Часы для времени прогона; в тестах — подставные.</param>
    public StrengthRunner(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _time = timeProvider;
    }

    /// <summary>Играет все партии плана и собирает отчёт.</summary>
    /// <param name="options">Настройки замера.</param>
    /// <param name="games">Исполнитель партий.</param>
    /// <returns>Отчёт с исходом каждой партии и временем прогона.</returns>
    public StrengthReport Run(StrengthOptions options, IStrengthGameRunner games)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(games);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Games);

        var started = _time.GetTimestamp();
        var plan = StrengthPlan.Create(options);
        var results = new List<StrengthGameResult>(plan.Count);

        foreach (var game in plan)
        {
            results.Add(new StrengthGameResult(game, games.Play(game)));
        }

        return new StrengthReport(options, results.AsReadOnly(), _time.GetElapsedTime(started));
    }
}

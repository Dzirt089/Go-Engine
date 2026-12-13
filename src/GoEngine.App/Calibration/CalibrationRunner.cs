using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.App.Calibration;

/// <summary>Итог одной калибровочной партии: победитель или причина аборта.</summary>
/// <param name="Winner">Победитель; <c>null</c>, если партия прервана.</param>
/// <param name="AbortReason">Причина аборта; <c>null</c>, если партия доиграна.</param>
public readonly record struct CalibrationGameOutcome(StoneColor? Winner, string? AbortReason)
{
    /// <summary>Партия прервана и не говорит о силе уровней.</summary>
    public bool IsAborted => AbortReason is not null;

    /// <summary>Партия доиграна с победителем.</summary>
    /// <param name="winner">Победитель.</param>
    /// <returns>Итог без причины аборта.</returns>
    public static CalibrationGameOutcome Won(StoneColor winner)
    {
        ArgumentNullException.ThrowIfNull(winner);

        return new CalibrationGameOutcome(winner, null);
    }

    /// <summary>Партия прервана с причиной.</summary>
    /// <param name="reason">Понятная причина для отчёта.</param>
    /// <returns>Итог без победителя.</returns>
    public static CalibrationGameOutcome Aborted(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new CalibrationGameOutcome(null, reason);
    }
}

/// <summary>Играет одну партию калибровочного плана.</summary>
/// <remarks>
/// Интерфейс отделён от <see cref="SelfPlayCalibrationGameRunner"/>, чтобы тесты проверяли
/// подсчёт и отчёт без настоящего self-play: матрица — часы, а тесты должны идти секунды.
/// </remarks>
public interface ICalibrationGameRunner
{
    /// <summary>Играет партию плана.</summary>
    /// <param name="game">Партия: пара, seed и цвета.</param>
    /// <returns>Победитель или причина аборта.</returns>
    CalibrationGameOutcome Play(CalibrationGame game);
}

/// <summary>Прогон калибровочной матрицы: план, подсчёт и отчёт.</summary>
public sealed class CalibrationRunner
{
    private readonly TimeProvider _time;

    /// <summary>Создаёт прогон с часами.</summary>
    /// <param name="timeProvider">Часы для времени прогона; в тестах — подставные.</param>
    public CalibrationRunner(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _time = timeProvider;
    }

    /// <summary>Играет план и собирает отчёт.</summary>
    /// <param name="options">Настройки режима.</param>
    /// <param name="games">Исполнитель партий.</param>
    /// <returns>Отчёт с итогами пар, пропущенными уровнями и временем.</returns>
    /// <remarks>
    /// Уровни, которым нужна модель, при её отсутствии не играют: их пары пропускаются,
    /// а имена попадают в отчёт. Ошибка одной партии — аборт с причиной, а не падение прогона.
    /// </remarks>
    public CalibrationReport Run(CalibrationOptions options, ICalibrationGameRunner games)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(games);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Games);

        var unavailable = options.Levels
            .Where(level => level.NeedsNetwork && !options.NeuralModelAvailable)
            .ToArray();
        var available = options.Levels
            .Where(level => !unavailable.Contains(level))
            .ToArray();
        var started = _time.GetTimestamp();
        var pairs = new List<CalibrationPairReport>();

        foreach (var pair in CalibrationPlan.Pairs(available, options.Pairs))
        {
            var blackWins = 0;
            var whiteWins = 0;
            var strongerWins = 0;
            var aborted = 0;
            var reasons = new List<string>();

            for (var index = 0; index < options.Games; index++)
            {
                var game = CalibrationPlan.CreateGame(pair, index, options.Seed);
                var outcome = games.Play(game);

                if (outcome.IsAborted)
                {
                    aborted++;
                    reasons.Add(outcome.AbortReason!);

                    continue;
                }

                if (outcome.Winner is not { } winner || winner.Id == StoneColor.Empty.Id)
                {
                    aborted++;
                    reasons.Add("партия завершилась без победителя");

                    continue;
                }

                if (winner == StoneColor.Black)
                {
                    blackWins++;
                }
                else
                {
                    whiteWins++;
                }

                // Победитель — цвет, а не уровень: сильнейший мог играть и чёрными, и белыми.
                var strongerColor = game.Black == pair.Stronger ? StoneColor.Black : StoneColor.White;

                if (winner == strongerColor)
                {
                    strongerWins++;
                }
            }

            pairs.Add(new CalibrationPairReport(
                pair,
                options.Games,
                blackWins,
                whiteWins,
                strongerWins,
                aborted,
                reasons.AsReadOnly()));
        }

        return new CalibrationReport(
            options,
            pairs.AsReadOnly(),
            unavailable,
            _time.GetElapsedTime(started));
    }
}

/// <summary>Играет калибровочную партию настоящими селекторами через <see cref="AiFactory"/>.</summary>
/// <remarks>
/// Каждый селектор получает <see cref="Random"/> с seed партии: прогон воспроизводим, пока
/// уровень не ограничен временем хода. Уровни с бюджетом по времени зависят от машины — это
/// ограничение самого MCTS, а не калибровки, и отмечено в отчёте задачи.
/// </remarks>
public sealed class SelfPlayCalibrationGameRunner : ICalibrationGameRunner
{
    private readonly BoardSize _size;
    private readonly Komi _komi;
    private readonly IPositionEvaluator? _evaluator;
    private readonly string? _modelsDirectory;

    /// <summary>Создаёт исполнитель партий.</summary>
    /// <param name="size">Размер доски.</param>
    /// <param name="komi">Коми партии.</param>
    /// <param name="evaluator">Оценщик; <c>null</c> — уровни играют без сети.</param>
    /// <param name="modelsDirectory">Каталог моделей; <c>null</c>, если модели нет.</param>
    public SelfPlayCalibrationGameRunner(
        BoardSize size,
        Komi komi,
        IPositionEvaluator? evaluator,
        string? modelsDirectory)
    {
        _size = size;
        _komi = komi;
        _evaluator = evaluator;
        _modelsDirectory = modelsDirectory;
    }

    /// <inheritdoc />
    public CalibrationGameOutcome Play(CalibrationGame game)
    {
        ArgumentNullException.ThrowIfNull(game);

        try
        {
            var black = AiFactory.Create(game.Black, new Random(game.Seed), _size, _evaluator, _modelsDirectory);
            var white = AiFactory.Create(game.White, new Random(game.Seed), _size, _evaluator, _modelsDirectory);
            var result = new SelfPlayHarness().PlayGame(black, white, _size, _komi, game.Seed);

            return result.Result.Winner is { } winner && winner.Id != StoneColor.Empty.Id
                ? CalibrationGameOutcome.Won(winner)
                : CalibrationGameOutcome.Aborted("партия завершилась без победителя");
        }
        catch (Exception exception) when (exception is AiException or DomainException)
        {
            return CalibrationGameOutcome.Aborted(exception.Message);
        }
    }
}

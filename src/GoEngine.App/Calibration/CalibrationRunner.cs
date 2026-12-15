using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.App.Calibration;

/// <summary>Итог одной калибровочной партии: победитель, запас в очках или причина аборта.</summary>
/// <param name="Winner">Победитель; <c>null</c>, если партия прервана.</param>
/// <param name="AbortReason">Причина аборта; <c>null</c>, если партия доиграна.</param>
/// <param name="Margin">Запас в очках с точки зрения сильного уровня; <c>null</c>, если счёта нет.</param>
/// <param name="BlackMargin">Запас в очках с точки зрения чёрных; <c>null</c>, если счёта нет.</param>
public readonly record struct CalibrationGameOutcome(
    StoneColor? Winner,
    string? AbortReason,
    double? Margin,
    double? BlackMargin)
{
    /// <summary>Партия прервана и не говорит о силе уровней.</summary>
    public bool IsAborted => AbortReason is not null;

    /// <summary>Партия доиграна с победителем и, если известен, запасом в очках.</summary>
    /// <param name="winner">Победитель.</param>
    /// <param name="margin">Запас с точки зрения сильного уровня; <c>null</c> — счёта нет.</param>
    /// <param name="blackMargin">Запас с точки зрения чёрных; <c>null</c> — счёта нет.</param>
    /// <returns>Итог без причины аборта.</returns>
    /// <remarks>
    /// Запас приходит уже со знаком сильного уровня: партия знает, каким цветом он играл.
    /// Сдача счёта не даёт, поэтому у доигранной партии запас может быть <c>null</c>.
    /// </remarks>
    public static CalibrationGameOutcome Won(
        StoneColor winner,
        double? margin = null,
        double? blackMargin = null)
    {
        ArgumentNullException.ThrowIfNull(winner);

        return new CalibrationGameOutcome(winner, null, margin, blackMargin);
    }

    /// <summary>Партия прервана с причиной.</summary>
    /// <param name="reason">Понятная причина для отчёта.</param>
    /// <returns>Итог без победителя.</returns>
    public static CalibrationGameOutcome Aborted(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new CalibrationGameOutcome(null, reason, null, null);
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
            var strongerBlackGames = 0;
            var strongerBlackWins = 0;
            var strongerWhiteGames = 0;
            var strongerWhiteWins = 0;
            var marginGames = 0;
            var marginSum = 0.0;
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
                // Счётчики по цветам показывают, не перекошен ли винрейт первым ходом.
                var strongerColor = game.StrongerColor;
                var strongerIsBlack = strongerColor == StoneColor.Black;

                if (strongerIsBlack)
                {
                    strongerBlackGames++;
                }
                else
                {
                    strongerWhiteGames++;
                }

                if (winner == strongerColor)
                {
                    strongerWins++;

                    if (strongerIsBlack)
                    {
                        strongerBlackWins++;
                    }
                    else
                    {
                        strongerWhiteWins++;
                    }
                }

                // Партия со счётом говорит не только «кто», но и «с каким перевесом»:
                // при равном винрейте это единственная различающая метрика.
                if (outcome.Margin is { } margin)
                {
                    marginSum += margin;
                    marginGames++;
                }
            }

            pairs.Add(new CalibrationPairReport(
                pair,
                options.Games,
                blackWins,
                whiteWins,
                strongerWins,
                aborted,
                reasons.AsReadOnly(),
                strongerBlackGames,
                strongerBlackWins,
                strongerWhiteGames,
                strongerWhiteWins,
                marginGames,
                marginGames == 0 ? null : marginSum / marginGames));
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
    /// <summary>Соль seed белых: разводит потоки случайности двух селекторов одной партии.</summary>
    private const int WhiteSeedSalt = 1_000_003;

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
            // Один seed на обе стороны сделал бы их потоки случайных чисел одинаковыми: слабые
            // ступени ошибались бы синхронно, и замер силы смещался. Соль разводит потоки,
            // но остаётся детерминированной: тот же seed партии даёт тот же прогон (T-086).
            var blackSeed = game.Seed;
            var whiteSeed = unchecked(game.Seed + WhiteSeedSalt);
            var black = AiFactory.Create(game.Black, new Random(blackSeed), _size, _evaluator, _modelsDirectory);
            var white = AiFactory.Create(game.White, new Random(whiteSeed), _size, _evaluator, _modelsDirectory);
            var result = new SelfPlayHarness().PlayGame(black, white, _size, _komi, game.Seed);
            var score = result.Result.Score;
            var blackMargin = score is { } value ? value.Black - value.White : (double?)null;

            return result.Result.Winner is { } winner && winner.Id != StoneColor.Empty.Id
                ? CalibrationGameOutcome.Won(winner, game.StrongerMargin(score), blackMargin)
                : CalibrationGameOutcome.Aborted("партия завершилась без победителя");
        }
        catch (Exception exception) when (exception is AiException or DomainException)
        {
            return CalibrationGameOutcome.Aborted(exception.Message);
        }
    }
}

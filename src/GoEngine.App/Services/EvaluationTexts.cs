using System.Globalization;
using GoEngine.AI;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Services;

/// <summary>Тексты оценки позиции и цены хода: общие для разбора партий и партии с ИИ.</summary>
/// <remarks>
/// <para>
/// Формулировки цены хода, оценки и лучшего хода вынесены из <c>ReviewViewModel</c> в одно место:
/// разбор партии и игровой экран обязаны говорить об одном и том же одинаково, а строки
/// не должны расползаться между двумя экранами.
/// </para>
/// <para>
/// Тексты на русском; числа — с десятичной запятой. Отрицательная потеря — прирост, а не «-3,0»;
/// около нуля — «ход оптимален» / «без потерь»; малая потеря вероятности показывается с двумя
/// знаками (0,04%), а не «0,0%» (C2).
/// </para>
/// </remarks>
public static class EvaluationTexts
{
    /// <summary>Честный текст разбора, когда ни цены хода, ни оценки позиции нет.</summary>
    public const string ReviewCostUnavailableText = "Оценка хода недоступна";

    /// <summary>Строка разбора на время фонового расчёта цены и оценки хода.</summary>
    public const string ReviewEvaluatingText = "Оценка хода…";

    /// <summary>Пояснение к цене хода в разборе: короткое, в одну строку панели.</summary>
    public const string ReviewCostHint = "Цена хода — хуже лучшего; меньше — лучше";

    /// <summary>Пояснение к оценке позиции в разборе: короткое, в одну строку панели.</summary>
    public const string ReviewAssessmentHint = "Оценка — вероятность победы стороны, сделавшей ход";

    /// <summary>Оценка позиции недоступна: нет оценщика, модели или сеть не ответила.</summary>
    public const string GameEvaluationUnavailableText = "Оценка недоступна";

    /// <summary>Партия с ИИ: в месте оценки и подсказки пока идёт фоновый расчёт.</summary>
    /// <remarks>
    /// Одно слово на все ожидания партии (оценка позиции, цена хода, подсказка): раньше были
    /// «Оценка…», «Считается…» и «Ищу подсказку…» разной длины, и смена строк меняла высоту
    /// карточки статуса — доска на телефоне сдвигалась. Пока идёт расчёт, пишется это.
    /// </remarks>
    public const string GameCalculationPendingText = "Идёт расчёт";

    /// <summary>Префикс строки оценки позиции в карточке хода: «Оценка: 54% за чёрных».</summary>
    public const string GameEvaluationPrefix = "Оценка";

    /// <summary>Подсказка хода недоступна: нет оценщика, модели или сеть не ответила.</summary>
    public const string HintUnavailableText = "Подсказка недоступна";

    /// <summary>Прочерк вместо значения, которого пока нет.</summary>
    public const string NoValueMark = "—";

    /// <summary>Значение строки «Цена вашего хода», когда цена недоступна.</summary>
    public const string MoveCostUnavailableText = "Недоступно";

    /// <summary>Форматирует число с одним знаком после запятой по-русски.</summary>
    /// <param name="value">Число.</param>
    /// <returns>Строка вида «12,4».</returns>
    public static string FormatNumber(double value) =>
        value.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Форматирует число с двумя знаками после запятой: для малых долей процента.</summary>
    /// <param name="value">Число.</param>
    /// <returns>Строка вида «0,04».</returns>
    public static string FormatNumber2(double value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Переводит вероятность победы в целые проценты: половина округляется вверх.</summary>
    /// <param name="probability">Вероятность от 0 до 1.</param>
    /// <returns>Процент от 0 до 100.</returns>
    public static int WinPercent(double probability) =>
        (int)Math.Round(Math.Clamp(probability, 0.0, 1.0) * 100.0, MidpointRounding.AwayFromZero);

    /// <summary>Цена хода словами по потере в очках.</summary>
    /// <param name="points">Потеря в очках: положительная — сыгранный ход хуже лучшего.</param>
    /// <returns>«0,0 очка — ход оптимален», «+3,0 очка» или «3,2 очка».</returns>
    public static string PointsValue(double points)
    {
        if (Math.Abs(points) < 0.05)
        {
            return "0,0 очка — ход оптимален";
        }

        return points < 0
            ? $"+{FormatNumber(Math.Abs(points))} очка"
            : $"{FormatNumber(points)} очка";
    }

    /// <summary>Цена хода словами по потере вероятности победы.</summary>
    /// <param name="probability">Потеря доли вероятности победы от 0 до 1.</param>
    /// <returns>«без потерь», «+6,0% — шансы на победу выросли» или «40,0% — потеря шансов на победу».</returns>
    public static string WinProbabilityValue(double probability)
    {
        var percent = probability * 100;

        if (Math.Abs(percent) < 0.005)
        {
            return "без потерь";
        }

        var number = Math.Abs(percent) < 0.1 ? FormatNumber2(Math.Abs(percent)) : FormatNumber(Math.Abs(percent));

        return percent < 0
            ? $"+{number}% — шансы на победу выросли"
            : $"{number}% — потеря шансов на победу";
    }

    /// <summary>Строка «Цена хода: …» для панели разбора партии.</summary>
    /// <param name="cost">Цена хода или <c>null</c>, если она ещё не считалась.</param>
    /// <param name="isEvaluating">Идёт ли сейчас фоновый расчёт.</param>
    /// <returns>Текст для панели разбора; пустая строка — показывать нечего.</returns>
    /// <remarks>
    /// Когда очков и вероятности нет, но оценка позиции есть (9×9), строка цены пуста: цену
    /// не показываем, чтобы не выдумывать числа (C2). Честное «оценка хода недоступна» остаётся
    /// только там, где нет ни цены, ни оценки позиции.
    /// </remarks>
    public static string ReviewCostText(ReviewCost? cost, bool isEvaluating) => cost switch
    {
        { LossPoints: { } points } => $"Цена хода: {PointsValue(points)}",
        { LossWinProbability: { } probability } => $"Цена хода: {WinProbabilityValue(probability)}",
        { PositionWinProbability: not null } => string.Empty,
        not null => ReviewCostUnavailableText,
        null when isEvaluating => ReviewEvaluatingText,
        _ => string.Empty
    };

    /// <summary>Строка «Лучший ход …» для панели разбора или пустая, если лучший ход — не точка.</summary>
    /// <param name="move">Лучший ход политики или <c>null</c>.</param>
    /// <returns>«Лучший ход D4» или пустая строка.</returns>
    public static string ReviewBestMoveText(Move? move) =>
        move is { } typed && typed.Type is not null && typed.Type == MoveType.Play
            ? $"Лучший ход {DescribeMove(typed)}"
            : string.Empty;

    /// <summary>Подпись полосы оценки в разборе: «Оценка хода 18 из 25 · 54% за чёрных».</summary>
    /// <param name="moveNumber">Номер хода партии с единицы.</param>
    /// <param name="moveCount">Всего ходов в партии.</param>
    /// <param name="percent">Вероятность победы стороны, сделавшей ход, в процентах.</param>
    /// <param name="color">Цвет стороны, сделавшей ход.</param>
    /// <returns>Подпись полосы оценки.</returns>
    public static string ReviewAssessmentText(int moveNumber, int moveCount, int percent, StoneColor? color) =>
        $"Оценка хода {moveNumber} из {moveCount} · {percent}% {SideInWords(color)}";

    /// <summary>Называет сторону, чьи шансы на победу показывает оценка.</summary>
    /// <param name="color">Цвет стороны.</param>
    /// <returns>«за чёрных», «за белых» или нейтральная формулировка.</returns>
    public static string SideInWords(StoneColor? color) => color == StoneColor.Black
        ? "за чёрных"
        : color == StoneColor.White
            ? "за белых"
            : "за сторону, сделавшую ход";

    /// <summary>Описывает ход словами: координата точки, «пас» или имя другого типа хода.</summary>
    /// <param name="move">Ход партии.</param>
    /// <returns>Координата точки, «пас», имя типа хода или «—» для хода без типа.</returns>
    public static string DescribeMove(Move move)
    {
        if (move.Type == MoveType.Play)
        {
            return move.Point.ToString();
        }

        return move.Type == MoveType.Pass ? "пас" : move.Type?.Name ?? NoValueMark;
    }

    /// <summary>Сторона с большей вероятностью победы словами: «54% за чёрных».</summary>
    /// <param name="blackWinProbability">Вероятность победы чёрных от 0 до 1.</param>
    /// <param name="whiteWinProbability">Вероятность победы белых от 0 до 1.</param>
    /// <returns>Процент лидирующей стороны и её название.</returns>
    /// <remarks>При равных шансах называется чёрная сторона: 50% за чёрных — честная ничья.</remarks>
    public static string LeadingSideLine(double blackWinProbability, double whiteWinProbability) =>
        blackWinProbability >= whiteWinProbability
            ? $"{WinPercent(blackWinProbability)}% за чёрных"
            : $"{WinPercent(whiteWinProbability)}% за белых";

    /// <summary>Строка оценки позиции для карточки хода и мобильной карточки статуса.</summary>
    /// <param name="blackWinProbability">Вероятность победы чёрных от 0 до 1.</param>
    /// <param name="whiteWinProbability">Вероятность победы белых от 0 до 1.</param>
    /// <param name="bestMove">Лучший ход политики или <c>null</c>.</param>
    /// <returns>«Оценка: 54% за чёрных · лучший ход D4» или «Оценка: 54% за белых».</returns>
    public static string GameEvaluationLine(
        double blackWinProbability,
        double whiteWinProbability,
        Move? bestMove)
    {
        var line = $"{GameEvaluationPrefix}: {LeadingSideLine(blackWinProbability, whiteWinProbability)}";

        if (bestMove is { } move && move.Type is not null)
        {
            line += move.Type == MoveType.Play
                ? $" · лучший ход {move.Point}"
                : $" · лучший ход: {DescribeMove(move)}";
        }

        return line;
    }

    /// <summary>Значение строки «Цена вашего хода» без названия хода.</summary>
    /// <param name="cost">Цена сыгранного хода.</param>
    /// <returns>«3,2 очка», «0,0 очка — ход оптимален» или «40,0% — потеря шансов на победу».</returns>
    public static string GameMoveCostValue(MoveCost cost)
    {
        if (cost.LossPoints is { } points)
        {
            return PointsValue(points);
        }

        if (cost.LossWinProbability is { } probability)
        {
            return WinProbabilityValue(probability);
        }

        return cost.PositionWinProbability is { } win
            ? $"{WinPercent(win)}% {SideInWords(cost.PlayedMove.Color)}"
            : string.Empty;
    }

    /// <summary>Строка цены последнего хода игрока для карточки хода.</summary>
    /// <param name="cost">Цена сыгранного хода.</param>
    /// <returns>«Ваш ход D4: 3,2 очка» или пустая строка, если числа нет.</returns>
    public static string GameMoveCostLine(MoveCost cost)
    {
        var value = GameMoveCostValue(cost);

        if (value.Length == 0)
        {
            return string.Empty;
        }

        var move = cost.PlayedMove;
        var subject = move.Type == MoveType.Play
            ? $"Ваш ход {move.Point}"
            : $"Ваш ход ({DescribeMove(move)})";

        return $"{subject}: {value}";
    }

    /// <summary>Короткая подпись хода для строк «Лучший ход» и «Подсказка».</summary>
    /// <param name="move">Ход или <c>null</c>.</param>
    /// <returns>«D4», «пас» или «—».</returns>
    public static string MoveLabel(Move? move) =>
        move is { } typed && typed.Type is not null ? DescribeMove(typed) : NoValueMark;
}

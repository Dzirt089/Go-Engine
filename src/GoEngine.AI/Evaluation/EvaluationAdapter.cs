namespace GoEngine.AI;

using GoEngine.Core;

/// <summary>Адаптер оценки позиции: отказ оценщика превращается в ожидаемый исход.</summary>
/// <remarks>
/// <para>
/// Порт <see cref="IPositionEvaluator.Evaluate"/> не возвращает <see cref="Result{T}"/>: поиск
/// MCTS идёт тысячами итераций, и разбирать отказ на каждой — не выход. Разбору партии наоборот
/// нужен честный исход: падение загруженной сети ONNX не должно ронять разбор (фаза C, C2).
/// </para>
/// <para>
/// Адаптер живёт в <c>AI</c>, а не в <c>Problems</c>: <c>Problems</c> не ссылается на
/// <c>AI.Onnx</c>, и принимать исключения оценщика через <see cref="IPositionEvaluator"/> может
/// так же, как MCTS. Преобразование <c>OnnxEvaluation</c> в <see cref="PositionEvaluation"/>
/// остаётся в реализации порта (<c>OnnxEvaluator</c>), потому что тип <c>OnnxEvaluation</c>
/// объявлен в <c>AI.Onnx</c> и слою <c>AI</c> не виден.
/// </para>
/// </remarks>
public sealed class EvaluationAdapter
{
    private readonly IPositionEvaluator? _evaluator;

    /// <summary>Создаёт адаптер над оценщиком.</summary>
    /// <param name="evaluator">Оценщик позиции; <c>null</c> — оценки нет.</param>
    public EvaluationAdapter(IPositionEvaluator? evaluator) => _evaluator = evaluator;

    /// <summary>Подключён ли оценщик позиции.</summary>
    public bool IsAvailable => _evaluator is not null;

    /// <summary>Оценивает позицию или возвращает причину отказа.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <param name="komi">Коми партии.</param>
    /// <param name="moves">Ходы партии — для плоскостей истории.</param>
    /// <returns>Оценка позиции или причина отказа на русском языке.</returns>
    /// <exception cref="ArgumentNullException">Позиция, цвет или список ходов не заданы.</exception>
    public Result<PositionEvaluation> Evaluate(
        Board board,
        StoneColor toMove,
        Komi komi,
        IReadOnlyList<Move> moves)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(toMove);
        ArgumentNullException.ThrowIfNull(moves);

        if (_evaluator is null)
        {
            return Result<PositionEvaluation>.Fail("Оценщик позиции не подключён.");
        }

        try
        {
            return Result<PositionEvaluation>.Ok(_evaluator.Evaluate(board, toMove, komi, moves));
        }
        catch (AiException exception)
        {
            return Result<PositionEvaluation>.Fail($"Сеть не оценила позицию: {exception.Message}");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Падение нативной библиотеки или порча модели — ожидаемая беда разбора: игрок
            // получает честное «оценка недоступна», а сессия остаётся рабочей (C2).
            return Result<PositionEvaluation>.Fail($"Оценка позиции не удалась: {exception.Message}");
        }
    }
}

using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.App.Diagnostics;

/// <summary>Оценщик, который не перезагружает уже загруженную модель на каждый селектор.</summary>
/// <remarks>
/// <see cref="AiFactory"/> вызывает <see cref="IPositionEvaluator.LoadModelForBoardSize"/>
/// при создании каждого селектора, а <c>OnnxEvaluator</c> на каждый вызов создаёт новую сессию.
/// Калибровка создаёт селекторы на каждую партию — без этой обёртки модель грузилась бы сотни раз
/// и прогон тонул бы в загрузке файла. Оценщик один на прогон и выбран под один размер доски.
/// </remarks>
internal sealed class ModelCachingEvaluator : IPositionEvaluator
{
    private readonly IPositionEvaluator _inner;
    private readonly int _loadedSize;

    /// <summary>Оборачивает оценщик с уже загруженной моделью.</summary>
    /// <param name="inner">Настоящий оценщик.</param>
    /// <param name="loadedSize">Размер доски, под который модель уже загружена.</param>
    public ModelCachingEvaluator(IPositionEvaluator inner, int loadedSize)
    {
        ArgumentNullException.ThrowIfNull(inner);

        _inner = inner;
        _loadedSize = loadedSize;
    }

    /// <inheritdoc />
    public PositionEvaluation Evaluate(
        Board board,
        StoneColor toMove,
        Komi komi,
        IReadOnlyList<Move> moves) =>
        _inner.Evaluate(board, toMove, komi, moves);

    /// <inheritdoc />
    public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) =>
        boardSize == _loadedSize || _inner.LoadModelForBoardSize(boardSize, modelsDirectory);
}

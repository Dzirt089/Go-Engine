namespace GoEngine.AI;

using System.Collections.ObjectModel;
using GoEngine.Core;

/// <summary>Оценка позиции сетью: вероятности ходов и шансы ходящего.</summary>
public readonly record struct PositionEvaluation
{
    private readonly IReadOnlyList<double> _policy;

    /// <summary>Создаёт оценку позиции.</summary>
    /// <param name="policy">Вероятности ходов: точки доски по порядку, затем пас.</param>
    /// <param name="winProbability">Вероятность победы ходящего от 0 до 1.</param>
    /// <param name="boardArea">Число точек доски: индекс паса равен этому числу.</param>
    /// <param name="scoreLead">
    /// Перевес ходящего в очках с учётом коми: положительное значение — ходящий впереди.
    /// <c>null</c> — сеть счёт не считает: у модели нет головы <c>ownership</c> (9×9), и подставлять
    /// ноль вместо неизвестного перевеса нельзя — разбор назвал бы цену ошибки, которой нет.
    /// </param>
    /// <exception cref="ArgumentNullException">Политика не задана.</exception>
    public PositionEvaluation(
        IReadOnlyList<double> policy,
        double winProbability,
        int boardArea,
        double? scoreLead = null)
    {
        ArgumentNullException.ThrowIfNull(policy);

        // Политика приходит массивом или списком; наружу отдаём только обёртку чтения,
        // иначе получатель мог бы изменить чужой вектор вероятностей через приведение типа.
        _policy = policy is IList<double> list
            ? new ReadOnlyCollection<double>(list)
            : Array.AsReadOnly(policy.ToArray());
        WinProbability = winProbability;
        BoardArea = boardArea;
        ScoreLead = scoreLead;
    }

    /// <summary>Вероятности ходов: точки доски по порядку, затем пас.</summary>
    public IReadOnlyList<double> Policy => _policy;

    /// <summary>Вероятность победы ходящего от 0 до 1.</summary>
    public double WinProbability { get; init; }

    /// <summary>Число точек доски: индекс паса равен этому числу.</summary>
    public int BoardArea { get; init; }

    /// <summary>Перевес ходящего в очках с учётом коми или <c>null</c>, если сеть его не считает.</summary>
    public double? ScoreLead { get; init; }

    /// <summary>Индекс паса в векторе вероятностей.</summary>
    public int PassIndex => BoardArea;

    /// <summary>Вероятность хода по индексу: 0, если индекса нет.</summary>
    /// <param name="index">Индекс хода.</param>
    /// <returns>Вероятность от 0 до 1.</returns>
    public double ProbabilityOf(int index) =>
        index >= 0 && index < Policy.Count ? Policy[index] : 0.0;

    /// <summary>Раскладывает оценку на составляющие.</summary>
    /// <param name="policy">Вероятности ходов с пасом в конце.</param>
    /// <param name="winProbability">Вероятность победы ходящего.</param>
    /// <param name="boardArea">Число точек доски.</param>
    /// <param name="scoreLead">Перевес в очках или <c>null</c>.</param>
    public void Deconstruct(
        out IReadOnlyList<double> policy,
        out double winProbability,
        out int boardArea,
        out double? scoreLead)
    {
        policy = Policy;
        winProbability = WinProbability;
        boardArea = BoardArea;
        scoreLead = ScoreLead;
    }
}

/// <summary>Источник оценки позиции для MCTS: нейросеть или её замена в тестах.</summary>
/// <remarks>
/// Порт объявлен в слое <c>AI</c>, а реализация живёт в <c>AI.Onnx</c>: движок не должен
/// зависеть от ONNX Runtime (<c>AGENTS.md</c>, раздел 1). Благодаря этому MCTS с оценкой
/// проверяется на подставном оценщике — быстро и без файла модели.
/// </remarks>
public interface IPositionEvaluator
{
    /// <summary>Оценивает позицию с точки зрения цвета, который ходит.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <param name="komi">Коми партии.</param>
    /// <param name="moves">Ходы партии — для плоскостей истории.</param>
    /// <returns>
    /// Вероятности ходов и шансы ходящего; перевес в очках <c>null</c>, если сеть его не считает.
    /// </returns>
    public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves);

    /// <summary>Загружает модель, подходящую для указанного размера доски.</summary>
    /// <param name="boardSize">Сторона доски: 9, 13 или 19.</param>
    /// <param name="modelsDirectory">Каталог, в котором лежат файлы моделей.</param>
    /// <returns><c>true</c>, если модель для этого размера загружена; иначе <c>false</c>.</returns>
    /// <remarks>
    /// Профили моделей — <c>DECISIONS.md</c>, D-039: у каждого размера доски своя сеть.
    /// Возврат <c>false</c> — ожидаемый исход (профиля или файла нет), а не ошибка: решение
    /// об уровнях принимает вызывающий код.
    /// </remarks>
    public bool LoadModelForBoardSize(int boardSize, string modelsDirectory);
}

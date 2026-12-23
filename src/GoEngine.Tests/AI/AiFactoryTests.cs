using GoEngine.AI;
using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Тесты фабрики селекторов — T-018.</summary>
public sealed class AiFactoryTests
{
    private const int Seed = 20260926;

    /// <summary>Каталог моделей для тестов: файлов в нём нет, наличие модели решает подстановка.</summary>
    private const string ModelsDirectory = "models";

    [Fact]
    public void Factory_Создаёт_Mcts_Селектор_Для_20_Кю()
    {
        // Слабые уровни тоже играют поиском: эвристики выглядели «тупыми» рядом с 15 кю (D-054).
        Assert.IsType<MctsMoveSelector>(AiFactory.Create(DifficultyLevel.Kyu20, new Random(Seed)));
    }

    [Fact]
    public void Factory_Создаёт_Mcts_Селектор_Для_30_Кю()
    {
        Assert.IsType<MctsMoveSelector>(AiFactory.Create(DifficultyLevel.Kyu30, new Random(Seed)));
    }

    [Fact]
    public void Factory_Создаёт_Нейроселектор_Для_5_Кю()
    {
        var selector = AiFactory.Create(
            DifficultyLevel.Kyu5, new Random(Seed), BoardSize.Size9, new FakeEvaluator(), ModelsDirectory);

        Assert.IsType<MctsMoveSelector>(selector);
    }

    [Fact]
    public void Factory_Без_Модели_Для_5_Кю_Бросает()
    {
        Assert.Throws<DomainException>(() => AiFactory.Create(DifficultyLevel.Kyu5, new Random(Seed)));
    }

    [Theory]
    [InlineData("Kyu5")]
    [InlineData("Kyu10")]
    public void Factory_Пробельный_Каталог_Моделей_Бросает(string levelName)
    {
        var level = DifficultyLevel.FromName<DifficultyLevel>(levelName);

        Assert.Throws<ArgumentException>(() => AiFactory.Create(
            level, new Random(Seed), BoardSize.Size9, new FakeEvaluator(), "  "));
    }

    [Fact]
    public void Factory_Недопустимый_Уровень_Бросает()
    {
        Assert.Throws<ArgumentNullException>(() => AiFactory.Create(null!, new Random(Seed)));
    }

    [Fact]
    public void Factory_Без_Источника_Случайности_Бросает()
    {
        Assert.Throws<ArgumentNullException>(() => AiFactory.Create(DifficultyLevel.Kyu20, null!));
    }

    [Fact]
    public void Factory_Вид_Селектора_Соответствует_Уровню()
    {
        var selector = AiFactory.Create(DifficultyLevel.Kyu10, new Random(Seed));

        Assert.IsType<MctsMoveSelector>(selector);
    }

    [Fact]
    public void Factory_Селектор_Играет_Легальный_Ход()
    {
        var game = GameState.NewGame(BoardSize.Size9, Komi.For9x9);
        var selector = AiFactory.Create(DifficultyLevel.Kyu20, new Random(Seed));

        Assert.True(game.Board.IsLegal(selector.SelectMove(game)).IsSuccess);
    }

    [Fact]
    public void Factory_Имя_Селектора_Заполнено()
    {
        Assert.False(string.IsNullOrWhiteSpace(AiFactory.Create(DifficultyLevel.Kyu25, new Random(Seed)).Name));
    }

    /// <summary>Подставная оценка позиции: тестам не нужна модель.</summary>
    private sealed class FakeEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves)
        {
            var area = board.Size.Area;
            var policy = new double[area + 1];
            policy[0] = 1.0;

            return new PositionEvaluation(policy, 0.5, area);
        }

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }
}

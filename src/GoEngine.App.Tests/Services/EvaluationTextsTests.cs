using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Тесты общего форматтера оценки позиции и цены хода.</summary>
public sealed class EvaluationTextsTests
{
    [Fact]
    public void Цена_хода_в_очках_показывает_число_с_запятой()
    {
        var cost = new ReviewCost(0, Move.Play(new Point(4, 4), StoneColor.Black), null, 3.2, null);

        Assert.Equal("Цена хода: 3,2 очка", EvaluationTexts.ReviewCostText(cost, isEvaluating: false));
    }

    [Fact]
    public void Нулевая_потеря_в_очках_называется_оптимальным_ходом()
    {
        var cost = new ReviewCost(0, Move.Play(new Point(4, 4), StoneColor.Black), null, 0.0, null);

        Assert.Equal("Цена хода: 0,0 очка — ход оптимален", EvaluationTexts.ReviewCostText(cost, isEvaluating: false));
    }

    [Fact]
    public void Отрицательная_потеря_в_очках_показывается_приростом()
    {
        var cost = new ReviewCost(0, Move.Play(new Point(4, 4), StoneColor.Black), null, -6.0, null);

        Assert.Equal("Цена хода: +6,0 очка", EvaluationTexts.ReviewCostText(cost, isEvaluating: false));
    }

    [Fact]
    public void Цена_хода_по_вероятности_показывает_потерю_шансов()
    {
        var cost = new ReviewCost(0, Move.Play(new Point(4, 4), StoneColor.Black), null, null, 0.4);

        Assert.Equal("Цена хода: 40,0% — потеря шансов на победу", EvaluationTexts.ReviewCostText(cost, isEvaluating: false));
    }

    [Fact]
    public void Малая_потеря_вероятности_показывается_с_двумя_знаками()
    {
        var cost = new ReviewCost(0, Move.Play(new Point(4, 4), StoneColor.Black), null, null, 0.0004);

        Assert.Equal("Цена хода: 0,04% — потеря шансов на победу", EvaluationTexts.ReviewCostText(cost, isEvaluating: false));
    }

    [Fact]
    public void Нулевая_потеря_вероятности_называется_без_потерь()
    {
        var cost = new ReviewCost(0, Move.Play(new Point(4, 4), StoneColor.Black), null, null, 0.0);

        Assert.Equal("Цена хода: без потерь", EvaluationTexts.ReviewCostText(cost, isEvaluating: false));
    }

    [Fact]
    public void Рост_вероятности_показывается_плюсом()
    {
        var cost = new ReviewCost(0, Move.Play(new Point(4, 4), StoneColor.Black), null, null, -0.06);

        Assert.Equal("Цена хода: +6,0% — шансы на победу выросли", EvaluationTexts.ReviewCostText(cost, isEvaluating: false));
    }

    [Fact]
    public void Оценка_только_позиции_не_показывает_строку_цены()
    {
        var cost = new ReviewCost(0, Move.Play(new Point(4, 4), StoneColor.Black), null, null, null)
        {
            PositionWinProbability = 0.54
        };

        Assert.Equal(string.Empty, EvaluationTexts.ReviewCostText(cost, isEvaluating: false));
    }

    [Fact]
    public void Без_цены_во_время_расчёта_показывается_оценка_хода()
    {
        Assert.Equal("Оценка хода…", EvaluationTexts.ReviewCostText(null, isEvaluating: true));
    }

    [Fact]
    public void Недоступная_цена_показывает_честный_отказ()
    {
        var cost = new ReviewCost(0, Move.Play(new Point(4, 4), StoneColor.Black), null, null, null);

        Assert.Equal("Оценка хода недоступна", EvaluationTexts.ReviewCostText(cost, isEvaluating: false));
    }

    [Fact]
    public void Оценка_корня_называет_лидирующую_сторону_и_лучший_ход()
    {
        var line = EvaluationTexts.GameEvaluationLine(
            0.54,
            0.46,
            Move.Play(new Point(3, 3), StoneColor.Black));

        Assert.Equal("Оценка: 54% за чёрных · лучший ход D4", line);
    }

    [Fact]
    public void Оценка_корня_при_перевесе_белых_называет_белых()
    {
        var line = EvaluationTexts.GameEvaluationLine(
            0.4,
            0.6,
            Move.Play(new Point(3, 3), StoneColor.White));

        Assert.Equal("Оценка: 60% за белых · лучший ход D4", line);
    }

    [Fact]
    public void Оценка_корня_с_пасом_пишет_пас_словами()
    {
        var line = EvaluationTexts.GameEvaluationLine(0.5, 0.5, Move.Pass(StoneColor.Black));

        Assert.Equal("Оценка: 50% за чёрных · лучший ход: пас", line);
    }

    [Fact]
    public void Цена_хода_игрока_называет_ход_и_очки()
    {
        var cost = new MoveCost(
            Move.Play(new Point(3, 3), StoneColor.Black),
            Move.Play(new Point(4, 4), StoneColor.Black),
            3.2,
            null);

        Assert.Equal("Ваш ход D4: 3,2 очка", EvaluationTexts.GameMoveCostLine(cost));
    }

    [Fact]
    public void Цена_хода_игрока_по_вероятности_называет_потерю_шансов()
    {
        var cost = new MoveCost(
            Move.Play(new Point(3, 3), StoneColor.Black),
            null,
            null,
            0.4);

        Assert.Equal("Ваш ход D4: 40,0% — потеря шансов на победу", EvaluationTexts.GameMoveCostLine(cost));
    }

    [Fact]
    public void Оптимальный_ход_игрока_называется_без_потерь()
    {
        var cost = new MoveCost(
            Move.Play(new Point(3, 3), StoneColor.Black),
            null,
            0.0,
            null);

        Assert.Equal("Ваш ход D4: 0,0 очка — ход оптимален", EvaluationTexts.GameMoveCostLine(cost));
    }

    [Fact]
    public void Паc_игрока_показывается_словами()
    {
        var cost = new MoveCost(Move.Pass(StoneColor.Black), null, 3.0, null);

        Assert.Equal("Ваш ход (пас): 3,0 очка", EvaluationTexts.GameMoveCostLine(cost));
    }

    [Fact]
    public void Проценты_округляются_к_целому()
    {
        Assert.Equal(55, EvaluationTexts.WinPercent(0.545));
        Assert.Equal(44, EvaluationTexts.WinPercent(0.444));
        Assert.Equal(100, EvaluationTexts.WinPercent(1.5));
        Assert.Equal(0, EvaluationTexts.WinPercent(-0.2));
    }

    [Fact]
    public void Подпись_хода_называет_точку_пас_или_прочерк()
    {
        Assert.Equal("D4", EvaluationTexts.MoveLabel(Move.Play(new Point(3, 3), StoneColor.Black)));
        Assert.Equal("пас", EvaluationTexts.MoveLabel(Move.Pass(StoneColor.White)));
        Assert.Equal("—", EvaluationTexts.MoveLabel(null));
    }
}

using GoEngine.AI.Onnx;
using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Тесты разбора выходов сети — срез 3 фазы 11 и счёт в очках T-086 (C0).</summary>
/// <remarks>
/// Математика над тензорами проверяется без модели и без рантайма ONNX: разбор отделён
/// от сессии (<c>ModelSession</c>) и от оценщика (<see cref="OnnxEvaluator"/>).
/// Перевес в очках здесь считается на синтетических картах владения: так видно и знак,
/// и коми, и то, что сырые значения проходят через <c>tanh</c>, а не складываются как есть.
/// </remarks>
public sealed class EvaluationReaderTests
{
    /// <summary>Площадь доски 9×9: точек 81, ходов вместе с пасом 82.</summary>
    private const int Area9 = 9 * 9;

    /// <summary>Площадь доски 19×19: точек 361.</summary>
    private const int Area19 = 19 * 19;

    /// <summary>Коми доски 19×19: столько получают белые.</summary>
    private const double Komi19 = 7.5;

    /// <summary>Сырое значение, у которого <c>tanh</c> неотличим от единицы: карта «вся доска за одного».</summary>
    private const float Saturated = 20f;

    [Fact]
    public void Вероятности_Политики_Суммируются_В_Единицу()
    {
        var evaluation = EvaluationReader.Read(
            new RawEvaluation(Logits(Area9 + 1), [1f, 0f, 0f], Area9),
            Komi.For9x9,
            StoneColor.Black);

        Assert.Equal(1.0, evaluation.Policy.Sum(static probability => (double)probability), 0.000001);
    }

    [Fact]
    public void Порядок_Вероятностей_Повторяет_Порядок_Логитов()
    {
        var logits = Logits(Area9 + 1);
        logits[7] = 10f;

        var evaluation = EvaluationReader.Read(new RawEvaluation(logits, [1f, 0f, 0f], Area9), Komi.For9x9, StoneColor.Black);

        Assert.Equal(7, evaluation.BestMove());
        Assert.Equal(evaluation.Policy[7], evaluation.Policy.Max());
    }

    [Fact]
    public void Индекс_Паса_Равен_Площади_Доски()
    {
        var evaluation = EvaluationReader.Read(
            new RawEvaluation(Logits(Area9 + 1), [1f, 0f, 0f], Area9),
            Komi.For9x9,
            StoneColor.Black);

        Assert.Equal(Area9, evaluation.PassIndex);
        Assert.Equal(Area9 + 1, evaluation.Policy.Count);
    }

    [Fact]
    public void Короткая_Политика_Ломает_Инвариант()
    {
        // Ходов вместе с пасом должно быть не меньше площади+1: иначе часть доски без вероятностей.
        Assert.Throws<DomainException>(() => EvaluationReader.Read(
            new RawEvaluation(new float[Area9 - 1], [1f, 0f, 0f], Area9),
            Komi.For9x9,
            StoneColor.Black));
    }

    [Fact]
    public void Доска_Без_Точек_Ломает_Инвариант()
    {
        Assert.Throws<DomainException>(() => EvaluationReader.Read(new RawEvaluation([1f, 2f], [1f, 0f, 0f], 0), Komi.For9x9, StoneColor.Black));
    }

    [Fact]
    public void Пустой_Логит_Исхода_Даёт_Нулевую_Вероятность_Победы()
    {
        // Так выглядит модель без головы исхода: политику читаем, а шансы неизвестны.
        var evaluation = EvaluationReader.Read(new RawEvaluation(Logits(Area9 + 1), [], Area9), Komi.For9x9, StoneColor.Black);

        Assert.Equal(0.0, evaluation.WinProbability);
    }

    [Fact]
    public void Перевес_В_Логитах_Исхода_Читается_Как_Победа()
    {
        var evaluation = EvaluationReader.Read(new RawEvaluation(Logits(Area9 + 1), [10f, 0f, 0f], Area9), Komi.For9x9, StoneColor.Black);

        Assert.True(evaluation.WinProbability > 0.99, $"победа: {evaluation.WinProbability}");
    }

    [Fact]
    public void Отставание_В_Логитах_Исхода_Читается_Как_Поражение()
    {
        var evaluation = EvaluationReader.Read(new RawEvaluation(Logits(Area9 + 1), [0f, 10f, 0f], Area9), Komi.For9x9, StoneColor.Black);

        Assert.True(evaluation.WinProbability < 0.001, $"победа: {evaluation.WinProbability}");
    }

    [Fact]
    public void Карта_Плюс_Единица_Даёт_Чёрным_Площадь_Минус_Коми()
    {
        // tanh(20) в double совпадает с единицей в пределах точности: карта «каждая точка за чёрных».
        var evaluation = ReadCard(Card(Area19, Saturated), Komi.For19x19, StoneColor.Black);

        Assert.Equal(Area19 - Komi19, Lead(evaluation), 0.000001);
    }

    [Fact]
    public void Карта_Минус_Единица_Даёт_Чёрным_Минус_Площадь_Минус_Коми()
    {
        var evaluation = ReadCard(Card(Area19, -Saturated), Komi.For19x19, StoneColor.Black);

        Assert.Equal(-Area19 - Komi19, Lead(evaluation), 0.000001);
    }

    [Fact]
    public void Коми_Сдвигает_Перевес_Ровно_На_Семь_С_Половиной()
    {
        var card = Card(Area19, Saturated);

        var blackWithout = ReadCard(card, new Komi(0), StoneColor.Black);
        var blackWith = ReadCard(card, Komi.For19x19, StoneColor.Black);
        var whiteWithout = ReadCard(card, new Komi(0), StoneColor.White);
        var whiteWith = ReadCard(card, Komi.For19x19, StoneColor.White);

        Assert.Equal(Komi19, Lead(blackWithout) - Lead(blackWith), 0.000001);
        Assert.Equal(Komi19, Lead(whiteWith) - Lead(whiteWithout), 0.000001);
    }

    [Fact]
    public void Без_Карты_Владения_Перевес_Неизвестен()
    {
        // Так выглядит модель 9×9: голов ownership и scoring у неё нет, и счёт честно неизвестен.
        var evaluation = EvaluationReader.Read(
            new RawEvaluation(Logits(Area19 + 1), [1f, 0f, 0f], Area19),
            Komi.For19x19,
            StoneColor.Black);

        Assert.Null(evaluation.ScoreLead);
        Assert.Null(evaluation.ScoringLead);
    }

    [Fact]
    public void Короткая_Карта_Владения_Даёт_Неизвестный_Перевес()
    {
        // Счёт по части доски — не счёт: половина карты выдала бы перевес вдвое меньше настоящего.
        var evaluation = ReadCard(Card(Area19 / 2, Saturated), Komi.For19x19, StoneColor.Black);

        Assert.Null(evaluation.ScoreLead);
    }

    [Fact]
    public void Сырые_Значения_Сжимаются_Тангенсом()
    {
        // Без tanh карта из 2.0 дала бы 722 очка на доске в 361 точку.
        var evaluation = ReadCard(Card(Area19, 2f), new Komi(0), StoneColor.Black);

        Assert.Equal(Area19 * Math.Tanh(2.0), Lead(evaluation), 0.000001);
    }

    [Fact]
    public void Перевес_Не_Выходит_За_Площадь_Доски_С_Комой()
    {
        // Граница ловит забытый tanh: у настоящего перевеса модуль не больше площади плюс коми.
        var lead = Lead(ReadCard(Card(Area19, 2f), Komi.For19x19, StoneColor.Black));

        Assert.True(Math.Abs(lead) <= Area19 + Komi19, $"перевес: {lead:F1}");
    }

    [Fact]
    public void Голова_Scoring_Даёт_Вторую_Сумму_Для_Проверки()
    {
        var card = Card(Area19, Saturated);

        var evaluation = EvaluationReader.Read(
            new RawEvaluation(Logits(Area19 + 1), [1f, 0f, 0f], Area19, card, card),
            Komi.For19x19,
            StoneColor.Black);

        var scoring = evaluation.ScoringLead ?? throw new InvalidOperationException("вторая сумма не посчитана");

        Assert.Equal(Area19, scoring, 0.000001);
    }

    /// <summary>Ровные логиты: до правок все вероятности одинаковы.</summary>
    /// <param name="count">Сколько логитов нужно.</param>
    /// <returns>Массив логитов.</returns>
    private static float[] Logits(int count)
    {
        var logits = new float[count];
        Array.Fill(logits, 1f);

        return logits;
    }

    /// <summary>Сырая карта владения: одно значение на каждую точку доски.</summary>
    /// <param name="area">Число точек доски.</param>
    /// <param name="value">Сырое значение каждой точки.</param>
    /// <returns>Карта владения.</returns>
    private static float[] Card(int area, float value)
    {
        var map = new float[area];
        Array.Fill(map, value);

        return map;
    }

    /// <summary>Собирает оценку по карте владения на доске 19×19.</summary>
    /// <param name="card">Сырая карта владения.</param>
    /// <param name="komi">Коми партии.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <returns>Оценка позиции.</returns>
    private static OnnxEvaluation ReadCard(float[] card, Komi komi, StoneColor toMove) =>
        EvaluationReader.Read(new RawEvaluation(Logits(Area19 + 1), [1f, 0f, 0f], Area19, card), komi, toMove);

    /// <summary>Возвращает перевес в очках; отсутствие перевеса — сбой теста, а не ожидаемый исход.</summary>
    /// <param name="evaluation">Оценка позиции.</param>
    /// <returns>Перевес ходящего в очках.</returns>
    private static double Lead(OnnxEvaluation evaluation) =>
        evaluation.ScoreLead ?? throw new InvalidOperationException("перевес в очках не посчитан");
}

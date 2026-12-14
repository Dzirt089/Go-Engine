using GoEngine.Core;

namespace GoEngine.AI.Onnx;

/// <summary>Разбирает сырые выходы сети: проверяет форму, считает вероятности и перевес в очках.</summary>
/// <remarks>
/// Отделено от сессии (<see cref="ModelSession"/>) и от оценщика (<see cref="OnnxEvaluator"/>):
/// здесь только математика над тензорами, поэтому её можно проверить тестами без модели и без
/// рантайма ONNX. Порядок значений задан моделью: сначала ходы первого канала политики, затем
/// вспомогательные головы; логит исхода — три значения (победа, поражение, ничья).
/// <para>
/// Перевес в очках считается по карте владения: голова <c>ownership</c> отдаёт сырые значения,
/// поэтому каждое сжимается гиперболическим тангенсом (<c>tanh</c>): без него сумма логитов
/// не имеет смысла очков и легко выходит за площадь доски. Знак карты — за цвет, который ходит
/// (как у головы <c>value</c>, D-033), значит сумма и есть его перевес без коми.
/// </para>
/// </remarks>
internal static class EvaluationReader
{
    /// <summary>Собирает оценку позиции из сырых выходов.</summary>
    /// <param name="raw">Логиты политики и исхода, карты владения, площадь доски.</param>
    /// <param name="komi">Коми партии: прибавляется белым.</param>
    /// <param name="toMove">Цвет, который ходит: перевес считается с его точки зрения.</param>
    /// <returns>Оценка с вероятностями ходов и перевесом в очках.</returns>
    /// <exception cref="DomainException">
    /// Модель вернула политику короче доски: ходов+пас должно быть не меньше, чем площадь+1.
    /// </exception>
    /// <remarks>
    /// Карта владения необязательна: у модели 9×9 головы <c>ownership</c> нет, и <c>ScoreLead</c>
    /// тогда <c>null</c>. Короткая карта тоже даёт <c>null</c>: счёт по части доски — не счёт,
    /// а ошибку формы, которую незачем выдавать за оценку.
    /// </remarks>
    public static OnnxEvaluation Read(RawEvaluation raw, Komi komi, StoneColor toMove)
    {
        ArgumentNullException.ThrowIfNull(toMove);

        if (raw.BoardArea <= 0)
        {
            throw new DomainException($"Сеть оценена на доске без точек: площадь {raw.BoardArea}.");
        }

        var count = raw.BoardArea + 1;

        if (raw.PolicyLogits.Length < count)
        {
            throw new DomainException(
                $"Сеть вернула политику короче доски: {raw.PolicyLogits.Length} значений на {count} ходов.");
        }

        var policy = Softmax.Over(raw.PolicyLogits, count);
        var ownership = SumOwnership(raw.Ownership, raw.BoardArea);
        var scoring = SumOwnership(raw.Scoring, raw.BoardArea);

        // Коми принадлежит белым: чёрным оно вычитается, белым прибавляется. Перевес обоих цветов
        // на одной позиции тогда ровно противоположен по знаку — это и проверяет тест.
        var scoreLead = ownership is { } sum
            ? sum + (toMove == StoneColor.White ? komi.Value : -komi.Value)
            : (double?)null;

        return new OnnxEvaluation(policy.AsReadOnly(), raw.ValueLogits.AsReadOnly(), raw.BoardArea, scoreLead, scoring);
    }

    /// <summary>Считает перевес по карте владения: сумму <c>tanh</c> сырых значений.</summary>
    /// <param name="map">Сырая карта владения: по значению на точку доски, порядок — как у политики.</param>
    /// <param name="area">Число точек доски.</param>
    /// <returns>Перевес в очках без коми или <c>null</c>, если карты нет или она короче доски.</returns>
    private static double? SumOwnership(float[]? map, int area)
    {
        if (map is null || map.Length < area)
        {
            return null;
        }

        var sum = 0.0;

        for (var index = 0; index < area; index++)
        {
            sum += Math.Tanh(map[index]);
        }

        return sum;
    }
}

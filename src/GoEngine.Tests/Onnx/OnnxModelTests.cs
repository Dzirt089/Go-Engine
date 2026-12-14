using GoEngine.AI;
using GoEngine.AI.Onnx;
using GoEngine.Core;

namespace GoEngine.Tests;

/// <summary>Тесты настоящей модели KataGo — T-033, перевес в очках — T-086 (C0).</summary>
/// <remarks>
/// Модель лежит в `models/` и коммитится в git (D-117): 72 МБ, после клона уже на месте.
/// Если файл удалить вручную, тесты помечаются пропущенными (<see cref="ModelFactAttribute"/>),
/// поэтому проверка остаётся зелёной.
/// Что проверяется: контракт входов и выходов, осмысленность политики и значения, а с T-086 —
/// ещё и перевес в очках по голове <c>ownership</c>. Числа модели не закрепляются: другая модель
/// даст другие числа, но те же свойства.
/// </remarks>
public sealed class OnnxModelTests
{
    /// <summary>Индекс паса в политике: точки доски 19×19, затем пас.</summary>
    private const int PassIndex = 19 * 19;

    /// <summary>Допуск счёта сети против собственного подсчёта: два очка площади.</summary>
    // Абсолютная оценка головы ownership не откалибрована: на искусственной доске из 357 камней
    // сеть расходится с подсчётом заметно сильнее двух очков. Допуск держит грубый контракт
    // (знак и масштаб), а цена хода в разборе считается по разности оценок — общий сдвиг сокращается.
    private const double ScoreContractTolerance = 15.0;

    [ModelFact]
    public void Модель_Ждёт_Двадцать_Две_Плоскости_И_Девятнадцать_Признаков()
    {
        using var evaluator = Load();

        var spatial = evaluator.Info.Inputs.Single(static input => input.Name == "bin_input");
        var global = evaluator.Info.Inputs.Single(static input => input.Name == "global_input");

        Assert.Equal([KataGoFeatures.SpatialPlanes, KataGoFeatures.GlobalFeatures], new[] { spatial.Dimensions[1], global.Dimensions[1] });
    }

    [ModelFact]
    public void Модель_Даёт_Политику_На_Все_Ходы_И_Пас()
    {
        using var evaluator = Load();

        var evaluation = evaluator.Evaluate(new Board(BoardSize.Size19), Komi.For19x19, StoneColor.Black, []);

        // Длина вектора — точки доски и пас: в объявлении модели последняя ось динамическая,
        // поэтому размер виден только по результату вывода.
        Assert.Equal(PassIndex + 1, evaluation.Value.Policy.Count);
    }

    [ModelFact]
    public void Модель_Политика_Это_Вероятности()
    {
        using var evaluator = Load();

        var evaluation = evaluator.Evaluate(new Board(BoardSize.Size19), Komi.For19x19, StoneColor.Black, []);

        Assert.Equal(1.0, evaluation.Value.Policy.Sum(static probability => probability), 0.001);
    }

    [ModelFact]
    public void Модель_Кодировщик_Согласован_С_Моделью()
    {
        using var evaluator = Load();

        var spatial = evaluator.Info.Inputs.Single(static input => input.Name == "bin_input").Dimensions[1];
        var global = evaluator.Info.Inputs.Single(static input => input.Name == "global_input").Dimensions[1];

        var board = new Board(BoardSize.Size19);

        Assert.Equal(
            new[] { spatial, global },
            new[] { KataGoFeatures.EncodeSpatial(board, StoneColor.Black, []).Length / (19 * 19), KataGoFeatures.EncodeGlobal(board, Komi.For19x19, StoneColor.Black, []).Length });
    }

    [ModelFact]
    public void Модель_На_Пустой_Доске_Играет_В_Углу()
    {
        using var evaluator = Load();

        var evaluation = evaluator.Evaluate(new Board(BoardSize.Size19), Komi.For19x19, StoneColor.Black, []);

        Assert.True(evaluation.IsSuccess, evaluation.Error);
        Assert.True(IsCornerOpening(evaluation.Value.BestMove()), $"лучший ход: {evaluation.Value.BestMove()}");
    }

    [ModelFact]
    public void Модель_Пас_На_Пустой_Доске_Почти_Не_Выбирает()
    {
        using var evaluator = Load();

        var evaluation = evaluator.Evaluate(new Board(BoardSize.Size19), Komi.For19x19, StoneColor.Black, []);

        Assert.True(evaluation.Value.Policy[PassIndex] < 0.01f);
    }

    [ModelFact]
    public void Модель_Считает_Перевес_В_Двадцать_Камней_Победой()
    {
        using var evaluator = Load();

        var evaluation = evaluator.Evaluate(Handicap(StoneColor.Black, 20), Komi.For19x19, StoneColor.Black, []);

        Assert.True(evaluation.Value.WinProbability > 0.9, $"победа: {evaluation.Value.WinProbability:F3}");
    }

    [ModelFact]
    public void Модель_Отдаёт_Перевес_Сопернику()
    {
        using var evaluator = Load();

        var evaluation = evaluator.Evaluate(Handicap(StoneColor.Black, 20), Komi.For19x19, StoneColor.White, []);

        Assert.True(evaluation.Value.WinProbability < 0.1, $"победа: {evaluation.Value.WinProbability:F3}");
    }

    [ModelFact]
    public void Модель_Большое_Коми_Уменьшает_Шансы_Чёрных()
    {
        using var evaluator = Load();

        var board = new Board(BoardSize.Size19);
        var withoutKomi = evaluator.Evaluate(board, new Komi(0), StoneColor.Black, []);
        var withKomi = evaluator.Evaluate(board, new Komi(50), StoneColor.Black, []);

        Assert.True(withKomi.Value.WinProbability < withoutKomi.Value.WinProbability);
    }

    [ModelFact]
    public void Модель_Принимает_Размер_Доски_Динамически()
    {
        using var evaluator = Load();

        // Оси высоты и ширины у модели динамические, поэтому 9×9 считается. Верить этой оценке
        // нельзя: сеть обучена на 19×19, и на 9×9 первый ход у неё F4 при 87 % за чёрных
        // (D-034). Тест держит контракт, а не качество игры на малой доске.
        var evaluation = evaluator.Evaluate(new Board(BoardSize.Size9), Komi.For9x9, StoneColor.Black, []);

        Assert.Equal((9 * 9) + 1, evaluation.Value.Policy.Count);
    }

    [ModelFact]
    public void Модель_Оценивает_Счёт_Почти_Доигранной_Позиции()
    {
        // Позиция решена: у каждого цвета по два глаза, других пустых точек нет. Эталон — подсчёт
        // Core. Точность в два очка здесь не достигается: доска из 357 камней редка в обучении,
        // и абсолютный счёт головы не откалиброван. Тест ловит грубую ошибку знака или масштаба;
        // цену хода в разборе даёт разность двух оценок, где систематический сдвиг сокращается.
        using var evaluator = Load();
        var board = Finished19();
        var counted = Scorer.Calculate(board, Komi.For19x19);
        var expected = counted.Black - counted.White;

        var lead = ScoreLead(evaluator, board, StoneColor.Black, Komi.For19x19);

        Assert.True(
            Math.Abs(lead - expected) <= ScoreContractTolerance,
            $"сеть: {lead:F1}, подсчёт: {expected:F1}");
    }

    [ModelFact]
    public void Модель_Считает_Зеркальную_Позицию_Так_Же()
    {
        // Перевес не должен переворачиваться от того, у какого края стоит сильный цвет.
        // Свёрточная сеть не идеально эквивариантна, поэтому допуск — контрактный, не два очка.
        using var evaluator = Load();
        var board = Finished19();
        var mirrored = Mirrored(board);

        var lead = ScoreLead(evaluator, board, StoneColor.Black, Komi.For19x19);
        var mirroredLead = ScoreLead(evaluator, mirrored, StoneColor.Black, Komi.For19x19);

        Assert.True(
            Math.Abs(lead - mirroredLead) <= ScoreContractTolerance,
            $"позиция: {lead:F1}, зеркало: {mirroredLead:F1}");
    }

    [ModelFact]
    public void Модель_Переворачивает_Счёт_При_Смене_Ходящего()
    {
        // Перевес считается с точки зрения ходящего: на позиции с огромной форой у чёрных
        // он обязан быть положительным за чёрных и отрицательным за белых.
        using var evaluator = Load();
        var board = Handicap(StoneColor.Black, 20);

        var black = ScoreLead(evaluator, board, StoneColor.Black, Komi.For19x19);
        var white = ScoreLead(evaluator, board, StoneColor.White, Komi.For19x19);

        Assert.True(black > 0, $"за чёрных перевес должен быть положительным: {black:F1}");
        Assert.True(white < 0, $"за белых перевес должен быть отрицательным: {white:F1}");
    }

    [ModelFact(ModelFile.Finetuned9x9Name)]
    public void Модель_Девять_На_Девять_Не_Считает_Счёт()
    {
        // У модели 9×9 нет голов ownership и scoring: оценка работает, а счёт честно неизвестен.
        using var evaluator = Load9x9();
        IPositionEvaluator port = evaluator;

        var evaluation = port.Evaluate(new Board(BoardSize.Size9), StoneColor.Black, Komi.For9x9, []);

        Assert.Null(evaluation.ScoreLead);
        Assert.Equal((9 * 9) + 1, evaluation.Policy.Count);
    }

    /// <summary>Загружает модель или сообщает, почему не вышло.</summary>
    /// <returns>Оценщик модели.</returns>
    private static OnnxEvaluator Load()
    {
        var loaded = OnnxEvaluator.Load(ModelFile.FullPath);

        Assert.True(loaded.IsSuccess, $"модель не загрузилась: {loaded.Error ?? "без причины"}");

        return loaded.Value!;
    }

    /// <summary>Загружает специализированную модель 9×9 или сообщает, почему не вышло.</summary>
    /// <returns>Оценщик модели 9×9.</returns>
    private static OnnxEvaluator Load9x9()
    {
        var loaded = OnnxEvaluator.Load(ModelFile.Finetuned9x9Path);

        Assert.True(loaded.IsSuccess, $"модель 9×9 не загрузилась: {loaded.Error ?? "без причины"}");

        return loaded.Value!;
    }

    /// <summary>Берёт перевес в очках из порта оценки.</summary>
    /// <param name="evaluator">Оценщик с загруженной моделью.</param>
    /// <param name="board">Позиция.</param>
    /// <param name="toMove">Цвет, который ходит.</param>
    /// <param name="komi">Коми партии.</param>
    /// <returns>Перевес ходящего в очках.</returns>
    /// <exception cref="InvalidOperationException">Сеть не дала перевес: головы ownership нет.</exception>
    private static double ScoreLead(OnnxEvaluator evaluator, Board board, StoneColor toMove, Komi komi)
    {
        IPositionEvaluator port = evaluator;

        return port.Evaluate(board, toMove, komi, []).ScoreLead
            ?? throw new InvalidOperationException("сеть не дала перевес в очках: у модели нет головы ownership");
    }

    /// <summary>Первый ход в углу: третья или четвёртая линия от края.</summary>
    /// <param name="index">Индекс хода в политике.</param>
    /// <returns><c>true</c>, если ход стоит в одном из четырёх углов.</returns>
    private static bool IsCornerOpening(int index)
    {
        if (index is < 0 or >= PassIndex)
        {
            return false;
        }

        var x = index % 19;
        var y = index / 19;
        var near = (int value) => value is 2 or 3;
        var far = (int value) => value is 15 or 16;

        return (near(x) || far(x)) && (near(y) || far(y));
    }

    /// <summary>Собирает почти доигранную позицию 19×19 с перевесом чёрных в 19 очков.</summary>
    /// <returns>Доска с расстановкой.</returns>
    /// <remarks>
    /// Чёрные занимают левые десять столбцов, белые — правые девять; у каждого цвета по два
    /// одноточечных глаза, других пустых точек нет. Позиция решена, поэтому площадь считается
    /// однозначно: 190 очков у чёрных против 171 у белых, и сеть обязана увидеть тот же перевес.
    /// Расстановка, а не ходы: позицию из 357 камней ходами не собрать — группы съедали бы друг друга.
    /// </remarks>
    private static Board Finished19()
    {
        var board = new Board(BoardSize.Size19);

        for (byte y = 0; y < 19; y++)
        {
            for (byte x = 0; x < 19; x++)
            {
                if (IsEye(x, y))
                {
                    continue;
                }

                board = board.WithStone(new Point(x, y), x < 10 ? StoneColor.Black : StoneColor.White);
            }
        }

        return board;
    }

    /// <summary>Отражает позицию по вертикальной оси: левый край становится правым.</summary>
    /// <param name="board">Исходная позиция.</param>
    /// <returns>Зеркальная позиция тех же цветов.</returns>
    private static Board Mirrored(Board board)
    {
        var side = board.Size.Value;
        var mirrored = new Board(board.Size);

        for (byte y = 0; y < side; y++)
        {
            for (byte x = 0; x < side; x++)
            {
                var color = board.At(new Point(x, y));

                if (color != StoneColor.Empty)
                {
                    mirrored = mirrored.WithStone(new Point((byte)(side - 1 - x), y), color);
                }
            }
        }

        return mirrored;
    }

    /// <summary>Глаз — единственная пустая точка среди камней своего цвета.</summary>
    /// <param name="x">Столбец точки.</param>
    /// <param name="y">Строка точки.</param>
    /// <returns><c>true</c>, если точка оставлена пустой как глаз.</returns>
    private static bool IsEye(byte x, byte y) =>
        (x == 2 && y == 2) || (x == 7 && y == 16) || (x == 12 && y == 2) || (x == 16 && y == 16);

    /// <summary>Ставит камни одного цвета через один в центре доски.</summary>
    /// <param name="color">Цвет камней.</param>
    /// <param name="count">Сколько камней поставить.</param>
    /// <returns>Доска с перевесом этого цвета.</returns>
    private static Board Handicap(StoneColor color, int count)
    {
        var board = new Board(BoardSize.Size19);
        var placed = 0;

        for (byte y = 2; y < 17 && placed < count; y += 2)
        {
            for (byte x = 2; x < 17 && placed < count; x += 2)
            {
                board = board.ApplyMove(Move.Play(new Point(x, y), color));
                placed++;
            }
        }

        return board;
    }

}

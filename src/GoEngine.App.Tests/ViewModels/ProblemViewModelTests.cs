using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Problems;

namespace GoEngine.App.Tests;

/// <summary>Тесты модели представления режима задач: вердикты, подсказка, отмена, переходы.</summary>
/// <remarks>
/// Проверки идут по встроенной библиотеке задач: режим должен работать с настоящими задачами,
/// а не с выдуманными в тесте. Верный ход берётся из принимаемых ходов текущей позиции — тот же
/// набор, на который опирается подсказка (правило согласованности, <c>PROBLEMS.md</c>).
/// </remarks>
public sealed class ProblemViewModelTests
{
    [Fact]
    public void Библиотека_Задач_Не_Пуста_И_Модель_Её_Показывает()
    {
        var model = new ProblemViewModel();

        Assert.NotEmpty(model.Problems);
        Assert.Equal(model.Problems.Count, model.Labels.Count);
        Assert.Equal(0, model.SelectedIndex);
        Assert.Equal(model.Problems[0].Id, model.Current.Id);
        Assert.Equal($"Задача 1 из {model.Problems.Count}", model.StatusText);
    }

    [Fact]
    public void Категории_Всех_Встроенных_Задач_Верны()
    {
        var model = new ProblemViewModel();
        Dictionary<string, string> expected = new(StringComparer.Ordinal)
        {
            ["ts-001"] = "Атари",
            ["ts-002"] = "Жизнь и смерть",
            ["ts-003"] = "Жизнь и смерть",
            ["ts-004"] = "Жизнь и смерть",
            ["ts-005"] = "Жизнь и смерть",
            ["ts-006"] = "Жизнь и смерть",
            ["ts-007"] = "Жизнь и смерть",
            ["ts-008"] = "Ко-борьба",
            ["ts-009"] = "Жизнь и смерть",
            ["ts-010"] = "Атари",
            ["ts-011"] = "Жизнь и смерть",
            ["ts-012"] = "Атари",
            ["ts-013"] = "Жизнь и смерть",
            ["ts-014"] = "Жизнь и смерть",
            ["ts-015"] = "Жизнь и смерть",
            ["ts-016"] = "Жизнь и смерть",
            ["ts-017"] = "Жизнь и смерть",
            ["ts-018"] = "Жизнь и смерть",
            ["ts-019"] = "Жизнь и смерть",
            ["ts-020"] = "Жизнь и смерть",
            ["ts-021"] = "Жизнь и смерть",
            ["ts-022"] = "Жизнь и смерть",
            ["ts-023"] = "Жизнь и смерть",
            ["ts-024"] = "Жизнь и смерть",
            ["ts-025"] = "Жизнь и смерть",
            ["ts-026"] = "Жизнь и смерть",
            ["ts-027"] = "Жизнь и смерть",
            ["ts-028"] = "Жизнь и смерть",
            ["ts-029"] = "Жизнь и смерть",
            ["ts-030"] = "Жизнь и смерть",
            ["ts-031"] = "Ко-борьба",
            ["ts-032"] = "Жизнь и смерть",
            ["ts-033"] = "Жизнь и смерть",
            ["ts-034"] = "Жизнь и смерть",
            ["ts-035"] = "Жизнь и смерть",
            ["ts-036"] = "Жизнь и смерть"
        };

        Assert.Equal(expected.Count, model.Problems.Count);

        for (var index = 0; index < model.Problems.Count; index++)
        {
            model.Select(index);
            var id = model.Problems[index].Id;
            var category = expected[id];

            Assert.Equal(category, model.ProblemCategory);
            Assert.Equal($"ЗАДАЧА {index + 1} · {category.ToUpperInvariant()}", model.ProblemEyebrow);
            Assert.Equal($"Задача {index + 1}", model.ProblemHeading);
        }

        Assert.Equal("ЗАДАЧА 3 · ЖИЗНЬ И СМЕРТЬ", EyebrowOf(model, "ts-003"));
        Assert.Equal("ЗАДАЧА 5 · ЖИЗНЬ И СМЕРТЬ", EyebrowOf(model, "ts-005"));
        Assert.Equal("ЗАДАЧА 6 · ЖИЗНЬ И СМЕРТЬ", EyebrowOf(model, "ts-006"));
        Assert.Equal("ЗАДАЧА 18 · ЖИЗНЬ И СМЕРТЬ", EyebrowOf(model, "ts-018"));
        Assert.Equal("ЗАДАЧА 8 · КО-БОРЬБА", EyebrowOf(model, "ts-008"));
        Assert.Equal("ЗАДАЧА 1 · АТАРИ", EyebrowOf(model, "ts-001"));
    }

    /// <summary>Надзаголовок задачи по её идентификатору в библиотеке.</summary>
    /// <param name="model">Модель задач.</param>
    /// <param name="id">Идентификатор задачи.</param>
    /// <returns>Надзаголовок выбранной задачи.</returns>
    private static string EyebrowOf(ProblemViewModel model, string id)
    {
        for (var index = 0; index < model.Problems.Count; index++)
        {
            if (model.Problems[index].Id == id)
            {
                model.Select(index);
                return model.ProblemEyebrow;
            }
        }

        throw new InvalidOperationException($"Задача {id} не найдена.");
    }

    [Fact]
    public void Пустой_Список_Задач_Отвергается()
    {
        Assert.Throws<ArgumentException>(() => new ProblemViewModel([]));
    }

    [Fact]
    public void Промах_По_Занятой_Точке_Ничего_Не_Меняет()
    {
        var model = new ProblemViewModel();
        var occupied = model.Board.OccupiedPoints(StoneColor.Black).First();
        var before = Snapshot(model.Board);

        model.Play(occupied);

        Assert.Equal(before, Snapshot(model.Board));
        Assert.Equal(string.Empty, model.Verdict);
        Assert.Null(model.LastMove);
    }

    [Fact]
    public void Верный_Ход_Принимается_И_Задача_Доводится_До_Конца()
    {
        var model = new ProblemViewModel();
        var solved = false;

        for (var step = 0; step < 8 && !solved; step++)
        {
            Assert.True(model.CanHint, "У задачи нет принимаемого хода — библиотека повреждена.");

            model.ShowHint();
            Assert.StartsWith("Подсказка:", model.Verdict, StringComparison.Ordinal);

            var accepted = model.AcceptedMoves[0];
            model.Play(accepted.Point);

            solved = model.IsSolved;
            Assert.True(
                model.Verdict.StartsWith(ProblemViewModel.SolvedText, StringComparison.Ordinal)
                || model.Verdict.StartsWith(ProblemViewModel.CorrectText, StringComparison.Ordinal),
                $"Неожиданный вердикт после верного хода: {model.Verdict}");
        }

        Assert.True(solved, "Задача не доведена до конца по собственной подсказке.");
        Assert.StartsWith(ProblemViewModel.SolvedText, model.Verdict, StringComparison.Ordinal);
        Assert.False(model.CanHint);
    }

    [Fact]
    public void Неверный_Ход_Не_Меняет_Позицию_И_Объясняет_Себя()
    {
        var model = new ProblemViewModel();
        var before = Snapshot(model.Board);
        var far = FarEmptyPoint(model);

        model.Play(far);

        Assert.Equal(ProblemViewModel.WrongText, model.Verdict);
        Assert.Equal(before, Snapshot(model.Board));
        Assert.Null(model.LastMove);
        Assert.False(model.IsSolved);
    }

    [Fact]
    public void Подсказка_Называет_Первый_Принимаемый_Ход()
    {
        var model = new ProblemViewModel();
        var accepted = model.AcceptedMoves[0];

        Assert.True(model.CanHint);

        model.ShowHint();

        var label = BoardCoordinates.Label(accepted.Point, model.Current.Size);
        Assert.Equal($"Подсказка: {label}", model.Verdict);
    }

    [Fact]
    public void Отмена_Возвращает_Начальную_Позицию()
    {
        var model = new ProblemViewModel();
        var start = Snapshot(model.Board);

        model.Play(model.AcceptedMoves[0].Point);
        Assert.True(model.CanBack);

        model.Back();

        Assert.Equal(start, Snapshot(model.Board));
        Assert.False(model.CanBack);
        Assert.Equal(string.Empty, model.Verdict);
        Assert.Null(model.LastMove);
    }

    [Fact]
    public void Заново_Возвращает_Задачу_В_Начало()
    {
        var model = new ProblemViewModel();
        var start = Snapshot(model.Board);

        model.Play(model.AcceptedMoves[0].Point);
        model.ShowHint();

        model.Reset();

        Assert.Equal(start, Snapshot(model.Board));
        Assert.Equal(string.Empty, model.Verdict);
        Assert.False(model.CanBack);
        Assert.False(model.IsSolved);
    }

    [Fact]
    public void Переходы_По_Задачам_Меняют_Позицию_И_Доступность_Кнопок()
    {
        var model = new ProblemViewModel();

        Assert.False(model.CanGoPrevious);
        Assert.True(model.CanGoNext);

        var first = Snapshot(model.Board);

        model.Next();

        Assert.Equal(1, model.SelectedIndex);
        Assert.True(model.CanGoPrevious);
        Assert.NotEqual(model.Problems[0].Id, model.Current.Id);
        Assert.NotEqual(first, Snapshot(model.Board));

        model.Previous();

        Assert.Equal(0, model.SelectedIndex);
        Assert.False(model.CanGoPrevious);
        Assert.Equal(first, Snapshot(model.Board));

        model.Select(model.Problems.Count - 1);

        Assert.False(model.CanGoNext);
        Assert.Equal(model.Problems.Count - 1, model.SelectedIndex);
    }

    [Fact]
    public void Выбор_Задачи_В_Списке_Начинает_Её_Сначала()
    {
        var model = new ProblemViewModel();

        model.Play(model.AcceptedMoves[0].Point);
        Assert.True(model.CanBack);

        model.SelectedIndex = 2;

        Assert.Equal(2, model.SelectedIndex);
        Assert.False(model.CanBack);
        Assert.Equal(string.Empty, model.Verdict);
        Assert.Equal(model.Problems[2].Id, model.Current.Id);
    }

    [Fact]
    public void Смена_Задачи_Сообщает_Об_Изменениях()
    {
        var model = new ProblemViewModel();
        List<string> changed = [];

        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        model.Next();

        Assert.Contains(nameof(ProblemViewModel.Title), changed);
        Assert.Contains(nameof(ProblemViewModel.Board), changed);
        Assert.Contains(nameof(ProblemViewModel.SelectedIndex), changed);
        Assert.Contains(nameof(ProblemViewModel.StatusText), changed);
    }

    [Fact]
    public void Смена_Задачи_Оповещает_О_Всех_Зависимых_От_Неё_Свойствах()
    {
        // Регрессия: список оповещаемых имён ведётся руками, и пропущенное имя — это застывшая
        // надпись на экране: панель показывала текст предыдущей задачи. Проверка держит список
        // в согласии с моделью после правок панели.
        var model = new ProblemViewModel();
        List<string> changed = [];

        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        model.Next();

        string[] dependent =
        [
            nameof(ProblemViewModel.Current), nameof(ProblemViewModel.Board), nameof(ProblemViewModel.Title),
            nameof(ProblemViewModel.GoalText), nameof(ProblemViewModel.ToMoveText), nameof(ProblemViewModel.SizeText),
            nameof(ProblemViewModel.Verdict), nameof(ProblemViewModel.HasVerdict), nameof(ProblemViewModel.IsSolved),
            nameof(ProblemViewModel.CanBack), nameof(ProblemViewModel.CanHint), nameof(ProblemViewModel.HintPoint),
            nameof(ProblemViewModel.CanGoPrevious), nameof(ProblemViewModel.CanGoNext),
            nameof(ProblemViewModel.StatusText), nameof(ProblemViewModel.SelectedIndex),
            nameof(ProblemViewModel.LastMove), nameof(ProblemViewModel.LastCaptured),
            nameof(ProblemViewModel.LastCapturedColor)
        ];

        Assert.All(dependent, name => Assert.Contains(name, changed));
    }

    [Fact]
    public void Оповещение_Называет_Только_Существующие_Свойства()
    {
        // Регрессия: имя удалённого свойства остаётся в списке оповещения молча, и поймать его
        // можно только по имени в событии. Здесь список сверяется с самой моделью.
        var model = new ProblemViewModel();
        var known = typeof(ProblemViewModel)
            .GetProperties()
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);
        List<string> changed = [];

        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        model.Next();

        Assert.All(changed, name => Assert.Contains(name, known));
    }

    /// <summary>Возвращает самый дальний от цели пустой ход: он заведомо не решает задачу.</summary>
    /// <param name="model">Модель задачи.</param>
    /// <returns>Точка хода.</returns>
    private static Point FarEmptyPoint(ProblemViewModel model)
    {
        var target = model.Current.Target;
        var best = default(Point);
        var bestDistance = -1;

        foreach (var point in model.Board.EmptyPoints())
        {
            var distance = Math.Abs(point.X - target.X) + Math.Abs(point.Y - target.Y);

            if (distance > bestDistance)
            {
                bestDistance = distance;
                best = point;
            }
        }

        return best;
    }

    /// <summary>Снимок позиции: камни по всем точкам — сравнение «до и после».</summary>
    /// <param name="board">Доска.</param>
    /// <returns>Строка состояния доски.</returns>
    private static string Snapshot(Board board) =>
        string.Join('|', board.AllPoints().Select(point => $"{point.X},{point.Y}:{board.At(point).Name}"));
}

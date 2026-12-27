using System.Reflection;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

using static GoEngine.App.Tests.TestViewModel;

namespace GoEngine.App.Tests;

/// <summary>Тесты модели представления партии: пас, снятые камни, выбор доски и уровня.</summary>
/// <remarks>
/// Проверяется то, что видит игрок на панели: статус и итог партии, счёт, снятые камни,
/// подпись уровня и движка, доступность уровней Дан и смена партии при выборе доски или уровня.
/// </remarks>
public sealed class MainViewModelTests
{
    [Fact]
    public void Пас_Передаёт_Ход_И_Получает_Ответ_AI()
    {
        var model = Create();

        Assert.True(model.Pass());
        Assert.Equal("2", model.MoveNumber);
        Assert.Equal("Чёрные", model.ToMove);
    }

    [Fact]
    public void Партия_Завершается_Двумя_Пасами()
    {
        var model = Create();

        var loaded = model.LoadGame(TwoPasses());

        Assert.True(loaded.IsSuccess);
        Assert.Equal("Завершена двумя пасами", model.Status);
    }

    [Fact]
    public void У_Завершённой_Партии_Есть_Итог()
    {
        var model = Create();

        _ = model.LoadGame(TwoPasses());

        Assert.True(model.HasOutcome);
        Assert.NotEmpty(model.Outcome);
    }

    [Fact]
    public void Снятые_Камни_Считаются_За_Партию()
    {
        // Белый камень в углу окружён чёрными: пятый ход снимает его с доски.
        List<Move> moves =
        [
            Move.Play(new Point(1, 0), StoneColor.Black),
            Move.Play(new Point(0, 0), StoneColor.White),
            Move.Play(new Point(8, 8), StoneColor.Black),
            Move.Play(new Point(8, 0), StoneColor.White),
            Move.Play(new Point(0, 1), StoneColor.Black)
        ];
        var model = Create(StoneColor.White);

        var loaded = model.LoadGame(new SgfGame(BoardSize.Size9, Komi.For9x9, moves, null));

        Assert.True(loaded.IsSuccess);
        Assert.Equal(1, model.CapturedWhite);
        Assert.Equal(0, model.CapturedBlack);
    }

    [Fact]
    public void Подпись_Уровня_Показывает_Движок_Без_Сети()
    {
        var model = Create(level: DifficultyLevel.Kyu20);

        // 20 кю играет поиском, а без модели — перебором (D-045): подпись называет его
        // понятным словом, без «MCTS» и служебного числа доигрываний (жалоба 2026-09-30).
        Assert.Equal("20 кю · перебор", model.LevelDescription);
    }

    [Fact]
    public void Подпись_Уровня_Показывает_Нейросеть()
    {
        WithModelsDirectory(() =>
        {
            var model = Create(level: DifficultyLevel.Dan5, modelSizes: new HashSet<int> { 9 });

            Assert.Equal("5 дан · нейросеть 9×9", model.LevelDescription);
        });
    }

    [Fact]
    public void Уровень_Дан_Доступен_Для_Доски_С_Моделью()
    {
        WithModelsDirectory(() =>
        {
            var model = Create(modelSizes: new HashSet<int> { 9 });

            Assert.Contains(DifficultyLevel.Dan5, model.LevelOptions);
            Assert.False(model.HasLevelHint);
        });
    }

    [Fact]
    public void Без_Модели_Уровень_Дан_Скрыт()
    {
        var model = Create();

        Assert.DoesNotContain(DifficultyLevel.Dan5, model.LevelOptions);
    }

    [Fact]
    public void Без_Модели_Есть_Подсказка_Почему()
    {
        var model = Create();

        Assert.True(model.HasLevelHint);
        Assert.Contains("уровни кю", model.LevelHint!);
    }

    [Fact]
    public void Для_Доски_Без_Модели_Подсказка_Называет_Размер()
    {
        var model = Create(modelSizes: new HashSet<int> { 19 });

        Assert.Contains("9×9", model.LevelHint!);
    }

    [Fact]
    public void Смена_Размер_Доски_Начинает_Новую_Партию()
    {
        var model = Create();
        _ = model.PlayMove(new Point(4, 4));

        model.SelectedSizeIndex = 2;

        Assert.Equal(19, model.Board.Size.Value);
        Assert.Equal("0", model.MoveNumber);
        Assert.Equal(Komi.For19x19.ToString(), model.Komi);
    }

    [Fact]
    public void Смена_Уровня_Начинает_Новую_Партию()
    {
        var model = Create();
        _ = model.PlayMove(new Point(4, 4));

        model.SelectedLevelIndex = 0;

        Assert.Equal("30 кю", model.Level);
        Assert.Equal("0", model.MoveNumber);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(13)]
    [InlineData(19)]
    public void Выбор_Уровня_Создаёт_Партию_Именно_С_Этим_Уровнем(int side)
    {
        // Для каждого размера и каждого доступного уровня: выбор в модели представления
        // обязан создать партию ровно с этим уровнем, а подпись — назвать его движок и бюджет.
        WithModelsDirectory(() =>
        {
            var model = Create(size: new BoardSize((byte)side), modelSizes: new HashSet<int> { 9, 13, 19 });
            var options = model.LevelOptions;

            Assert.True(options.Count >= 10, $"уровней для {side}×{side}: {options.Count}");

            for (var index = 0; index < options.Count; index++)
            {
                model.SelectedLevelIndex = index;

                Assert.Equal(options[index], model.CurrentLevel);
                Assert.Equal(LevelChooser.Describe(options[index], model.Board.Size, true), model.LevelDescription);
            }
        });
    }

    [Fact]
    public void Список_Уровней_Не_Зависит_От_Прежнего_Выбора()
    {
        var model = Create(modelSizes: new HashSet<int> { 9 });
        var before = model.LevelOptions.ToArray();

        model.SelectedLevelIndex = 3;
        var afterAnother = model.LevelOptions.ToArray();
        model.SelectedLevelIndex = 0;

        Assert.Equal(before, afterAnother);
        Assert.Equal(before, model.LevelOptions.ToArray());
    }

    [Fact]
    public void Повторный_Выбор_Того_Же_Уровня_Не_Начинает_Новую_Партию()
    {
        var model = Create(modelSizes: new HashSet<int> { 9 });
        _ = model.PlayMove(new Point(4, 4));
        var moves = model.MoveNumber;
        var index = model.SelectedLevelIndex;

        model.SelectedLevelIndex = index;

        Assert.Equal(moves, model.MoveNumber);
    }

    [Fact]
    public void Список_Подписей_Уровней_Не_Пересоздаётся_Без_Причин()
    {
        // Регрессия: подмена ItemsSource заставляла список выбора сбросить индекс и вернуть его
        // в модель представления — партия начиналась не с выбранным уровнем.
        var model = Create(modelSizes: new HashSet<int> { 9 });
        var labels = model.LevelLabels;

        _ = model.PlayMove(new Point(4, 4));

        Assert.Same(labels, model.LevelLabels);
    }

    [Fact]
    public void Лестница_Сети_Доступна_Для_Доски_С_Моделью()
    {
        WithModelsDirectory(() =>
        {
            var model = Create(modelSizes: new HashSet<int> { 9 });

            Assert.Contains(DifficultyLevel.Kyu1, model.LevelOptions);
            Assert.Contains(DifficultyLevel.Kyu5, model.LevelOptions);
            Assert.Contains(DifficultyLevel.Dan5, model.LevelOptions);
        });
    }

    [Fact]
    public void Без_Модели_Вся_Лестница_Сети_Скрыта()
    {
        var model = Create();

        Assert.DoesNotContain(DifficultyLevel.Kyu1, model.LevelOptions);
        Assert.DoesNotContain(DifficultyLevel.Kyu5, model.LevelOptions);
        Assert.DoesNotContain(DifficultyLevel.Dan5, model.LevelOptions);
    }

    [Fact]
    public void Без_Модели_Dan1_Остаётся_В_Списке()
    {
        // 1 дан — MCTS: без модели он играет перебором по времени (T-086).
        var model = Create();

        Assert.Contains(DifficultyLevel.Dan1, model.LevelOptions);
    }

    [Fact]
    public void Подписи_Уровней_Называют_Движок_И_Бюджет()
    {
        WithModelsDirectory(() =>
        {
            var model = Create(modelSizes: new HashSet<int> { 9 });
            var options = model.LevelOptions;

            Assert.Equal(options.Count, model.LevelLabels.Count);

            for (var index = 0; index < options.Count; index++)
            {
                var level = options[index];
                var label = model.LevelLabels[index];

                // Список выбора показывает ту же подпись, что и панель партии: ранг и движок,
                // который сядет играть на этой доске (D-045, D-048).
                Assert.Equal(LevelChooser.Describe(level, model.Board.Size, true), label);
                Assert.Contains(LevelChooser.Rank(level), label, StringComparison.Ordinal);

                // Служебных чисел в подписи нет: ни итераций, ни секунд на ход (жалоба 2026-09-30).
                // Служебный бюджет остался отдельной функцией для замеров и логов.
                Assert.DoesNotContain("итерац", label, StringComparison.Ordinal);
                Assert.DoesNotContain("с/ход", label, StringComparison.Ordinal);
                Assert.DoesNotContain("MCTS", label, StringComparison.Ordinal);
            }
        });
    }

    [Fact]
    public void Смена_Доски_Сохраняет_Уровень_Если_Он_Доступен()
    {
        WithModelsDirectory(() =>
        {
            var model = Create(modelSizes: new HashSet<int> { 9, 13, 19 });
            var options = model.LevelOptions;
            model.SelectedLevelIndex = options.Count - 1;

            Assert.Equal(DifficultyLevel.Dan5, model.CurrentLevel);

            model.SelectedSizeIndex = 2;

            Assert.Equal(19, model.Board.Size.Value);
            Assert.Equal(DifficultyLevel.Dan5, model.CurrentLevel);
        });
    }

    [Fact]
    public void Смена_Доски_Откатывает_Недоступный_Уровень()
    {
        // Модель есть только для 19×19: на 9×9 уровень «5 дан» играть не сможет (D-038).
        var model = Create(
            modelSizes: new HashSet<int> { 19 },
            size: BoardSize.Size19,
            level: DifficultyLevel.Dan5);

        model.SelectedSizeIndex = 0;

        Assert.Equal(9, model.Board.Size.Value);
        Assert.Equal(LevelChooser.Fallback, model.CurrentLevel);
    }

    [Fact]
    public void Сброс_Индекса_Списком_Не_Меняет_Уровень_Партии()
    {
        // Регрессия: подмена ItemsSource сбрасывала индекс, и сброс уходил в модель как выбор.
        var model = Create(modelSizes: new HashSet<int> { 9 });
        var options = model.LevelOptions;
        model.SelectedLevelIndex = options.Count - 1;
        var chosen = model.CurrentLevel;
        var state = new ComboState();

        _ = state.BeginUpdate(model.LevelLabels, model.SelectedLevelIndex);

        // Пока идёт обновление, список сообщает о сбросе индекса — в модель это не попадает.
        if (state.TryAccept(0))
        {
            model.SelectedLevelIndex = 0;
        }

        state.EndUpdate();

        Assert.Equal(chosen, model.CurrentLevel);
    }

    [Fact]
    public void Настройки_Из_Диалога_Применяются_Вместе_С_Уровнем()
    {
        // Сценарий жалобы: в диалоге выбрали «5 дан» и 19×19, а панель показывала другой уровень.
        WithModelsDirectory(() =>
        {
            var model = Create(modelSizes: new HashSet<int> { 9, 13, 19 });

            model.ApplySettings(AppSettings.From(BoardSize.Size19, DifficultyLevel.Dan5, StoneColor.Black, Komi.For19x19));

            Assert.Equal(19, model.Board.Size.Value);
            Assert.Equal(DifficultyLevel.Dan5, model.CurrentLevel);
            Assert.Equal("5 дан · нейросеть 19×19", model.LevelDescription);
            Assert.Equal(model.SelectedLevelIndex, model.LevelOptions.ToList().IndexOf(DifficultyLevel.Dan5));
        });
    }

    [Fact]
    public void ToSgfGame_Передаёт_Результат_Сдачи()
    {
        var model = Create();
        var loaded = model.LoadGame(new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [Move.Play(new Point(4, 4), StoneColor.Black), Move.Resign(StoneColor.White)],
            null));

        Assert.True(loaded.IsSuccess, loaded.Error);
        var sgf = model.ToSgfGame();
        var text = SgfWriter.Write(sgf);

        Assert.Equal("B+R", sgf.Result);
        Assert.Contains("RE[B+R]", text, StringComparison.Ordinal);
        var restored = SgfReader.Read(text).Value.ToGameState();
        Assert.True(restored.IsSuccess, restored.Error);
        Assert.Equal(GameStatus.FinishedByResign, restored.Value!.Status);
        var result = restored.Value.Finish();
        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(StoneColor.Black, result.Value.Winner);
    }

    [Fact]
    public void ToSgfTree_Добавляет_RE_При_Сдаче_После_Загрузки_Дерева_Без_Результата()
    {
        // Регрессия F3: после загрузки дерева без RE сдача в сессии пропадала — ход-сдача
        // не пишется узлом, а RE в корень не добавлялся.
        var model = Create(color: StoneColor.White);
        var tree = SgfReader.ReadTree("(;GM[1]FF[4]SZ[9]HA[2]AB[cc][gg]AW[ee]PL[W])").Value!;
        var loaded = model.LoadGame(tree);

        Assert.True(loaded.IsSuccess, loaded.Error);
        var tryPlay = typeof(MainViewModel).GetMethod("TryPlay", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.True((bool)tryPlay.Invoke(model, [Move.Resign(StoneColor.White), 0.0, false, false])!);

        var built = model.ToSgfTree();

        Assert.True(built.IsSuccess, built.Error);
        var root = built.Value!.Root;
        Assert.Equal("B+R", root.GetValue(SgfPropertyNames.Result));
        Assert.Equal(tree.Root.GetValue(SgfPropertyNames.PlayerToMove), root.GetValue(SgfPropertyNames.PlayerToMove));
        Assert.Equal(tree.Root.GetValues(SgfPropertyNames.AddBlack), root.GetValues(SgfPropertyNames.AddBlack));
        var text = SgfWriter.WriteTree(built.Value!);
        var reread = SgfReader.ReadTree(text);
        Assert.True(reread.IsSuccess, reread.Error);
        Assert.Equal("B+R", reread.Value!.Root.GetValue(SgfPropertyNames.Result));
    }

    [Fact]
    public async Task Отказ_Сети_В_Ходе_AI_Не_Вешает_Партию()
    {
        // Регрессия G1#1/G3#3: исключение оценщика (AiException) роняло задачу PlayAiTurnAsync,
        // партия оставалась на ходе соперника без сообщения. Теперь отказ обрабатывается:
        // соперник пасует, ход возвращается игроку, «думает» сбрасывается.
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.White, Komi.For9x9);

        await WithModelsDirectoryAsync(async () =>
        {
            var model = new MainViewModel(
                settings,
                new Random(Seed),
                new ThrowingEvaluator(),
                new HashSet<int> { 9 });

            await model.StartGameAsync();

            Assert.False(model.IsThinking, "поиск хода соперника остался включён");
            Assert.Equal("1", model.MoveNumber);
            Assert.Equal("Белые", model.ToMove);
            Assert.True(model.CanPlayMove, "после отказа сети ход не вернулся игроку");
            Assert.Contains("Сеть не оценила позицию", model.AiErrorMessage ?? string.Empty, StringComparison.Ordinal);
            Assert.Contains("Ход передан вам", model.AiErrorMessage ?? string.Empty, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Загрузка_Sgf_Сбрасывает_Режим_Друга()
    {
        var model = Create();
        model.StartFriendGame();
        Assert.True(model.IsLocalFriendGame);

        var loaded = model.LoadGame(new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [Move.Play(new Point(4, 4), StoneColor.Black), Move.Play(new Point(5, 5), StoneColor.White)],
            null));

        Assert.True(loaded.IsSuccess, loaded.Error);
        Assert.False(model.IsLocalFriendGame);
    }

    [Fact]
    public void Новые_Настройки_Сбрасывают_Режим_Друга()
    {
        var model = Create();
        model.StartFriendGame();
        Assert.True(model.IsLocalFriendGame);

        model.ApplySettings(AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9));

        Assert.False(model.IsLocalFriendGame);
    }

    /// <summary>Временно задаёт каталог моделей и восстанавливает прежнее значение.</summary>
    /// <param name="test">Проверка, которой нужен заданный каталог.</param>
    private static void WithModelsDirectory(Action test)
    {
        var previous = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = "models";

        try
        {
            test();
        }
        finally
        {
            global::GoEngine.App.App.ModelsDirectory = previous;
        }
    }

    /// <summary>Временно задаёт каталог моделей для асинхронной проверки.</summary>
    /// <param name="test">Проверка, которой нужен заданный каталог.</param>
    /// <returns>Задача проверки.</returns>
    private static async Task WithModelsDirectoryAsync(Func<Task> test)
    {
        var previous = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = "models";

        try
        {
            await test();
        }
        finally
        {
            global::GoEngine.App.App.ModelsDirectory = previous;
        }
    }

    /// <summary>Строит партию из двух пасов: по правилам она завершена.</summary>
    /// <returns>Партия с двумя пасами.</returns>
    private static SgfGame TwoPasses() =>
        new(BoardSize.Size9, Komi.For9x9, [Move.Pass(StoneColor.Black), Move.Pass(StoneColor.White)], null);

    /// <summary>Оценщик, который отказывает при каждом обращении, как сеть при сбое.</summary>
    private sealed class ThrowingEvaluator : IPositionEvaluator
    {
        /// <inheritdoc />
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves) =>
            throw new AiException("Сеть не оценила позицию: тестовый отказ");

        /// <inheritdoc />
        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => true;
    }
}

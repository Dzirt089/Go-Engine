using GoEngine.AI;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты модели экрана настройки партии с ИИ.</summary>
/// <remarks>
/// Экран получает текущие настройки партии, меняет только параметры новой партии и сообщает
/// о начале игры и возврате событиями: так его поведение проверяется без окна. Случайный цвет
/// выбирается инжектированным генератором с фиксированным seed, поэтому проверка детерминирована.
/// </remarks>
public sealed class AiSetupViewModelTests
{
    /// <summary>Подсказки всех ступеней лестницы от 30 кю до 5 дана.</summary>
    public static IEnumerable<object[]> LevelHintCases =>
    [
        [DifficultyLevel.Kyu30, "Совсем новичок"],
        [DifficultyLevel.Kyu25, "Уверенный новичок"],
        [DifficultyLevel.Kyu20, "Для первых партий"],
        [DifficultyLevel.Kyu15, "Начинающий игрок"],
        [DifficultyLevel.Kyu10, "Спокойная игра для начала"],
        [DifficultyLevel.Kyu8, "Чуть сильнее 10 кю"],
        [DifficultyLevel.Kyu5, "Ровный соперник для практики"],
        [DifficultyLevel.Kyu1, "Сильная игра, нужен опыт"],
        [DifficultyLevel.Dan1, "Максимальная сложность"],
        [DifficultyLevel.Dan5, "Предельная сложность"]
    ];

    /// <summary>Подписи ступеней: кю и дан.</summary>
    public static IEnumerable<object[]> LevelLabelCases =>
    [
        [DifficultyLevel.Kyu30, "30 кю"],
        [DifficultyLevel.Kyu8, "8 кю"],
        [DifficultyLevel.Dan1, "1 дан"],
        [DifficultyLevel.Dan5, "5 дан"]
    ];

    /// <summary>Ранг в настройках для ступеней кю и дан.</summary>
    public static IEnumerable<object[]> LevelRankCases =>
    [
        [DifficultyLevel.Kyu30, 30],
        [DifficultyLevel.Kyu10, 10],
        [DifficultyLevel.Kyu5, 5],
        [DifficultyLevel.Kyu1, 1],
        [DifficultyLevel.Dan1, -1],
        [DifficultyLevel.Dan5, -5]
    ];

    [Fact]
    public void Значения_По_Умолчанию_Берутся_Из_Настроек()
    {
        var settings = Settings(BoardSize.Size13, DifficultyLevel.Kyu5, StoneColor.White, 7.5, ScoringRule.Chinese);

        var model = CreateModel(settings);

        Assert.Equal(BoardSize.Size13, model.BoardSize);
        Assert.Equal(DifficultyLevel.Kyu5, model.Level);
        Assert.Equal(StoneColor.White, model.PlayerColor);
        Assert.Equal(PlayerColorOption.White, model.PlayerColorChoice);
        Assert.Equal(7.5, model.Komi);
        Assert.Equal(ScoringRule.Chinese, model.ScoringRule);
        Assert.Equal("13×13", model.PreviewSizeLabel);
        Assert.Equal("Предпросмотр · 13×13", model.PreviewCaption);
        Assert.Equal(BoardSize.Size13, model.PreviewBoard.Size);
    }

    [Fact]
    public void Смена_Размера_Меняет_Свойство_И_Уведомляет()
    {
        var model = CreateModel();
        var changed = Changed(model);

        model.BoardSize = BoardSize.Size19;

        Assert.Equal(BoardSize.Size19, model.BoardSize);
        Assert.Equal(BoardSize.Size19, model.PreviewBoard.Size);
        Assert.Equal("19×19", model.PreviewSizeLabel);
        Assert.Equal("Предпросмотр · 19×19", model.PreviewCaption);
        Assert.Contains(nameof(AiSetupViewModel.BoardSize), changed);
        Assert.Contains(nameof(AiSetupViewModel.IsSize19), changed);
        Assert.Contains(nameof(AiSetupViewModel.SizeLabel), changed);
        Assert.Contains(nameof(AiSetupViewModel.PreviewSizeLabel), changed);
        Assert.Contains(nameof(AiSetupViewModel.PreviewCaption), changed);
        Assert.Contains(nameof(AiSetupViewModel.PreviewBoard), changed);
    }

    [Fact]
    public void Предпросмотр_Содержит_Демонстрационную_Позицию()
    {
        var model = CreateModel();
        var stones = model.PreviewBoard.OccupiedPoints(StoneColor.Black).Count()
            + model.PreviewBoard.OccupiedPoints(StoneColor.White).Count();

        Assert.Equal(13, stones);
        Assert.Equal(StoneColor.Black, model.PreviewBoard.At(new Point(2, 2)));
        Assert.Equal(StoneColor.White, model.PreviewBoard.At(new Point(3, 2)));
    }

    [Fact]
    public void Смена_Размера_Перестраивает_Демонстрационную_Позицию()
    {
        var model = CreateModel();

        model.BoardSize = BoardSize.Size13;
        var stones = model.PreviewBoard.OccupiedPoints(StoneColor.Black).Count()
            + model.PreviewBoard.OccupiedPoints(StoneColor.White).Count();

        Assert.Equal(BoardSize.Size13, model.PreviewBoard.Size);
        Assert.Equal(13, stones);
        Assert.Equal(StoneColor.Black, model.PreviewBoard.At(new Point(3, 3)));
        Assert.Equal(StoneColor.White, model.PreviewBoard.At(new Point(5, 3)));
    }

    [Fact]
    public void Смена_Уровня_Меняет_Свойство_И_Уведомляет()
    {
        var model = CreateModel();
        var changed = Changed(model);

        model.Level = DifficultyLevel.Kyu1;

        Assert.Equal(DifficultyLevel.Kyu1, model.Level);
        Assert.Equal("Сильная игра, нужен опыт", model.LevelHint);
        Assert.Equal(7, model.SelectedLevelIndex);
        Assert.Contains(nameof(AiSetupViewModel.Level), changed);
        Assert.Contains(nameof(AiSetupViewModel.SelectedLevelIndex), changed);
        Assert.Contains(nameof(AiSetupViewModel.LevelLabel), changed);
        Assert.Contains(nameof(AiSetupViewModel.LevelHint), changed);
    }

    [Fact]
    public void Доступные_Уровни_С_Моделью_Идут_По_Лестнице_От_30_Кю_До_5_Дан()
    {
        var model = CreateModel();

        Assert.Equal(RankCalibration.Ladder, model.AvailableLevels);
        Assert.Equal(
            ["30 кю", "25 кю", "20 кю", "15 кю", "10 кю", "8 кю", "5 кю", "1 кю", "1 дан", "5 дан"],
            model.LevelItems);
        Assert.True(model.IsModelAvailable);
    }

    [Fact]
    public void Без_Модели_Доступны_Уровни_LevelChooser_И_Подсказка_Об_Ограничении()
    {
        var model = CreateModel(modelAvailable: false);

        Assert.Equal(LevelChooser.Available(BoardSize.Size9, false), model.AvailableLevels);
        Assert.Equal(7, model.AvailableLevels.Count);
        Assert.DoesNotContain("5 кю", model.LevelItems);
        Assert.DoesNotContain("1 кю", model.LevelItems);
        Assert.DoesNotContain("5 дан", model.LevelItems);
        Assert.False(model.IsModelAvailable);
        Assert.True(model.HasLevelAvailabilityHint);
        Assert.Contains("кю 30–8", model.LevelAvailabilityHint);
        Assert.Contains("1 дан", model.LevelAvailabilityHint);
    }

    [Fact]
    public void Без_Модели_Смена_Размера_Обновляет_Подсказку_Об_Отсутствии_Нейросети()
    {
        var model = CreateModel(modelAvailable: false);
        model.BoardSize = BoardSize.Size13;

        Assert.Contains("13×13", model.LevelAvailabilityHint);

        var changed = Changed(model);
        model.BoardSize = BoardSize.Size19;

        Assert.Contains("19×19", model.LevelAvailabilityHint);
        Assert.DoesNotContain("13×13", model.LevelAvailabilityHint);
        Assert.Contains(nameof(AiSetupViewModel.LevelAvailabilityHint), changed);
    }

    [Fact]
    public void С_Моделью_Подсказки_Об_Ограничении_Нет()
    {
        var model = CreateModel();

        Assert.False(model.HasLevelAvailabilityHint);
        Assert.Equal(string.Empty, model.LevelAvailabilityHint);
    }

    [Fact]
    public void Без_Модели_Недоступный_Уровень_Заменяется_Доступным()
    {
        var settings = Settings(BoardSize.Size9, DifficultyLevel.Kyu5, StoneColor.Black, 5.5, ScoringRule.Japanese);
        var model = CreateModel(settings, modelAvailable: false);

        Assert.Equal(DifficultyLevel.Kyu10, model.Level);
        Assert.Equal(LevelChooser.Fallback, model.Level);
        Assert.Equal(10, model.BuildSettings().AiRankKyu);

        model.Level = DifficultyLevel.Dan5;

        Assert.Equal(DifficultyLevel.Kyu10, model.Level);
    }

    [Fact]
    public void Смена_Размера_Пересчитывает_Доступность_Уровней()
    {
        var settings = Settings(BoardSize.Size13, DifficultyLevel.Kyu5, StoneColor.Black, 5.5, ScoringRule.Japanese);
        var model = new AiSetupViewModel(
            settings,
            new Random(TestViewModel.Seed),
            size => size == BoardSize.Size13);

        Assert.Equal(10, model.AvailableLevels.Count);
        Assert.Equal(DifficultyLevel.Kyu5, model.Level);

        model.BoardSize = BoardSize.Size9;

        Assert.Equal(LevelChooser.Available(BoardSize.Size9, false), model.AvailableLevels);
        Assert.Equal(DifficultyLevel.Kyu10, model.Level);
        Assert.Equal(4, model.SelectedLevelIndex);
        Assert.True(model.HasLevelAvailabilityHint);
        Assert.Equal("10 кю", model.LevelItems[model.SelectedLevelIndex]);

        model.BoardSize = BoardSize.Size13;

        Assert.Equal(10, model.AvailableLevels.Count);
        Assert.Equal(DifficultyLevel.Kyu10, model.Level);
    }

    [Fact]
    public void Выбор_Индекса_Колеса_Меняет_Уровень_И_Уведомляет()
    {
        var model = CreateModel();
        var changed = Changed(model);

        model.SelectedLevelIndex = 9;

        Assert.Equal(DifficultyLevel.Dan5, model.Level);
        Assert.Equal("5 дан", model.LevelLabel);
        Assert.Equal("Предельная сложность", model.LevelHint);
        Assert.Equal(9, model.SelectedLevelIndex);
        Assert.Contains(nameof(AiSetupViewModel.SelectedLevelIndex), changed);
        Assert.Contains(nameof(AiSetupViewModel.Level), changed);
        Assert.Contains(nameof(AiSetupViewModel.LevelLabel), changed);
        Assert.Contains(nameof(AiSetupViewModel.LevelHint), changed);
    }

    [Fact]
    public void Выбор_Уровня_Меняет_Индекс_Колеса()
    {
        var model = CreateModel();

        model.Level = DifficultyLevel.Dan5;
        Assert.Equal(9, model.SelectedLevelIndex);

        model.Level = DifficultyLevel.Kyu30;
        Assert.Equal(0, model.SelectedLevelIndex);
    }

    [Theory]
    [MemberData(nameof(LevelLabelCases))]
    public void Подпись_Уровня_Показывает_Кю_И_Дан(DifficultyLevel level, string expected)
    {
        var model = CreateModel();

        model.Level = level;

        Assert.Equal(expected, model.LevelLabel);
    }

    [Theory]
    [MemberData(nameof(LevelRankCases))]
    public void Собранные_Настройки_Хранят_Ранг_Кю_И_Дан(DifficultyLevel level, int expected)
    {
        var model = CreateModel();

        model.Level = level;

        Assert.Equal(expected, model.BuildSettings().AiRankKyu);
    }

    [Fact]
    public void Сброс_Синхронизирует_Индекс_Колеса()
    {
        var model = CreateModel();
        model.Level = DifficultyLevel.Dan5;
        var next = Settings(BoardSize.Size9, DifficultyLevel.Kyu1, StoneColor.Black, 5.5, ScoringRule.Japanese);

        model.Reset(next);

        Assert.Equal(DifficultyLevel.Kyu1, model.Level);
        Assert.Equal(7, model.SelectedLevelIndex);

        model.Reset(Settings(BoardSize.Size9, DifficultyLevel.Dan5, StoneColor.Black, 5.5, ScoringRule.Japanese));

        Assert.Equal(DifficultyLevel.Dan5, model.Level);
        Assert.Equal(9, model.SelectedLevelIndex);
    }

    [Theory]
    [MemberData(nameof(LevelHintCases))]
    public void LevelHint_Соответствует_Выбранному_Уровню(DifficultyLevel level, string expected)
    {
        var model = CreateModel();

        model.Level = level;

        Assert.Equal(expected, model.LevelHint);
    }

    [Fact]
    public void Смена_Цвета_Меняет_Свойство_И_Уведомляет()
    {
        var model = CreateModel();
        var changed = Changed(model);

        model.PlayerColor = StoneColor.White;

        Assert.Equal(StoneColor.White, model.PlayerColor);
        Assert.Equal(PlayerColorOption.White, model.PlayerColorChoice);
        Assert.Contains(nameof(AiSetupViewModel.PlayerColor), changed);
        Assert.Contains(nameof(AiSetupViewModel.PlayerColorChoice), changed);
        Assert.Contains(nameof(AiSetupViewModel.IsWhite), changed);
        Assert.Contains(nameof(AiSetupViewModel.ColorLabel), changed);
    }

    [Fact]
    public void Выбор_Случайного_Цвета_Меняет_Подпись_И_Уведомляет()
    {
        var model = CreateModel();
        var changed = Changed(model);

        model.PlayerColorChoice = PlayerColorOption.Random;

        Assert.Equal(PlayerColorOption.Random, model.PlayerColorChoice);
        Assert.Equal("Случайно", model.ColorLabel);
        Assert.True(model.IsRandom);
        Assert.False(model.IsBlack);
        Assert.False(model.IsWhite);
        Assert.Contains(nameof(AiSetupViewModel.PlayerColorChoice), changed);
        Assert.Contains(nameof(AiSetupViewModel.IsRandom), changed);
        Assert.Contains(nameof(AiSetupViewModel.IsBlack), changed);
        Assert.Contains(nameof(AiSetupViewModel.IsWhite), changed);
        Assert.Contains(nameof(AiSetupViewModel.ColorLabel), changed);
    }

    [Fact]
    public void Случайный_Выбор_Не_Подменяется_Конкретным_Цветом()
    {
        // Владелец: «Случайный» — это выбор, а не цвет до старта; жребий бросает старт партии.
        var model = new AiSetupViewModel(Settings(), new Random(TestViewModel.Seed));
        model.PlayerColorChoice = PlayerColorOption.Random;

        model.Start();
        var built = model.BuildSettings();

        Assert.True(built.IsRandomPlayerColor);
        Assert.Equal(AppSettings.RandomPlayerColor, built.PlayerColor);
    }

    [Fact]
    public void Случайный_Выбор_Из_Настроек_Показывается_Случайным()
    {
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu10,
            StoneColor.Black,
            new Komi(5.5),
            randomColor: true);

        var model = new AiSetupViewModel(settings, new Random(TestViewModel.Seed));

        Assert.Equal(PlayerColorOption.Random, model.PlayerColorChoice);
        Assert.True(model.IsRandom);
        Assert.Equal("Случайно", model.ColorLabel);
    }

    [Fact]
    public void Явный_Цвет_Собирается_Конкретным_Цветом()
    {
        var model = new AiSetupViewModel(Settings(), new Random(TestViewModel.Seed));
        model.PlayerColorChoice = PlayerColorOption.White;

        var built = model.BuildSettings();

        Assert.False(built.IsRandomPlayerColor);
        Assert.Equal(nameof(StoneColor.White), built.PlayerColor);
    }

    [Fact]
    public void Сброс_Настройки_Со_Случайным_Выбором_Показывает_Случайный()
    {
        var model = CreateModel();
        var next = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu10,
            StoneColor.Black,
            new Komi(5.5),
            randomColor: true);

        model.Reset(next);

        Assert.True(model.IsRandom);
        Assert.Equal(PlayerColorOption.Random, model.PlayerColorChoice);
        Assert.Equal("Случайно", model.ColorLabel);
    }

    [Fact]
    public void Смена_Коми_Меняет_Свойство_И_Уведомляет()
    {
        var model = CreateModel();
        var changed = Changed(model);

        model.Komi = 6.5;

        Assert.Equal(6.5, model.Komi);
        Assert.Contains(nameof(AiSetupViewModel.Komi), changed);
        Assert.Contains(nameof(AiSetupViewModel.KomiLabel), changed);
    }

    [Fact]
    public void Смена_Подсчёта_Меняет_Свойство_И_Уведомляет()
    {
        var model = CreateModel();
        var changed = Changed(model);

        model.ScoringRule = ScoringRule.Chinese;

        Assert.Equal(ScoringRule.Chinese, model.ScoringRule);
        Assert.Contains(nameof(AiSetupViewModel.ScoringRule), changed);
        Assert.Contains(nameof(AiSetupViewModel.IsChinese), changed);
        Assert.Contains(nameof(AiSetupViewModel.ScoringLabel), changed);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(25, 20)]
    [InlineData(20.5, 20)]
    public void Коми_Ограничена_Диапазоном_0_20(double value, double expected)
    {
        var model = CreateModel();

        model.Komi = value;

        Assert.Equal(expected, model.Komi);
    }

    [Theory]
    [InlineData(5.2, 5.0)]
    [InlineData(5.3, 5.5)]
    [InlineData(5.8, 6.0)]
    public void Коми_Округляется_До_Шага_Пол_Пункта(double value, double expected)
    {
        var model = CreateModel();

        model.Komi = value;

        Assert.Equal(expected, model.Komi);
    }

    [Fact]
    public void Коми_Меняется_Кнопками_С_Шагом_Пол_Пункта()
    {
        var model = CreateModel();

        model.IncreaseKomi();
        var afterIncrease = model.Komi;
        model.DecreaseKomi();
        model.DecreaseKomi();

        Assert.Equal(6.0, afterIncrease);
        Assert.Equal(5.0, model.Komi);
    }

    [Fact]
    public void Начать_Партию_Поднимает_Событие()
    {
        var model = CreateModel();
        var raised = 0;
        model.StartRequested += (_, _) => raised++;

        model.Start();

        Assert.Equal(1, raised);
    }

    [Fact]
    public void Назад_Поднимает_Событие()
    {
        var model = CreateModel();
        var raised = 0;
        model.BackRequested += (_, _) => raised++;

        model.Back();

        Assert.Equal(1, raised);
    }

    [Fact]
    public void Собранные_Настройки_Содержат_Выбор_И_Сохраняют_Звук_И_Материал()
    {
        var source = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu10,
            StoneColor.Black,
            Komi.For9x9,
            ScoringRule.Japanese,
            soundEnabled: false,
            material: BoardMaterial.Cedar);
        var model = new AiSetupViewModel(source, new Random(TestViewModel.Seed), _ => true)
        {
            BoardSize = BoardSize.Size19,
            Level = DifficultyLevel.Kyu5,
            PlayerColor = StoneColor.White,
            Komi = 6.5,
            ScoringRule = ScoringRule.Chinese
        };

        var built = model.BuildSettings();

        Assert.Equal(19, built.BoardSize);
        Assert.Equal(5, built.AiRankKyu);
        Assert.Equal(nameof(StoneColor.White), built.PlayerColor);
        Assert.Equal(6.5, built.Komi);
        Assert.Equal(nameof(ScoringRule.Chinese), built.ScoringRule);
        Assert.False(built.SoundEnabled);
        Assert.Equal(BoardMaterial.Cedar.Name, built.BoardMaterial);
    }

    [Fact]
    public void Материал_Предпросмотра_Берётся_Из_Настроек()
    {
        var settings = AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu10,
            StoneColor.Black,
            Komi.For9x9,
            material: BoardMaterial.Obsidian);

        var model = CreateModel(settings);

        Assert.Equal(BoardMaterial.Obsidian, model.PreviewMaterial);
    }

    [Fact]
    public void Сброс_Заполняет_Значения_Из_Новых_Настроек()
    {
        var model = CreateModel();
        var next = Settings(BoardSize.Size19, DifficultyLevel.Dan1, StoneColor.White, 6.5, ScoringRule.Chinese);

        model.Reset(next);

        Assert.Equal(BoardSize.Size19, model.BoardSize);
        Assert.Equal(DifficultyLevel.Dan1, model.Level);
        Assert.Equal(StoneColor.White, model.PlayerColor);
        Assert.Equal(PlayerColorOption.White, model.PlayerColorChoice);
        Assert.Equal(6.5, model.Komi);
        Assert.Equal(ScoringRule.Chinese, model.ScoringRule);
    }

    [Fact]
    public void Сброс_После_Случайного_Цвета_Возвращает_Цвет_Из_Настроек()
    {
        var model = CreateModel();
        model.PlayerColorChoice = PlayerColorOption.Random;
        model.Start();
        var next = Settings(BoardSize.Size13, DifficultyLevel.Kyu5, StoneColor.White, 7.5, ScoringRule.Chinese);

        model.Reset(next);

        Assert.Equal(StoneColor.White, model.PlayerColor);
        Assert.Equal(PlayerColorOption.White, model.PlayerColorChoice);
        Assert.False(model.IsRandom);
        Assert.True(model.IsWhite);
        Assert.Equal("7,5", model.KomiLabel);
        Assert.Equal(ScoringRule.Chinese, model.ScoringRule);
    }

    [Fact]
    public void Сброс_После_Изменений_Возвращает_Исходные_Значения()
    {
        var model = CreateModel();
        model.BoardSize = BoardSize.Size19;
        model.Level = DifficultyLevel.Dan1;
        model.PlayerColorChoice = PlayerColorOption.Random;
        model.Komi = 12;
        model.ScoringRule = ScoringRule.Chinese;

        model.Reset(Settings());

        Assert.Equal(BoardSize.Size9, model.BoardSize);
        Assert.Equal(DifficultyLevel.Kyu10, model.Level);
        Assert.Equal(StoneColor.Black, model.PlayerColor);
        Assert.Equal(PlayerColorOption.Black, model.PlayerColorChoice);
        Assert.Equal(5.5, model.Komi);
        Assert.Equal(ScoringRule.Japanese, model.ScoringRule);
    }

    /// <summary>Создаёт модель с детерминированным генератором случайности.</summary>
    /// <param name="settings">Настройки партии; <c>null</c> — значения по умолчанию.</param>
    /// <param name="seed">Зерно генератора случайности.</param>
    /// <param name="modelAvailable">Есть ли нейросеть для любого размера доски.</param>
    /// <returns>Модель экрана настройки партии с ИИ.</returns>
    private static AiSetupViewModel CreateModel(
        AppSettings? settings = null,
        int seed = TestViewModel.Seed,
        bool modelAvailable = true) =>
        new(settings ?? Settings(), new Random(seed), _ => modelAvailable);

    /// <summary>Настройки партии для проверок со значениями по умолчанию.</summary>
    /// <returns>Настройки 9×9, 10 кю, чёрные, коми 5.5, японская система.</returns>
    private static AppSettings Settings() =>
        Settings(BoardSize.Size9, DifficultyLevel.Kyu10, StoneColor.Black, 5.5, ScoringRule.Japanese);

    /// <summary>Настройки партии с заданными значениями.</summary>
    /// <param name="size">Размер доски.</param>
    /// <param name="level">Уровень соперника.</param>
    /// <param name="color">Цвет игрока.</param>
    /// <param name="komi">Коми.</param>
    /// <param name="rule">Система подсчёта.</param>
    /// <returns>Настройки партии.</returns>
    private static AppSettings Settings(
        BoardSize size,
        DifficultyLevel level,
        StoneColor color,
        double komi,
        ScoringRule rule) =>
        AppSettings.From(size, level, color, new Komi(komi), rule);

    /// <summary>Подписывается на изменения модели и собирает имена свойств.</summary>
    /// <param name="model">Модель экрана настройки.</param>
    /// <returns>Список имён изменившихся свойств.</returns>
    private static List<string> Changed(AiSetupViewModel model)
    {
        List<string> changed = [];

        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        return changed;
    }
}

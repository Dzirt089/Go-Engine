using GoEngine.AI;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты модели экрана настройки партии с ИИ.</summary>
/// <remarks>
/// Экран получает текущие настройки партии, меняет только параметры новой партии и сообщает
/// о начале игры и возврате событиями: так его поведение проверяется без окна.
/// </remarks>
public sealed class AiSetupViewModelTests
{
    [Fact]
    public void Значения_По_Умолчанию_Берутся_Из_Настроек()
    {
        var settings = Settings(BoardSize.Size13, DifficultyLevel.Kyu5, StoneColor.White, 7.5, ScoringRule.Chinese);

        var model = new AiSetupViewModel(settings);

        Assert.Equal(BoardSize.Size13, model.BoardSize);
        Assert.Equal(DifficultyLevel.Kyu5, model.Level);
        Assert.Equal(StoneColor.White, model.PlayerColor);
        Assert.Equal(7.5, model.Komi);
        Assert.Equal(ScoringRule.Chinese, model.ScoringRule);
    }

    [Fact]
    public void Смена_Размера_Меняет_Свойство_И_Уведомляет()
    {
        var model = new AiSetupViewModel(Settings());
        var changed = Changed(model);

        model.BoardSize = BoardSize.Size19;

        Assert.Equal(BoardSize.Size19, model.BoardSize);
        Assert.Contains(nameof(AiSetupViewModel.BoardSize), changed);
        Assert.Contains(nameof(AiSetupViewModel.IsSize19), changed);
        Assert.Contains(nameof(AiSetupViewModel.SizeLabel), changed);
    }

    [Fact]
    public void Смена_Уровня_Меняет_Свойство_И_Уведомляет()
    {
        var model = new AiSetupViewModel(Settings());
        var changed = Changed(model);

        model.Level = DifficultyLevel.Kyu1;

        Assert.Equal(DifficultyLevel.Kyu1, model.Level);
        Assert.Contains(nameof(AiSetupViewModel.Level), changed);
        Assert.Contains(nameof(AiSetupViewModel.IsLevel1), changed);
        Assert.Contains(nameof(AiSetupViewModel.LevelLabel), changed);
    }

    [Fact]
    public void Смена_Цвета_Меняет_Свойство_И_Уведомляет()
    {
        var model = new AiSetupViewModel(Settings());
        var changed = Changed(model);

        model.PlayerColor = StoneColor.White;

        Assert.Equal(StoneColor.White, model.PlayerColor);
        Assert.Contains(nameof(AiSetupViewModel.PlayerColor), changed);
        Assert.Contains(nameof(AiSetupViewModel.IsWhite), changed);
        Assert.Contains(nameof(AiSetupViewModel.ColorLabel), changed);
    }

    [Fact]
    public void Смена_Коми_Меняет_Свойство_И_Уведомляет()
    {
        var model = new AiSetupViewModel(Settings());
        var changed = Changed(model);

        model.Komi = 6.5;

        Assert.Equal(6.5, model.Komi);
        Assert.Contains(nameof(AiSetupViewModel.Komi), changed);
        Assert.Contains(nameof(AiSetupViewModel.KomiLabel), changed);
    }

    [Fact]
    public void Смена_Подсчёта_Меняет_Свойство_И_Уведомляет()
    {
        var model = new AiSetupViewModel(Settings());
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
        var model = new AiSetupViewModel(Settings());

        model.Komi = value;

        Assert.Equal(expected, model.Komi);
    }

    [Theory]
    [InlineData(5.2, 5.0)]
    [InlineData(5.3, 5.5)]
    [InlineData(5.8, 6.0)]
    public void Коми_Округляется_До_Шага_Пол_Пункта(double value, double expected)
    {
        var model = new AiSetupViewModel(Settings());

        model.Komi = value;

        Assert.Equal(expected, model.Komi);
    }

    [Fact]
    public void Коми_Меняется_Кнопками_С_Шагом_Пол_Пункта()
    {
        var model = new AiSetupViewModel(Settings());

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
        var model = new AiSetupViewModel(Settings());
        var raised = 0;
        model.StartRequested += (_, _) => raised++;

        model.Start();

        Assert.Equal(1, raised);
    }

    [Fact]
    public void Назад_Поднимает_Событие()
    {
        var model = new AiSetupViewModel(Settings());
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
        var model = new AiSetupViewModel(source)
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
    public void Сброс_Заполняет_Значения_Из_Новых_Настроек()
    {
        var model = new AiSetupViewModel(Settings());
        var next = Settings(BoardSize.Size19, DifficultyLevel.Dan1, StoneColor.White, 6.5, ScoringRule.Chinese);

        model.Reset(next);

        Assert.Equal(BoardSize.Size19, model.BoardSize);
        Assert.Equal(DifficultyLevel.Dan1, model.Level);
        Assert.Equal(StoneColor.White, model.PlayerColor);
        Assert.Equal(6.5, model.Komi);
        Assert.Equal(ScoringRule.Chinese, model.ScoringRule);
    }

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

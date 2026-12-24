using GoEngine.AI;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using GoEngine.Multiplayer;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.App.Tests;

/// <summary>Тесты материала доски в модели представления партии: выбор, уведомления и сохранение партии.</summary>
/// <remarks>
/// Материал — оформление доски, а не свойство позиции: его смена не пересоздаёт партию,
/// а уведомляет вид, чтобы привязка материала дошла до элемента доски.
/// </remarks>
public sealed class MainViewModelBoardMaterialTests
{
    private const int Seed = 20260926;

    [Fact]
    public void Материал_По_Умолчанию_Равен_Авто()
    {
        var model = new MainViewModel(Settings(), new Random(Seed));

        Assert.Equal(BoardMaterial.Auto, model.BoardMaterial);
    }

    [Fact]
    public void RememberSettings_Меняет_Материал_И_Уведомляет()
    {
        var model = new MainViewModel(Settings(), new Random(Seed));
        var changed = new List<string?>();
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        model.RememberSettings(Settings(material: BoardMaterial.Obsidian));

        Assert.Equal(BoardMaterial.Obsidian, model.BoardMaterial);
        Assert.Contains(nameof(MainViewModel.BoardMaterial), changed);
    }

    [Fact]
    public void ApplyChosenSettings_Меняет_Материал_Без_Пересоздания_Партии()
    {
        var model = new MainViewModel(Settings(), new Random(Seed));
        var board = model.Board;

        var restarted = model.ApplyChosenSettings(Settings(material: BoardMaterial.Cedar));

        Assert.False(restarted);
        Assert.Same(board, model.Board);
        Assert.Equal(BoardMaterial.Cedar, model.BoardMaterial);
        Assert.Equal(BoardMaterial.Cedar.Name, model.Settings.BoardMaterial);
    }

    [Fact]
    public async Task ApplyChosenSettingsAsync_Меняет_Материал_Без_Пересоздания_Партии()
    {
        var model = new MainViewModel(Settings(), new Random(Seed));
        var board = model.Board;

        var restarted = await model.ApplyChosenSettingsAsync(Settings(material: BoardMaterial.Obsidian));

        Assert.False(restarted);
        Assert.Same(board, model.Board);
        Assert.Equal(BoardMaterial.Obsidian, model.BoardMaterial);
    }

    [Fact]
    public void Смена_Размера_Доски_Сохраняет_Материал()
    {
        var model = new MainViewModel(Settings(material: BoardMaterial.Obsidian), new Random(Seed));

        model.SelectedSizeIndex = 1;

        Assert.Equal(1, model.SelectedSizeIndex);
        Assert.Equal(BoardSize.Size13.Value, model.Settings.BoardSize);
        Assert.Equal(BoardMaterial.Obsidian, model.BoardMaterial);
    }

    [Fact]
    public async Task Старт_Сетевой_Партии_Хозяином_Сохраняет_Материал()
    {
        var time = new FakeTimeProvider();
        SynchronizationContext.SetSynchronizationContext(null);
        using var model = NetworkModel(time, BoardMaterial.Obsidian);
        var host = new FakeNetworkHost();

        var started = await model.StartNetworkHostAsync(
            host,
            9,
            5.5,
            StoneColor.Black,
            1,
            CancellationToken.None);

        Assert.True(started.IsSuccess, started.Error);
        Assert.Equal(BoardMaterial.Obsidian, model.BoardMaterial);
    }

    [Fact]
    public void Старт_Сетевой_Партии_Гостем_Сохраняет_Материал()
    {
        var time = new FakeTimeProvider();
        SynchronizationContext.SetSynchronizationContext(null);
        using var model = NetworkModel(time, BoardMaterial.Cedar);
        var client = new FakeNetworkClient();

        var started = model.StartNetworkGuest(
            client,
            new GuestSessionStarted("0123456789abcdef0123456789abcdef", 9, 5.5, StoneColor.Black, 1, 90_000));

        Assert.True(started.IsSuccess, started.Error);
        Assert.Equal(BoardMaterial.Cedar, model.BoardMaterial);
    }

    /// <summary>Модель с настройками сетевой партии и заданным материалом доски.</summary>
    /// <param name="time">Подставное время таймеров сети.</param>
    /// <param name="material">Материал доски.</param>
    /// <returns>Модель представления партии.</returns>
    private static MainViewModel NetworkModel(FakeTimeProvider time, BoardMaterial material) =>
        new(
            Settings(material: material),
            new Random(Seed),
            time: time,
            networkOptions: new MultiplayerOptions
            {
                TimeProvider = time,
                MoveTimeout = TimeSpan.FromSeconds(90),
                ReconnectTimeout = TimeSpan.FromSeconds(60)
            });

    /// <summary>Настройки 9×9 с выбранным материалом.</summary>
    /// <param name="material">Материал доски; <c>null</c> — авто.</param>
    /// <returns>Настройки партии.</returns>
    private static AppSettings Settings(BoardMaterial? material = null) =>
        AppSettings.From(
            BoardSize.Size9,
            DifficultyLevel.Kyu20,
            StoneColor.Black,
            Komi.For9x9,
            material: material);
}

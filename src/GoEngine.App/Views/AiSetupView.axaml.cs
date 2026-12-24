using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Views;

/// <summary>Экран настройки партии с ИИ: параметры новой партии и две кнопки выхода.</summary>
/// <remarks>
/// Вид не хранит выбор и не применяет настройки сам: клики переводятся в свойства
/// <see cref="AiSetupViewModel"/>, а события модели <see cref="AiSetupViewModel.StartRequested"/>
/// и <see cref="AiSetupViewModel.BackRequested"/> поднимаются дальше оболочке. Так экран
/// проверяется без окна, а навигация и запуск партии остаются в одном месте.
/// </remarks>
public sealed partial class AiSetupView : UserControl
{
    /// <summary>Создаёт экран настройки партии с готовой моделью.</summary>
    /// <param name="viewModel">Модель экрана с текущими настройками партии.</param>
    /// <exception cref="ArgumentNullException">Модель не задана.</exception>
    public AiSetupView(AiSetupViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        ViewModel = viewModel;

        AvaloniaXamlLoader.Load(this);

        DataContext = viewModel;

        WireButton("Size9Button", (_, _) => viewModel.BoardSize = BoardSize.Size9);
        WireButton("Size13Button", (_, _) => viewModel.BoardSize = BoardSize.Size13);
        WireButton("Size19Button", (_, _) => viewModel.BoardSize = BoardSize.Size19);
        WireButton("Level10Button", (_, _) => viewModel.Level = DifficultyLevel.Kyu10);
        WireButton("Level5Button", (_, _) => viewModel.Level = DifficultyLevel.Kyu5);
        WireButton("Level1Button", (_, _) => viewModel.Level = DifficultyLevel.Kyu1);
        WireButton("LevelDan1Button", (_, _) => viewModel.Level = DifficultyLevel.Dan1);
        WireButton("BlackButton", (_, _) => viewModel.PlayerColor = StoneColor.Black);
        WireButton("WhiteButton", (_, _) => viewModel.PlayerColor = StoneColor.White);
        WireButton("KomiDecreaseButton", (_, _) => viewModel.DecreaseKomi());
        WireButton("KomiIncreaseButton", (_, _) => viewModel.IncreaseKomi());
        WireButton("JapaneseButton", (_, _) => viewModel.ScoringRule = ScoringRule.Japanese);
        WireButton("ChineseButton", (_, _) => viewModel.ScoringRule = ScoringRule.Chinese);
        WireButton("BackButton", (_, _) => viewModel.Back());
        WireButton("StartButton", (_, _) => viewModel.Start());

        viewModel.BackRequested += OnBackRequested;
        viewModel.StartRequested += OnStartRequested;
    }

    /// <summary>Модель экрана настройки партии с ИИ.</summary>
    public AiSetupViewModel ViewModel { get; }

    /// <summary>Игрок вернулся на главный экран.</summary>
    public event EventHandler? BackRequested;

    /// <summary>Игрок нажал «Начать партию»: передаются выбранные настройки.</summary>
    public event EventHandler<AppSettings>? StartRequested;

    /// <summary>Заполняет экран текущими настройками партии перед показом.</summary>
    /// <param name="settings">Текущие настройки партии.</param>
    public void Reset(AppSettings settings) => ViewModel.Reset(settings);

    /// <summary>Подписывает кнопку разметки на обработчик нажатия.</summary>
    /// <param name="name">Имя кнопки в разметке.</param>
    /// <param name="handler">Обработчик нажатия.</param>
    private void WireButton(string name, EventHandler<RoutedEventArgs> handler)
    {
        if (this.FindControl<Button>(name) is { } button)
        {
            button.Click += handler;
        }
    }

    /// <summary>Передаёт оболочке запрос возврата на главный экран.</summary>
    /// <param name="sender">Модель экрана.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnBackRequested(object? sender, EventArgs e)
    {
        _ = sender;

        BackRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Передаёт оболочке выбранные настройки для новой партии.</summary>
    /// <param name="sender">Модель экрана.</param>
    /// <param name="e">Признак запроса.</param>
    private void OnStartRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        StartRequested?.Invoke(this, ViewModel.BuildSettings());
    }
}

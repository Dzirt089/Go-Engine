using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.Core;

namespace GoEngine.App.ViewModels;

/// <summary>Модель экрана настройки партии с ИИ.</summary>
/// <remarks>
/// Экран открывается по выбору «Партия с ИИ» на главном и получает текущие настройки партии:
/// размер доски, уровень соперника, цвет игрока, коми и систему подсчёта. Значения проверяются
/// и нормализуются здесь, а не в виде: коми ограничена диапазоном 0–20 и шагом 0,5, а начало
/// партии и возврат назад поднимаются событиями, которые обрабатывает оболочка.
/// </remarks>
public sealed class AiSetupViewModel : INotifyPropertyChanged
{
    /// <summary>Шаг изменения коми.</summary>
    public const double KomiStep = 0.5;

    /// <summary>Минимальное допустимое значение коми.</summary>
    public const double MinKomi = 0;

    /// <summary>Максимальное допустимое значение коми.</summary>
    public const double MaxKomi = 20;

    /// <summary>Подпись японской системы подсчёта.</summary>
    private const string JapaneseLabel = "Японская";

    /// <summary>Подпись китайской системы подсчёта.</summary>
    private const string ChineseLabel = "Китайская";

    /// <summary>Формат показа коми: одна цифра после запятой.</summary>
    private const string KomiFormat = "0.0";

    /// <summary>Уровни, предлагаемые на экране настройки партии с ИИ.</summary>
    private static readonly IReadOnlyList<DifficultyLevel> SetupLevels =
        Array.AsReadOnly<DifficultyLevel>(
        [
            DifficultyLevel.Kyu10,
            DifficultyLevel.Kyu5,
            DifficultyLevel.Kyu1,
            DifficultyLevel.Dan1
        ]);

    private AppSettings _source;
    private BoardSize _boardSize;
    private DifficultyLevel _level;
    private StoneColor _playerColor;
    private double _komi;
    private ScoringRule _scoringRule;

    /// <summary>Создаёт модель с настройками из текущей партии.</summary>
    /// <param name="settings">Текущие настройки партии: с них экран открывается.</param>
    /// <exception cref="ArgumentNullException">Настройки не заданы.</exception>
    public AiSetupViewModel(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _source = settings;
        _boardSize = settings.ToBoardSize();
        _level = settings.ToDifficultyLevel();
        _playerColor = settings.ToPlayerColor();
        _komi = NormalizeKomi(settings.ToKomi().Value);
        _scoringRule = settings.ToScoringRule();
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Игрок нажал «Начать партию».</summary>
    public event EventHandler? StartRequested;

    /// <summary>Игрок нажал «Назад».</summary>
    public event EventHandler? BackRequested;

    /// <summary>Размер доски: 9, 13 или 19.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Размер не 9, 13 и не 19.</exception>
    public BoardSize BoardSize
    {
        get => _boardSize;
        set
        {
            if (value != GoEngine.Core.BoardSize.Size9
                && value != GoEngine.Core.BoardSize.Size13
                && value != GoEngine.Core.BoardSize.Size19)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Размер доски должен быть 9, 13 или 19.");
            }

            if (_boardSize == value)
            {
                return;
            }

            _boardSize = value;

            OnPropertyChanged();
            OnPropertyChanged(nameof(SizeLabel));
            OnPropertyChanged(nameof(IsSize9));
            OnPropertyChanged(nameof(IsSize13));
            OnPropertyChanged(nameof(IsSize19));
        }
    }

    /// <summary>Уровень соперника.</summary>
    /// <exception cref="ArgumentNullException">Уровень не задан.</exception>
    public DifficultyLevel Level
    {
        get => _level;
        set
        {
            ArgumentNullException.ThrowIfNull(value);

            if (_level == value)
            {
                return;
            }

            _level = value;

            OnPropertyChanged();
            OnPropertyChanged(nameof(LevelLabel));
            OnPropertyChanged(nameof(IsLevel10));
            OnPropertyChanged(nameof(IsLevel5));
            OnPropertyChanged(nameof(IsLevel1));
            OnPropertyChanged(nameof(IsLevelDan1));
        }
    }

    /// <summary>Цвет игрока: чёрные или белые.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Выбран цвет, которым нельзя играть.</exception>
    public StoneColor PlayerColor
    {
        get => _playerColor;
        set
        {
            if (value != StoneColor.Black && value != StoneColor.White)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Игрок играет чёрными или белыми.");
            }

            if (_playerColor == value)
            {
                return;
            }

            _playerColor = value;

            OnPropertyChanged();
            OnPropertyChanged(nameof(ColorLabel));
            OnPropertyChanged(nameof(IsBlack));
            OnPropertyChanged(nameof(IsWhite));
        }
    }

    /// <summary>Коми партии: от 0 до 20 с шагом 0,5.</summary>
    /// <remarks>Значение вне диапазона прижимается к границе, а середина шага округляется до 0,5.</remarks>
    public double Komi
    {
        get => _komi;
        set
        {
            var normalized = NormalizeKomi(value);

            if (_komi.Equals(normalized))
            {
                return;
            }

            _komi = normalized;

            OnPropertyChanged();
            OnPropertyChanged(nameof(KomiLabel));
        }
    }

    /// <summary>Система подсчёта: японская или китайская.</summary>
    /// <exception cref="ArgumentNullException">Система подсчёта не задана.</exception>
    public ScoringRule ScoringRule
    {
        get => _scoringRule;
        set
        {
            ArgumentNullException.ThrowIfNull(value);

            if (_scoringRule == value)
            {
                return;
            }

            _scoringRule = value;

            OnPropertyChanged();
            OnPropertyChanged(nameof(ScoringLabel));
            OnPropertyChanged(nameof(IsJapanese));
            OnPropertyChanged(nameof(IsChinese));
        }
    }

    /// <summary>Уровни, которые предлагает экран настройки.</summary>
    public IReadOnlyList<DifficultyLevel> AvailableLevels => SetupLevels;

    /// <summary>Подпись выбранного размера доски.</summary>
    public string SizeLabel => BoardSizes.Label(BoardSize);

    /// <summary>Выбран размер 9×9.</summary>
    public bool IsSize9 => BoardSize == GoEngine.Core.BoardSize.Size9;

    /// <summary>Выбран размер 13×13.</summary>
    public bool IsSize13 => BoardSize == GoEngine.Core.BoardSize.Size13;

    /// <summary>Выбран размер 19×19.</summary>
    public bool IsSize19 => BoardSize == GoEngine.Core.BoardSize.Size19;

    /// <summary>Подпись выбранного уровня соперника.</summary>
    public string LevelLabel => LevelChooser.Rank(Level);

    /// <summary>Выбран уровень 10 кю.</summary>
    public bool IsLevel10 => Level == DifficultyLevel.Kyu10;

    /// <summary>Выбран уровень 5 кю.</summary>
    public bool IsLevel5 => Level == DifficultyLevel.Kyu5;

    /// <summary>Выбран уровень 1 кю.</summary>
    public bool IsLevel1 => Level == DifficultyLevel.Kyu1;

    /// <summary>Выбран уровень 1 дан.</summary>
    public bool IsLevelDan1 => Level == DifficultyLevel.Dan1;

    /// <summary>Подпись выбранного цвета игрока.</summary>
    public string ColorLabel => StoneColorLabels.Label(PlayerColor);

    /// <summary>Игрок играет чёрными.</summary>
    public bool IsBlack => PlayerColor == StoneColor.Black;

    /// <summary>Игрок играет белыми.</summary>
    public bool IsWhite => PlayerColor == StoneColor.White;

    /// <summary>Подпись коми в русской записи: например, «5,5».</summary>
    public string KomiLabel => Komi.ToString(KomiFormat, CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Подпись выбранной системы подсчёта.</summary>
    public string ScoringLabel => ScoringRule == ScoringRule.Chinese ? ChineseLabel : JapaneseLabel;

    /// <summary>Выбрана японская система подсчёта.</summary>
    public bool IsJapanese => ScoringRule == ScoringRule.Japanese;

    /// <summary>Выбрана китайская система подсчёта.</summary>
    public bool IsChinese => ScoringRule == ScoringRule.Chinese;

    /// <summary>Обновляет модель настройками партии: экран открывается с текущими значениями.</summary>
    /// <param name="settings">Текущие настройки партии.</param>
    /// <exception cref="ArgumentNullException">Настройки не заданы.</exception>
    public void Reset(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _source = settings;
        BoardSize = settings.ToBoardSize();
        Level = settings.ToDifficultyLevel();
        PlayerColor = settings.ToPlayerColor();
        Komi = settings.ToKomi().Value;
        ScoringRule = settings.ToScoringRule();
    }

    /// <summary>Увеличивает коми на шаг 0,5 в пределах 0–20.</summary>
    public void IncreaseKomi() => Komi += KomiStep;

    /// <summary>Уменьшает коми на шаг 0,5 в пределах 0–20.</summary>
    public void DecreaseKomi() => Komi -= KomiStep;

    /// <summary>Собирает настройки партии с выбранными значениями.</summary>
    /// <returns>Настройки для новой партии.</returns>
    /// <remarks>
    /// Звук и материал доски не меняются на этом экране и переходят из исходных настроек:
    /// экран настройки партии с ИИ отвечает только за параметры новой партии.
    /// </remarks>
    public AppSettings BuildSettings() => AppSettings.From(
        BoardSize,
        Level,
        PlayerColor,
        new Komi(Komi),
        ScoringRule,
        _source.SoundEnabled,
        _source.ToBoardMaterial());

    /// <summary>Сообщает о запросе начать партию с выбранными настройками.</summary>
    public void Start() => StartRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Сообщает о возврате на главный экран.</summary>
    public void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Прижимает коми к диапазону 0–20 и округляет до шага 0,5.</summary>
    /// <param name="value">Введённое значение.</param>
    /// <returns>Нормализованное значение коми.</returns>
    private static double NormalizeKomi(double value)
    {
        if (double.IsNaN(value))
        {
            return MinKomi;
        }

        var clamped = Math.Clamp(value, MinKomi, MaxKomi);

        return Math.Round(clamped / KomiStep, MidpointRounding.AwayFromZero) * KomiStep;
    }

    /// <summary>Сообщает об изменении свойства модели.</summary>
    /// <param name="propertyName">Имя изменившегося свойства.</param>
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

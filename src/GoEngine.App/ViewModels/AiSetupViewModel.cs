using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using GoEngine.AI;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.Core;

namespace GoEngine.App.ViewModels;

/// <summary>Выбор цвета игрока на экране настройки партии с ИИ.</summary>
/// <remarks>
/// «Случайно» хранится только в пределах экрана: при начале партии генератор случайности
/// выбирает конкретный цвет, и он уже записывается в настройки.
/// </remarks>
public enum PlayerColorOption
{
    /// <summary>Игрок ходит чёрными.</summary>
    Black,

    /// <summary>Игрок ходит белыми.</summary>
    White,

    /// <summary>Цвет выбирается случайно при начале партии.</summary>
    Random
}

/// <summary>Модель экрана настройки партии с ИИ.</summary>
/// <remarks>
/// Экран открывается по выбору «Партия с ИИ» на главном и получает текущие настройки партии:
/// размер доски, уровень соперника, цвет игрока, коми и систему подсчёта. Значения проверяются
/// и нормализуются здесь, а не в виде: коми ограничена диапазоном 0–20 и шагом 0,5, а начало
/// партии и возврат назад поднимаются событиями, которые обрабатывает оболочка. Цвет «Случайно»
/// выбирается инжектированным генератором случайности в момент старта, чтобы тесты были
/// детерминированными, а повторное чтение настроек не меняло выбранную сторону.
/// </remarks>
public sealed class AiSetupViewModel : INotifyPropertyChanged
{
    /// <summary>Шаг изменения коми.</summary>
    public const double KomiStep = 0.5;

    /// <summary>Минимальное допустимое значение коми.</summary>
    public const double MinKomi = 0;

    /// <summary>Максимальное допустимое значение коми.</summary>
    public const double MaxKomi = 20;

    /// <summary>Префикс подписи предпросмотра доски.</summary>
    private const string PreviewCaptionPrefix = "Предпросмотр · ";

    /// <summary>Подпись японской системы подсчёта.</summary>
    private const string JapaneseLabel = "Японская";

    /// <summary>Подпись китайской системы подсчёта.</summary>
    private const string ChineseLabel = "Китайская";

    /// <summary>Подпись случайного выбора цвета.</summary>
    private const string RandomColorLabel = "Случайно";

    /// <summary>Подсказка уровня 30 кю.</summary>
    private const string Kyu30Hint = "Совсем новичок";

    /// <summary>Подсказка уровня 25 кю.</summary>
    private const string Kyu25Hint = "Уверенный новичок";

    /// <summary>Подсказка уровня 20 кю.</summary>
    private const string Kyu20Hint = "Для первых партий";

    /// <summary>Подсказка уровня 15 кю.</summary>
    private const string Kyu15Hint = "Начинающий игрок";

    /// <summary>Подсказка уровня 10 кю из макета.</summary>
    private const string Kyu10Hint = "Спокойная игра для начала";

    /// <summary>Подсказка уровня 8 кю.</summary>
    private const string Kyu8Hint = "Чуть сильнее 10 кю";

    /// <summary>Подсказка уровня 5 кю из макета.</summary>
    private const string Kyu5Hint = "Ровный соперник для практики";

    /// <summary>Подсказка уровня 1 кю из макета.</summary>
    private const string Kyu1Hint = "Сильная игра, нужен опыт";

    /// <summary>Подсказка уровня 1 дан из макета.</summary>
    private const string Dan1Hint = "Максимальная сложность";

    /// <summary>Подсказка уровня 5 дан.</summary>
    private const string Dan5Hint = "Предельная сложность";

    /// <summary>Подсказка для уровней вне лестницы.</summary>
    private const string DefaultLevelHint = "Кю и дан — сила соперника: меньше кю — сильнее.";

    /// <summary>Формат показа коми: одна цифра после запятой.</summary>
    private const string KomiFormat = "0.0";

    /// <summary>Демонстрационная позиция предпросмотра доски на 9×9 из макета.</summary>
    /// <remarks>
    /// Координаты — пары «столбец, строка» от 0 до 8; на других размерах они масштабируются
    /// так же, как в прототипе, а совпавшие после округления точки пропускаются. Это статичная
    /// картинка для предпросмотра, а не партия: камни ставятся начальной расстановкой
    /// (<see cref="Board.WithStone"/>), правила ходов и история не участвуют.
    /// </remarks>
    private static readonly (byte X, byte Y, bool Black)[] PreviewStones =
    [
        (2, 2, true), (6, 2, true), (4, 4, true), (2, 6, true), (5, 6, true), (7, 4, true),
        (3, 2, false), (5, 2, false), (3, 5, false), (4, 6, false), (6, 5, false),
        (2, 4, false), (6, 7, false)
    ];

    private AppSettings _source;
    private BoardSize _boardSize;
    private DifficultyLevel _level;
    private IReadOnlyList<DifficultyLevel> _availableLevels = [];
    private IReadOnlyList<string> _levelItems = [];
    private bool _modelAvailable;
    private StoneColor _playerColor;
    private PlayerColorOption _playerColorChoice;
    private StoneColor? _resolvedRandomColor;
    private double _komi;
    private ScoringRule _scoringRule;
    private Board _previewBoard;
    private readonly Random _random;
    private readonly Func<BoardSize, bool>? _modelAvailableFor;

    /// <summary>Создаёт модель с настройками из текущей партии.</summary>
    /// <param name="settings">Текущие настройки партии: с них экран открывается.</param>
    /// <param name="random">Генератор случайности для выбора цвета «Случайно».</param>
    /// <param name="modelAvailableFor">
    /// Проверка наличия нейросети для размера доски; <c>null</c> — нейросети нет, доступны
    /// только уровни без сети. Оболочка передаёт сюда <c>MainViewModel.HasModelFor</c>.
    /// </param>
    /// <exception cref="ArgumentNullException">Настройки или генератор не заданы.</exception>
    public AiSetupViewModel(
        AppSettings settings,
        Random random,
        Func<BoardSize, bool>? modelAvailableFor = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);

        _source = settings;
        _random = random;
        _modelAvailableFor = modelAvailableFor;
        _boardSize = settings.ToBoardSize();
        _modelAvailable = HasModelFor(_boardSize);
        _availableLevels = LevelChooser.Available(_boardSize, _modelAvailable);
        _levelItems = BuildLevelItems(_availableLevels);
        _level = LevelChooser.Resolve(settings.ToDifficultyLevel(), _boardSize, _modelAvailable);
        _playerColor = settings.ToPlayerColor();
        _playerColorChoice = _playerColor == StoneColor.White ? PlayerColorOption.White : PlayerColorOption.Black;
        _komi = NormalizeKomi(settings.ToKomi().Value);
        _scoringRule = settings.ToScoringRule();
        _previewBoard = BuildPreviewBoard(_boardSize);
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Игрок нажал «Начать партию».</summary>
    public event EventHandler? StartRequested;

    /// <summary>Игрок нажал «Назад».</summary>
    public event EventHandler? BackRequested;

    /// <summary>Генератор случайности выбора цвета «Случайно».</summary>
    /// <remarks>Приходит снаружи: тесты передают генератор с фиксированным seed.</remarks>
    public Random Random => _random;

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
            _previewBoard = BuildPreviewBoard(value);
            var (listChanged, levelChanged) = RefreshLevelAvailability();

            OnPropertyChanged();
            OnPropertyChanged(nameof(SizeLabel));
            OnPropertyChanged(nameof(PreviewSizeLabel));
            OnPropertyChanged(nameof(PreviewCaption));
            OnPropertyChanged(nameof(PreviewBoard));
            OnPropertyChanged(nameof(IsSize9));
            OnPropertyChanged(nameof(IsSize13));
            OnPropertyChanged(nameof(IsSize19));
            NotifyAvailabilityChanged(listChanged, levelChanged);
        }
    }

    /// <summary>Уровень соперника.</summary>
    /// <remarks>
    /// Недоступный для текущей доски без нейросети уровень заменяется резервным
    /// (<see cref="LevelChooser.Resolve"/>): иначе партия упала бы при создании соперника.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Уровень не задан.</exception>
    public DifficultyLevel Level
    {
        get => _level;
        set
        {
            ArgumentNullException.ThrowIfNull(value);

            var resolved = LevelChooser.Resolve(value, _boardSize, _modelAvailable);

            if (_level == resolved)
            {
                return;
            }

            _level = resolved;

            OnPropertyChanged();
            OnPropertyChanged(nameof(LevelLabel));
            OnPropertyChanged(nameof(LevelHint));
            OnPropertyChanged(nameof(SelectedLevelIndex));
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

            var choice = value == StoneColor.White ? PlayerColorOption.White : PlayerColorOption.Black;

            if (_playerColor == value && _playerColorChoice == choice)
            {
                return;
            }

            _playerColor = value;
            _playerColorChoice = choice;
            _resolvedRandomColor = null;

            OnPropertyChanged();
            OnPropertyChanged(nameof(PlayerColorChoice));
            OnPropertyChanged(nameof(ColorLabel));
            OnPropertyChanged(nameof(IsBlack));
            OnPropertyChanged(nameof(IsWhite));
            OnPropertyChanged(nameof(IsRandom));
        }
    }

    /// <summary>Выбор цвета игрока: чёрные, белые или случайно.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Неизвестный вариант выбора.</exception>
    public PlayerColorOption PlayerColorChoice
    {
        get => _playerColorChoice;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Неизвестный выбор цвета игрока.");
            }

            if (_playerColorChoice == value)
            {
                return;
            }

            var previousColor = _playerColor;

            _playerColorChoice = value;
            _resolvedRandomColor = null;

            if (value != PlayerColorOption.Random)
            {
                _playerColor = value == PlayerColorOption.White ? StoneColor.White : StoneColor.Black;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(ColorLabel));
            OnPropertyChanged(nameof(IsBlack));
            OnPropertyChanged(nameof(IsWhite));
            OnPropertyChanged(nameof(IsRandom));

            if (_playerColor != previousColor)
            {
                OnPropertyChanged(nameof(PlayerColor));
            }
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

    /// <summary>Доступные уровни для текущего размера доски и наличия нейросети.</summary>
    /// <remarks>Порядок — лестница силы от 30 кю до 5 дана (<c>LevelChooser.Available</c>).</remarks>
    public IReadOnlyList<DifficultyLevel> AvailableLevels => _availableLevels;

    /// <summary>Подписи строк колеса уровня в порядке <see cref="AvailableLevels"/>.</summary>
    public IReadOnlyList<string> LevelItems => _levelItems;

    /// <summary>Есть ли нейросеть для текущего размера доски.</summary>
    public bool IsModelAvailable => _modelAvailable;

    /// <summary>Номер выбранного уровня в <see cref="AvailableLevels"/>.</summary>
    public int SelectedLevelIndex
    {
        get => IndexOfLevel(_level);

        set
        {
            if (_availableLevels.Count == 0)
            {
                return;
            }

            var index = Math.Clamp(value, 0, _availableLevels.Count - 1);
            var level = _availableLevels[index];

            if (_level == level)
            {
                return;
            }

            Level = level;
        }
    }

    /// <summary>Подсказка об ограничении уровней, когда нейросети для доски нет.</summary>
    public string LevelAvailabilityHint => _modelAvailable
        ? string.Empty
        : $"Для доски {BoardSizes.Label(BoardSize)} нет нейросети: доступны уровни кю 30–8 и 1 дан.";

    /// <summary>Нужно ли показывать подсказку об ограничении уровней.</summary>
    public bool HasLevelAvailabilityHint => !_modelAvailable;

    /// <summary>Подпись выбранного размера доски.</summary>
    public string SizeLabel => BoardSizes.Label(BoardSize);

    /// <summary>Подпись размера доски в предпросмотре: например, «9×9».</summary>
    public string PreviewSizeLabel => SizeLabel;

    /// <summary>Подпись под предпросмотром: «Предпросмотр · 9×9».</summary>
    public string PreviewCaption => $"{PreviewCaptionPrefix}{PreviewSizeLabel}";

    /// <summary>Пустая доска выбранного размера для предпросмотра.</summary>
    public Board PreviewBoard => _previewBoard;

    /// <summary>Материал доски из исходных настроек: авто, кедр или обсидиан.</summary>
    public BoardMaterial PreviewMaterial => _source.ToBoardMaterial();

    /// <summary>Выбран размер 9×9.</summary>
    public bool IsSize9 => BoardSize == GoEngine.Core.BoardSize.Size9;

    /// <summary>Выбран размер 13×13.</summary>
    public bool IsSize13 => BoardSize == GoEngine.Core.BoardSize.Size13;

    /// <summary>Выбран размер 19×19.</summary>
    public bool IsSize19 => BoardSize == GoEngine.Core.BoardSize.Size19;

    /// <summary>Подпись выбранного уровня соперника.</summary>
    public string LevelLabel => LevelChooser.Rank(Level);

    /// <summary>Подсказка к выбранному уровню соперника.</summary>
    public string LevelHint => Level switch
    {
        var level when level == DifficultyLevel.Kyu30 => Kyu30Hint,
        var level when level == DifficultyLevel.Kyu25 => Kyu25Hint,
        var level when level == DifficultyLevel.Kyu20 => Kyu20Hint,
        var level when level == DifficultyLevel.Kyu15 => Kyu15Hint,
        var level when level == DifficultyLevel.Kyu10 => Kyu10Hint,
        var level when level == DifficultyLevel.Kyu8 => Kyu8Hint,
        var level when level == DifficultyLevel.Kyu5 => Kyu5Hint,
        var level when level == DifficultyLevel.Kyu1 => Kyu1Hint,
        var level when level == DifficultyLevel.Dan1 => Dan1Hint,
        var level when level == DifficultyLevel.Dan5 => Dan5Hint,
        _ => DefaultLevelHint
    };

    /// <summary>Подпись выбранного цвета игрока.</summary>
    public string ColorLabel => PlayerColorChoice == PlayerColorOption.Random
        ? RandomColorLabel
        : StoneColorLabels.Label(PlayerColor);

    /// <summary>Игрок играет чёрными.</summary>
    public bool IsBlack => PlayerColorChoice == PlayerColorOption.Black;

    /// <summary>Игрок играет белыми.</summary>
    public bool IsWhite => PlayerColorChoice == PlayerColorOption.White;

    /// <summary>Цвет игрока выбирается случайно при начале партии.</summary>
    public bool IsRandom => PlayerColorChoice == PlayerColorOption.Random;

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

        var previousMaterial = _source.ToBoardMaterial();

        _source = settings;
        _resolvedRandomColor = null;

        BoardSize = settings.ToBoardSize();
        var (listChanged, levelChanged) = RefreshLevelAvailability();
        NotifyAvailabilityChanged(listChanged, levelChanged);
        Level = settings.ToDifficultyLevel();
        PlayerColor = settings.ToPlayerColor();
        PlayerColorChoice = settings.ToPlayerColor() == StoneColor.White
            ? PlayerColorOption.White
            : PlayerColorOption.Black;
        Komi = settings.ToKomi().Value;
        ScoringRule = settings.ToScoringRule();

        if (previousMaterial != PreviewMaterial)
        {
            OnPropertyChanged(nameof(PreviewMaterial));
        }
    }

    /// <summary>Увеличивает коми на шаг 0,5 в пределах 0–20.</summary>
    public void IncreaseKomi() => Komi += KomiStep;

    /// <summary>Уменьшает коми на шаг 0,5 в пределах 0–20.</summary>
    public void DecreaseKomi() => Komi -= KomiStep;

    /// <summary>Собирает настройки партии с выбранными значениями.</summary>
    /// <returns>Настройки для новой партии.</returns>
    /// <remarks>
    /// Звук и материал доски не меняются на этом экране и переходят из исходных настроек:
    /// экран настройки партии с ИИ отвечает только за параметры новой партии. Случайный цвет
    /// фиксируется здесь: повторный вызов возвращает ту же сторону.
    /// </remarks>
    public AppSettings BuildSettings()
    {
        var playerColor = ResolvePlayerColor();

        return AppSettings.From(
            BoardSize,
            Level,
            playerColor,
            new Komi(Komi),
            ScoringRule,
            _source.SoundEnabled,
            _source.ToBoardMaterial());
    }

    /// <summary>Сообщает о запросе начать партию с выбранными настройками.</summary>
    public void Start()
    {
        _ = ResolvePlayerColor();

        StartRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Сообщает о возврате на главный экран.</summary>
    public void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Определяет цвет игрока с учётом случайного выбора.</summary>
    /// <returns>Чёрные или белые.</returns>
    /// <remarks>
    /// Случайный цвет бросается один раз и запоминается до смены выбора или сброса экрана:
    /// иначе «Начать партию» и сборка настроек могли бы разойтись по цвету.
    /// </remarks>
    private StoneColor ResolvePlayerColor()
    {
        if (_playerColorChoice != PlayerColorOption.Random)
        {
            return _playerColor;
        }

        if (_resolvedRandomColor is null)
        {
            _resolvedRandomColor = _random.Next(2) == 0 ? StoneColor.Black : StoneColor.White;

            if (_playerColor != _resolvedRandomColor)
            {
                _playerColor = _resolvedRandomColor;
                OnPropertyChanged(nameof(PlayerColor));
            }
        }

        return _resolvedRandomColor;
    }

    /// <summary>Строит демонстрационную позицию предпросмотра для выбранного размера.</summary>
    /// <param name="size">Размер доски.</param>
    /// <returns>Доска с камнями из макета, масштабированными под размер.</returns>
    private static Board BuildPreviewBoard(BoardSize size)
    {
        var board = new Board(size);
        var scale = (size.Value - 1) / 8.0;
        HashSet<Point> occupied = [];

        foreach (var (x, y, black) in PreviewStones)
        {
            var point = new Point(
                (byte)Math.Round(x * scale, MidpointRounding.AwayFromZero),
                (byte)Math.Round(y * scale, MidpointRounding.AwayFromZero));

            if (point.IsOnBoard(size) && occupied.Add(point))
            {
                board = board.WithStone(point, black ? StoneColor.Black : StoneColor.White);
            }
        }

        return board;
    }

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

    /// <summary>Проверяет наличие нейросети для размера доски.</summary>
    /// <param name="size">Размер доски.</param>
    /// <returns><c>true</c>, если нейросеть для доски доступна.</returns>
    private bool HasModelFor(BoardSize size) => _modelAvailableFor?.Invoke(size) ?? false;

    /// <summary>Строит подписи строк колеса для списка уровней.</summary>
    /// <param name="levels">Уровни в порядке лестницы.</param>
    /// <returns>Подписи «30 кю» … «5 дан» только для чтения.</returns>
    private static IReadOnlyList<string> BuildLevelItems(IReadOnlyList<DifficultyLevel> levels) =>
        Array.AsReadOnly(levels.Select(LevelChooser.Rank).ToArray());

    /// <summary>Пересчитывает доступные уровни по текущему размеру доски и наличию модели.</summary>
    /// <returns>Признаки смены списка уровней и текущего уровня.</returns>
    private (bool ListChanged, bool LevelChanged) RefreshLevelAvailability()
    {
        var modelAvailable = HasModelFor(_boardSize);
        var levels = LevelChooser.Available(_boardSize, modelAvailable);
        var resolved = LevelChooser.Resolve(_level, _boardSize, modelAvailable);
        var listChanged = modelAvailable != _modelAvailable || !levels.SequenceEqual(_availableLevels);
        var levelChanged = resolved != _level;

        _modelAvailable = modelAvailable;
        _availableLevels = levels;

        if (listChanged)
        {
            _levelItems = BuildLevelItems(levels);
        }

        _level = resolved;

        return (listChanged, levelChanged);
    }

    /// <summary>Уведомляет об изменении доступности уровней и выбранного уровня.</summary>
    /// <param name="listChanged">Список доступных уровней изменился.</param>
    /// <param name="levelChanged">Текущий уровень изменился после проверки доступности.</param>
    private void NotifyAvailabilityChanged(bool listChanged, bool levelChanged)
    {
        if (listChanged)
        {
            OnPropertyChanged(nameof(AvailableLevels));
            OnPropertyChanged(nameof(LevelItems));
            OnPropertyChanged(nameof(IsModelAvailable));
            OnPropertyChanged(nameof(SelectedLevelIndex));
        }

        // Подсказка называет размер доски: у 13×13 и 19×19 список уровней без модели одинаков,
        // поэтому уведомлять её нужно при любой смене размера, а не только при смене списка.
        OnPropertyChanged(nameof(LevelAvailabilityHint));
        OnPropertyChanged(nameof(HasLevelAvailabilityHint));

        if (levelChanged)
        {
            OnPropertyChanged(nameof(Level));
            OnPropertyChanged(nameof(LevelLabel));
            OnPropertyChanged(nameof(LevelHint));

            if (!listChanged)
            {
                OnPropertyChanged(nameof(SelectedLevelIndex));
            }
        }
    }

    /// <summary>Ищет уровень в списке доступных.</summary>
    /// <param name="level">Выбранный уровень.</param>
    /// <returns>Номер в списке или 0, если списка нет.</returns>
    private int IndexOfLevel(DifficultyLevel level)
    {
        for (var index = 0; index < _availableLevels.Count; index++)
        {
            if (_availableLevels[index] == level)
            {
                return index;
            }
        }

        return 0;
    }

    /// <summary>Сообщает об изменении свойства модели.</summary>
    /// <param name="propertyName">Имя изменившегося свойства.</param>
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

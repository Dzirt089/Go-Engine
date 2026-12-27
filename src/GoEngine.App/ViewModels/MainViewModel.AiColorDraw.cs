using GoEngine.App.Services;
using GoEngine.Core;

namespace GoEngine.App.ViewModels;

/// <summary>Розыгрыш случайного цвета перед партией с ИИ.</summary>
/// <remarks>
/// Цвет выбирается инжектированным генератором случайности заново для каждой новой партии:
/// «Случайный» в настройках — это выбор, а не конкретный цвет. Оверлей тот же, что у сетевого
/// нигири: сначала короткая фаза «жребий бросается», затем показ итога с цветами сторон,
/// и только после него партия начинается с выпавшим цветом игрока. Паузы идут через
/// <see cref="TimeProvider"/>, поэтому тесты управляют временем, а отмена закрывает розыгрыш
/// и не оставляет таймеров.
/// </remarks>
public sealed partial class MainViewModel
{
    /// <summary>Текст первой фазы розыгрыша: итог ещё не показан.</summary>
    internal const string AiColorDrawSpinText = "Бросаем жребий…";

    /// <summary>Сколько длится первая фаза розыгрыша — «жребий бросается».</summary>
    internal static readonly TimeSpan AiColorDrawSpinDuration = TimeSpan.FromMilliseconds(1200);

    /// <summary>Сколько держится показанный итог розыгрыша до старта партии.</summary>
    internal static readonly TimeSpan AiColorDrawResultDuration = TimeSpan.FromMilliseconds(1400);

    /// <summary>Идёт розыгрыш случайного цвета перед партией с ИИ.</summary>
    private bool _aiColorDrawActive;

    /// <summary>Итог розыгрыша уже показан: цвета сторон можно называть.</summary>
    /// <remarks>
    /// На спине жребия (<c>false</c>) подписи сторон скрыты, на показе итога и после него
    /// (<c>true</c>) показываются настоящие цвета — см. <c>SideColorsRevealed</c>.
    /// </remarks>
    private bool _aiColorDrawRevealed;

    /// <summary>Отмена текущего розыгрыша цвета перед партией с ИИ.</summary>
    private CancellationTokenSource? _aiColorDrawCancellation;

    /// <summary>Идёт розыгрыш случайного цвета перед партией с ИИ.</summary>
    public bool IsAiColorDrawActive => _aiColorDrawActive;

    /// <summary>Отменяет розыгрыш цвета и закрывает оверлей, не начиная партию.</summary>
    /// <returns><c>true</c>, если розыгрыш шёл и был отменён.</returns>
    /// <remarks>
    /// Вызывается при уходе с экрана партии (Back/Esc) и в проверках: отменённое ожидание
    /// не запускает партию задним числом и не оставляет висящих таймеров.
    /// </remarks>
    public bool CancelAiColorDraw()
    {
        if (!CancelAiColorDrawCore())
        {
            return false;
        }

        NotifyColorDraw();
        NotifyAll();

        return true;
    }

    /// <summary>Запускает розыгрыш и после двух фаз начинает партию с выпавшим цветом.</summary>
    /// <param name="settings">Настройки новой партии; цвет в них — «Случайный».</param>
    /// <returns>Задача, завершающаяся стартом партии или отменой розыгрыша.</returns>
    private async Task RunAiColorDrawAsync(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (CancelAiColorDrawCore())
        {
            NotifyColorDraw();
        }

        LogSettings(settings);
        ResetGameState(settings);
        _gameStarted = false;
        _clock.Reset();
        _localFriendMode = false;

        // Жребий бросается заново на каждую партию: кэш прошлого исхода недопустим.
        var playerColor = _random.Next(2) == 0 ? StoneColor.Black : StoneColor.White;
        var cancellation = new CancellationTokenSource();
        _aiColorDrawCancellation = cancellation;
        _aiColorDrawActive = true;
        _aiColorDrawRevealed = false;
        _colorDrawActive = true;
        _colorDrawShowGuess = false;
        _colorDrawShowChoice = false;
        _colorDrawDeadlineSet = false;
        _colorDrawStateText = AiColorDrawSpinText;
        NotifyColorDraw();
        NotifyAll();

        var token = cancellation.Token;

        try
        {
            await Task.Delay(AiColorDrawSpinDuration, _timeProvider, token).ConfigureAwait(true);

            if (token.IsCancellationRequested)
            {
                return;
            }

            // Итог показывается словами и камнями: игрок видит, каким цветом играет он, а каким ИИ.
            // Подписи цветов на экране обновляются сразу вместе с итогом: иначе под оверлеем
            // (особенно в нижней шторке телефона) оставался бы старый цвет прошлой партии.
            _colorDrawStateText = SidesColorLine(playerColor);
            _aiColorDrawRevealed = true;
            _gamePlayerColor = playerColor;
            NotifyColorDraw();
            NotifyAll();

            await Task.Delay(AiColorDrawResultDuration, _timeProvider, token).ConfigureAwait(true);

            if (token.IsCancellationRequested)
            {
                return;
            }
        }
        catch (OperationCanceledException)
        {
            // Отмена (выход с экрана партии): партия не начинается, оверлей уже закрыт отменой.
            return;
        }

        if (!_aiColorDrawActive || !ReferenceEquals(_aiColorDrawCancellation, cancellation))
        {
            return;
        }

        _aiColorDrawActive = false;
        _aiColorDrawCancellation = null;
        cancellation.Dispose();
        _aiColorDrawRevealed = false;
        _colorDrawActive = false;
        _colorDrawStateText = string.Empty;
        NotifyColorDraw();

        _gamePlayerColor = playerColor;
        BeginGame(settings);
        MarkStarted();
        NotifyAll();
        await PlayAiTurnAsync().ConfigureAwait(true);
    }

    /// <summary>Запускает розыгрыш из синхронного пути, не роняя фон нехваткой памяти.</summary>
    /// <param name="settings">Настройки новой партии; цвет в них — «Случайный».</param>
    /// <returns>Задача розыгрыша, завершающаяся без исключения.</returns>
    private async Task RunAiColorDrawInBackgroundAsync(AppSettings settings)
    {
        try
        {
            await RunAiColorDrawAsync(settings).ConfigureAwait(true);
        }
        catch (OutOfMemoryException exception)
        {
            LogAiTurnOutOfMemory(_log, exception.GetType().Name);
        }
    }

    /// <summary>Сбрасывает состояние розыгрыша цвета перед ИИ и отменяет ожидание.</summary>
    /// <returns><c>true</c>, если что-то было активно и сброшено.</returns>
    private bool CancelAiColorDrawCore()
    {
        var changed = false;
        var cancellation = _aiColorDrawCancellation;
        _aiColorDrawCancellation = null;

        if (cancellation is not null)
        {
            cancellation.Cancel();
            cancellation.Dispose();
            changed = true;
        }

        if (_aiColorDrawActive)
        {
            _aiColorDrawActive = false;
            changed = true;
        }

        _aiColorDrawRevealed = false;

        if (!_networkMode && _colorDrawActive)
        {
            _colorDrawActive = false;
            _colorDrawShowGuess = false;
            _colorDrawShowChoice = false;
            _colorDrawDeadlineSet = false;
            _colorDrawStateText = string.Empty;
            changed = true;
        }

        return changed;
    }
}

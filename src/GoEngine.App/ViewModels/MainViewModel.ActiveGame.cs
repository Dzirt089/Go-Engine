using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.Core;

namespace GoEngine.App.ViewModels;

/// <summary>Снимок незавершённой локальной партии: сохранение при выходе и продолжение.</summary>
/// <remarks>
/// Здесь собрано всё, что знает модель партии о незавершённой партии: когда её можно сохранить
/// (локальная, идёт и есть ходы), как собрать снимок и как восстановить позицию повторным
/// применением ходов. Сеть снимок не пишет и не читает: у сетевой партии свой выход и своего
/// продолжения нет. Хранилище приходит конструктором; <c>null</c> — проверки без диска.
/// </remarks>
public sealed partial class MainViewModel
{
    /// <summary>Хранилище снимка незавершённой партии; <c>null</c> — не сохранять и не читать.</summary>
    private readonly ActiveGameStore? _activeGameStore;

    /// <summary>Выход из локальной партии нужно подтвердить.</summary>
    /// <remarks>
    /// Подтверждение спрашивается только у идущей начатой партии с ИИ или с другом. Розыгрыш
    /// цвета ещё не начал партию (его отменяет Esc без вопроса), завершённая партия к продолжению
    /// не предлагается, а сеть спрашивает своим подтверждением выхода.
    /// </remarks>
    public bool NeedsExitConfirmation =>
        !_networkMode && _gameStarted && _game.Status == GameStatus.InProgress && !IsColorDrawActive;

    /// <summary>В партии есть что сохранить для продолжения.</summary>
    /// <remarks>
    /// Пустой снимок (партия только начата, ходов нет) не пишется. Партия, загруженная из SGF,
    /// тоже не сохраняется снимком: он хранит только ходы, и восстановление с пустой доски
    /// потеряло бы фору, начальную расстановку и очередь хода из корня дерева.
    /// </remarks>
    public bool CanSaveActiveGame =>
        !_networkMode
        && _loadedRootProperties is null
        && _game.Status == GameStatus.InProgress
        && _game.Moves.Count > 0;

    /// <summary>Сохраняет снимок незавершённой локальной партии, если есть что сохранить.</summary>
    /// <returns>Успех или причина отказа словами.</returns>
    public Result SaveActiveGame()
    {
        if (_activeGameStore is null || !CanSaveActiveGame)
        {
            return Result.Ok();
        }

        return _activeGameStore.Save(BuildActiveGameSnapshot());
    }

    /// <summary>Сохраняет партию, отменяет поиск соперника и останавливает часы при выходе.</summary>
    /// <returns>Успех или причина отказа сохранения.</returns>
    /// <remarks>
    /// Часы останавливаются, а не ставятся на паузу: игрок вышел из партии, а не приостановил её,
    /// и на главном экране время идти не должно. Снимок собирается до остановки, чтобы накопленное
    /// время попало в файл.
    /// </remarks>
    public Result SaveAndStopActiveGame()
    {
        var saved = SaveActiveGame();
        CancelThinking();
        _clock.Stop();

        return saved;
    }

    /// <summary>Удаляет сохранённый снимок незавершённой партии.</summary>
    /// <remarks>Сеть снимок не трогает: даже загрузка SGF во время сетевой партии уже отклонена,
    /// а случайный вызов очистки не должен удалять чужой локальный снимок.</remarks>
    public void ClearActiveGame()
    {
        if (_networkMode)
        {
            return;
        }

        _ = _activeGameStore?.Clear();
    }

    /// <summary>Восстанавливает партию из снимка и продолжает её.</summary>
    /// <param name="snapshot">Снимок незавершённой партии.</param>
    /// <param name="chosenSettings">
    /// Настройки, выбранные игроком при старте: из них берутся звук и материал доски, а выбор
    /// «Случайный» сохраняется как выбор на будущие партии. <c>null</c> — текущие настройки модели.
    /// </param>
    /// <returns>Успех или причина отказа, если ходы снимка не проходят по правилам.</returns>
    /// <remarks>
    /// Позиция восстанавливается повторным применением ходов на новой партии: так доска, очередь,
    /// пленные, номер хода и история суперко совпадают с исходной без отдельного формата позиции.
    /// История партий не пополняется, лог новой партии не пишется: партия продолжается, а не
    /// начинается заново. После успешного восстановления снимок удаляется, чтобы следующий выход
    /// записал его заново. Если очередь хода за ИИ, запускается обычный механизм его хода.
    /// </remarks>
    public async Task<Result> RestoreActiveGameAsync(ActiveGameSnapshot snapshot, AppSettings? chosenSettings = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (_networkMode)
        {
            return RestoreFailed("нельзя продолжить партию во время сетевой игры");
        }

        if (snapshot.Mode != GameMode.AI && snapshot.Mode != GameMode.Friend)
        {
            return RestoreFailed("снимок сетевой партии не продолжается");
        }

        var size = ActiveGameSnapshot.BoardSizeOf(snapshot.BoardSize);

        if (size is null || !double.IsFinite(snapshot.Komi) || snapshot.Komi < 0)
        {
            return RestoreFailed("в снимке недопустимые размер доски или коми");
        }

        var rule = Enumeration.TryFromName<ScoringRule>(snapshot.ScoringRule);

        if (rule is null)
        {
            return RestoreFailed("в снимке неизвестная система подсчёта");
        }

        var baseSettings = chosenSettings ?? _settings;
        var level = snapshot.Mode == GameMode.AI
            ? LevelChooser.TryParseRank(snapshot.Difficulty) ?? baseSettings.ToDifficultyLevel()
            : baseSettings.ToDifficultyLevel();

        GameState state;

        try
        {
            state = GameState.NewGame(size.Value, new Komi(snapshot.Komi));
        }
        catch (DomainException exception)
        {
            AppLogMessages.ActiveGameRestoreFailed(
                _log,
                $"{exception.GetType().Name}: {exception.Message}");

            return RestoreFailed("недопустимые параметры партии");
        }

        foreach (var encoded in snapshot.Moves)
        {
            if (!ActiveGameSnapshot.TryDecodeMove(encoded, size.Value, state.ToMove, out var move))
            {
                return RestoreFailed("ход партии не разобран");
            }

            var played = state.Play(move);

            if (!played.IsSuccess)
            {
                return RestoreFailed(played.Error ?? "ход партии отклонён правилами");
            }
        }

        if (state.Status != GameStatus.InProgress)
        {
            return RestoreFailed("партия из снимка уже завершена");
        }

        if (CancelAiColorDrawCore())
        {
            NotifyColorDraw();
        }

        CancelThinking();
        _game = state;
        _finishedGameRecorded = false;
        _localFriendMode = snapshot.Mode == GameMode.Friend;
        _loadedRootProperties = null;
        _showTerritory = false;
        _gamePlayerColor = snapshot.PlayerColor;
        _settings = AppSettings.From(
            size.Value,
            level,
            snapshot.PlayerColor,
            new Komi(snapshot.Komi),
            rule,
            baseSettings.SoundEnabled,
            baseSettings.ToBoardMaterial(),
            randomColor: snapshot.Mode == GameMode.AI && baseSettings.IsRandomPlayerColor);
        _scoring.Sync(_game.Board, _game.Status);
        InvalidateScoreCache();
        _gameStarted = true;
        _clock.Start(TimeSpan.FromSeconds(Math.Max(0, snapshot.ElapsedSeconds)));
        StopClockIfFinished();
        ClearActiveGame();
        AppLogMessages.ActiveGameRestored(
            _log,
            _game.Board.Size.ToString(),
            _game.Moves.Count,
            StoneColorLabels.Label(_gamePlayerColor));
        NotifyAll();
        await PlayAiTurnAsync().ConfigureAwait(true);

        return Result.Ok();
    }

    /// <summary>Собирает снимок текущей локальной партии.</summary>
    /// <returns>Снимок с ходами, фактическим цветом и накопленным временем.</returns>
    private ActiveGameSnapshot BuildActiveGameSnapshot()
    {
        var mode = _localFriendMode ? GameMode.Friend : GameMode.AI;
        List<string> moves = [];

        foreach (var move in _game.Moves)
        {
            moves.Add(ActiveGameSnapshot.EncodeMove(move));
        }

        var seconds = Math.Clamp(
            Math.Round(_clock.Elapsed.TotalSeconds, MidpointRounding.AwayFromZero),
            0,
            int.MaxValue);

        return new ActiveGameSnapshot
        {
            Mode = mode,
            BoardSize = _game.Board.Size.Value,
            Difficulty = mode == GameMode.AI ? LevelChooser.Rank(EffectiveLevel()) : null,
            Komi = _game.Komi.Value,
            ScoringRule = _settings.ToScoringRule().Name,
            PlayerColor = _gamePlayerColor,
            Moves = moves.AsReadOnly(),
            ElapsedSeconds = (int)seconds,
            SavedAt = _timeProvider.GetUtcNow()
        };
    }

    /// <summary>Пишет причину отказа восстановления в лог и возвращает результат.</summary>
    /// <param name="reason">Причина словами.</param>
    /// <returns>Неуспешный результат.</returns>
    private Result RestoreFailed(string reason)
    {
        AppLogMessages.ActiveGameRestoreFailed(_log, reason);

        return Result.Fail($"Не удалось продолжить партию: {reason}.");
    }
}

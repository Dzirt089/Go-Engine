using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using GoEngine.AI;
using GoEngine.App.Strength;
using GoEngine.Core;

namespace GoEngine.App.Diagnostics;

/// <summary>Играет партию уровня приложения против KataGo Human SL по GTP.</summary>
/// <remarks>
/// Каждая партия запускает отдельный процесс KataGo с детерминированными seed поиска и сети,
/// чтобы повторный запуск давал те же условия. Правила — Tromp-Taylor (площадь, позиционное
/// суперко), коми как в приложении; счёт и победитель берутся из <see cref="GameState"/>.
/// </remarks>
internal sealed class KataGoStrengthGameRunner : IStrengthGameRunner
{
    /// <summary>Соль к seed для белых: разводит потоки случайности, как в калибровке.</summary>
    private const int WhiteSeedSalt = 1_000_003;

    private readonly StrengthOptions _options;
    private readonly IPositionEvaluator _evaluator;
    private readonly string _modelsDirectory;
    private readonly string _kataGoExecutable;
    private readonly string _configPath;
    private readonly string _humanModel;
    private readonly string _normalModel;
    private readonly string _logDirectory;
    private readonly TimeProvider _time = TimeProvider.System;

    /// <summary>Создаёт исполнитель партий против внешнего KataGo.</summary>
    /// <param name="options">Настройки замера.</param>
    /// <param name="evaluator">Оценщик приложения для выбранного размера доски.</param>
    /// <param name="modelsDirectory">Каталог ONNX-моделей приложения.</param>
    /// <param name="kataGoExecutable">Путь к исполняемому файлу KataGo.</param>
    /// <param name="configPath">Путь к конфигу GTP.</param>
    /// <param name="humanModel">Путь к Human SL модели.</param>
    /// <param name="normalModel">Путь к обычной модели KataGo.</param>
    /// <param name="logDirectory">Каталог логов GTP.</param>
    public KataGoStrengthGameRunner(
        StrengthOptions options,
        IPositionEvaluator evaluator,
        string modelsDirectory,
        string kataGoExecutable,
        string configPath,
        string humanModel,
        string normalModel,
        string logDirectory)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(kataGoExecutable);
        ArgumentException.ThrowIfNullOrWhiteSpace(configPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(humanModel);
        ArgumentException.ThrowIfNullOrWhiteSpace(normalModel);
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);

        _options = options;
        _evaluator = evaluator;
        _modelsDirectory = modelsDirectory;
        _kataGoExecutable = kataGoExecutable;
        _configPath = configPath;
        _humanModel = humanModel;
        _normalModel = normalModel;
        _logDirectory = logDirectory;
    }

    /// <inheritdoc />
    public StrengthGameOutcome Play(StrengthGame game)
    {
        ArgumentNullException.ThrowIfNull(game);

        var started = _time.GetTimestamp();

        try
        {
            using var opponent = new KataGoGtpProcess(
                _kataGoExecutable,
                _configPath,
                _normalModel,
                _humanModel,
                _logDirectory,
                game,
                _options);

            return PlayGame(game, opponent, started);
        }
        catch (Exception exception) when (exception is AiException
            or DomainException
            or IOException
            or InvalidOperationException
            or Win32Exception
            or UnauthorizedAccessException)
        {
            return StrengthGameOutcome.Aborted(
                exception.Message,
                elapsed: _time.GetElapsedTime(started));
        }
    }

    /// <summary>Проводит партию через уже запущенный процесс соперника.</summary>
    /// <param name="game">Партия плана.</param>
    /// <param name="opponent">Процесс KataGo в режиме GTP.</param>
    /// <param name="started">Метка времени старта партии.</param>
    /// <returns>Итог партии или причина аборта.</returns>
    private StrengthGameOutcome PlayGame(StrengthGame game, KataGoGtpProcess opponent, long started)
    {
        var state = GameState.NewGame(game.Size, Komi.For(game.Size));
        var appRandom = new Random(game.Seed);
        var selector = AiFactory.Create(game.Level, appRandom, game.Size, _evaluator, _modelsDirectory);
        var movesText = new List<string>();

        while (!state.Status.IsFinished)
        {
            var color = state.ToMove;
            var colorCode = color == StoneColor.Black ? "B" : "W";
            Move move;

            if (color == game.AppColor)
            {
                move = selector.SelectMove(state);

                if (move.Type == MoveType.Play)
                {
                    var point = GtpProtocol.ToGtp(move.Point, game.Size.Value);
                    var response = opponent.Send($"play {colorCode} {point}");

                    if (!response.Success)
                    {
                        return Aborted($"KataGo отверг ход приложения [{colorCode} {point}]: {response.Payload}", movesText, started);
                    }
                }
                else if (move.Type == MoveType.Pass)
                {
                    var response = opponent.Send($"play {colorCode} pass");

                    if (!response.Success)
                    {
                        return Aborted($"KataGo отверг пас приложения: {response.Payload}", movesText, started);
                    }
                }
                else if (move.IsNone)
                {
                    return Aborted("Селектор приложения вернул отсутствующий ход.", movesText, started);
                }
            }
            else
            {
                var response = opponent.Send($"genmove {colorCode}");

                if (!response.Success)
                {
                    return Aborted($"KataGo {colorCode}: {response.Payload}", movesText, started);
                }

                var parsed = GtpProtocol.FromGtp(response.Payload, color, game.Size.Value);

                if (!parsed.IsSuccess || parsed.Value.IsNone)
                {
                    return Aborted($"Не разобран ход KataGo: «{response.Payload}».", movesText, started);
                }

                move = parsed.Value;
            }

            var played = state.Play(move);

            if (!played.IsSuccess)
            {
                return Aborted(
                    $"Ход отвергнут GoEngine ({color.Name}): {played.Error}",
                    movesText,
                    started);
            }

            var notation = move.Type == MoveType.Play
                ? GtpProtocol.ToGtp(move.Point, game.Size.Value)
                : move.Type == MoveType.Pass ? "pass" : "resign";
            movesText.Add($"{colorCode}:{notation}");
        }

        var finished = state.Finish();

        if (!finished.IsSuccess)
        {
            return Aborted("Партия завершена без результата.", movesText, started);
        }

        var result = finished.Value;
        var winner = result.Winner;

        if (winner is null || winner.Id == StoneColor.Empty.Id)
        {
            return Aborted("Партия завершилась без победителя.", movesText, started);
        }

        return StrengthGameOutcome.Won(
            winner,
            result.Score,
            movesText.Count,
            _time.GetElapsedTime(started),
            string.Join(' ', movesText));
    }

    /// <summary>Создаёт итог аборта с текущим временем и ходами.</summary>
    /// <param name="reason">Причина аборта.</param>
    /// <param name="movesText">Сделанные ходы.</param>
    /// <param name="started">Метка времени старта партии.</param>
    /// <returns>Итог с причиной аборта.</returns>
    private StrengthGameOutcome Aborted(
        string reason,
        List<string> movesText,
        long started) =>
        StrengthGameOutcome.Aborted(reason, movesText.Count, _time.GetElapsedTime(started));

    /// <summary>Процесс KataGo в режиме GTP с построчным чтением ответов.</summary>
    private sealed class KataGoGtpProcess : IDisposable
    {
        private readonly Process _process;
        private readonly StringBuilder _error = new();
        private readonly object _errorLock = new();
        private bool _disposed;

        /// <summary>Запускает KataGo и задаёт размер доски, коми и пустую позицию.</summary>
        /// <param name="executable">Путь к исполняемому файлу.</param>
        /// <param name="configPath">Путь к конфигу GTP.</param>
        /// <param name="normalModel">Путь к обычной модели.</param>
        /// <param name="humanModel">Путь к Human SL модели.</param>
        /// <param name="logDirectory">Каталог логов.</param>
        /// <param name="game">Партия: задаёт размер, профиль и seed.</param>
        /// <param name="options">Настройки визитов и потоков.</param>
        public KataGoGtpProcess(
            string executable,
            string configPath,
            string normalModel,
            string humanModel,
            string logDirectory,
            StrengthGame game,
            StrengthOptions options)
        {
            var start = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = Path.GetDirectoryName(executable) ?? Environment.CurrentDirectory,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            start.ArgumentList.Add("gtp");
            start.ArgumentList.Add("-config");
            start.ArgumentList.Add(configPath);
            start.ArgumentList.Add("-model");
            start.ArgumentList.Add(normalModel);
            start.ArgumentList.Add("-human-model");
            start.ArgumentList.Add(humanModel);
            start.ArgumentList.Add("-override-config");
            start.ArgumentList.Add(BuildOverrides(game, options, logDirectory));
            _process = Process.Start(start) ?? throw new InvalidOperationException("KataGo не запустился.");
            _process.ErrorDataReceived += (_, eventArgs) =>
            {
                if (eventArgs.Data is null)
                {
                    return;
                }

                lock (_errorLock)
                {
                    _error.AppendLine(eventArgs.Data);
                }
            };
            _process.BeginErrorReadLine();
            Require($"boardsize {game.Size.Value.ToString(CultureInfo.InvariantCulture)}");
            Require($"komi {Komi.For(game.Size).Value.ToString(CultureInfo.InvariantCulture)}");
            Require("clear_board");
        }

        /// <summary>Обменивается командой GTP и возвращает успех и текст ответа.</summary>
        /// <param name="command">Команда GTP.</param>
        /// <returns>Признак успеха и текст ответа.</returns>
        /// <exception cref="IOException">Процесс закрыл stdout.</exception>
        public (bool Success, string Payload) Send(string command)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _process.StandardInput.WriteLine(command);
            _process.StandardInput.Flush();
            var lines = new List<string>();

            while (true)
            {
                var line = _process.StandardOutput.ReadLine();

                if (line is null)
                {
                    throw new IOException($"KataGo закрыл stdout после команды «{command}»: {ErrorTail()}");
                }

                if (line.Length == 0)
                {
                    if (lines.Count > 0)
                    {
                        break;
                    }

                    continue;
                }

                lines.Add(line);
            }

            return GtpProtocol.ParseResponse(lines);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                if (!_process.HasExited)
                {
                    _ = SendUnchecked("quit");

                    if (!_process.WaitForExit(3_000))
                    {
                        _process.Kill(entireProcessTree: true);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException
                or InvalidOperationException
                or Win32Exception
                or ObjectDisposedException)
            {
                try
                {
                    _process.Kill(entireProcessTree: true);
                }
                catch (Exception killException) when (killException is InvalidOperationException or Win32Exception)
                {
                    // Процесс уже завершился между проверкой и попыткой остановки — это не ошибка замера.
                }
            }
            finally
            {
                _disposed = true;
                _process.Dispose();
            }
        }

        /// <summary>Собирает строку <c>-override-config</c> для партии.</summary>
        /// <param name="game">Партия плана.</param>
        /// <param name="options">Настройки замера.</param>
        /// <param name="logDirectory">Каталог логов.</param>
        /// <returns>Список переопределений через запятую.</returns>
        private static string BuildOverrides(StrengthGame game, StrengthOptions options, string logDirectory) =>
            string.Join(',',
                $"humanSLProfile={game.Profile}",
                "rules=tromp-taylor",
                "allowResignation=false",
                $"maxVisits={options.MaxVisits.ToString(CultureInfo.InvariantCulture)}",
                "numSearchThreads=1",
                $"numEigenThreadsPerModel={options.EigenThreads.ToString(CultureInfo.InvariantCulture)}",
                "humanSLChosenMoveIgnorePass=false",
                "rootNumSymmetriesToSample=1",
                "delayMoveScale=0",
                "delayMoveMax=0",
                "logAllGTPCommunication=false",
                "logSearchInfo=false",
                "logToStderr=false",
                $"logDir={logDirectory}",
                "nnCacheSizePowerOfTwo=17",
                $"searchRandSeed={game.Seed.ToString(CultureInfo.InvariantCulture)}",
                $"nnRandSeed={game.Seed.ToString(CultureInfo.InvariantCulture)}");

        /// <summary>Отправляет команду и требует успешный ответ.</summary>
        /// <param name="command">Команда GTP.</param>
        private void Require(string command)
        {
            var response = Send(command);

            if (!response.Success)
            {
                throw new InvalidOperationException($"KataGo отверг «{command}»: {response.Payload}; stderr: {ErrorTail()}");
            }
        }

        /// <summary>Отправляет команду при освобождении, не бросая наружу.</summary>
        /// <param name="command">Команда GTP.</param>
        /// <returns>Признак успеха ответа или <c>false</c> при ошибке ввода-вывода.</returns>
        private bool SendUnchecked(string command)
        {
            try
            {
                return Send(command).Success;
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException or ObjectDisposedException)
            {
                return false;
            }
        }

        /// <summary>Возвращает хвост stderr для сообщения об ошибке.</summary>
        /// <returns>Последние строки stderr, не длиннее 2000 символов.</returns>
        private string ErrorTail()
        {
            lock (_errorLock)
            {
                var text = _error.ToString();

                return text.Length <= 2_000 ? text : text[^2_000..];
            }
        }
    }
}

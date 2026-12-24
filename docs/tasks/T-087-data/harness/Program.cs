using System.Diagnostics;
using System.Globalization;
using System.Text;
using GoEngine.AI;
using GoEngine.AI.Onnx;
using GoEngine.Core;

namespace MatchRunner;

internal static class Program
{
    private const string GtpLetters = "ABCDEFGHJKLMNOPQRST";
    private const int WhiteSeedSalt = 1_000_003;

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            var options = Options.Parse(args);
            return Run(options);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"ОШИБКА: {exception}");
            return 1;
        }
    }

    private static int Run(Options options)
    {
        var size = options.Size switch
        {
            9 => BoardSize.Size9,
            13 => BoardSize.Size13,
            19 => BoardSize.Size19,
            _ => throw new ArgumentException("Размер доски: 9, 13 или 19")
        };
        var komi = options.Komi ?? Komi.For(size);
        var level = ResolveLevel(options.Level);
        var modelsDirectory = options.ModelsDirectory;

        if (ModelProfiles.FindForBoardSize(size.Value) is not { } profile)
        {
            throw new InvalidOperationException($"Нет профиля модели для {size}");
        }

        var modelPath = Path.Combine(modelsDirectory, profile.FileName);
        var loaded = OnnxEvaluator.Load(modelPath);
        if (!loaded.IsSuccess || loaded.Value is null)
        {
            throw new InvalidOperationException($"Не загружена модель {modelPath}: {loaded.Error}");
        }

        using var evaluator = loaded.Value;
        var cachingEvaluator = new CachingEvaluator((IPositionEvaluator)evaluator, size.Value);

        var opponentLabel = options.Opponent == "gnugo" ? $"gnugo_level_{options.GnuGoLevel}" : options.Profile;
        using var kata = GtpOpponent.Create(options, size, komi, opponentLabel);
        Console.WriteLine($"Соперник запущен: {opponentLabel}, size {size}, komi {komi}, level {level.Name}, модель {profile.FileName}");
        Console.WriteLine("game;app_color;winner;app_won;b;w;moves;seconds;abort");

        var outPath = Path.GetFullPath(options.Output);
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        var newFile = !File.Exists(outPath);
        using var writer = new StreamWriter(outPath, append: true, new UTF8Encoding(false));
        if (newFile)
        {
            writer.WriteLine("game;size;app_level;app_profile;app_color;winner;app_won;black;white;moves;seconds;abort;moves_text");
        }

        for (var index = 0; index < options.Games; index++)
        {
            var appIsBlack = index % 2 == 0;
            var gameSeed = unchecked(options.Seed + index * 7919);
            var blackSeed = appIsBlack ? gameSeed : unchecked(gameSeed + WhiteSeedSalt);
            var whiteSeed = appIsBlack ? unchecked(gameSeed + WhiteSeedSalt) : gameSeed;
            var appRandom = new Random(appIsBlack ? blackSeed : whiteSeed);
            var appSelector = AiFactory.Create(level, appRandom, size, cachingEvaluator, modelsDirectory);
            var game = GameState.NewGame(size, komi);
            var movesText = new List<string>();
            var stopwatch = Stopwatch.StartNew();
            string? abort = null;
            try
            {
                kata.NewGame();
                while (!game.Status.IsFinished)
                {
                    var color = game.ToMove;
                    var appTurn = color == StoneColor.Black ? appIsBlack : !appIsBlack;
                    Move move;
                    if (appTurn)
                    {
                        move = appSelector.SelectMove(game);
                        var gtpColor = color == StoneColor.Black ? "B" : "W";
                        if (move.Type == MoveType.Resign)
                        {
                            abort = "Сдача приложения: счёт не определён";
                            break;
                        }

                        var gtpPoint = move.Type == MoveType.Pass ? "pass" : ToGtp(move.Point, size.Value);
                        var playResponse = kata.Send($"play {gtpColor} {gtpPoint}");
                        if (!playResponse.Success)
                        {
                            abort = $"Соперник отверг ход приложения [{gtpColor} {gtpPoint}]: {playResponse.Payload}";
                            break;
                        }
                    }
                    else
                    {
                        var gtpColor = color == StoneColor.Black ? "B" : "W";
                        var generated = kata.Send($"genmove {gtpColor}");
                        if (!generated.Success)
                        {
                            abort = $"Ошибка genmove {gtpColor}: {generated.Payload}";
                            break;
                        }

                        move = ParseOpponentMove(generated.Payload, color, size.Value, ref abort);
                        if (abort is not null)
                        {
                            break;
                        }
                    }

                    if (!game.Status.IsFinished && move.Type == MoveType.Resign)
                    {
                        abort = $"Сдача {(appTurn ? "приложения" : "KataGo")}: счёт не определён";
                        break;
                    }

                    var played = game.Play(move);
                    if (!played.IsSuccess)
                    {
                        abort = $"Ход отвергнут GoEngine ({(appTurn ? "приложение" : "KataGo")}): {move} — {played.Error}";
                        break;
                    }

                    movesText.Add($"{(color == StoneColor.Black ? "B" : "W")}:{(move.Type == MoveType.Pass ? "pass" : ToGtp(move.Point, size.Value))}");
                }
            }
            catch (Exception exception)
            {
                abort = $"Исключение: {exception.GetType().Name}: {exception.Message}";
            }

            stopwatch.Stop();
            string? appWon = null;
            double? blackScore = null;
            double? whiteScore = null;
            string? winner = null;
            if (abort is null)
            {
                var finished = game.Finish();
                if (finished.IsSuccess && finished.Value.Score is { } score)
                {
                    blackScore = score.Black;
                    whiteScore = score.White;
                    var winnerColor = score.Winner;
                    winner = winnerColor == StoneColor.Black ? "B" : winnerColor == StoneColor.White ? "W" : "draw";
                    appWon = winnerColor == (appIsBlack ? StoneColor.Black : StoneColor.White) ? "1" : "0";
                }
                else
                {
                    abort = "Партия завершена без счёта";
                }
            }

            Console.WriteLine(string.Join(';',
                index,
                appIsBlack ? "B" : "W",
                winner ?? "-",
                appWon ?? "-",
                blackScore?.ToString("0.##", CultureInfo.InvariantCulture) ?? "-",
                whiteScore?.ToString("0.##", CultureInfo.InvariantCulture) ?? "-",
                movesText.Count,
                stopwatch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture),
                abort ?? "-"));

            var line = string.Join(';',
                index,
                size.Value,
                level.Name,
                opponentLabel,
                appIsBlack ? "B" : "W",
                winner ?? "-",
                appWon ?? "-",
                blackScore?.ToString("0.##", CultureInfo.InvariantCulture) ?? "-",
                whiteScore?.ToString("0.##", CultureInfo.InvariantCulture) ?? "-",
                movesText.Count,
                stopwatch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture),
                abort ?? "-",
                string.Join(' ', movesText));
            writer.WriteLine(line);
            writer.Flush();
        }

        return 0;
    }

    private static Move ParseOpponentMove(string payload, StoneColor color, int size, ref string? abort)
    {
        var token = payload.Trim().Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (token.Equals("pass", StringComparison.OrdinalIgnoreCase))
        {
            return Move.Pass(color);
        }

        if (token.Equals("resign", StringComparison.OrdinalIgnoreCase))
        {
            return Move.Resign(color);
        }

        if (token.Length < 2)
        {
            abort = $"Не разобран ход KataGo: '{payload}'";
            return Move.None;
        }

        var column = token[0];
        if (column is >= 'a' and <= 'z')
        {
            column = (char)(column - 'a' + 'A');
        }

        var x = GtpLetters.IndexOf(column);
        if (x < 0 || !int.TryParse(token[1..], out var row) || row < 1 || row > size)
        {
            abort = $"Не разобран ход KataGo: '{payload}'";
            return Move.None;
        }

        return Move.Play(new Point((byte)x, (byte)(size - row)), color);
    }

    private static string ToGtp(Point point, int size)
    {
        var column = GtpLetters[point.X];
        var row = size - point.Y;
        return $"{column}{row}";
    }

    private static DifficultyLevel ResolveLevel(string name) => name switch
    {
        "Kyu30" => DifficultyLevel.Kyu30,
        "Kyu25" => DifficultyLevel.Kyu25,
        "Kyu20" => DifficultyLevel.Kyu20,
        "Kyu15" => DifficultyLevel.Kyu15,
        "Kyu10" => DifficultyLevel.Kyu10,
        "Kyu8" => DifficultyLevel.Kyu8,
        "Kyu5" => DifficultyLevel.Kyu5,
        "Kyu1" => DifficultyLevel.Kyu1,
        "Dan1" => DifficultyLevel.Dan1,
        "Dan5" => DifficultyLevel.Dan5,
        _ => throw new ArgumentException($"Неизвестный уровень: {name}")
    };

    private sealed class CachingEvaluator(IPositionEvaluator inner, int loadedSize) : IPositionEvaluator
    {
        public PositionEvaluation Evaluate(Board board, StoneColor toMove, Komi komi, IReadOnlyList<Move> moves) =>
            inner.Evaluate(board, toMove, komi, moves);

        public bool LoadModelForBoardSize(int boardSize, string modelsDirectory) => boardSize == loadedSize;
    }

    private sealed class GtpOpponent : IDisposable
    {
        private readonly Process _process;
        private readonly StringBuilder _error = new();
        private readonly object _errorLock = new();

        private GtpOpponent(ProcessStartInfo start, BoardSize size, Komi komi, int? gnugoLevel)
        {
            _process = Process.Start(start) ?? throw new InvalidOperationException("Соперник не запустился");
            _process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null)
                {
                    return;
                }

                lock (_errorLock)
                {
                    _error.AppendLine(e.Data);
                }
            };
            _process.BeginErrorReadLine();
            Check($"boardsize {size.Value}");
            Check($"komi {komi.Value.ToString(CultureInfo.InvariantCulture)}");
            if (gnugoLevel is { } level)
            {
                Check($"level {level}");
            }
        }

        public static GtpOpponent Create(Options options, BoardSize size, Komi komi, string opponentLabel)
        {
            if (options.Opponent == "gnugo")
            {
                // Рабочий каталог может ещё не существовать (например, значение по умолчанию
                // в новом окружении): ProcessStartInfo падает, если WorkingDirectory не найден.
                Directory.CreateDirectory(options.WorkDirectory);
                var start = new ProcessStartInfo
                {
                    FileName = "wsl.exe",
                    WorkingDirectory = options.WorkDirectory,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                start.ArgumentList.Add("-e");
                start.ArgumentList.Add(options.GnuGoPath);
                start.ArgumentList.Add("--mode");
                start.ArgumentList.Add("gtp");
                start.ArgumentList.Add("--quiet");
                start.ArgumentList.Add("--never-resign");
                start.ArgumentList.Add("--chinese-rules");
                return new GtpOpponent(start, size, komi, options.GnuGoLevel);
            }

            var kataDirectory = options.KataGoDirectory;
            var exe = Path.Combine(kataDirectory, "katago.exe");
            var config = Path.Combine(kataDirectory, "gtp_human5k_example.cfg");
            var logDir = Path.Combine(options.WorkDirectory, "gtp_logs");
            Directory.CreateDirectory(logDir);
            var overrides = string.Join(',',
                $"humanSLProfile={options.Profile}",
                "rules=tromp-taylor",
                "allowResignation=false",
                $"maxVisits={options.MaxVisits}",
                "numSearchThreads=1",
                $"numEigenThreadsPerModel={options.EigenThreads}",
                "humanSLChosenMoveIgnorePass=false",
                "rootNumSymmetriesToSample=1",
                "logAllGTPCommunication=false",
                "logSearchInfo=false",
                "logToStderr=false",
                $"logDir={logDir}",
                "nnCacheSizePowerOfTwo=17");
            var kataStart = new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = kataDirectory,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            kataStart.ArgumentList.Add("gtp");
            kataStart.ArgumentList.Add("-config");
            kataStart.ArgumentList.Add(config);
            kataStart.ArgumentList.Add("-model");
            kataStart.ArgumentList.Add(options.NormalModel);
            kataStart.ArgumentList.Add("-human-model");
            kataStart.ArgumentList.Add(options.HumanModel);
            kataStart.ArgumentList.Add("-override-config");
            kataStart.ArgumentList.Add(overrides);
            return new GtpOpponent(kataStart, size, komi, null);
        }

        private void Check(string command)
        {
            var response = Send(command);
            if (!response.Success)
            {
                throw new InvalidOperationException($"Соперник отверг '{command}': {response.Payload}; stderr: {ErrorTail()}");
            }
        }

        public void NewGame()
        {
            var response = Send("clear_board");
            if (!response.Success)
            {
                throw new InvalidOperationException($"clear_board: {response.Payload}; stderr: {ErrorTail()}");
            }
        }

        public (bool Success, string Payload) Send(string command)
        {
            _process.StandardInput.WriteLine(command);
            _process.StandardInput.Flush();
            var lines = new List<string>();
            while (true)
            {
                var line = _process.StandardOutput.ReadLine();
                if (line is null)
                {
                    throw new IOException($"KataGo закрыл stdout после команды '{command}'; stderr: {ErrorTail()}");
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

            var responseLine = lines.FirstOrDefault(l => l.StartsWith('=') || l.StartsWith('?'));
            if (responseLine is null)
            {
                return (false, string.Join(" | ", lines));
            }

            var success = responseLine.StartsWith('=');
            var payload = responseLine[1..].Trim();
            if (lines.Count > 1)
            {
                var extra = string.Join(" ", lines.Where(l => !ReferenceEquals(l, responseLine)).Select(l => l.Trim()));
                payload = payload.Length == 0 ? extra : payload + " " + extra;
            }

            return (success, payload);
        }

        public string ErrorTail()
        {
            lock (_errorLock)
            {
                var text = _error.ToString();
                return text.Length <= 2000 ? text : text[^2000..];
            }
        }

        public void Dispose()
        {
            try
            {
                if (!_process.HasExited)
                {
                    Send("quit");
                    if (!_process.WaitForExit(5000))
                    {
                        _process.Kill(true);
                    }
                }
            }
            catch
            {
                try
                {
                    _process.Kill(true);
                }
                catch
                {
                }
            }
            finally
            {
                _process.Dispose();
            }
        }
    }

    private sealed record Options
    {
        public int Size { get; init; } = 9;
        public string Level { get; init; } = "Kyu15";
        public string Opponent { get; init; } = "kata";
        public string Profile { get; init; } = "rank_15k";
        public int GnuGoLevel { get; init; } = 10;
        public string GnuGoPath { get; init; } = "gnugo";
        public int Games { get; init; } = 1;
        public int Seed { get; init; } = 20261218;
        public Komi? Komi { get; init; }
        public string Output { get; init; } = "matches.csv";
        public string ModelsDirectory { get; init; } = "models";
        public string KataGoDirectory { get; init; } = Path.Combine(Path.GetTempPath(), "go-verify", "katago");
        public string NormalModel { get; init; } = Path.Combine(Path.GetTempPath(), "go-verify", "small-model.txt.gz");
        public string HumanModel { get; init; } = Path.Combine(Path.GetTempPath(), "go-verify", "human-model-github.bin.gz");
        public string WorkDirectory { get; init; } = Path.Combine(Path.GetTempPath(), "go-verify");
        public int MaxVisits { get; init; } = 1;
        public int EigenThreads { get; init; } = 8;

        public static Options Parse(string[] args)
        {
            var options = new Options();
            for (var i = 0; i < args.Length; i++)
            {
                var key = args[i];
                string Value() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Нет значения для {key}");
                options = key switch
                {
                    "--size" => options with { Size = int.Parse(Value(), CultureInfo.InvariantCulture) },
                    "--level" => options with { Level = Value() },
                    "--opponent" => options with { Opponent = Value() },
                    "--profile" => options with { Profile = Value() },
                    "--gnugo-level" => options with { GnuGoLevel = int.Parse(Value(), CultureInfo.InvariantCulture) },
                    "--gnugo-path" => options with { GnuGoPath = Value() },
                    "--games" => options with { Games = int.Parse(Value(), CultureInfo.InvariantCulture) },
                    "--seed" => options with { Seed = int.Parse(Value(), CultureInfo.InvariantCulture) },
                    "--komi" => options with { Komi = new Komi(double.Parse(Value(), CultureInfo.InvariantCulture)) },
                    "--out" => options with { Output = Value() },
                    "--models" => options with { ModelsDirectory = Value() },
                    "--katago-dir" => options with { KataGoDirectory = Value() },
                    "--normal-model" => options with { NormalModel = Value() },
                    "--human-model" => options with { HumanModel = Value() },
                    "--work-dir" => options with { WorkDirectory = Value() },
                    "--max-visits" => options with { MaxVisits = int.Parse(Value(), CultureInfo.InvariantCulture) },
                    "--eigen-threads" => options with { EigenThreads = int.Parse(Value(), CultureInfo.InvariantCulture) },
                    _ => throw new ArgumentException($"Неизвестный аргумент: {key}")
                };
            }

            return options;
        }
    }
}

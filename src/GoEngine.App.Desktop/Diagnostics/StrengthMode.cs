using System.ComponentModel;
using System.IO.Compression;
using System.Text;
using GoEngine.AI;
using GoEngine.AI.Onnx;
using GoEngine.App.Strength;
using GoEngine.Core;

namespace GoEngine.App.Diagnostics;

/// <summary>Ручной режим замера силы уровня против эталонного KataGo Human SL.</summary>
/// <remarks>
/// Режим не входит в <c>check.ps1</c> / CI: партии с внешним соперником идут минуты.
/// Он повторяем: seed партий, цвета, правила, коми и параметры поиска фиксированы, эталонные
/// модели и сборка KataGo лежат в <c>models/reference</c> и проверяются контрактом.
/// </remarks>
internal static class StrengthMode
{
    /// <summary>Имя эталонного архива KataGo в <c>models/reference/katago</c>.</summary>
    private const string KataGoZipName = "katago-v1.19.0-eigenavx2-windows-x64.zip";

    /// <summary>Каталог распаковки эталонного KataGo в <c>artifacts/strength</c>.</summary>
    private const string KataGoExtractDirectory = "katago-v1.19.0";

    /// <summary>Запускает замер по аргументам командной строки.</summary>
    /// <param name="args">Аргументы процесса, включая ключ <c>--strength</c>.</param>
    /// <returns>0, если отчёт и CSV собраны; 1 при ошибке аргументов, ассетов или записи.</returns>
    public static int Run(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (!StrengthOptions.TryParse(WithoutModeKey(args), out var options, out var error))
        {
            Console.Error.WriteLine($"Go Engine: --strength: {error}");

            return 1;
        }

        try
        {
            var modelsDirectory = Program.FindModelsDirectory()
                ?? throw new InvalidOperationException("Каталог models не найден рядом с приложением.");
            var referenceDirectory = Path.Combine(modelsDirectory, "reference");
            var humanModel = RequireFile(
                options.HumanModel ?? Path.Combine(referenceDirectory, "human-sl", "b18c384nbt-humanv0.bin.gz"),
                "Human SL модель");
            var normalModel = RequireFile(
                options.NormalModel ?? Path.Combine(referenceDirectory, "normal", "g170e-b10c128-s1141046784-d204142634.txt.gz"),
                "обычная модель KataGo");
            var config = RequireFile(
                options.KataGoConfig ?? Path.Combine(referenceDirectory, "katago", "gtp_human5k_example.cfg"),
                "конфиг GTP KataGo");
            var kataGo = ResolveKataGoExecutable(options.KataGoExecutable, referenceDirectory, modelsDirectory);
            var profile = ModelProfiles.FindForBoardSize(options.Size.Value)
                ?? throw new InvalidOperationException($"Нет профиля ONNX-модели для доски {options.Size}.");
            var modelPath = RequireFile(Path.Combine(modelsDirectory, profile.FileName), "ONNX-модель приложения");
            var loaded = OnnxEvaluator.Load(modelPath);

            if (!loaded.IsSuccess || loaded.Value is null)
            {
                throw new InvalidOperationException($"Модель приложения не загружена: {loaded.Error}");
            }

            using var evaluator = loaded.Value;
            var cached = new ModelCachingEvaluator((IPositionEvaluator)evaluator, options.Size.Value);
            var logDirectory = Path.Combine(Path.GetTempPath(), "goengine-strength-gtp");
            Directory.CreateDirectory(logDirectory);
            var runner = new KataGoStrengthGameRunner(
                options,
                cached,
                modelsDirectory,
                kataGo,
                config,
                humanModel,
                normalModel,
                logDirectory);
            var report = new StrengthRunner(TimeProvider.System).Run(options, runner);
            Console.Write(report.ToMarkdown());
            var outputPath = Path.GetFullPath(options.OutputPath);
            var directory = Path.GetDirectoryName(outputPath);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(outputPath, report.ToCsv(), new UTF8Encoding(false));
            Console.WriteLine($"Go Engine: CSV замера записан в {Path.GetFileName(outputPath)}.");

            return 0;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidOperationException
            or ArgumentException
            or Win32Exception)
        {
            Console.Error.WriteLine($"Go Engine: --strength: {exception.Message}");

            return 1;
        }
    }

    /// <summary>Находит исполняемый файл KataGo: из аргумента или из эталонного zip.</summary>
    /// <param name="overridePath">Путь из <c>--katago</c> или <c>null</c>.</param>
    /// <param name="referenceDirectory">Каталог <c>models/reference</c>.</param>
    /// <param name="modelsDirectory">Каталог <c>models</c> (для поиска корня репозитория).</param>
    /// <returns>Путь к исполняемому файлу KataGo.</returns>
    /// <remarks>
    /// На Windows эталонный архив распаковывается в <c>artifacts/strength/katago-v1.19.0</c>
    /// один раз. На других ОС zip содержит Windows-сборку, поэтому нужен свой бинарник
    /// через <c>--katago</c>.
    /// </remarks>
    private static string ResolveKataGoExecutable(
        string? overridePath,
        string referenceDirectory,
        string modelsDirectory)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return RequireFile(overridePath, "исполняемый файл KataGo");
        }

        if (!OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException("Для этой ОС нужен свой KataGo: укажите --katago <путь>.");
        }

        var zip = RequireFile(
            Path.Combine(referenceDirectory, "katago", KataGoZipName),
            "архив KataGo");
        var repositoryRoot = Directory.GetParent(modelsDirectory)?.FullName ?? modelsDirectory;
        var destination = Path.Combine(repositoryRoot, "artifacts", "strength", KataGoExtractDirectory);
        var executable = Path.Combine(destination, "katago.exe");

        if (!File.Exists(executable))
        {
            Directory.CreateDirectory(destination);
            ZipFile.ExtractToDirectory(zip, destination, overwriteFiles: true);
        }

        return executable;
    }

    /// <summary>Проверяет, что файл существует, и возвращает полный путь.</summary>
    /// <param name="path">Путь к файлу.</param>
    /// <param name="what">Название файла для сообщения об ошибке.</param>
    /// <returns>Полный путь к существующему файлу.</returns>
    /// <exception cref="InvalidOperationException">Файл не найден.</exception>
    private static string RequireFile(string path, string what)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = Path.GetFullPath(path);

        if (!File.Exists(fullPath))
        {
            throw new InvalidOperationException($"{what} не найден: {fullPath}");
        }

        return fullPath;
    }

    /// <summary>Убирает ключ режима из аргументов, оставляя его аргументы.</summary>
    /// <param name="args">Аргументы процесса.</param>
    /// <returns>Аргументы без первого вхождения <c>--strength</c>.</returns>
    /// <remarks>Повторный <c>--strength</c> остаётся ошибкой разбора: опечатка не должна молча выбирать режим.</remarks>
    private static string[] WithoutModeKey(string[] args)
    {
        var remaining = new List<string>(args.Length);
        var removed = false;

        foreach (var argument in args)
        {
            if (!removed && string.Equals(argument, ModeArguments.Strength, StringComparison.Ordinal))
            {
                removed = true;

                continue;
            }

            remaining.Add(argument);
        }

        return [.. remaining];
    }
}

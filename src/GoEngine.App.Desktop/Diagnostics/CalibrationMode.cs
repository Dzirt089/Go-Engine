using System.Text;
using GoEngine.AI;
using GoEngine.AI.Onnx;
using GoEngine.App.Calibration;
using GoEngine.Core;

namespace GoEngine.App.Diagnostics;

/// <summary>Ручной режим калибровки: матрица «уровень против уровня» и CSV.</summary>
/// <remarks>
/// Режим не входит в <c>check.ps1</c> и CI: полная матрица идёт часы. Один оценщик загружается
/// на весь прогон; без модели уровни с сетью честно помечаются «нет модели», а партии кю
/// продолжают играть. Разбор аргументов — в <see cref="CalibrationOptions"/>, чтобы тесты
/// проверяли его без окна и без self-play.
/// </remarks>
internal static class CalibrationMode
{
    /// <summary>Запускает калибровку по аргументам командной строки.</summary>
    /// <param name="args">Аргументы процесса, включая ключ <c>--calibrate</c>.</param>
    /// <returns>0, если таблица и CSV собраны; 1 при ошибке аргументов или записи.</returns>
    public static int Run(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (!CalibrationOptions.TryParse(WithoutModeKey(args), out var options, out var error))
        {
            Console.Error.WriteLine($"Go Engine: --calibrate: {error}");

            return 1;
        }

        OnnxEvaluator? evaluator = null;

        try
        {
            var modelsDirectory = Program.FindModelsDirectory();
            evaluator = LoadEvaluator(options.Size, modelsDirectory);
            IPositionEvaluator? selectorEvaluator = evaluator is null
                ? null
                : new ModelCachingEvaluator(evaluator, options.Size.Value);

            if (selectorEvaluator is null)
            {
                Console.WriteLine("Go Engine: модель не найдена — уровни с сетью будут помечены «нет модели».");
            }

            var report = new CalibrationRunner(TimeProvider.System).Run(
                options with { NeuralModelAvailable = selectorEvaluator is not null },
                new SelfPlayCalibrationGameRunner(
                    options.Size,
                    Komi.For(options.Size),
                    selectorEvaluator,
                    modelsDirectory));

            Console.Write(report.ToMarkdown());

            try
            {
                var path = Path.GetFullPath(options.OutputPath);
                var directory = Path.GetDirectoryName(path);

                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(path, report.ToCsv(), new UTF8Encoding(false));
                Console.WriteLine($"Go Engine: CSV калибровки записан в {Path.GetFileName(path)}.");
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException)
            {
                Console.Error.WriteLine($"Go Engine: --calibrate: не удалось записать CSV — {exception.Message}");

                return 1;
            }

            return 0;
        }
        finally
        {
            evaluator?.Dispose();
        }
    }

    /// <summary>Убирает ключ режима из аргументов, оставляя его аргументы.</summary>
    /// <param name="args">Аргументы процесса.</param>
    /// <returns>Аргументы без первого вхождения <c>--calibrate</c>.</returns>
    /// <remarks>
    /// Повторный <c>--calibrate</c> остаётся в списке и становится понятной ошибкой разбора:
    /// два режима в одной командной строке — опечатка, а не повод выбрать один молча.
    /// </remarks>
    private static string[] WithoutModeKey(string[] args)
    {
        var remaining = new List<string>(args.Length);
        var removed = false;

        foreach (var argument in args)
        {
            if (!removed && string.Equals(argument, ModeArguments.Calibrate, StringComparison.Ordinal))
            {
                removed = true;

                continue;
            }

            remaining.Add(argument);
        }

        return [.. remaining];
    }

    /// <summary>Загружает модель, подходящую для размера доски, если она есть.</summary>
    /// <param name="size">Размер доски.</param>
    /// <param name="modelsDirectory">Каталог моделей или <c>null</c>.</param>
    /// <returns>Оценщик с одной загрузкой модели или <c>null</c>, если модели нет.</returns>
    private static OnnxEvaluator? LoadEvaluator(BoardSize size, string? modelsDirectory)
    {
        if (modelsDirectory is null || ModelProfiles.FindForBoardSize(size.Value) is not { } profile)
        {
            return null;
        }

        var path = Path.Combine(modelsDirectory, profile.FileName);

        if (!File.Exists(path))
        {
            return null;
        }

        var loaded = OnnxEvaluator.Load(path);

        if (!loaded.IsSuccess)
        {
            Console.Error.WriteLine($"Go Engine: модель не загружена — {loaded.Error}.");

            return null;
        }

        return loaded.Value;
    }
}

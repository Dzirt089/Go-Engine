using System.Globalization;
using System.Text;
using GoEngine.Core;

namespace GoEngine.App.Strength;

/// <summary>Отчёт замера силы: сводка по партиям, Markdown и CSV.</summary>
/// <remarks>
/// Отчёт только собирает данные и печатает их: файл пишет голова Desktop, чтобы у библиотеки
/// не появлялось лишнего знания о расположении артефактов. Колонки CSV совпадают с прежними
/// замерами силы, чтобы старые и новые таблицы читались одной сводкой.
/// </remarks>
public sealed class StrengthReport
{
    /// <summary>Заголовок CSV: одна строка на партию.</summary>
    public const string CsvHeader =
        "game;size;app_level;profile;app_color;winner;app_won;black;white;moves;seconds;abort;moves_text";

    /// <summary>Собирает отчёт прогона.</summary>
    /// <param name="options">Настройки прогона.</param>
    /// <param name="results">Исходы партий в порядке плана.</param>
    /// <param name="elapsed">Время прогона.</param>
    public StrengthReport(
        StrengthOptions options,
        IReadOnlyList<StrengthGameResult> results,
        TimeSpan elapsed)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(results);

        Options = options;
        Results = results;
        Elapsed = elapsed;
    }

    /// <summary>Настройки прогона.</summary>
    public StrengthOptions Options { get; }

    /// <summary>Исходы партий в порядке плана.</summary>
    public IReadOnlyList<StrengthGameResult> Results { get; }

    /// <summary>Время прогона.</summary>
    public TimeSpan Elapsed { get; }

    /// <summary>Число партий плана.</summary>
    public int Games => Results.Count;

    /// <summary>Число абортов.</summary>
    public int Aborted => Results.Count(result => result.Outcome.IsAborted);

    /// <summary>Число побед приложения.</summary>
    public int AppWins => Results.Count(IsAppWin);

    /// <summary>Число решившихся партий (без абортов).</summary>
    public int Decided => Results.Count - Aborted;

    /// <summary>Доля побед приложения среди решившихся партий.</summary>
    /// <remarks>Аборты не входят в знаменатель: упавшая партия не говорит о силе уровня.</remarks>
    public double Winrate => Decided <= 0 ? 0 : (double)AppWins / Decided;

    /// <summary>Средний запас приложения в очках; <c>null</c>, если счёта нет.</summary>
    public double? AverageMargin
    {
        get
        {
            var sum = 0.0;
            var count = 0;

            foreach (var result in Results)
            {
                if (result.Outcome.IsAborted)
                {
                    continue;
                }

                if (result.Outcome.AppMargin(result.Game.AppIsBlack) is { } margin)
                {
                    sum += margin;
                    count++;
                }
            }

            return count == 0 ? null : sum / count;
        }
    }

    /// <summary>Собирает CSV с заголовком и строкой на каждую партию.</summary>
    /// <returns>Текст CSV с разделителем «точка с запятой».</returns>
    public string ToCsv()
    {
        var builder = new StringBuilder();
        builder.AppendLine(CsvHeader);

        foreach (var result in Results)
        {
            var game = result.Game;
            var outcome = result.Outcome;
            var winner = outcome.IsAborted || outcome.Winner is null || outcome.Winner.Id == StoneColor.Empty.Id
                ? "-"
                : outcome.Winner == StoneColor.Black ? "B" : outcome.Winner == StoneColor.White ? "W" : "draw";
            var appWon = outcome.IsAborted || outcome.Winner is null || outcome.Winner.Id == StoneColor.Empty.Id
                ? "-"
                : outcome.Winner == game.AppColor ? "1" : "0";

            builder
                .Append(game.Index.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(game.Size.Value.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(game.Level.Name).Append(';')
                .Append(game.Profile).Append(';')
                .Append(game.AppIsBlack ? "B" : "W").Append(';')
                .Append(winner).Append(';')
                .Append(appWon).Append(';')
                .Append(FormatScore(outcome.Score?.Black)).Append(';')
                .Append(FormatScore(outcome.Score?.White)).Append(';')
                .Append(outcome.Moves.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(outcome.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)).Append(';')
                .Append(Sanitize(outcome.AbortReason ?? "-")).Append(';')
                .Append(Sanitize(outcome.MovesText))
                .AppendLine();
        }

        return builder.ToString();
    }

    /// <summary>Собирает Markdown-сводку для консоли и отчёта.</summary>
    /// <returns>Текст с параметрами, таблицей партий и итогом.</returns>
    public string ToMarkdown()
    {
        var builder = new StringBuilder();
        builder.AppendLine(
            $"### Замер силы: доска {Options.Size.Value}x{Options.Size.Value}, "
            + $"{Options.Level.Name} против {Options.Profile}, "
            + $"seed {Options.Seed.ToString(CultureInfo.InvariantCulture)}, "
            + $"партий {Options.Games.ToString(CultureInfo.InvariantCulture)}");
        builder.AppendLine();
        builder.AppendLine("| Партия | Цвет | Победитель | Приложение | Чёрные | Белые | Запас приложения | Ходы | Время, с | Аборт |");
        builder.AppendLine("|---:|---|---|---|---:|---:|---:|---:|---:|---|");

        foreach (var result in Results)
        {
            var game = result.Game;
            var outcome = result.Outcome;
            var winner = outcome.IsAborted || outcome.Winner is null || outcome.Winner.Id == StoneColor.Empty.Id
                ? "—"
                : outcome.Winner == StoneColor.Black ? "B" : "W";
            var appResult = outcome.IsAborted || outcome.Winner is null || outcome.Winner.Id == StoneColor.Empty.Id
                ? "—"
                : outcome.Winner == game.AppColor ? "победа" : "поражение";
            var margin = outcome.IsAborted ? null : outcome.AppMargin(game.AppIsBlack);

            builder.AppendLine(
                $"| {game.Index.ToString(CultureInfo.InvariantCulture)} | {game.AppColor.Name[..1]} | {winner} | {appResult} | "
                + $"{FormatMarkdownScore(outcome.Score?.Black)} | {FormatMarkdownScore(outcome.Score?.White)} | "
                + $"{FormatMarkdownMargin(margin)} | {outcome.Moves.ToString(CultureInfo.InvariantCulture)} | "
                + $"{outcome.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} | "
                + $"{Sanitize(outcome.AbortReason ?? "—")} |");
        }

        builder.AppendLine();
        builder.AppendLine(
            $"Итог: побед приложения {AppWins.ToString(CultureInfo.InvariantCulture)} из "
            + $"{Decided.ToString(CultureInfo.InvariantCulture)} (винрейт {Winrate.ToString("0.000", CultureInfo.InvariantCulture)}), "
            + $"средний запас {FormatMarkdownMargin(AverageMargin)}, абортов {Aborted.ToString(CultureInfo.InvariantCulture)}.");
        builder.AppendLine($"Время прогона: {Elapsed:hh\\:mm\\:ss}.");

        return builder.ToString();
    }

    /// <summary>Проверяет, что партия завершена победой приложения.</summary>
    /// <param name="result">Результат партии.</param>
    /// <returns><c>true</c>, если победило приложение.</returns>
    private static bool IsAppWin(StrengthGameResult result) =>
        !result.Outcome.IsAborted
        && result.Outcome.Winner is not null
        && result.Outcome.Winner.Id != StoneColor.Empty.Id
        && result.Outcome.Winner == result.Game.AppColor;

    /// <summary>Форматирует очки для CSV.</summary>
    /// <param name="value">Очки; <c>null</c> — счёта нет.</param>
    /// <returns>Число с двумя знаками или прочерк.</returns>
    private static string FormatScore(double? value) =>
        value is { } score ? score.ToString("0.##", CultureInfo.InvariantCulture) : "-";

    /// <summary>Форматирует очки для Markdown.</summary>
    /// <param name="value">Очки; <c>null</c> — счёта нет.</param>
    /// <returns>Число с одним знаком или прочерк.</returns>
    private static string FormatMarkdownScore(double? value) =>
        value is { } score ? score.ToString("0.#", CultureInfo.InvariantCulture) : "—";

    /// <summary>Форматирует запас для Markdown.</summary>
    /// <param name="value">Запас; <c>null</c> — счёта нет.</param>
    /// <returns>Число со знаком или прочерк.</returns>
    private static string FormatMarkdownMargin(double? value) =>
        value is { } margin ? margin.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) : "—";

    /// <summary>Убирает из ячейки CSV разделитель и переводы строк.</summary>
    /// <param name="value">Текст ячейки.</param>
    /// <returns>Безопасный для CSV текст.</returns>
    private static string Sanitize(string value) =>
        value.Replace(';', ',').Replace('\r', ' ').Replace('\n', ' ');
}

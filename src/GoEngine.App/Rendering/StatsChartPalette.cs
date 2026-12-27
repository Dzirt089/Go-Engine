namespace GoEngine.App.Rendering;

using SkiaSharp;

/// <summary>Цвета графиков статистики, взятые из ресурсов текущей темы.</summary>
/// <remarks>
/// Палитра — только значения цветов, без рисования: те же роли, что у карточек итога партии
/// (победа, поражение, ничья), плюс акцент и линии сетки. Значения приходят из темы
/// (<c>UiTheme.axaml</c>), поэтому график читается и в «Тёплом кедре», и в «Обсидиане».
/// </remarks>
public sealed record StatsChartPalette
{
    /// <summary>Акцент: линия винрейта и заполнение горизонтальных баров.</summary>
    public required SKColor Accent { get; init; }

    /// <summary>Цвет побед на столбцах и кольце.</summary>
    public required SKColor Win { get; init; }

    /// <summary>Цвет поражений на столбцах и кольце.</summary>
    public required SKColor Loss { get; init; }

    /// <summary>Цвет ничьих на столбцах и кольце.</summary>
    public required SKColor Draw { get; init; }

    /// <summary>Линии сетки и дорожки баров.</summary>
    public required SKColor Grid { get; init; }

    /// <summary>Основной текст подписей.</summary>
    public required SKColor Text { get; init; }

    /// <summary>Приглушённый текст подписей и пустых состояний.</summary>
    public required SKColor Muted { get; init; }
}

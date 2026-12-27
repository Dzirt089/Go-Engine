using GoEngine.App.Rendering;
using GoEngine.Core;
using SkiaSharp;

namespace GoEngine.App.Tests;

/// <summary>Материалы доски и палитры: разрешение по теме и контраст цветов.</summary>
/// <remarks>
/// Проверки идут по относительной яркости (WCAG): линии сетки и подписи координат должны
/// отличаться от поля, а метки последнего хода, подсказки и мёртвых камней — от камней.
/// Иначе метка тонет в фоне или на камне другого цвета.
/// </remarks>
public sealed class BoardPaletteTests
{
    /// <summary>Порог контраста линий сетки и подписей координат к полю.</summary>
    private const double MinimumLineContrast = 3.0;

    /// <summary>Минимальный перепад канала, при котором метка отличима от камня.</summary>
    private const int MinimumChannelDelta = 60;

    /// <summary>Обе палитры материалов для параметризованных проверок контраста.</summary>
    public static TheoryData<BoardPalette> Palettes => new()
    {
        BoardPalettes.Cedar,
        BoardPalettes.Obsidian
    };

    [Fact]
    public void Разрешение_Авто_В_Светлой_Теме_Даёт_Кедр()
    {
        Assert.Equal(BoardPalettes.Cedar, BoardPalettes.Resolve(BoardMaterial.Auto, darkTheme: false));
    }

    [Fact]
    public void Разрешение_Авто_В_Тёмной_Теме_Даёт_Обсидиан()
    {
        Assert.Equal(BoardPalettes.Obsidian, BoardPalettes.Resolve(BoardMaterial.Auto, darkTheme: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Явный_Кедр_Не_Зависит_От_Темы(bool darkTheme)
    {
        Assert.Equal(BoardPalettes.Cedar, BoardPalettes.Resolve(BoardMaterial.Cedar, darkTheme));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Явный_Обсидиан_Не_Зависит_От_Темы(bool darkTheme)
    {
        Assert.Equal(BoardPalettes.Obsidian, BoardPalettes.Resolve(BoardMaterial.Obsidian, darkTheme));
    }

    [Fact]
    public void Обсидиан_Находится_По_Имени()
    {
        Assert.Equal(BoardMaterial.Obsidian, Enumeration.TryFromName<BoardMaterial>("Obsidian"));
    }

    [Theory]
    [InlineData("Granite")]
    [InlineData("obsidian")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Неизвестное_Имя_Материала_Даёт_Нулл(string? name)
    {
        Assert.Null(Enumeration.TryFromName<BoardMaterial>(name));
    }

    [Fact]
    public void Все_Материалы_Перечислены_В_Порядке_Показа()
    {
        Assert.Equal(
            [BoardMaterial.Auto, BoardMaterial.Cedar, BoardMaterial.Obsidian],
            BoardMaterial.All);
    }

    [Theory]
    [InlineData("Auto", 1)]
    [InlineData("Cedar", 2)]
    [InlineData("Obsidian", 3)]
    public void Материал_Имеет_Ожидаемые_Идентификатор_И_Имя(string name, int id)
    {
        var material = BoardMaterial.FromName<BoardMaterial>(name);

        Assert.Equal(id, material.Id);
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Поле_Светлее_Чёрного_Камня(BoardPalette palette)
    {
        Assert.True(
            RelativeLuminance(palette.Board) > RelativeLuminance(palette.BlackCore),
            "поле доски должно быть светлее ядра чёрного камня");
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Поле_Темнее_Белого_Камня(BoardPalette palette)
    {
        Assert.True(
            RelativeLuminance(palette.Board) < RelativeLuminance(palette.WhiteCore),
            "поле доски должно быть темнее ядра белого камня");
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Сетка_Контрастна_Полю(BoardPalette palette)
    {
        Assert.True(
            ContrastRatio(palette.Grid, palette.Board) >= MinimumLineContrast,
            "линии сетки должны отличаться от поля не меньше чем в 3 раза по контрасту");
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Координаты_Контрастны_Полю(BoardPalette palette)
    {
        Assert.True(
            ContrastRatio(palette.Coordinate, palette.Board) >= MinimumLineContrast,
            "подписи координат должны отличаться от поля не меньше чем в 3 раза по контрасту");
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Последний_Ход_Отличается_От_Поля_И_Камней(BoardPalette palette)
    {
        Assert.True(Differs(palette.LastMove, palette.Board), "маркер последнего хода сливается с полем");
        Assert.True(Differs(palette.LastMove, palette.BlackCore), "маркер последнего хода сливается с чёрным камнем");
        Assert.True(Differs(palette.LastMove, palette.WhiteCore), "маркер последнего хода сливается с белым камнем");
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Подсказка_Отличается_От_Камней(BoardPalette palette)
    {
        Assert.True(Differs(palette.Hint, palette.BlackCore), "кольцо подсказки сливается с чёрным камнем");
        Assert.True(Differs(palette.Hint, palette.WhiteCore), "кольцо подсказки сливается с белым камнем");
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Мёртвый_На_Чёрном_Отличается_От_Чёрного_Камня(BoardPalette palette)
    {
        Assert.True(
            Differs(palette.DeadOnBlack, palette.BlackCore),
            "метка мёртвого камня сливается с чёрным камнем");
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Мёртвый_На_Белом_Отличается_От_Белого_Камня(BoardPalette palette)
    {
        Assert.True(
            Differs(palette.DeadOnWhite, palette.WhiteCore),
            "метка мёртвого камня сливается с белым камнем");
    }

    /// <summary>Чёрный камень в «Обсидиане» обязан читаться на тёмном поле, а не сливаться с ним.</summary>
    [Fact]
    public void Обсидиан_Чёрный_Камень_Контрастен_Полю()
    {
        var palette = BoardPalettes.Obsidian;
        var delta = Math.Max(
            Math.Max(Math.Abs(palette.Board.Red - palette.BlackCore.Red), Math.Abs(palette.Board.Green - palette.BlackCore.Green)),
            Math.Abs(palette.Board.Blue - palette.BlackCore.Blue));

        Assert.True(delta >= 24, $"чёрный камень сливается с полем: перепад {delta}");
        Assert.True(
            ContrastRatio(palette.Board, palette.BlackCore) >= 1.2,
            $"контраст чёрного камня к полю {ContrastRatio(palette.Board, palette.BlackCore):F2} меньше 1,2");
        var rimDelta = Math.Max(
            Math.Max(Math.Abs(palette.Board.Red - palette.BlackRim.Red), Math.Abs(palette.Board.Green - palette.BlackRim.Green)),
            Math.Abs(palette.Board.Blue - palette.BlackRim.Blue));

        Assert.True(rimDelta >= 24, $"контур чёрного камня сливается с тёмным полем: перепад {rimDelta}");
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Надпись_Значка_Светлая_И_Контрастна_Кругу(BoardPalette palette)
    {
        Assert.True(
            RelativeLuminance(palette.BadgeText) > 0.5
                && ContrastRatio(palette.BadgeText, palette.Badge) >= MinimumLineContrast,
            "надпись значка должна быть светлой и контрастной кругу");
    }

    /// <summary>Относительная яркость цвета по WCAG 2: от 0 (чёрный) до 1 (белый).</summary>
    /// <param name="color">Цвет Skia.</param>
    /// <returns>Относительная яркость.</returns>
    private static double RelativeLuminance(SKColor color)
    {
        static double ToLinear(byte channel)
        {
            var value = channel / 255.0;

            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * ToLinear(color.Red))
            + (0.7152 * ToLinear(color.Green))
            + (0.0722 * ToLinear(color.Blue));
    }

    /// <summary>Отношение контраста двух цветов по WCAG 2: от 1 до 21.</summary>
    /// <param name="first">Первый цвет.</param>
    /// <param name="second">Второй цвет.</param>
    /// <returns>Отношение яркостей плюс 0.05.</returns>
    private static double ContrastRatio(SKColor first, SKColor second)
    {
        var lighter = Math.Max(RelativeLuminance(first), RelativeLuminance(second));
        var darker = Math.Min(RelativeLuminance(first), RelativeLuminance(second));

        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>Отличается ли один цвет от другого хотя бы по одному каналу.</summary>
    /// <param name="first">Первый цвет.</param>
    /// <param name="second">Второй цвет.</param>
    /// <returns><c>true</c>, если перепад канала не меньше порога.</returns>
    private static bool Differs(SKColor first, SKColor second)
    {
        var delta = Math.Max(
            Math.Max(Math.Abs(first.Red - second.Red), Math.Abs(first.Green - second.Green)),
            Math.Abs(first.Blue - second.Blue));

        return delta >= MinimumChannelDelta;
    }
}

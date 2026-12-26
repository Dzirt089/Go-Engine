using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace GoEngine.App.Tests;

/// <summary>Проверки токенов, типографики и общих классов редизайна по макетам.</summary>
/// <remarks>
/// <para>
/// Без окна и темы классы не материализуются, поэтому тест читает ту же разметку, что уезжает
/// в приложение: <c>UiTheme.axaml</c>, <c>UiStyles*.axaml</c>, <c>App.axaml</c> и все
/// <c>Views/*.axaml</c> из каталога тестовой сборки (см. <c>GoEngine.App.Tests.csproj</c>).
/// </para>
/// <para>
/// Проверяются значения из спецификации редизайна: радиусы 12/14/22/26/999, Display 38
/// (телефон 32), Eyebrow 11, акценты Cedar/Obsidian, новые токены обоих скинов и общие
/// классы <c>app-segmented</c>, <c>app-seg-btn</c>, <c>app-icon-btn</c>, <c>app-modal-card</c>,
/// <c>app-chip</c>, <c>app-eyebrow</c>.
/// </para>
/// </remarks>
public sealed class UiThemeSkinTests
{
    /// <summary>Новые токены, которые обязаны быть в обоих ThemeDictionaries.</summary>
    private static readonly string[] NewTokens =
    [
        "AppSurfaceStrongBrush",
        "AppLineBrush",
        "AppMutedBrush",
        "AppAccentTextBrush",
        "AppSecondaryBrush",
        "AppChipBrush",
        "AppChipTextBrush",
        "AppOkBrush",
        "AppSegmentedBgBrush",
        "AppShadowModal"
    ];

    /// <summary>Числовые ресурсы темы: ключ — значение как записано.</summary>
    private static readonly IReadOnlyDictionary<string, string> NumericValues = ReadNumericValues();

    /// <summary>Словари Light и Dark: ключи, цвета и кисти с прямым hex.</summary>
    private static readonly IReadOnlyDictionary<string, ThemePalette> Themes = ReadThemes();

    [Fact]
    public void Скины_Содержат_Новые_Токены()
    {
        foreach (var themeName in new[] { "Light", "Dark" })
        {
            var theme = Themes[themeName];

            foreach (var token in NewTokens)
            {
                Assert.True(theme.Keys.Contains(token), $"{themeName}: нет токена {token}");
            }
        }
    }

    [Fact]
    public void Радиусы_И_Типографика_По_Макету()
    {
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AppRadiusSmall"] = "12",
            ["AppRadiusMedium"] = "14",
            ["AppRadiusSegment"] = "10",
            ["AppMobileRadiusSegment"] = "9",
            ["AppRadiusLarge"] = "22",
            ["AppRadiusPanel"] = "26",
            ["AppRadiusPill"] = "999",
            ["AppFontDisplay"] = "38",
            ["AppFontEyebrow"] = "11",
            ["AppFontDisplayMobile"] = "32"
        };

        foreach (var (key, value) in expected)
        {
            Assert.True(NumericValues.TryGetValue(key, out var actual), $"в теме нет ресурса {key}");
            Assert.Equal(value, actual);
        }
    }

    [Fact]
    public void Акценты_Скинов_Заданы_И_Контрастны()
    {
        Assert.Equal("#9A521A", BrushColor(Themes["Light"], "AppAccentBrush"));
        Assert.Equal("#C8A45C", BrushColor(Themes["Dark"], "AppAccentBrush"));

        foreach (var themeName in new[] { "Light", "Dark" })
        {
            var theme = Themes[themeName];

            Assert.True(theme.Keys.Contains("AppAccentTextBrush"), $"{themeName}: нет AppAccentTextBrush");

            var ratio = Contrast(BrushColor(theme, "AppAccentTextBrush"), BrushColor(theme, "AppAccentBrush"));
            Assert.True(ratio >= 4.5, $"{themeName}: текст на акценте — контраст {ratio:F2}:1, нужно не ниже 4.5:1");
        }
    }

    [Fact]
    public void Классы_Макета_Определены()
    {
        var styles = ReadStyles();

        foreach (var selector in new[]
        {
            "Border.app-segmented",
            "Button.app-seg-btn",
            "ToggleButton.app-seg-btn",
            "Button.app-icon-btn",
            "Border.app-modal-card",
            "Border.app-chip",
            "TextBlock.app-eyebrow"
        })
        {
            Assert.True(
                styles.Contains($"Selector=\"{selector}\"", StringComparison.Ordinal),
                $"в стилях нет правила {selector}");
        }

        var card = StyleBlock(styles, "Border.app-card");
        Assert.Equal("{DynamicResource AppRadiusLarge}", Value(card, "CornerRadius"));

        var sheet = StyleBlock(styles, "Border.app-sheet");
        Assert.Equal("26,26,0,0", Value(sheet, "CornerRadius"));

        var segmented = StyleBlock(styles, "Border.app-segmented");
        Assert.Equal("{DynamicResource AppSegmentedBgBrush}", Value(segmented, "Background"));

        var modal = StyleBlock(styles, "Border.app-modal-card");
        Assert.Equal("{DynamicResource AppSurfaceStrongBrush}", Value(modal, "Background"));
        Assert.Equal("{DynamicResource AppBorderBrush}", Value(modal, "BorderBrush"));
        Assert.Equal("{DynamicResource AppRadiusPanel}", Value(modal, "CornerRadius"));
        Assert.Equal("22,24", Value(modal, "Padding"));
        Assert.Equal("{DynamicResource AppShadowModal}", Value(modal, "BoxShadow"));

        var chip = StyleBlock(styles, "Border.app-chip");
        Assert.Equal("{DynamicResource AppChipBrush}", Value(chip, "Background"));
        Assert.Equal("{DynamicResource AppRadiusPill}", Value(chip, "CornerRadius"));

        var eyebrow = StyleBlock(styles, "TextBlock.app-eyebrow");
        Assert.Equal("{DynamicResource AppFontEyebrow}", Value(eyebrow, "FontSize"));
        Assert.Equal("SemiBold", Value(eyebrow, "FontWeight"));
        Assert.Equal("{DynamicResource AppTextMutedBrush}", Value(eyebrow, "Foreground"));

        var iconButton = StyleBlock(styles, "Button.app-icon-btn");
        Assert.Equal("{DynamicResource AppRadiusPill}", Value(iconButton, "CornerRadius"));
        Assert.Equal("48", ResolveNumber(Value(iconButton, "Width")));
        Assert.Equal("48", ResolveNumber(Value(iconButton, "Height")));

        var buttonChip = StyleBlock(styles, "Button.app-chip");
        Assert.Equal("{DynamicResource AppChipBrush}", Value(buttonChip, "Background"));
        Assert.Equal("{DynamicResource AppChipTextBrush}", Value(buttonChip, "Foreground"));
        Assert.Equal("{DynamicResource AppRadiusPill}", Value(buttonChip, "CornerRadius"));

        var selectedSegment = StyleBlock(styles, "Button.app-seg-btn.selected");
        Assert.Equal("{DynamicResource AppAccentBrush}", Value(selectedSegment, "Background"));
        Assert.Equal("{DynamicResource AppAccentTextBrush}", Value(selectedSegment, "Foreground"));

        var checkedSegment = StyleBlock(styles, "ToggleButton.app-seg-btn:checked");
        Assert.Equal("{DynamicResource AppAccentBrush}", Value(checkedSegment, "Background"));
        Assert.Equal("{DynamicResource AppAccentTextBrush}", Value(checkedSegment, "Foreground"));
    }

    [Fact]
    public void Роли_Кнопок_Имеют_Единый_Радиус_А_Сегменты_Концентрические()
    {
        var baseStyles = ReadMarkup("UiStyles.axaml");
        var controls = ReadMarkup("UiStyles.Controls.axaml");

        foreach (var selector in new[] { "Button.app-primary", "Button.app-action", "Button.app-ghost", "ToggleButton" })
        {
            Assert.Equal("{DynamicResource AppRadiusSmall}", Value(StyleBlock(baseStyles, selector), "CornerRadius"));
        }

        Assert.Equal("{DynamicResource AppRadiusSmall}", Value(StyleBlock(controls, "ToggleButton.app-toggle"), "CornerRadius"));
        Assert.Equal("{DynamicResource AppRadiusSmall}", Value(StyleBlock(controls, "Button.app-row-action"), "CornerRadius"));

        foreach (var selector in new[] { "Button.app-seg-btn", "ToggleButton.app-seg-btn" })
        {
            var rule = StyleBlock(baseStyles, selector);
            Assert.Equal("{DynamicResource AppRadiusSegment}", Value(rule, "CornerRadius"));
            Assert.Equal("Stretch", Value(rule, "HorizontalAlignment"));
            Assert.Equal("Center", Value(rule, "HorizontalContentAlignment"));
            Assert.Equal("Center", Value(rule, "VerticalContentAlignment"));
        }

        var segmented = StyleBlock(baseStyles, "Border.app-segmented");
        Assert.Equal("{DynamicResource AppRadiusMedium}", Value(segmented, "CornerRadius"));
        Assert.Equal("4", Value(segmented, "Padding"));

        Assert.Equal("{DynamicResource AppRadiusPill}", Value(StyleBlock(baseStyles, "Button.app-icon-btn"), "CornerRadius"));
        Assert.Equal("{DynamicResource AppRadiusPill}", Value(StyleBlock(controls, "Button.app-chip"), "CornerRadius"));
        Assert.Equal("{DynamicResource AppRadiusPill}", Value(StyleBlock(controls, "Border.app-chip"), "CornerRadius"));
    }

    [Fact]
    public void Радиус_Лица_Не_Задан_Отдельно_От_Кнопки()
    {
        var baseStyles = ReadMarkup("UiStyles.axaml");

        foreach (var selector in new[]
        {
            "Button /template/ ContentPresenter#PART_ContentPresenter",
            "ToggleButton /template/ ContentPresenter#PART_ContentPresenter",
            "Button.app-primary /template/ ContentPresenter#PART_ContentPresenter",
            "Button.accent /template/ ContentPresenter#PART_ContentPresenter",
            "Button.app-icon-btn /template/ ContentPresenter#PART_ContentPresenter"
        })
        {
            Assert.DoesNotContain($"Selector=\"{selector}\"", baseStyles, StringComparison.Ordinal);
        }

        foreach (var selector in new[]
        {
            "Button.app-seg-btn /template/ ContentPresenter#PART_ContentPresenter",
            "ToggleButton.app-seg-btn /template/ ContentPresenter#PART_ContentPresenter"
        })
        {
            Assert.DoesNotContain("Property=\"CornerRadius\"", StyleBlock(baseStyles, selector), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Состояния_Не_Меняют_Радиус()
    {
        var styles = ReadStyles();

        foreach (Match style in Regex.Matches(
            styles,
            "<Style\\s+Selector=\"(?<selector>[^\"]+)\"\\s*>(?<body>.*?)</Style>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2)))
        {
            var selector = style.Groups["selector"].Value;
            var body = style.Groups["body"].Value;
            var isState = selector.Contains(":pointerover", StringComparison.Ordinal)
                || selector.Contains(":pressed", StringComparison.Ordinal)
                || selector.Contains(".selected", StringComparison.Ordinal)
                || selector.Contains(":checked", StringComparison.Ordinal)
                || selector.Contains(":focus-visible", StringComparison.Ordinal)
                || selector.Contains(":disabled", StringComparison.Ordinal);

            Assert.False(
                isState && body.Contains("Property=\"CornerRadius\"", StringComparison.Ordinal),
                $"состояние меняет радиус: {selector}");
        }
    }

    [Fact]
    public void Системный_Квадратный_Адорнер_Фокуса_Отключён_В_Общих_Стилях()
    {
        var controls = ReadMarkup("UiStyles.Controls.axaml");
        var rule = StyleBlock(controls, "AdornerLayer");

        // Регрессия задачи 4: Fluent рисует фокус с клавиатуры прямоугольной рамкой в AdornerLayer
        // (DefaultFocusAdorner) поверх скруглённых кнопок. Свой фокус приложения — рамка 2 DIP
        // на лице контрола с его радиусом, поэтому системный квадратный адорнер выключен.
        Assert.Equal("{x:Null}", Value(rule, "DefaultFocusAdorner"));
    }

    [Fact]
    public void Мобильные_Радиусы_Только_В_Скоупленных_Правилах()
    {
        var mobile = ReadMarkup("UiStyles.Mobile.axaml");

        foreach (Match style in Regex.Matches(
            mobile,
            "<Style\\s+Selector=\"(?<selector>[^\"]+)\"\\s*>(?<body>.*?)</Style>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2)))
        {
            var selector = style.Groups["selector"].Value;
            var body = style.Groups["body"].Value;

            if (!body.Contains("Property=\"CornerRadius\"", StringComparison.Ordinal))
            {
                continue;
            }

            Assert.True(
                selector.Contains(".compact", StringComparison.Ordinal) || selector.Contains(".touch", StringComparison.Ordinal),
                $"безусловное правило радиуса в UiStyles.Mobile: {selector}");
        }

        var segmented = StyleBlock(mobile, "Border.app-segmented.compact");
        Assert.Equal("12", ResolveNumber(Value(segmented, "CornerRadius")));
        Assert.Equal("3", Value(segmented, "Padding"));

        foreach (var selector in new[]
        {
            "Border.app-segmented.compact Button.app-seg-btn",
            "Border.app-segmented.compact ToggleButton.app-seg-btn",
            "Button.app-seg-btn.compact",
            "ToggleButton.app-seg-btn.compact"
        })
        {
            Assert.Equal("9", ResolveNumber(Value(StyleBlock(mobile, selector), "CornerRadius")));
        }
    }

    [Fact]
    public void Touch_Кнопки_Приглашения_Растянуты_И_Центрированы()
    {
        var controls = ReadMarkup("UiStyles.Controls.axaml");

        foreach (var selector in new[] { "Button.app-ghost.touch", "Button.app-primary.touch" })
        {
            var rule = StyleBlock(controls, selector);
            Assert.Equal("Stretch", Value(rule, "HorizontalAlignment"));
            Assert.Equal("Center", Value(rule, "HorizontalContentAlignment"));
            Assert.Equal("Center", Value(rule, "VerticalContentAlignment"));
            Assert.Equal("{DynamicResource AppMobileTapTarget}", Value(rule, "MinHeight"));
        }
    }

    [Fact]
    public void Трекинг_Eyebrow_По_Макету()
    {
        var styles = ReadStyles();
        var eyebrow = StyleBlock(styles, "TextBlock.app-eyebrow");
        var spacing = double.Parse(Value(eyebrow, "LetterSpacing"), CultureInfo.InvariantCulture);

        // CSS-трекинг .12em при кегле 11 равен 1.32 DIP; у Avalonia LetterSpacing в DIP, не в em.
        Assert.Equal(1.32, spacing, 2);
    }

    [Fact]
    public void Мобильные_Сегменты_По_Макету()
    {
        var mobile = ReadMarkup("UiStyles.Mobile.axaml");

        var segmented = StyleBlock(mobile, "Border.app-segmented.compact");
        Assert.Equal("12", ResolveNumber(Value(segmented, "CornerRadius")));
        Assert.Equal("3", Value(segmented, "Padding"));

        foreach (var selector in new[]
        {
            "Border.app-segmented.compact Button.app-seg-btn",
            "Border.app-segmented.compact ToggleButton.app-seg-btn",
            "Button.app-seg-btn.compact",
            "ToggleButton.app-seg-btn.compact"
        })
        {
            var button = StyleBlock(mobile, selector);
            Assert.Equal("12", ResolveNumber(Value(button, "FontSize")));
        }
    }

    [Fact]
    public void В_Разметке_Нет_Старых_Синих_Цветов()
    {
        var assemblyDirectory = Path.GetDirectoryName(typeof(UiThemeSkinTests).Assembly.Location)!;
        var viewsDirectory = Path.Combine(assemblyDirectory, "Views");
        var appMarkup = Path.Combine(assemblyDirectory, "App.axaml");

        Assert.True(File.Exists(appMarkup), "в каталоге сборки нет App.axaml");

        var files = Directory.GetFiles(viewsDirectory, "*.axaml")
            .Order(StringComparer.Ordinal)
            .Append(appMarkup)
            .ToArray();

        Assert.True(files.Length > 1, "в каталоге сборки нет разметки Views");

        var oldBlue = new Regex(
            "#(?:1F62C4|6CB6FF|F3F5F9|0B0F19)",
            RegexOptions.IgnoreCase,
            TimeSpan.FromSeconds(2));

        foreach (var file in files)
        {
            var match = oldBlue.Match(File.ReadAllText(file));

            Assert.False(match.Success, $"{Path.GetFileName(file)}: найден старый синий цвет {match.Value}");
        }
    }

    /// <summary>Числовые ресурсы темы из разметки рядом со сборкой тестов.</summary>
    /// <returns>Словарь «ключ — значение как записано».</returns>
    private static IReadOnlyDictionary<string, string> ReadNumericValues()
    {
        var text = ReadMarkup("UiTheme.axaml");
        Dictionary<string, string> values = new(StringComparer.Ordinal);

        foreach (Match match in Regex.Matches(
            text,
            "<(?:x:Double|CornerRadius|Thickness)\\s+x:Key=\"(?<key>[^\"]+)\"\\s*>(?<value>[^<]+)<",
            RegexOptions.None,
            TimeSpan.FromSeconds(2)))
        {
            values[match.Groups["key"].Value] = match.Groups["value"].Value.Trim();
        }

        return values;
    }

    /// <summary>Разбирает ThemeDictionaries темы на ключи, цвета и кисти с прямым hex.</summary>
    /// <returns>Словарь «имя темы — палитра».</returns>
    private static IReadOnlyDictionary<string, ThemePalette> ReadThemes()
    {
        var text = ReadMarkup("UiTheme.axaml");
        Dictionary<string, ThemePalette> themes = new(StringComparer.Ordinal);

        foreach (Match block in Regex.Matches(
            text,
            "<ResourceDictionary x:Key=\"(?<theme>Light|Dark)\">(?<body>.*?)</ResourceDictionary>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2)))
        {
            var body = block.Groups["body"].Value;
            var palette = new ThemePalette();

            foreach (Match key in Regex.Matches(
                body,
                "<(?<type>[A-Za-z]+)\\s+x:Key=\"(?<key>[^\"]+)\"",
                RegexOptions.None,
                TimeSpan.FromSeconds(2)))
            {
                _ = palette.Keys.Add(key.Groups["key"].Value);
            }

            foreach (Match color in Regex.Matches(
                body,
                "<Color x:Key=\"(?<key>[^\"]+)\">(?<value>#[0-9A-Fa-f]{6})</Color>",
                RegexOptions.None,
                TimeSpan.FromSeconds(2)))
            {
                palette.Colors[color.Groups["key"].Value] = color.Groups["value"].Value;
            }

            foreach (Match brush in Regex.Matches(
                body,
                "<SolidColorBrush x:Key=\"(?<key>[^\"]+)\"\\s+Color=\"(?<value>#[0-9A-Fa-f]{6})\"",
                RegexOptions.None,
                TimeSpan.FromSeconds(2)))
            {
                palette.DirectBrushColors[brush.Groups["key"].Value] = brush.Groups["value"].Value;
            }

            themes[block.Groups["theme"].Value] = palette;
        }

        return themes;
    }

    /// <summary>Читает и склеивает все файлы стилей UiStyles*.axaml из каталога сборки.</summary>
    /// <returns>Текст правил всех файлов стилей.</returns>
    private static string ReadStyles()
    {
        var assemblyDirectory = Path.GetDirectoryName(typeof(UiThemeSkinTests).Assembly.Location)!;
        var viewsDirectory = Path.Combine(assemblyDirectory, "Views");

        return string.Join(
            "\n",
            Directory.GetFiles(viewsDirectory, "UiStyles*.axaml")
                .Order(StringComparer.Ordinal)
                .Select(static path => File.ReadAllText(path)));
    }

    /// <summary>Текст файла разметки рядом со сборкой тестов.</summary>
    /// <param name="name">Имя файла в каталоге Views.</param>
    /// <returns>Содержимое файла.</returns>
    private static string ReadMarkup(string name)
    {
        var assemblyDirectory = Path.GetDirectoryName(typeof(UiThemeSkinTests).Assembly.Location)!;

        return File.ReadAllText(Path.Combine(assemblyDirectory, "Views", name));
    }

    /// <summary>Возвращает текст правила по точному селектору.</summary>
    /// <param name="styles">Текст файлов стилей.</param>
    /// <param name="selector">Селектор правила.</param>
    /// <returns>Содержимое элемента Style.</returns>
    private static string StyleBlock(string styles, string selector)
    {
        var match = Regex.Match(
            styles,
            "<Style\\s+Selector=\"" + Regex.Escape(selector) + "\"\\s*>(?<body>.*?)</Style>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.True(match.Success, $"в стилях нет правила {selector}");

        return match.Groups["body"].Value;
    }

    /// <summary>Значение сеттера свойства из текста правила.</summary>
    /// <param name="block">Текст правила.</param>
    /// <param name="property">Имя свойства.</param>
    /// <returns>Значение сеттера как записано.</returns>
    private static string Value(string block, string property)
    {
        var match = Regex.Match(
            block,
            "Property=\"" + Regex.Escape(property) + "\"\\s+Value=\"(?<value>[^\"]+)\"",
            RegexOptions.None,
            TimeSpan.FromSeconds(2));

        Assert.True(match.Success, $"в правиле нет свойства {property}");

        return match.Groups["value"].Value;
    }

    /// <summary>Раскрывает числовой ресурс темы или возвращает записанное число.</summary>
    /// <param name="raw">Значение сеттера.</param>
    /// <returns>Число строкой.</returns>
    private static string ResolveNumber(string raw)
    {
        var match = Regex.Match(
            raw,
            "^\\{DynamicResource\\s+(?<key>[^}]+)\\}$",
            RegexOptions.None,
            TimeSpan.FromSeconds(2));

        if (!match.Success)
        {
            return raw.Trim();
        }

        var key = match.Groups["key"].Value.Trim();

        Assert.True(NumericValues.TryGetValue(key, out var value), $"в теме нет числового ресурса {key}");

        return value!.Trim();
    }

    /// <summary>Цвет кисти: прямой hex или парный Color-ресурс по имени кисти.</summary>
    /// <param name="theme">Палитра темы.</param>
    /// <param name="brushKey">Ключ кисти.</param>
    /// <returns>Цвет вида <c>#RRGGBB</c>.</returns>
    private static string BrushColor(ThemePalette theme, string brushKey)
    {
        if (theme.DirectBrushColors.TryGetValue(brushKey, out var direct))
        {
            return direct;
        }

        var colorKey = brushKey.EndsWith("Brush", StringComparison.Ordinal)
            ? string.Concat(brushKey.AsSpan(0, brushKey.Length - "Brush".Length), "Color")
            : brushKey;

        if (theme.Colors.TryGetValue(colorKey, out var color))
        {
            return color;
        }

        if (theme.Colors.TryGetValue(brushKey, out color))
        {
            return color;
        }

        throw new InvalidOperationException($"В теме нет цвета для кисти {brushKey}.");
    }

    /// <summary>Считает контраст двух цветов по WCAG.</summary>
    /// <param name="foreground">Цвет текста.</param>
    /// <param name="background">Цвет подложки.</param>
    /// <returns>Отношение контраста от 1 до 21.</returns>
    private static double Contrast(string foreground, string background)
    {
        var light = Math.Max(Luminance(foreground), Luminance(background));
        var dark = Math.Min(Luminance(foreground), Luminance(background));

        return (light + 0.05) / (dark + 0.05);
    }

    /// <summary>Считает относительную яркость цвета по WCAG.</summary>
    /// <param name="hex">Цвет вида <c>#RRGGBB</c>.</param>
    /// <returns>Яркость от 0 до 1.</returns>
    private static double Luminance(string hex)
    {
        var value = hex.TrimStart('#');
        var channels = new double[3];

        for (var index = 0; index < 3; index++)
        {
            var raw = int.Parse(value.AsSpan(index * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            channels[index] = raw <= 0.03928 ? raw / 12.92 : Math.Pow((raw + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * channels[0]) + (0.7152 * channels[1]) + (0.0722 * channels[2]);
    }

    /// <summary>Ресурсы одной темы из ThemeDictionaries.</summary>
    private sealed class ThemePalette
    {
        /// <summary>Все ключи, объявленные в наборе темы.</summary>
        public HashSet<string> Keys { get; } = new(StringComparer.Ordinal);

        /// <summary>Ресурсы Color: ключ — цвет.</summary>
        public Dictionary<string, string> Colors { get; } = new(StringComparer.Ordinal);

        /// <summary>Кисти с цветом, записанным прямо в атрибуте.</summary>
        public Dictionary<string, string> DirectBrushColors { get; } = new(StringComparer.Ordinal);
    }
}

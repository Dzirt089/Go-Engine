using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace GoEngine.App.Tests;

/// <summary>Стражи размеров целей и зазоров между ними по разметке и стилям (D-158, T-086 D3).</summary>
/// <remarks>
/// <para>
/// Требование D3: интерактивные элементы не меньше 48 DIP, между соседними целями не меньше
/// 8 DIP. Без окна и темы кнопки не материализуются, поэтому значения читаются из той же
/// разметки, что уезжает в приложение: файлы стилей и экранов включены в выходные файлы
/// тестов ссылкой.
/// </para>
/// <para>
/// Осознанные исключения перечислены в <c>DECISIONS.md</c> (D-158): пересечения доски,
/// полноэкранная подложка и ручка шторки. Здесь проверяются именно цели-кнопки, поля и вкладки.
/// </para>
/// </remarks>
public sealed class TargetSizeMarkupTests
{
    /// <summary>Значения ресурсов темы: имя — число или пара чисел как записано.</summary>
    private static readonly IReadOnlyDictionary<string, string> ThemeValues = ReadTheme();

    [Fact]
    public void Ресурсы_Целей_Темы_Не_Меньше_48()
    {
        foreach (var key in new[] { "AppTouchTarget", "AppIconTarget", "TextControlThemeMinHeight", "AppMobileTapTarget" })
        {
            var value = double.Parse(ThemeValues[key], CultureInfo.InvariantCulture);

            Assert.True(value >= 48, $"{key} = {value}, меньше 48");
        }
    }

    [Fact]
    public void Базовые_Кнопки_И_Иконочные_Кнопки_Не_Меньше_48()
    {
        var styles = ReadMarkup("UiStyles.axaml");

        AssertStyleSizeAtLeast(styles, "Button", "MinHeight", 48);
        AssertStyleSizeAtLeast(styles, "Button.app-primary", "MinHeight", 48);
        AssertStyleSizeAtLeast(styles, "Button.accent", "MinHeight", 48);
        AssertStyleSizeAtLeast(styles, "Button.app-action", "MinHeight", 48);
        AssertStyleSizeAtLeast(styles, "Button.app-ghost", "MinHeight", 48);
        AssertStyleSizeAtLeast(styles, "Button.app-icon", "Width", 48);
        AssertStyleSizeAtLeast(styles, "Button.app-icon", "Height", 48);
        AssertStyleSizeAtLeast(styles, "ToggleButton", "MinHeight", 48);
    }

    [Fact]
    public void Поля_Вкладки_Флажки_И_Меню_Не_Меньше_48()
    {
        var styles = ReadMarkup("UiStyles.axaml");

        AssertStyleSizeAtLeast(styles, "MenuItem", "MinHeight", 48);
        AssertStyleSizeAtLeast(styles, "TextBox", "MinHeight", 48);
        AssertStyleSizeAtLeast(styles, "ComboBox", "MinHeight", 48);
        AssertStyleSizeAtLeast(styles, "ComboBoxItem", "MinHeight", 48);
        AssertStyleSizeAtLeast(styles, "NumericUpDown", "MinHeight", 48);
        AssertStyleSizeAtLeast(styles, "CheckBox", "MinHeight", 48);
        AssertStyleSizeAtLeast(styles, "TabItem", "MinHeight", 48);
    }

    [Fact]
    public void Чипы_Формы_И_Кнопки_Панелей_Не_Меньше_48()
    {
        var desktop = ReadMarkup("UiStyles.Controls.axaml");
        var mobile = ReadMarkup("UiStyles.Mobile.axaml");

        AssertStyleSizeAtLeast(desktop, "Button.app-chip", "MinHeight", 48);
        AssertStyleSizeAtLeast(desktop, "Border.narrow Button.app-chip", "MinHeight", 48);
        AssertStyleSizeAtLeast(desktop, "Button.app-row-action", "MinHeight", 48);
        AssertStyleSizeAtLeast(desktop, "ToggleButton.app-toggle", "MinHeight", 48);
        AssertStyleSizeAtLeast(desktop, "Button.app-banner-action", "MinHeight", 48);
        AssertStyleSizeAtLeast(mobile, "Button.app-chip", "MinHeight", 48);
    }

    [Fact]
    public void Между_Соседними_Чипами_И_Кнопками_Ряда_Зазор_Не_Меньше_8()
    {
        var chips = ReadMarkup("ShapeChipsControl.axaml");
        var chipMatch = Regex.Match(
            chips,
            "<Button\\s+Classes=\"app-chip\"[^>]*Margin=\"(?<value>[^\"]+)\"",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.True(chipMatch.Success, "у кнопки-чипа не найден отступ");
        var margins = ExtractNumbers(chipMatch.Groups["value"].Value);
        Assert.True(margins.Length >= 4 && margins[2] >= 8 && margins[3] >= 8, "зазор чипов меньше 8");

        var controls = ReadMarkup("UiStyles.Controls.axaml");
        var touchRow = StyleBlock(controls, "Grid.app-touch-row.touch > Button, Grid.app-touch-row.touch > ToggleButton");

        // 4 слева + 4 справа у соседних кнопок = 8 DIP между ними.
        var rowMargins = ExtractNumbers(ResolveValue(Value(touchRow, "Margin")));
        Assert.True(rowMargins.Length >= 2 && rowMargins[0] * 2 >= 8, "зазор мобильного ряда меньше 8");
    }

    [Fact]
    public void Строки_Меню_И_Пункты_Меню_Окна_Разнесены_На_8()
    {
        var styles = ReadMarkup("UiStyles.axaml");
        var row = StyleBlock(styles, "Button.app-menu-row");

        Assert.True(VerticalGap(Value(row, "Margin")) >= 8, "зазор между строками меню меньше 8");

        var menuItem = StyleBlock(styles, "MenuItem");
        var item = Edges(Value(menuItem, "Margin"));

        Assert.True(item.Left >= 4 && item.Top >= 4, "у пункта меню нет отступа 4");
        Assert.True(item.Left + item.Right >= 8 && item.Top + item.Bottom >= 8, "зазор между пунктами меню меньше 8");
    }

    [Fact]
    public void Вкладки_Настроек_Разнесены_На_8()
    {
        var styles = ReadMarkup("UiStyles.axaml");

        foreach (var selector in new[] { "TabItem", "TabControl.app-settings-tabs TabItem" })
        {
            var margins = ExtractNumbers(Value(StyleBlock(styles, selector), "Margin"));

            Assert.True(margins.Length >= 2 && margins[2] >= 8, $"{selector}: правый отступ вкладки меньше 8");
        }
    }

    [Fact]
    public void Ряд_Действий_Партии_Имеет_Зазор_8_Между_Кнопками()
    {
        var markup = ReadMarkup("BoardView.axaml");

        Assert.Contains("x:Name=\"PassButton\"", markup, StringComparison.Ordinal);
        foreach (var name in new[] { "PassButton", "UndoButton", "MobilePassButton", "MobileUndoButton" })
        {
            var margins = ExtractNumbers(Attribute(Element(markup, name), "Margin"));
            Assert.True(margins.Length >= 4 && margins[2] >= 8, $"{name}: правый отступ меньше 8");
        }

        foreach (var name in new[] { "RedoButton", "MobileRedoButton" })
        {
            var element = ElementOrNull(markup, name);
            Assert.NotNull(element);
            Assert.Contains("Content=\"Вернуть\"", element, StringComparison.Ordinal);
            Assert.Contains("Classes=\"app-action", element, StringComparison.Ordinal);
            Assert.Contains("IsVisible=\"{Binding CanRedo}\"", element, StringComparison.Ordinal);
            Assert.Contains("IsEnabled=\"{Binding CanRedo}\"", element, StringComparison.Ordinal);
            Assert.Contains("AutomationProperties.Name=\"Вернуть ход\"", element, StringComparison.Ordinal);

            var margins = ExtractNumbers(Attribute(element!, "Margin"));
            Assert.True(margins.Length >= 4 && margins[1] >= 8, $"{name}: верхний отступ меньше 8");
        }

        Assert.Null(ElementOrNull(markup, "DesktopPauseButton"));

        // Круглые кнопки шапки: «Подробности», «Настройки» и «Меню партии» — цели 48×48,
        // мобильных дублей нет. Левый отступ задан стилем (на столе 8, в компакте 4): локальный
        // Margin в Avalonia сильнее стиля и не дал бы компакту сжать шапку под пилюлю хода.
        foreach (var name in new[] { "DetailsButton", "SettingsButton", "GameMenuButton" })
        {
            var element = ElementOrNull(markup, name);
            Assert.NotNull(element);
            Assert.DoesNotContain("Margin=\"", element!, StringComparison.Ordinal);
            var classes = Attribute(element!, "Classes").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Assert.Contains("app-icon-btn", classes);
            Assert.Contains("game-topbar-action", classes);
        }

        var actionMargin = ExtractNumbers(Value(
            StyleBlock(markup, "Border.game-topbar Button.app-icon-btn.game-topbar-action"),
            "Margin"));
        var actionMarginCompact = ExtractNumbers(Value(
            StyleBlock(markup, "Border.game-topbar.compact Button.app-icon-btn.game-topbar-action"),
            "Margin"));
        Assert.True(actionMargin.Length >= 4 && actionMargin[0] >= 8, "кнопки шапки на столе: левый отступ меньше 8");
        Assert.True(actionMarginCompact.Length >= 4 && actionMarginCompact[0] == 4, "кнопки компактной шапки: левый отступ не 4");

        Assert.NotNull(ElementOrNull(markup, "GameMenuButton"));
        Assert.Contains("app-icon-btn", ElementOrNull(markup, "GameMenuButton"), StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name=\"Меню партии\"", ElementOrNull(markup, "GameMenuButton"), StringComparison.Ordinal);

        // Задача 5: прозрачной кнопки поверх пилюли хода и мобильного дубля меню больше нет.
        Assert.Null(ElementOrNull(markup, "MobileMenuButton"));
        Assert.DoesNotContain("turn-pill-hit", markup, StringComparison.Ordinal);
        Assert.Null(ElementOrNull(markup, "MobileDetailsButton"));
        Assert.Null(ElementOrNull(markup, "MobileSettingsButton"));
    }

    [Fact]
    public void Компактная_Шапка_Оставляет_Пилюле_Запас_На_Широких_Шрифтах()
    {
        // Регрессия CI Linux 2026-12-27: headless-шрифт Ubuntu шире, и «Ход 0 · Чёрные» при
        // кегле 11 SemiBold просит 98 DIP против 84 DIP на Windows. Компактная шапка на 360 dp
        // обязана оставить тексту пилюли не меньше 98 + 10 = 108 DIP; расчёт идёт по значениям
        // стилей, поэтому одинаков на всех платформах и не зависит от шрифта машины.
        var markup = ReadMarkup("BoardView.axaml");
        var topbarPadding = Edges(Value(StyleBlock(markup, "Border.game-topbar.compact"), "Padding"));
        var hostMargin = Edges(Value(StyleBlock(markup, "Border.game-topbar Grid.game-topbar-pill-host"), "Margin"));
        var hostMarginCompact = Edges(Value(StyleBlock(markup, "Border.game-topbar.compact Grid.game-topbar-pill-host"), "Margin"));
        var actionMargin = Edges(Value(StyleBlock(markup, "Border.game-topbar Button.app-icon-btn.game-topbar-action"), "Margin"));
        var actionMarginCompact = Edges(Value(StyleBlock(markup, "Border.game-topbar.compact Button.app-icon-btn.game-topbar-action"), "Margin"));
        var pillPadding = Edges(Value(StyleBlock(markup, "Border.game-topbar.compact Border.turn-pill"), "Padding"));
        var pillTextStyle = StyleBlock(markup, "Border.game-topbar.compact Border.turn-pill TextBlock");
        var pillTextGap = Edges(Value(pillTextStyle, "Margin")).Left;

        const double screenWidth = 360;
        const double backButton = 48;
        const double iconButton = 48;
        const double turnDot = 12;
        const double linuxTextNeed = 98;
        const double reserve = 10;

        var pillWidth = screenWidth
            - (topbarPadding.Left + topbarPadding.Right)
            - backButton
            - hostMarginCompact.Left
            - (3 * (iconButton + actionMarginCompact.Left));
        var textWidth = pillWidth
            - (pillPadding.Left + pillPadding.Right)
            - turnDot
            - pillTextGap;

        Assert.Equal(8, topbarPadding.Left);
        Assert.Equal(8, hostMargin.Left);
        Assert.Equal(4, hostMarginCompact.Left);
        Assert.Equal(8, actionMargin.Left);
        Assert.Equal(4, actionMarginCompact.Left);
        Assert.Equal("11", Value(pillTextStyle, "FontSize"));
        Assert.True(
            textWidth >= linuxTextNeed + reserve,
            $"тексту пилюли на 360 dp достаётся {textWidth} DIP, нужно не меньше {linuxTextNeed + reserve} (Linux-шрифт {linuxTextNeed} + запас {reserve})");
        Assert.Equal(108, textWidth);
    }

    /// <summary>Блок элемента разметки по имени или <c>null</c>, если его нет.</summary>
    /// <param name="markup">Текст разметки.</param>
    /// <param name="name">Значение x:Name.</param>
    /// <returns>Начальный тег элемента или <c>null</c>.</returns>
    private static string? ElementOrNull(string markup, string name)
    {
        var match = Regex.Match(
            markup,
            "<[A-Za-z:]+\\b[^>]*x:Name=\"" + Regex.Escape(name) + "\"[^>]*>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        return match.Success ? match.Value : null;
    }

    [Fact]
    public void Старых_Шапок_Обучения_Нет_А_Выбор_Материала_Остался()
    {
        foreach (var (file, combo) in new[]
        {
            ("ProblemView.axaml", "ProblemBox"),
            ("LessonView.axaml", "LessonBox"),
            ("ReviewView.axaml", "GameBox")
        })
        {
            var markup = ReadMarkup(file);

            Assert.NotNull(ElementOrNull(markup, combo));
            Assert.Null(ElementOrNull(markup, "PanelHeader"));
            Assert.Null(ElementOrNull(markup, "GlossaryButton"));
            Assert.Null(ElementOrNull(markup, "PreviousLessonButton"));
            Assert.Null(ElementOrNull(markup, "PreviousGameButton"));
            Assert.Null(ElementOrNull(markup, "PreviousButton"));
        }
    }

    [Fact]
    public void Кнопка_Словаря_В_Шапке_Обучения_Есть_И_Цель_Не_Меньше_48()
    {
        // Задача 2: словарь терминов вернулся в шапку обучения и виден на всех вкладках.
        var shell = ReadMarkup("ShellView.axaml");
        var button = ElementOrNull(shell, "GlossaryButton");

        Assert.NotNull(button);
        Assert.Contains("Content=\"Словарь терминов\"", button, StringComparison.Ordinal);
        Assert.Contains("Classes=\"app-action\"", button, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name=\"Словарь терминов\"", button, StringComparison.Ordinal);

        // Цель — общий класс app-action: его MinHeight проверяет тест базовых кнопок (>= 48).
        var styles = ReadMarkup("UiStyles.axaml");
        AssertStyleSizeAtLeast(styles, "Button.app-action", "MinHeight", 48);
    }

    [Fact]
    public void В_Общем_Меню_Нет_Строки_Словаря()
    {
        var menu = ReadMarkup("AppMenuView.axaml");

        Assert.Null(ElementOrNull(menu, "GlossaryRow"));
        Assert.DoesNotContain("Словарь терминов", menu, StringComparison.Ordinal);
    }

    [Fact]
    public void Лобби_Разносит_Поля_Ручного_Ввода_На_8()
    {
        var markup = ReadMarkup("NetworkLobbyView.axaml");
        var spacing = double.Parse(Attribute(Element(markup, "ManualPanel"), "Spacing"), CultureInfo.InvariantCulture);

        Assert.True(spacing >= 8, $"ManualPanel.Spacing = {spacing}, меньше 8");
    }

    [Fact]
    public void Фокус_С_Клавиатуры_Виден_Рамкой_2_На_Кнопках_И_Полях()
    {
        var styles = ReadMarkup("UiStyles.Controls.axaml");

        foreach (var selector in new[]
        {
            "Button:focus-visible /template/ ContentPresenter#PART_ContentPresenter",
            "ToggleButton:focus-visible /template/ ContentPresenter#PART_ContentPresenter",
            "TextBox:focus-visible /template/ Border#PART_BorderElement",
            "ComboBox:focus-visible /template/ Border#HighlightBackground",
            "CheckBox:focus-visible /template/ Border#NormalRectangle",
            "TabItem:focus-visible /template/ Border#PART_LayoutRoot",
            "MenuItem:focus-visible /template/ Border#PART_LayoutRoot"
        })
        {
            var block = StyleBlock(styles, selector);
            Assert.Contains("Property=\"BorderThickness\" Value=\"2\"", block, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Фокус_Акцентных_Кнопок_Идёт_Контрастным_Цветом_На_Акценте()
    {
        var styles = ReadMarkup("UiStyles.Controls.axaml");

        foreach (var selector in new[]
        {
            "Button.app-primary:focus-visible /template/ ContentPresenter#PART_ContentPresenter",
            "Button.accent:focus-visible /template/ ContentPresenter#PART_ContentPresenter",
            "Button.app-row-action.primary:focus-visible /template/ ContentPresenter#PART_ContentPresenter",
            "Button.app-touch.primary:focus-visible /template/ ContentPresenter#PART_ContentPresenter",
            "Button.app-banner-action.primary:focus-visible /template/ ContentPresenter#PART_ContentPresenter",
            "Button.home-card.primary:focus-visible /template/ ContentPresenter#PART_ContentPresenter"
        })
        {
            var block = StyleBlock(styles, selector);

            Assert.Contains(
                "Property=\"BorderBrush\" Value=\"{DynamicResource AppOnAccentBrush}\"",
                block,
                StringComparison.Ordinal);
            Assert.Contains("Property=\"BorderThickness\" Value=\"2\"", block, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Выбранные_Строки_Меню_Озвучены_Словом_А_Навигационных_Дублей_Нет()
    {
        var menu = ReadMarkup("AppMenuView.axaml");
        var shell = ReadMarkup("ShellView.axaml");

        foreach (var binding in new[]
        {
            "AutomationProperties.ItemStatus=\"{Binding SystemThemeStatus}\"",
            "AutomationProperties.ItemStatus=\"{Binding LightThemeStatus}\"",
            "AutomationProperties.ItemStatus=\"{Binding DarkThemeStatus}\""
        })
        {
            Assert.Contains(binding, menu, StringComparison.Ordinal);
        }

        // Дублирующая навигация удалена вместе со своими статусами для диктора: выбор раздела
        // теперь идёт карточками главного экрана, а не строкой режимов и нижней навигацией.
        foreach (var binding in new[]
        {
            "GameSectionStatus",
            "LessonSectionStatus",
            "MenuSectionStatus",
            "NetworkSectionStatus",
            "GameModeStatus",
            "LessonModeStatus",
            "HomeModeStatus"
        })
        {
            Assert.DoesNotContain(binding, shell, StringComparison.Ordinal);
        }
    }

    /// <summary>Проверяет, что размер из стиля (число или ресурс темы) не меньше минимума.</summary>
    /// <param name="styles">Текст файла стилей.</param>
    /// <param name="selector">Селектор правила.</param>
    /// <param name="property">Проверяемое свойство.</param>
    /// <param name="minimum">Минимально допустимое значение.</param>
    private static void AssertStyleSizeAtLeast(string styles, string selector, string property, double minimum)
    {
        var block = StyleBlock(styles, selector);
        var resolved = ResolveValue(Value(block, property));
        var number = double.Parse(resolved, CultureInfo.InvariantCulture);

        Assert.True(number >= minimum, $"{selector}.{property} = {number}, меньше {minimum}");
    }

    /// <summary>Раскрывает ссылку на ресурс темы или возвращает записанное число.</summary>
    /// <param name="raw">Значение сеттера.</param>
    /// <returns>Число строкой.</returns>
    private static string ResolveValue(string raw)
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

        Assert.True(ThemeValues.TryGetValue(key, out var value), $"в теме нет ресурса {key}");

        return value!.Trim();
    }

    /// <summary>Стороны толщины: 1 значение — со всех сторон, 2 — по горизонтали/вертикали, 4 — как записано.</summary>
    /// <param name="raw">Значение Margin или подобное.</param>
    /// <returns>Стороны в порядке лево, верх, право, низ.</returns>
    private static (double Left, double Top, double Right, double Bottom) Edges(string raw)
    {
        var values = ExtractNumbers(raw);

        return values.Length switch
        {
            1 => (values[0], values[0], values[0], values[0]),
            2 => (values[0], values[1], values[0], values[1]),
            >= 4 => (values[0], values[1], values[2], values[3]),
            _ => (0, 0, 0, 0)
        };
    }

    /// <summary>Вертикальный зазор толщины: 2 значения — по половине на сторону, 4 — сумма двух.</summary>
    /// <param name="raw">Значение Margin.</param>
    /// <returns>Зазор между соседними элементами.</returns>
    private static double VerticalGap(string raw)
    {
        var margins = ExtractNumbers(raw);

        return margins.Length switch
        {
            2 => margins[1] * 2,
            >= 4 => margins[1] + margins[3],
            _ => 0
        };
    }

    /// <summary>Возвращает текст правила по точному селектору.</summary>
    /// <param name="styles">Текст файла стилей.</param>
    /// <param name="selector">Селектор правила.</param>
    /// <returns>Содержимое элемента Style.</returns>
    private static string StyleBlock(string styles, string selector)
    {
        var pattern = "<Style\\s+Selector=\"" + Regex.Escape(selector) + "\"\\s*>(?<body>.*?)</Style>";
        var match = Regex.Match(styles, pattern, RegexOptions.Singleline, TimeSpan.FromSeconds(2));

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

    /// <summary>Блок элемента разметки по имени.</summary>
    /// <param name="markup">Текст разметки.</param>
    /// <param name="name">Значение x:Name.</param>
    /// <returns>Начальный тег элемента вместе с атрибутами.</returns>
    private static string Element(string markup, string name)
    {
        var match = Regex.Match(
            markup,
            "<[A-Za-z:]+\\b[^>]*x:Name=\"" + Regex.Escape(name) + "\"[^>]*>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.True(match.Success, $"в разметке нет элемента {name}");

        return match.Value;
    }

    /// <summary>Значение атрибута в теге элемента.</summary>
    /// <param name="element">Текст элемента.</param>
    /// <param name="attribute">Имя атрибута.</param>
    /// <returns>Значение атрибута.</returns>
    private static string Attribute(string element, string attribute)
    {
        var match = Regex.Match(
            element,
            "\\b" + Regex.Escape(attribute) + "=\"(?<value>[^\"]*)\"",
            RegexOptions.None,
            TimeSpan.FromSeconds(2));

        Assert.True(match.Success, $"у элемента нет атрибута {attribute}");

        return match.Groups["value"].Value;
    }

    /// <summary>Числа из значения вида «0,0,8,8».</summary>
    /// <param name="value">Значение толщины.</param>
    /// <returns>Массив чисел в порядке записи.</returns>
    private static double[] ExtractNumbers(string value) => value
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(part => double.Parse(part, CultureInfo.InvariantCulture))
        .ToArray();

    /// <summary>Читает значения числовых ресурсов темы из разметки рядом со сборкой тестов.</summary>
    /// <returns>Словарь «ключ — значение как записано».</returns>
    private static IReadOnlyDictionary<string, string> ReadTheme()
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

    /// <summary>Текст файла разметки, скопированного рядом с тестовой сборкой.</summary>
    /// <param name="name">Имя файла в каталоге Views.</param>
    /// <returns>Содержимое файла.</returns>
    private static string ReadMarkup(string name)
    {
        var directory = Path.GetDirectoryName(typeof(TargetSizeMarkupTests).Assembly.Location)!;

        return File.ReadAllText(Path.Combine(directory, "Views", name));
    }
}

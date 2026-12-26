using System.Text.RegularExpressions;

namespace GoEngine.App.Tests;

/// <summary>Страж разметки: дубли навигации и переключателей темы удалены, а не скрыты.</summary>
/// <remarks>
/// <para>
/// Навигация идёт с карточек главного экрана и стрелками «Назад» в шапках экранов; нативного
/// меню окна и дублирующих полос навигации в разметке нет. Выбор темы — только сегмент
/// «Оформление» (<c>ThemeSegments</c>) в теле общего меню; из шапок главного экрана, настройки
/// партии, обучения, словаря, лобби и меню дубли удалены.
/// </para>
/// <para>
/// Тест читает ту же разметку, что уезжает в приложение (см. <c>GoEngine.App.Tests.csproj</c>):
/// отсутствие элемента в XAML важнее проверки <c>IsVisible=false</c> — скрытый дубль всё ещё
/// занимает место, ловит фокус и возвращается при смене раскладки.
/// </para>
/// </remarks>
public sealed class ThemeAndNavigationMarkupTests
{
    /// <summary>Файлы экранов, где дублей быть не должно.</summary>
    private static readonly string[] ScreenFiles =
        ["HomeView.axaml", "AiSetupView.axaml", "ShellView.axaml", "NetworkLobbyView.axaml", "AppMenuView.axaml"];

    /// <summary>Единственный набор кнопок темы в общем меню.</summary>
    private static readonly string[] ThemeButtonNames =
        ["ThemeAutoButton", "ThemeCedarButton", "ThemeObsidianButton"];

    [Fact]
    public void В_Оболочке_Нет_Дублирующих_Полос_Навигации_И_Их_Кнопок()
    {
        var markup = ReadMarkup("ShellView.axaml");

        foreach (var name in new[]
        {
            "DesktopBar",
            "MobileNav",
            "ModeHintText",
            "NetworkModeHintText",
            "GameModeButton",
            "NetworkModeButton",
            "LessonModeButton",
            "NavGameButton",
            "NavNetworkButton",
            "NavLessonButton",
            "NavMenuButton"
        })
        {
            Assert.DoesNotContain(name, markup, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void В_Главном_Окне_Нет_Нативного_Меню()
    {
        var markup = ReadMarkup("MainWindow.axaml");

        foreach (var name in new[]
        {
            "MainMenu",
            "<Menu ",
            "<MenuItem",
            "GameMenuItem",
            "NewGameItem",
            "SettingsItem",
            "NetworkItem",
            "FinishGameItem",
            "SaveGameItem",
            "LoadGameItem",
            "LeaveNetworkItem",
            "ResignNetworkItem",
            "ExitItem",
            "HomeItem",
            "AboutItem"
        })
        {
            Assert.DoesNotContain(name, markup, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void В_Экранах_Нет_Шапочных_Переключателей_Скина()
    {
        foreach (var file in ScreenFiles)
        {
            var markup = ReadMarkup(file);

            foreach (var name in new[]
            {
                "skin-switch",
                "skin-swatch",
                "skin-drop",
                "SkinCedarButton",
                "SkinObsidianButton",
                "StudyThemeCedarButton",
                "StudyThemeObsidianButton",
                "GlossaryThemeCedarButton",
                "GlossaryThemeObsidianButton"
            })
            {
                Assert.False(
                    markup.Contains(name, StringComparison.Ordinal),
                    $"{file}: остался дубль переключателя темы «{name}»");
            }
        }
    }

    [Fact]
    public void На_Главном_Экране_Нет_Подписи_О_Скинах()
    {
        var markup = ReadMarkup("HomeView.axaml");

        Assert.DoesNotContain("HomeFootText", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("home-foot-text", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("один стиль на всю игру", markup, StringComparison.Ordinal);
    }

    [Fact]
    public void В_Общем_Меню_Ровно_Один_Набор_Кнопок_Темы()
    {
        var markup = ReadMarkup("AppMenuView.axaml");
        var names = Regex.Matches(
                markup,
                "x:Name=\"(?<name>Theme[A-Za-z]*Button|Skin[A-Za-z]*Button)\"",
                RegexOptions.None,
                TimeSpan.FromSeconds(2))
            .Select(match => match.Groups["name"].Value)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ThemeButtonNames, names);
        Assert.Single(Regex.Matches(markup, "x:Name=\"ThemeSegments\""));
        Assert.Contains("x:Name=\"ThemeAutoButton\"", markup, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ThemeCedarButton\"", markup, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ThemeObsidianButton\"", markup, StringComparison.Ordinal);
    }

    [Fact]
    public void В_Экранах_Кроме_Меню_Нет_Кнопок_Выбора_Темы()
    {
        foreach (var file in ScreenFiles.Where(file => !string.Equals(file, "AppMenuView.axaml", StringComparison.Ordinal)))
        {
            var markup = ReadMarkup(file);

            Assert.DoesNotMatch(
                new Regex("x:Name=\"Theme[A-Za-z]*Button\"", RegexOptions.None, TimeSpan.FromSeconds(2)),
                markup);
            Assert.DoesNotMatch(
                new Regex("x:Name=\"Skin[A-Za-z]*Button\"", RegexOptions.None, TimeSpan.FromSeconds(2)),
                markup);
        }
    }

    /// <summary>Читает разметку экрана из каталога тестовой сборки.</summary>
    /// <param name="name">Имя файла в Views.</param>
    /// <returns>Текст XAML.</returns>
    private static string ReadMarkup(string name)
    {
        var directory = Path.GetDirectoryName(typeof(ThemeAndNavigationMarkupTests).Assembly.Location)!;

        return File.ReadAllText(Path.Combine(directory, "Views", name));
    }
}

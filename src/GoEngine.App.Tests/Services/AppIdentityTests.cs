using GoEngine.App.Services;

namespace GoEngine.App.Tests;

/// <summary>Тесты единых констант имени приложения.</summary>
/// <remarks>
/// Имя для RuStore, короткое имя и подзаголовок задаются в <see cref="AppIdentity"/>, чтобы
/// не расползались по разметке и коду; разметка экранов сверяется с этими же константами.
/// </remarks>
public sealed class AppIdentityTests
{
    [Fact]
    public void Полное_Имя_Приложения_Совпадает_С_Именем_Для_RuStore()
    {
        Assert.Equal("Го: настольная игра", AppIdentity.Name);
    }

    [Fact]
    public void Короткое_Имя_И_Подзаголовок_Заданы_Явно()
    {
        Assert.Equal("Го", AppIdentity.ShortName);
        Assert.Equal("настольная игра", AppIdentity.Subtitle);
    }

    [Fact]
    public void Заголовок_Главного_Окна_Совпадает_С_Именем()
    {
        var markup = ReadMarkup("MainWindow.axaml");

        Assert.Contains($"Title=\"{AppIdentity.Name}\"", markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Экран_Загрузки_И_Главный_Экран_Называют_Приложение_Из_Констант()
    {
        var loading = ReadMarkup("LoadingView.axaml");
        var home = ReadMarkup("HomeView.axaml");

        Assert.Contains($"Text=\"{AppIdentity.ShortName}\"", loading, StringComparison.Ordinal);
        Assert.Contains($"Text=\"{AppIdentity.Subtitle}\"", loading, StringComparison.Ordinal);
        Assert.Contains($"Text=\"{AppIdentity.ShortName}\"", home, StringComparison.Ordinal);
        Assert.Contains($"Text=\"{AppIdentity.Subtitle}\"", home, StringComparison.Ordinal);
        Assert.Contains($"Text=\"{AppIdentity.Name}\"", home, StringComparison.Ordinal);
    }

    /// <summary>Читает разметку экрана из каталога тестовой сборки.</summary>
    /// <param name="name">Имя файла в Views.</param>
    /// <returns>Текст XAML.</returns>
    private static string ReadMarkup(string name)
    {
        var directory = Path.GetDirectoryName(typeof(AppIdentityTests).Assembly.Location)!;

        return File.ReadAllText(Path.Combine(directory, "Views", name));
    }
}

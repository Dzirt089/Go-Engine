using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using GoEngine.App.Tests;

namespace GoEngine.App.Headless.Tests;

/// <summary>Стенд UI-тестов без окна: приложение Avalonia с темой, стилями и настоящим Skia.</summary>
/// <remarks>
/// <para>
/// Окно в этих тестах не открывается: платформа <c>Avalonia.Headless</c> поднимает приложение
/// целиком в памяти, а верхним уровнем остаётся <c>TopLevel</c> без оконной системы
/// (<c>AGENTS.md</c>, п. 14). Экран при этом не занимается, и живой интерфейс на машине один,
/// как и прежде.
/// </para>
/// <para>
/// Рисование — настоящее: <c>UseHeadlessDrawing = false</c> отдаёт кадр Skia, а не заглушку
/// платформы. Без этого <c>CaptureRenderedFrame</c> возвращает пустоту, и проверка «кадр запрошен»
/// ничего не доказывает.
/// </para>
/// </remarks>
public static class HeadlessApp
{
    /// <summary>Создаёт приложение стенда: его поднимает Avalonia.Headless.XUnit.</summary>
    /// <returns>Построитель приложения с headless-платформой и рендером Skia.</returns>
    /// <remarks>
    /// Имя метода обязательно: по нему <c>AvaloniaTestApplication</c> находит точку сборки
    /// (<c>BuildAvaloniaApp</c>), и переименование сломает все тесты стенда сразу.
    /// </remarks>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<HeadlessTestApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Приложение стенда: тема и стили проекта без окон и без бизнес-логики.</summary>
/// <remarks>
/// Копия <c>App.axaml</c> в коде: приложение тестов не грузит разметку приложения, потому что
/// у него нет ни жизненного цикла, ни окна. Состав повторяет <c>App.axaml</c> один в один —
/// Fluent с теми же акцентами, общие стили, мобильные размеры и стили органов управления, —
/// иначе вид в тестах выглядел бы иначе, чем у игрока, и проверка класса <c>selected</c>
/// доказывала бы не то, что видит игрок.
/// </remarks>
public sealed class HeadlessTestApp : Application
{
    /// <summary>Акцент светлой темы: тот же, что у <c>AppAccentColor</c> в UiTheme.axaml.</summary>
    private const string LightAccent = "#1F62C4";

    /// <summary>Акцент тёмной темы: тот же, что на главном экране приложения.</summary>
    private const string DarkAccent = "#6CB6FF";

    /// <summary>Корень ресурсов приложения: от него отсчитываются пути <c>avares://</c>.</summary>
    private static readonly Uri ResourceRoot = new("avares://GoEngine.App/");

    /// <inheritdoc />
    public override void Initialize()
    {
        // Палитра Fluent: значения дублируют App.axaml — Fluent не умеет читать наш ресурс
        // в момент создания палитры, а расхождение с приложением здесь было бы ошибкой.
        var fluent = new FluentTheme();
        fluent.Palettes[ThemeVariant.Light] = new ColorPaletteResources { Accent = Color.Parse(LightAccent) };
        fluent.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = Color.Parse(DarkAccent) };

        Styles.Add(fluent);
        Styles.Add(Include("Views/UiStyles.axaml"));
        Styles.Add(Include("Views/UiStyles.Mobile.axaml"));
        Styles.Add(Include("Views/UiStyles.Controls.axaml"));

        Resources.MergedDictionaries.Add(new ResourceInclude(ResourceRoot)
        {
            Source = new Uri(ResourceRoot, "Views/UiTheme.axaml")
        });
    }

    /// <summary>Подключает файл стилей проекта.</summary>
    /// <param name="path">Путь внутри сборки приложения.</param>
    /// <returns>Включение стилей для <see cref="Application.Styles"/>.</returns>
    private static StyleInclude Include(string path) => new(ResourceRoot)
    {
        Source = new Uri(ResourceRoot, path)
    };
}
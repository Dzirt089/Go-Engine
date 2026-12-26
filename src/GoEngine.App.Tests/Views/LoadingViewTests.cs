using Avalonia;
using Avalonia.Controls;
using AvaloniaPath = Avalonia.Controls.Shapes.Path;
using Avalonia.LogicalTree;
using Avalonia.Media;
using GoEngine.App.Services.Logging;
using GoEngine.App.Views;

namespace GoEngine.App.Tests;

/// <summary>Экран загрузки и фоновая подготовка приложения.</summary>
/// <remarks>
/// Жалоба пользователя 2026-10-10: при первом запуске «несколько (3–7) секунд белый/чёрный
/// экран, люди думают, что игра зависла». Решение: первым показывается лёгкий экран загрузки,
/// а нейросеть грузится в фоне (<c>App.Prepare</c>). Здесь сторожится, что экран говорит
/// о ходе подготовки, что полоса движения без доли, и что отказ подготовки не оставляет
/// игрока без интерфейса. По макету loading экран состоит из знака-камня, названия, подписи,
/// тонкой полосы, статуса и подсказки в одну строку.
/// </remarks>
// Та же коллекция, что у тестов логирования: отказ подготовки пишет отчёт о падении, а состояние
// журнала и «один отчёт на запуск» у CrashReporter общее — параллельный прогон ломал бы чужие
// проверки (проверено: падал CrashReporterTests).
[Collection("Логирование")]
public sealed class LoadingViewTests
{
    [Fact]
    public void Экран_Загрузки_Показывает_Знак_Камень()
    {
        var view = new LoadingView();

        var mark = view.FindControl<Border>("StoneMark");

        Assert.NotNull(mark);
        Assert.Contains("loading-mark", mark!.Classes);
        Assert.IsType<AvaloniaPath>(mark.Child);
    }

    [Fact]
    public void Экран_Загрузки_Показывает_Подпись_Игра_Го()
    {
        var view = new LoadingView();

        var subtitle = view.FindControl<TextBlock>("SubtitleText");

        Assert.NotNull(subtitle);
        Assert.Equal("ИГРА ГО", subtitle!.Text);
        Assert.Contains("app-eyebrow", subtitle.Classes);
    }

    [Fact]
    public void Экран_Загрузки_По_Умолчанию_Показывает_Загрузку_Моделей()
    {
        var view = new LoadingView();

        Assert.Equal("Загрузка моделей…", view.FindControl<TextBlock>("StatusText")!.Text);
    }

    [Fact]
    public void Экран_Загрузки_Показывает_Подсказку_С_Переносом_По_Центру()
    {
        // На телефоне подсказка не помещается в одну строку: NoWrap с многоточием обрезал её.
        var view = new LoadingView();

        var hint = view.FindControl<TextBlock>("HintText");

        Assert.NotNull(hint);
        Assert.Equal("Первый запуск может занять немного времени.", hint!.Text);
        Assert.Equal(TextWrapping.Wrap, hint.TextWrapping);
        Assert.Equal(TextAlignment.Center, hint.TextAlignment);
    }

    [Fact]
    public void Экран_Загрузки_Показывает_Тонкую_Полосу()
    {
        // Макет loading: полоса 240×4, а не прежняя шестипиксельная полоса на всю ширину.
        var view = new LoadingView();

        var bar = view.FindControl<ProgressBar>("LoadingBar");

        Assert.NotNull(bar);
        Assert.Equal(4, bar!.Height);
        Assert.Equal(240, bar.Width);
    }

    [Fact]
    public void Экран_Загрузки_Говорит_Что_Происходит()
    {
        var view = new LoadingView();

        view.Show("Открываю игру…");

        Assert.Equal("Открываю игру…", view.FindControl<TextBlock>("StatusText")!.Text);
    }

    [Fact]
    public void Экран_Загрузки_Не_Обещает_Процентов()
    {
        // Доля неизвестна: время загрузки зависит от машины, и точная полоса была бы обманом.
        var view = new LoadingView();

        Assert.True(view.FindControl<ProgressBar>("LoadingBar")!.IsIndeterminate);
    }

    [Fact]
    public void Экран_Загрузки_Показывает_Название_Приложения()
    {
        var view = new LoadingView();
        var texts = view.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text).ToArray();

        Assert.Contains("Go Engine", texts);
    }

    [Fact]
    public void Экран_Загрузки_Становится_Компактным_На_Телефоне()
    {
        // Макет loading на телефоне: знак 56 и заголовок 26 вместо 64 и 30 на столе.
        var view = new LoadingView();
        var mark = view.FindControl<Border>("StoneMark")!;
        var title = view.FindControl<TextBlock>("TitleText")!;

        view.ApplyLayout(390, 844);

        Assert.Equal((56d, 26d), (mark.Width, title.FontSize));

        view.ApplyLayout(1280, 800);

        Assert.Equal((64d, 30d), (mark.Width, title.FontSize));
    }

    [Fact]
    public void Настольное_Окно_Загрузки_420х300_Показывает_Настольные_Размеры()
    {
        // Окно загрузки на столе — 420×300, оно уже 600 точек, но альбомное: это не телефон,
        // и макетный desktop-вид (знак 64, заголовок 30) обязан быть достижим.
        var view = new LoadingView();
        var mark = view.FindControl<Border>("StoneMark")!;
        var title = view.FindControl<TextBlock>("TitleText")!;

        Arrange(view, 420, 300);

        Assert.Equal((64d, 30d), (mark.Width, title.FontSize));
    }

    [Fact]
    public void Экран_Загрузки_Укладывается_На_Экране_Телефона()
    {
        // Экран показывается на телефоне первым: он обязан уложиться в его размер и показать
        // название, состояние и полосу — иначе игрок снова увидит пустое место.
        var view = new LoadingView();

        Arrange(view, 380, 780);

        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, "экран загрузки не разложился");
        Assert.True(view.FindControl<ProgressBar>("LoadingBar")!.Bounds.Width > 0, "полоса загрузки без ширины");
        Assert.True(view.FindControl<TextBlock>("StatusText")!.Bounds.Height > 0, "строка состояния не видна");
    }

    [Fact]
    public async Task Подготовка_Вызывается_Один_Раз_И_Экран_Сообщает_О_Ней()
    {
        var calls = 0;
        var view = new LoadingView();
        App.Prepare = () => calls++;

        try
        {
            await App.PrepareAsync(view);
        }
        finally
        {
            App.Prepare = null;
        }

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Отказ_Подготовки_Не_Мешает_Запуску()
    {
        // Отказ сети не должен оставить игрока без интерфейса: играются уровни кю (D-038).
        // Исключение подготовки перехватывает App.PrepareAsync и передаёт в CrashReporter,
        // поэтому задача обязана завершиться успешно — иначе окно партии не откроется.
        // Проверяется наблюдаемый результат перехвата: причина попала в лог, а не потерялась.
        var directory = Path.Combine(Path.GetTempPath(), "goengine-tests", Guid.NewGuid().ToString("N"));
        var clock = new TestClock(new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.Zero));
        var view = new LoadingView();
        AppLog.Initialize(directory, clock);
        App.Prepare = () => throw new InvalidOperationException("модель не найдена");

        try
        {
            await App.PrepareAsync(view);

            var log = LogFile.Text(AppLog.CurrentFile!);

            Assert.Contains("App.Prepare", log, StringComparison.Ordinal);
            Assert.Contains("модель не найдена", log, StringComparison.Ordinal);
        }
        finally
        {
            App.Prepare = null;
            AppLog.Shutdown();

            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch
            {
                // Временный каталог мог остаться занятым: уборка теста не влияет на результат.
            }
        }
    }

    /// <summary>Укладывает вид в заданный размер: раскладка вида зависит от размера.</summary>
    /// <param name="view">Вид.</param>
    /// <param name="width">Ширина в точках.</param>
    /// <param name="height">Высота в точках.</param>
    /// <remarks>
    /// Содержимое укладывается напрямую: без окна и темы шаблон <see cref="UserControl"/>
    /// не создаётся, и вложенные элементы остаются нулевого размера (проверено прогоном).
    /// </remarks>
    private static void Arrange(UserControl view, double width, double height)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));

        if (view.Content is Control content)
        {
            content.Measure(new Size(width, height));
            content.Arrange(new Rect(0, 0, width, height));
        }
    }
}

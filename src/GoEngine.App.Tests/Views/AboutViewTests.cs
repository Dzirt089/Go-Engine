using System.Reflection;
using Avalonia.Controls;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.Services.Updates;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты экрана «О программе»: версия, модели, логи и обновление.</summary>
/// <remarks>
/// Раньше это был третий подраздел настроек; теперь сведения о программе живут отдельным экраном:
/// на телефоне его показывает оболочка вложенным экраном раздела «Меню», в настольном окне —
/// диалог <see cref="AboutWindow"/> (замечание пользователя 2026-10-06, <c>DECISIONS.md</c>, D-075).
/// Проверки идут по разметке: окно в этой среде не открывается (<c>AGENTS.md</c>, п. 14).
/// </remarks>
// Тест отказа открытия Issues пишет в общий журнал AppLog: та же коллекция, что у тестов
// логирования, чтобы подмена каталога лога не мешала соседним проверкам.
[Collection("Логирование")]
public sealed class AboutViewTests
{
    /// <summary>Поля экрана: версия, модели, логи и обновление.</summary>
    private static readonly string[] Controls =
        ["VersionText", "ModelsText", "LogsText", "CrashText", "OpenLogsButton", "CheckUpdatesButton"];

    [Fact]
    public void Экран_Содержит_Версию_Модели_Логи_И_Обновление()
    {
        var view = new AboutView();

        Assert.All(
            Controls,
            name => Assert.True(view.FindControl<Control>(name) is not null, name));
    }

    [Fact]
    public void Версия_Показана_Игроку()
    {
        var view = new AboutView();

        Assert.StartsWith("Версия: ", view.FindControl<TextBlock>("VersionText")!.Text ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Строка_Версии_Совпадает_С_Источником_Версии()
    {
        // Регрессия QA 2026-10-17: «О программе» показывало 0.2.1 вместо 0.2.100. Строка на экране
        // обязана собираться из того же источника, что и версия приложения (сборка головы),
        // а не из своего числа, которое можно обрезать.
        var view = new AboutView();

        Assert.Equal(
            AboutView.VersionLine(AppVersion.InformationalVersion, AppVersion.IsOfficialBuild),
            view.FindControl<TextBlock>("VersionText")!.Text ?? string.Empty);
    }

    [Theory]
    [InlineData("0.2.100")]
    [InlineData("0.2.100+d4cce20")]
    [InlineData("v0.2.100")]
    public void Версия_Выпуска_Не_Обрезается(string informational)
    {
        // Трёхзначный патч выпуска обязан остаться собой: «0.2.100», а не «0.2.1».
        Assert.Equal("Версия: 0.2.100", AboutView.VersionLine(informational, official: true));
    }

    [Fact]
    public void Подсказка_Показывает_Версию_Сборки_Целиком()
    {
        // Полная строка сборки (с хвостом коммита) нужна для диагностики, поэтому она
        // в подсказке рядом с номером выпуска, а не вместо него.
        var view = new AboutView();

        Assert.Equal(
            $"Сборка: {AppVersion.InformationalVersion}",
            ToolTip.GetTip(view.FindControl<TextBlock>("VersionText")!));
    }

    [Fact]
    public void Состояние_Моделей_Заполнено()
    {
        // Пустой строки быть не должно: без неё отказ сети виден только по отсутствию уровней
        // с нейросетью, и причину на телефоне узнать нечем.
        var view = new AboutView();

        Assert.False(string.IsNullOrWhiteSpace(view.FindControl<TextBlock>("ModelsText")!.Text));
    }

    [Fact]
    public void Строка_Логов_Заполнена()
    {
        var view = new AboutView();

        Assert.StartsWith("Логи: ", view.FindControl<TextBlock>("LogsText")!.Text ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Обновление_Показано_Переданной_Моделью()
    {
        // Модель обновления приходит явно: вид больше не читает сервис-локатор App.Updates.
        var updates = new UpdateViewModel(null);
        await updates.CheckAsync();
        var view = new AboutView();

        view.Attach(updates);

        Assert.Equal(updates.StatusText, view.FindControl<TextBlock>("UpdateStatusText")!.Text);
    }

    [Fact]
    public async Task Оболочка_Передаёт_В_О_Программе_Свою_Модель_Обновления()
    {
        // A11: «О программе» в оболочке показывает модель обновления оболочки, а не
        // статическую App.Updates из контейнера.
        var custom = new UpdateViewModel(null);
        await custom.CheckAsync();
        var other = new UpdateViewModel(null);
        Assert.NotEqual(other.StatusText, custom.StatusText);

        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var shell = ShellViewModel.Create(settings, new Random(TestViewModel.Seed), updates: custom);
        var view = new ShellView(shell);
        var about = view.FindControl<AboutView>("AboutArea");

        Assert.NotNull(about);
        var status = about!.FindControl<TextBlock>("UpdateStatusText");

        Assert.NotNull(status);
        Assert.Equal(custom.StatusText, status!.Text);
    }

    [Fact]
    public void Экран_Подсказывает_Как_Сообщить_О_Проблеме()
    {
        // G1#10: в продукте не было пользовательского канала «как сообщить о проблеме» —
        // раздел прятался только во внутренней документации. Теперь он есть в «О программе».
        var view = new AboutView();
        var title = view.FindControl<TextBlock>("ReportProblemTitle");
        var text = view.FindControl<TextBlock>("ReportProblemText");
        var copy = view.FindControl<Button>("CopyReportButton");

        Assert.NotNull(title);
        Assert.NotNull(text);
        Assert.NotNull(copy);
        Assert.Contains("сообщить о проблеме", title!.Text ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("версию", text!.Text ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("лог", text.Text ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Скопировать сведения о проблеме", copy!.Content);
    }

    [Fact]
    public void Экран_Содержит_Кнопку_Открыть_Issues()
    {
        // F9: в «О программе» должна быть конкретная ссылка на канал обратной связи.
        var view = new AboutView();
        var button = view.FindControl<Button>("OpenIssuesButton");

        Assert.NotNull(button);
        Assert.Equal("Открыть Issues", button!.Content);
        Assert.Equal("https://github.com/Dzirt089/Go-Engine/issues", ToolTip.GetTip(button));
    }

    [Fact]
    public void Адрес_Issues_Задан_Константой()
    {
        var field = typeof(AboutView).GetField(
            "IssuesUrl",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(field);
        Assert.True(field!.IsLiteral);
        Assert.Equal("https://github.com/Dzirt089/Go-Engine/issues", field.GetRawConstantValue());
    }

    [Fact]
    public async Task Открытие_Issues_Передаёт_Адрес_Запуску()
    {
        // F9: адрес канала обратной связи передаётся платформенному запуску URI без искажений.
        var view = new AboutView();
        Uri? requested = null;

        await view.OpenIssuesAsync(uri =>
        {
            requested = uri;
            return Task.FromResult(true);
        });

        Assert.Equal(new Uri(AboutView.IssuesUrl), requested);
    }

    [Fact]
    public void Кнопка_Поделиться_Логом_Есть_И_Скрыта_Без_Платформы()
    {
        // F9: на настольных системах шаринг не зарегистрирован — кнопка не показывается.
        // Сброс в finally: состояние LogSharing статическое на процесс, и соседний тест,
        // зарегистрировавший делегат, не должен влиять на результат (порядок тестов не задан).
        try
        {
            LogSharing.Register(null);
            var view = new AboutView();
            var button = view.FindControl<Button>("ShareLogButton");

            Assert.NotNull(button);
            Assert.Equal("Поделиться логом", button!.Content);
            Assert.False(button.IsVisible);
        }
        finally
        {
            LogSharing.Register(null);
        }
    }

    [Fact]
    public async Task Открытие_Issues_Без_Лаунчера_Пишет_Причину_В_Лог()
    {
        // F9: без TopLevel/Launcher нажатие не должно теряться молча — причина остаётся в логе.
        var directory = Path.Combine(Path.GetTempPath(), "goengine-tests", Guid.NewGuid().ToString("N"));
        var clock = new TestClock(new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.Zero));
        AppLog.Initialize(directory, clock);

        try
        {
            var view = new AboutView();

            await view.OpenIssuesAsync();

            var log = LogFile.Text(AppLog.CurrentFile!);

            Assert.Contains("Открытие страницы Issues", log, StringComparison.Ordinal);
            Assert.Contains("средство открытия ссылок", log, StringComparison.Ordinal);
        }
        finally
        {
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

    [Fact]
    public void Кнопка_Поделиться_Логом_Видна_При_Зарегистрированном_Делегате()
    {
        // F9: Android-голова регистрирует шаринг при старте, и кнопка становится видимой.
        try
        {
            LogSharing.Register(() => Result.Ok());
            var view = new AboutView();
            var button = view.FindControl<Button>("ShareLogButton");

            Assert.NotNull(button);
            Assert.True(button!.IsVisible);
        }
        finally
        {
            LogSharing.Register(null);
        }
    }

    [Fact]
    public void LogSharing_Без_Делегата_Недоступен()
    {
        try
        {
            LogSharing.Register(null);
            Assert.False(LogSharing.IsAvailable);
            Assert.False(LogSharing.Share().IsSuccess);
        }
        finally
        {
            LogSharing.Register(null);
        }
    }

    [Fact]
    public void LogSharing_Вызывает_Зарегистрированный_Делегат()
    {
        var called = false;
        try
        {
            LogSharing.Register(() =>
            {
                called = true;
                return Result.Ok();
            });

            var result = LogSharing.Share();

            Assert.True(called);
            Assert.True(result.IsSuccess);
        }
        finally
        {
            LogSharing.Register(null);
        }
    }

    [Fact]
    public async Task Кнопка_Поделиться_Логом_Вызывает_Делегат()
    {
        var called = false;
        try
        {
            LogSharing.Register(() =>
            {
                called = true;
                return Result.Ok();
            });
            var view = new AboutView();

            await view.ShareLogAsync();

            Assert.True(called);
        }
        finally
        {
            LogSharing.Register(null);
        }
    }

    [Fact]
    public void Кнопки_Обновления_Есть()
    {
        var view = new AboutView();

        Assert.Equal("Проверить обновления", view.FindControl<Button>("CheckUpdatesButton")!.Content);
        Assert.Equal("Скачать и установить", view.FindControl<Button>("InstallUpdateButton")!.Content);
        Assert.Equal("Отмена", view.FindControl<Button>("CancelUpdateButton")!.Content);
    }

    [Fact]
    public void Кнопок_Начать_Партию_И_Сохранить_Здесь_Нет()
    {
        // Экран ничего не настраивает и не начинает: это сведения, а не настройка партии.
        var view = new AboutView();

        Assert.Null(view.FindControl<Button>("SaveButton"));
        Assert.Null(view.FindControl<Button>("CancelButton"));
    }
}

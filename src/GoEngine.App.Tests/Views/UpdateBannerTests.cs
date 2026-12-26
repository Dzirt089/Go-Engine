using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using AvaloniaPath = Avalonia.Controls.Shapes.Path;
using Avalonia.Interactivity;
using Avalonia.Layout;
using GoEngine.App.Services.Updates;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Тесты приглашения обновления по макету update: модальная карточка по центру экрана.</summary>
/// <remarks>
/// Жалоба пользователя 2026-10-02: сообщение «вышло обновление» стояло полосой сверху и на телефоне
/// оказывалось строкой поверх доски — блок обязан быть по центру экрана. Слоёв два: затемнение
/// и карточка. Затемнение нажатия не ловит, иначе игрок остался бы заперт в приглашении
/// (во время установки кнопок на карточке нет вовсе). По макету update карточка — модальная
/// 460 с eyebrow «Обновление», крестиком, заголовком «Доступна версия X», полосой и кнопками
/// «Позже» / «Обновить сейчас»; отдельной «Отмены» нет, а скачивание останавливает крестик.
/// </remarks>
public sealed class UpdateBannerTests
{
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("пакет обновления для приглашения");

    [Fact]
    public void Карточка_Приглашения_Стоит_По_Центру_Экрана()
    {
        var banner = new UpdateBanner();

        var card = Card(banner);

        Assert.Equal((HorizontalAlignment.Center, VerticalAlignment.Center), (card.HorizontalAlignment, card.VerticalAlignment));
    }

    [Fact]
    public void Карточка_Приглашения_Оформлена_Модальной_Карточкой()
    {
        var banner = new UpdateBanner();

        Assert.Contains("app-modal-card", Card(banner).Classes);
        Assert.DoesNotContain("app-banner", Card(banner).Classes);
        Assert.DoesNotContain("app-overlay-card", Card(banner).Classes);
    }

    [Fact]
    public void Карточка_Приглашения_Ограничена_По_Ширине()
    {
        var banner = new UpdateBanner();

        Assert.Equal(460, Card(banner).MaxWidth);
    }

    [Fact]
    public void Затемнение_Приглашения_Растянуто_На_Весь_Вид()
    {
        var banner = new UpdateBanner();

        var scrim = Scrim(banner);

        Assert.Equal((HorizontalAlignment.Stretch, VerticalAlignment.Stretch), (scrim.HorizontalAlignment, scrim.VerticalAlignment));
    }

    [Fact]
    public void Затемнение_Приглашения_Не_Ловит_Нажатия()
    {
        // Затемнение — отдельный слой: признак стоит на нём, а не на общем слое с карточкой,
        // иначе он унаследовался бы кнопками и «Позже» перестала бы работать.
        var banner = new UpdateBanner();

        Assert.False(Scrim(banner).IsHitTestVisible);
    }

    [Fact]
    public void Затемнение_Приглашения_Взято_Из_Темы()
    {
        var banner = new UpdateBanner();

        Assert.Contains("app-overlay", Scrim(banner).Classes);
    }

    [Fact]
    public void Eyebrow_Приглашения_Над_Заголовком()
    {
        var banner = new UpdateBanner();

        var eyebrow = banner.FindControl<TextBlock>("EyebrowText");

        Assert.NotNull(eyebrow);
        Assert.Equal("ОБНОВЛЕНИЕ", eyebrow!.Text);
        Assert.Contains("app-eyebrow", eyebrow.Classes);
    }

    [Fact]
    public void Кнопки_Приглашения_Называют_Свои_Действия()
    {
        var banner = new UpdateBanner();

        Assert.Equal(
            ("Позже", "Обновить сейчас"),
            (ActionButton(banner, "LaterButton").Content, ActionButton(banner, "UpdateNowButton").Content));
    }

    [Fact]
    public void Кнопки_Приглашения_Оформлены_По_Макету()
    {
        var banner = new UpdateBanner();

        Assert.Contains("app-ghost", ActionButton(banner, "LaterButton").Classes);
        Assert.Contains("app-primary", ActionButton(banner, "UpdateNowButton").Classes);
    }

    [Fact]
    public void Кнопки_Отмены_В_Приглашении_Нет()
    {
        // По макету update «Отмены» нет: скачивание останавливает крестик карточки.
        var banner = new UpdateBanner();

        Assert.Null(banner.FindControl<Button>("CancelButton"));
    }

    [Fact]
    public void Кнопка_Закрытия_Есть_И_Доступна()
    {
        var banner = new UpdateBanner();

        var close = ActionButton(banner, "CloseIconButton");

        Assert.Contains("app-icon-btn", close.Classes);
        Assert.Equal("Закрыть", AutomationProperties.GetName(close));
        Assert.IsType<AvaloniaPath>(close.Content);
    }

    [Fact]
    public async Task Кнопка_Закрытия_Закрывает_Приглашение()
    {
        using var directory = new TempDirectory();
        var model = await AvailableModelAsync(directory.FullPath);
        var banner = new UpdateBanner(model);

        Assert.True(banner.IsVisible);

        ActionButton(banner, "CloseIconButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.False(banner.IsVisible);
        Assert.False(model.IsBannerVisible);
    }

    [Fact]
    public async Task Кнопка_Закрытия_Во_Время_Загрузки_Останавливает_Скачивание()
    {
        using var directory = new TempDirectory();
        var handler = new GatedHandler(Manifest("0.2.15"), Payload);
        var model = new UpdateViewModel(Service(handler, new StubInstaller(), directory.FullPath));
        await model.CheckAsync();
        var banner = new UpdateBanner(model);
        var download = model.DownloadAndInstallAsync();
        await handler.DownloadStarted.Task;

        ActionButton(banner, "CloseIconButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var result = await download;

        Assert.False(result.IsSuccess);
        Assert.Equal(UpdateStage.Available, model.Stage);
    }

    [Fact]
    public async Task Приглашение_Показывает_Заголовок_С_Версией()
    {
        using var directory = new TempDirectory();
        var model = await AvailableModelAsync(directory.FullPath);
        var banner = new UpdateBanner(model);

        Assert.Equal("Доступна версия 0.2.15", banner.FindControl<TextBlock>("HeadlineText")!.Text);
    }

    [Fact]
    public async Task Приглашение_Показывает_Текущую_Версию_Подсказкой()
    {
        using var directory = new TempDirectory();
        var model = await AvailableModelAsync(directory.FullPath);
        var banner = new UpdateBanner(model);
        var current = banner.FindControl<TextBlock>("CurrentVersionText")!;

        Assert.Equal("У вас 0.1.0", current.Text);
        Assert.True(current.IsVisible);
    }

    [Fact]
    public async Task Полоса_Приглашения_Видна_И_Тонкая()
    {
        using var directory = new TempDirectory();
        var model = await AvailableModelAsync(directory.FullPath);
        var banner = new UpdateBanner(model);
        var bar = banner.FindControl<ProgressBar>("ProgressBar")!;

        Assert.True(bar.IsVisible);
        Assert.Equal(5, bar.Height);
        Assert.Equal(0, bar.Value);
    }

    [Fact]
    public async Task Во_Время_Установки_Крестик_И_Позже_Скрыты()
    {
        // Установку модель отменить не даёт и приглашение не откладывает: кнопок, которые
        // ничего не делают, на карточке быть не должно.
        using var directory = new TempDirectory();
        var installer = new GatedInstaller();
        var model = new UpdateViewModel(
            Service(new StubHandler(Manifest("0.2.15"), Payload), installer, directory.FullPath));
        await model.CheckAsync();
        var banner = new UpdateBanner(model);

        var download = model.DownloadAndInstallAsync();
        Assert.True(installer.Started.Wait(TimeSpan.FromSeconds(10)), "установка не началась");

        try
        {
            Assert.Equal(UpdateStage.Installing, model.Stage);
            Assert.False(ActionButton(banner, "CloseIconButton").IsVisible);
            Assert.False(ActionButton(banner, "LaterButton").IsVisible);
        }
        finally
        {
            installer.Release.Set();
        }

        await download;
    }

    [Fact]
    public void Мобильная_Раскладка_Делает_Карточку_Шторкой()
    {
        var banner = new UpdateBanner();
        var card = Card(banner);
        var headline = banner.FindControl<TextBlock>("HeadlineText")!;

        banner.IsTouch = true;

        Assert.Contains("bottom-sheet", card.Classes);
        Assert.Equal(
            (HorizontalAlignment.Stretch, VerticalAlignment.Bottom),
            (card.HorizontalAlignment, card.VerticalAlignment));
        Assert.Equal(20, headline.FontSize);
    }

    [Fact]
    public void На_Телефоне_Кнопки_Получают_Класс_Touch_И_Правила_Растяжения()
    {
        var banner = new UpdateBanner();
        banner.IsTouch = true;

        foreach (var name in new[] { "LaterButton", "UpdateNowButton" })
        {
            Assert.Contains("touch", banner.FindControl<Button>(name)!.Classes);
        }

        var directory = Path.GetDirectoryName(typeof(UpdateBannerTests).Assembly.Location)!;
        var controls = File.ReadAllText(Path.Combine(directory, "Views", "UiStyles.Controls.axaml"));

        foreach (var selector in new[] { "Button.app-ghost.touch", "Button.app-primary.touch" })
        {
            var match = Regex.Match(
                controls,
                "<Style\\s+Selector=\"" + Regex.Escape(selector) + "\"\\s*>(?<body>.*?)</Style>",
                RegexOptions.Singleline,
                TimeSpan.FromSeconds(2));

            Assert.True(match.Success, $"нет правила {selector}");
            Assert.Contains("Property=\"HorizontalAlignment\" Value=\"Stretch\"", match.Groups["body"].Value, StringComparison.Ordinal);
            Assert.Contains("Property=\"HorizontalContentAlignment\" Value=\"Center\"", match.Groups["body"].Value, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Возврат_К_Настольной_Раскладке_Возвращает_Карточку_В_Центр()
    {
        var banner = new UpdateBanner();
        banner.IsTouch = true;

        banner.IsTouch = false;

        var card = Card(banner);

        Assert.DoesNotContain("bottom-sheet", card.Classes);
        Assert.Equal(
            (HorizontalAlignment.Center, VerticalAlignment.Center),
            (card.HorizontalAlignment, card.VerticalAlignment));
        Assert.Equal(22, banner.FindControl<TextBlock>("HeadlineText")!.FontSize);
    }

    /// <summary>Карточка приглашения.</summary>
    /// <param name="banner">Приглашение с разметкой.</param>
    /// <returns>Рамка карточки.</returns>
    private static Border Card(UpdateBanner banner) => banner.FindControl<Border>("BannerCard")!;

    /// <summary>Затемнение под карточкой.</summary>
    /// <param name="banner">Приглашение с разметкой.</param>
    /// <returns>Рамка затемнения.</returns>
    private static Border Scrim(UpdateBanner banner) => banner.FindControl<Border>("Scrim")!;

    /// <summary>Кнопка приглашения по имени в разметке.</summary>
    /// <param name="banner">Приглашение с разметкой.</param>
    /// <param name="name">Имя кнопки.</param>
    /// <returns>Кнопка разметки.</returns>
    private static Button ActionButton(UpdateBanner banner, string name) => banner.FindControl<Button>(name)!;

    /// <summary>Модель с найденным обновлением 0.2.15 поверх текущей 0.1.0.</summary>
    /// <param name="directory">Каталог загрузки.</param>
    /// <returns>Модель в состоянии «доступно обновление».</returns>
    private static async Task<UpdateViewModel> AvailableModelAsync(string directory)
    {
        var model = new UpdateViewModel(
            Service(new StubHandler(Manifest("0.2.15"), Payload), new StubInstaller(), directory));
        await model.CheckAsync();

        return model;
    }

    /// <summary>Собирает службу обновления на подставном HTTP.</summary>
    /// <param name="handler">Подставной обработчик.</param>
    /// <param name="installer">Подставной установщик.</param>
    /// <param name="directory">Каталог загрузки.</param>
    /// <returns>Служба обновления.</returns>
    private static UpdateService Service(HttpMessageHandler handler, IUpdateInstaller installer, string directory) =>
        new(
            new UpdateChecker(
                new HttpClient(handler),
                new Uri("https://github.com/Dzirt089/Go-Engine/releases/download/latest/update.json"),
                new AppVersion(0, 1, 0),
                localBuild: false),
            new UpdateDownloader(new HttpClient(handler)),
            installer,
            directory);

    /// <summary>Манифест обновления для проверок.</summary>
    /// <param name="version">Версия выпуска.</param>
    /// <returns>JSON манифеста.</returns>
    private static string Manifest(string version) => $$"""
        {
          "version": "{{version}}",
          "tag": "v{{version}}",
          "publishedAt": "2026-01-01T00:00:00Z",
          "assets": {
            "win-x64": {
              "name": "update.bin",
              "url": "https://github.com/Dzirt089/Go-Engine/releases/download/v0.2.15/update.bin",
              "size": {{Payload.Length}},
              "sha256": "{{Convert.ToHexString(SHA256.HashData(Payload))}}"
            }
          }
        }
        """;

    /// <summary>Временный каталог, который убирает за собой.</summary>
    private sealed class TempDirectory : IDisposable
    {
        /// <summary>Создаёт временный каталог.</summary>
        public TempDirectory() => FullPath = Directory.CreateTempSubdirectory("goengine-update-banner").FullName;

        /// <summary>Путь к каталогу.</summary>
        public string FullPath { get; }

        /// <inheritdoc />
        public void Dispose() => Directory.Delete(FullPath, recursive: true);
    }

    /// <summary>Подставной обработчик HTTP: манифест и файл обновления без сети.</summary>
    /// <param name="manifest">Манифест обновления.</param>
    /// <param name="payload">Тело файла обновления.</param>
    private sealed class StubHandler(string manifest, byte[] payload) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = request.RequestUri!.AbsolutePath.EndsWith("update.json", StringComparison.Ordinal)
                    ? new StringContent(manifest)
                    : new ByteArrayContent(payload)
            });
    }

    /// <summary>Подставной обработчик HTTP с задержкой файла: проверяет отмену скачивания крестиком.</summary>
    /// <param name="manifest">Манифест обновления.</param>
    /// <param name="payload">Тело файла обновления.</param>
    private sealed class GatedHandler(string manifest, byte[] payload) : HttpMessageHandler
    {
        /// <summary>Сигнал, что загрузка файла началась.</summary>
        public TaskCompletionSource DownloadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("update.json", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(manifest)
                };
            }

            DownloadStarted.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(payload)
            };
        }
    }

    /// <summary>Подставной установщик: установка всегда успешна.</summary>
    private sealed class StubInstaller : IUpdateInstaller
    {
        /// <inheritdoc />
        public string PlatformKey => "win-x64";

        /// <inheritdoc />
        public Result<string> Install(string filePath) => Result<string>.Ok("Обновление установлено.");

        /// <inheritdoc />
        public Result<string> OpenDownloadPage(Uri url) => Result<string>.Ok("Страница загрузки открыта.");
    }

    /// <summary>Подставной установщик с задержкой: проверяет вид карточки на этапе установки.</summary>
    private sealed class GatedInstaller : IUpdateInstaller
    {
        /// <summary>Сигнал, что установка началась.</summary>
        public ManualResetEventSlim Started { get; } = new(false);

        /// <summary>Сигнал, что установку можно завершить.</summary>
        public ManualResetEventSlim Release { get; } = new(false);

        /// <inheritdoc />
        public string PlatformKey => "win-x64";

        /// <inheritdoc />
        public Result<string> Install(string filePath)
        {
            Started.Set();
            Release.Wait();

            return Result<string>.Ok("Обновление установлено.");
        }

        /// <inheritdoc />
        public Result<string> OpenDownloadPage(Uri url) => Result<string>.Ok("Страница загрузки открыта.");
    }
}

using System.IO;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Threading;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.Services.Reporting;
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
// Кнопка шаринга и лог — статические на процесс: та же коллекция, что у тестов логирования,
// чтобы соседние проверки не мешали друг другу.
[Collection("Логирование")]
public sealed class AboutViewTests
{
    /// <summary>Поля карточки: заголовок, сведения, сбой, логи, отчёт и обновление.</summary>
    private static readonly string[] Controls =
    [
        "AboutCard", "AboutTitle", "AboutSubtitle", "ModelsText", "LogsText",
        "CrashChip", "CrashText", "OpenLogsButton", "CheckUpdatesButton",
        "SendReportButton", "CopyReportButton", "ShareLogButton", "ReportStatusText", "CloseButton"
    ];

    [Fact]
    public void Экран_Содержит_Заголовок_Модели_Логи_И_Обновление()
    {
        var view = new AboutView();

        Assert.All(
            Controls,
            name => Assert.True(view.FindControl<Control>(name) is not null, name));
    }

    [Fact]
    public void Заголовок_Показан_Игроку()
    {
        var view = new AboutView();

        Assert.StartsWith($"{AppIdentity.Name} ", view.FindControl<TextBlock>("AboutTitle")!.Text ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Заголовок_Совпадает_С_Источником_Версии()
    {
        // Регрессия QA 2026-10-17: «О программе» показывало 0.2.1 вместо 0.2.100. Заголовок на экране
        // обязан собираться из того же источника, что и версия приложения (сборка головы),
        // а не из своего числа, которое можно обрезать.
        var view = new AboutView();

        Assert.Equal(
            $"{AppIdentity.Name} {AppVersion.Display}",
            view.FindControl<TextBlock>("AboutTitle")!.Text ?? string.Empty);
    }

    [Fact]
    public void Подзаголовок_По_Макету()
    {
        var view = new AboutView();

        Assert.Equal("Игра го · офлайн", view.FindControl<TextBlock>("AboutSubtitle")!.Text);
    }

    [Fact]
    public void Карточка_Оформлена_Как_Модальная()
    {
        var view = new AboutView();
        var card = view.FindControl<Border>("AboutCard");

        Assert.NotNull(card);
        Assert.Contains("app-modal-card", card!.Classes);
        Assert.Equal(460, card.MaxWidth);
    }

    [Fact]
    public void Старая_Строка_Версии_Убрана_Из_Разметки()
    {
        // По макету about версия переехала в заголовок карточки «Го: настольная игра …», отдельной строки нет.
        var view = new AboutView();

        Assert.Null(view.FindControl<TextBlock>("VersionText"));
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
            ToolTip.GetTip(view.FindControl<TextBlock>("AboutTitle")!));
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
    public void Экран_Позволяет_Скопировать_Сведения_О_Проблеме()
    {
        // G1#10, задача 3: на карточке три кнопки отчёта, и копирование берёт полный текст
        // из построителя, включая сведения о сбое и хвост лога.
        var view = new AboutView();
        var copy = view.FindControl<Button>("CopyReportButton");

        Assert.NotNull(copy);
        Assert.Equal("Скопировать сведения о проблеме", copy!.Content);
    }

    [Fact]
    public void Кнопки_Отчёта_Всегда_Видны_И_Оформлены_Кнопками()
    {
        // Требование владельца: все три кнопки рабочие, видимые и похожи на кнопки,
        // без скрытия через IsVisible и без «призрачного» стиля.
        ProblemReportChannel.Register(null, null);

        var view = new AboutView();
        var send = view.FindControl<Button>("SendReportButton");
        var copy = view.FindControl<Button>("CopyReportButton");
        var share = view.FindControl<Button>("ShareLogButton");

        Assert.NotNull(send);
        Assert.Equal("Отправить отчёт на почту", send!.Content);
        Assert.True(send.IsVisible);
        Assert.Contains(send.Classes, name => name is "app-primary" or "app-action");

        Assert.NotNull(copy);
        Assert.Equal("Скопировать сведения о проблеме", copy!.Content);
        Assert.True(copy.IsVisible);
        Assert.Contains("app-action", copy.Classes);

        Assert.NotNull(share);
        Assert.Equal("Поделиться логом", share!.Content);
        Assert.True(share.IsVisible);
        Assert.Contains("app-action", share.Classes);
        Assert.DoesNotContain("app-ghost", share.Classes);
    }

    [Fact]
    public void Статус_Отчёта_Изначально_Скрыт_И_Переносится()
    {
        var view = new AboutView();
        var status = view.FindControl<TextBlock>("ReportStatusText");

        Assert.NotNull(status);
        Assert.False(status!.IsVisible);
        Assert.True(string.IsNullOrEmpty(status.Text));
        Assert.Equal(Avalonia.Media.TextWrapping.Wrap, status.TextWrapping);
    }

    [Fact]
    public void Кнопки_Открыть_Issues_Больше_Нет()
    {
        // По макету about отдельной ссылки на Issues нет: остаются копирование сведений и логи.
        var view = new AboutView();

        Assert.Null(view.FindControl<Button>("OpenIssuesButton"));
    }

    [Fact]
    public void Сбой_Прошлого_Запуска_Показан_Чипом()
    {
        // По спеке сбой — чип-предупреждение, а не отдельный красный блок.
        var view = new AboutView();
        var chip = view.FindControl<Border>("CrashChip");
        var text = view.FindControl<TextBlock>("CrashText");

        Assert.NotNull(chip);
        Assert.Contains("app-chip", chip!.Classes);
        Assert.NotNull(text);
        Assert.Same(text, chip.Child);
        Assert.False(chip.IsVisible);
    }

    [Fact]
    public void Чип_Сбоя_Остаётся_Пилюлей_По_Макету()
    {
        // Ruling 6: чип — пилюля с радиусом 999; локальный стиль не должен превращать его
        // в полноширинный баннер с радиусом 14.
        var markup = File.ReadAllText(
            Path.Combine(
                Path.GetDirectoryName(typeof(AboutViewTests).Assembly.Location)!,
                "Views",
                "AboutView.axaml"));
        var match = Regex.Match(
            markup,
            "<Style\\s+Selector=\"Border\\.about-crash-chip\"\\s*>(?<body>.*?)</Style>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.True(match.Success, "в разметке нет стиля Border.about-crash-chip");
        var body = match.Groups["body"].Value;
        Assert.Contains("{DynamicResource AppRadiusPill}", body, StringComparison.Ordinal);
        Assert.DoesNotContain("AppRadiusMedium", body, StringComparison.Ordinal);
        Assert.Contains("HorizontalAlignment\" Value=\"Left\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public void Кнопка_Закрыть_Призрачная_И_Иконочная()
    {
        var view = new AboutView();
        var close = view.FindControl<Button>("CloseButton");
        var iconClose = view.FindControl<Button>("AboutCloseIconButton");

        Assert.NotNull(close);
        Assert.Equal("Закрыть", close!.Content);
        Assert.Contains("app-ghost", close.Classes);
        Assert.NotNull(iconClose);
        Assert.Contains("app-icon-btn", iconClose!.Classes);
    }

    [Fact]
    public async Task Копирование_Сведений_Кладёт_Полный_Отчёт_В_Буфер_Обмена()
    {
        using var workspace = new ReportWorkspace();
        var view = new AboutView { ReportBuilder = workspace.Builder() };
        var copied = string.Empty;
        view.ClipboardWriter = text =>
        {
            copied = text;
            return Task.CompletedTask;
        };

        await CompleteReportActionAsync(view, view.CopyReportAsync);

        Assert.Contains($"{AppIdentity.Name} {AppVersion.Display}", copied, StringComparison.Ordinal);
        Assert.Contains("ОС: ", copied, StringComparison.Ordinal);
        Assert.Contains("строка лога", copied, StringComparison.Ordinal);
        var status = view.FindControl<TextBlock>("ReportStatusText")!;
        Assert.True(status.IsVisible);
        Assert.Equal(ProblemReportTexts.CopyStatus, status.Text);
    }

    [Fact]
    public async Task Копирование_При_Отказе_Буфера_Показывает_Статус()
    {
        using var workspace = new ReportWorkspace();
        var view = new AboutView { ReportBuilder = workspace.Builder() };
        view.ClipboardWriter = _ => throw new InvalidOperationException("буфер недоступен");

        await CompleteReportActionAsync(view, view.CopyReportAsync);

        var status = view.FindControl<TextBlock>("ReportStatusText")!;
        Assert.True(status.IsVisible);
        Assert.Equal(ProblemReportTexts.CopyFailedStatus, status.Text);
    }

    [Fact]
    public async Task Отправка_Отчёта_Вызывает_Канал_И_Показывает_Статус()
    {
        using var workspace = new ReportWorkspace();
        ProblemReport? sent = null;
        var copied = string.Empty;

        try
        {
            ProblemReportChannel.Register(
                report =>
                {
                    sent = report;
                    return Result<string>.Ok(ProblemReportTexts.SendOpened(report));
                },
                null);

            var view = new AboutView { ReportBuilder = workspace.Builder() };
            view.ClipboardWriter = text =>
            {
                copied = text;
                return Task.CompletedTask;
            };

            await CompleteReportActionAsync(view, view.SendReportAsync);

            Assert.NotNull(sent);
            Assert.Equal(ProblemReportTexts.Recipient, sent!.Recipient);
            Assert.Equal(sent.Body, copied);
            var status = view.FindControl<TextBlock>("ReportStatusText")!;
            Assert.True(status.IsVisible);
            Assert.Equal(ProblemReportTexts.SendOpened(sent), status.Text);
            Assert.Contains(ProblemReportTexts.Recipient, status.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.Contains(sent.ArchivePath, status.Text ?? string.Empty, StringComparison.Ordinal);
        }
        finally
        {
            ProblemReportChannel.Register(null, null);
        }
    }

    [Fact]
    public async Task Отправка_Отчёта_При_Отказе_Канала_Оставляет_Сведения_В_Буфере()
    {
        using var workspace = new ReportWorkspace();
        var copied = string.Empty;

        try
        {
            ProblemReportChannel.Register(null, null);

            var view = new AboutView { ReportBuilder = workspace.Builder() };
            view.ClipboardWriter = text =>
            {
                copied = text;
                return Task.CompletedTask;
            };

            await CompleteReportActionAsync(view, view.SendReportAsync);

            var status = view.FindControl<TextBlock>("ReportStatusText")!;
            var archive = workspace.ExpectedArchivePath;
            Assert.True(status.IsVisible);
            Assert.Contains("Почтовое приложение недоступно", status.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.Contains(ProblemReportTexts.Recipient, status.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.Contains(archive, status.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.Contains("ОС: ", copied, StringComparison.Ordinal);
        }
        finally
        {
            ProblemReportChannel.Register(null, null);
        }
    }

    [Fact]
    public async Task Поделиться_Логом_Вызывает_Канал_И_Показывает_Статус()
    {
        using var workspace = new ReportWorkspace();
        string? sharedPath = null;

        try
        {
            ProblemReportChannel.Register(
                null,
                (logPath, _) =>
                {
                    sharedPath = logPath;
                    return Result<string>.Ok(ProblemReportTexts.ShareLogOpened(logPath));
                });

            var view = new AboutView { ReportBuilder = workspace.Builder() };

            await CompleteReportActionAsync(view, view.ShareLogAsync);

            Assert.Equal(workspace.LogFile, sharedPath);
            var status = view.FindControl<TextBlock>("ReportStatusText")!;
            Assert.True(status.IsVisible);
            Assert.Equal(ProblemReportTexts.ShareLogOpened(workspace.LogFile), status.Text);
        }
        finally
        {
            ProblemReportChannel.Register(null, null);
        }
    }

    [Fact]
    public async Task Поделиться_Логом_При_Отказе_Канала_Копирует_Хвост_Лога_В_Буфер()
    {
        using var workspace = new ReportWorkspace("первая строка\nпоследняя строка");
        var copied = string.Empty;

        try
        {
            ProblemReportChannel.Register(
                null,
                (_, _) => Result<string>.Fail(ProblemReportTexts.MailUnavailable));

            var view = new AboutView { ReportBuilder = workspace.Builder() };
            view.ClipboardWriter = text =>
            {
                copied = text;
                return Task.CompletedTask;
            };

            await CompleteReportActionAsync(view, view.ShareLogAsync);

            Assert.Contains("последняя строка", copied, StringComparison.Ordinal);
            var status = view.FindControl<TextBlock>("ReportStatusText")!;
            Assert.True(status.IsVisible);
            Assert.Contains("Почтовое приложение недоступно", status.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.Contains("Хвост лога скопирован", status.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.Contains(workspace.LogFile, status.Text ?? string.Empty, StringComparison.Ordinal);
        }
        finally
        {
            ProblemReportChannel.Register(null, null);
        }
    }

    [Fact]
    public async Task Поделиться_Логом_Без_Файла_Лога_Показывает_Статус()
    {
        using var workspace = new ReportWorkspace();
        File.Delete(workspace.LogFile);

        var view = new AboutView { ReportBuilder = workspace.Builder() };
        await CompleteReportActionAsync(view, view.ShareLogAsync);

        var status = view.FindControl<TextBlock>("ReportStatusText")!;
        Assert.True(status.IsVisible);
        Assert.Equal(ProblemReportTexts.LogNotFound, status.Text);
    }

    [Fact]
    public void Кнопки_Обновления_Есть()
    {
        var view = new AboutView();

        Assert.Equal("Проверить обновления", view.FindControl<Button>("CheckUpdatesButton")!.Content);
        Assert.Equal("Обновить сейчас", view.FindControl<Button>("InstallUpdateButton")!.Content);
        Assert.Equal("Отмена", view.FindControl<Button>("CancelUpdateButton")!.Content);
    }

    [Fact]
    public void Проверка_Обновлений_Основная_А_Полоса_Тонкая()
    {
        var view = new AboutView();
        var check = view.FindControl<Button>("CheckUpdatesButton")!;
        var bar = view.FindControl<ProgressBar>("UpdateProgressBar")!;

        Assert.Contains("app-primary", check.Classes);
        Assert.Equal(5, bar.Height);
    }

    [Fact]
    public void Карточка_На_Телефоне_Шторка_Снизу()
    {
        var view = new AboutView();
        var card = view.FindControl<Border>("AboutCard")!;

        view.ApplyLayout(390, 844);
        Assert.Contains("bottom-sheet", card.Classes);
        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, card.HorizontalAlignment);
        Assert.Equal(Avalonia.Layout.VerticalAlignment.Bottom, card.VerticalAlignment);
        view.ApplyLayout(1280, 800);
        Assert.DoesNotContain("bottom-sheet", card.Classes);
        Assert.Equal(Avalonia.Layout.VerticalAlignment.Center, card.VerticalAlignment);
    }

    [Fact]
    public void Оверлей_Оболочки_Показывает_Карточку_И_Закрывается_Кнопкой()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu20, StoneColor.Black, Komi.For9x9);
        var shell = ShellViewModel.Create(settings, new Random(TestViewModel.Seed), updates: new UpdateViewModel(null));
        var view = new ShellView(shell);
        var overlay = view.FindControl<Border>("AboutOverlay");
        var about = view.FindControl<AboutView>("AboutArea");

        Assert.NotNull(overlay);
        Assert.Contains("app-overlay", overlay!.Classes);

        // Модалка макета about — inset:0: корень оболочки — одна ячейка, поэтому оверлей
        // растягивается на всю оболочку и объявлен после содержимого и приглашения обновления.
        var root = Assert.IsType<Grid>(overlay.Parent);
        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, overlay.HorizontalAlignment);
        Assert.Equal(Avalonia.Layout.VerticalAlignment.Stretch, overlay.VerticalAlignment);
        Assert.True(
            root.Children.IndexOf(overlay) > root.Children.IndexOf(view.FindControl<Grid>("Root")!.Children
                .OfType<Grid>()
                .First()),
            "AboutOverlay должен лежать поверх содержимого оболочки");
        Assert.True(
            root.Children.IndexOf(overlay) > root.Children.IndexOf(view.FindControl<Panel>("UpdateHost")!),
            "AboutOverlay должен лежать поверх приглашения обновления");
        Assert.NotNull(about);
        Assert.Contains("app-modal-card", about!.FindControl<Border>("AboutCard")!.Classes);

        view.ShowAbout();
        var close = about.FindControl<Button>("CloseButton")!;
        close.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.False(view.IsAboutShown);
    }

    [Fact]
    public void Кнопок_Начать_Партию_И_Сохранить_Здесь_Нет()
    {
        // Экран ничего не настраивает и не начинает: это сведения, а не настройка партии.
        var view = new AboutView();

        Assert.Null(view.FindControl<Button>("SaveButton"));
        Assert.Null(view.FindControl<Button>("CancelButton"));
    }

    [Fact]
    public void Заголовок_В_Шапке_Ограничен_Колонкой_И_Не_Уходит_Под_Крестик()
    {
        // Находка UI/UX 2026-12-26: горизонтальный StackPanel измерял заголовок без ограничения
        // по ширине, и длинное имя с версией уходило под круглую кнопку «×».
        var markup = ReadMarkup("AboutView.axaml");
        var header = Regex.Match(
            markup,
            "<Grid\\s+x:Name=\"AboutHeader\"[^>]*>(?<body>.*?)</Grid>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.True(header.Success, "в AboutView.axaml нет шапки AboutHeader");
        Assert.Contains("ColumnDefinitions=\"Auto,*,Auto\"", header.Value, StringComparison.Ordinal);
        Assert.Contains("ColumnSpacing=\"12\"", header.Value, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"AboutTitle\"", header.Groups["body"].Value, StringComparison.Ordinal);
        Assert.DoesNotContain("Orientation=\"Horizontal\"", header.Groups["body"].Value, StringComparison.Ordinal);
    }

    /// <summary>Ждёт фоновую сборку отчёта и публикацию статуса в UI-потоке.</summary>
    /// <param name="view">Экран «О программе».</param>
    /// <param name="action">Действие вида.</param>
    /// <returns>Задача ожидания.</returns>
    /// <remarks>
    /// Сборка отчёта уходит в <c>Task.Run</c>, а буфер и статус публикуются через
    /// <c>Dispatcher.UIThread.Post</c>; у отказа общего доступа к логу хвост читается
    /// отдельным фоновым шагом. Проверка без окна ждёт задачу и прокручивает очередь
    /// диспетчера, пока статус не появится, — с конечным сроком, как в headless-тестах.
    /// </remarks>
    private static async Task CompleteReportActionAsync(AboutView view, Func<Task> action)
    {
        await action();

        for (var attempt = 0; attempt < 400; attempt++)
        {
            Dispatcher.UIThread.RunJobs();

            if (view.FindControl<TextBlock>("ReportStatusText") is { IsVisible: true, Text.Length: > 0 })
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail("статус отчёта о проблеме не появился за отведённое время");
    }

    /// <summary>Читает разметку экрана из каталога тестовой сборки.</summary>
    /// <param name="name">Имя файла в Views.</param>
    /// <returns>Текст XAML.</returns>
    private static string ReadMarkup(string name)
    {
        var directory = Path.GetDirectoryName(typeof(AboutViewTests).Assembly.Location)!;

        return File.ReadAllText(Path.Combine(directory, "Views", name));
    }

    /// <summary>Временный каталог с логом и сборщиком отчёта на поддельных часах.</summary>
    private sealed class ReportWorkspace : IDisposable
    {
        /// <summary>Момент сборки для имени архива.</summary>
        private static readonly DateTimeOffset Moment = new(2026, 12, 27, 10, 11, 12, TimeSpan.Zero);

        /// <summary>Создаёт каталог и файл текущего лога.</summary>
        /// <param name="logText">Содержимое лога.</param>
        public ReportWorkspace(string logText = "строка лога")
        {
            Directory = Path.Combine(Path.GetTempPath(), "goengine-report-tests", Guid.NewGuid().ToString("N"));
            _ = System.IO.Directory.CreateDirectory(Directory);
            LogFile = Path.Combine(Directory, FileLogWriter.FilePrefix + "20261227" + FileLogWriter.FileExtension);
            File.WriteAllText(LogFile, logText);
        }

        /// <summary>Каталог логов теста.</summary>
        public string Directory { get; }

        /// <summary>Файл текущего лога теста.</summary>
        public string LogFile { get; }

        /// <summary>Ожидаемое имя архива по поддельным часам.</summary>
        public string ExpectedArchivePath =>
            Path.Combine(Directory, ProblemReportTexts.ArchivePrefix + "20261227-101112.zip");

        /// <summary>Сборщик отчёта с явным контекстом теста.</summary>
        /// <returns>Построитель отчёта.</returns>
        public ProblemReportBuilder Builder() => new(
            new TestClock(Moment),
            new ProblemReportContext
            {
                LogDirectory = Directory,
                CurrentLogFile = LogFile,
                Settings = AppSettings.Default,
                Theme = "светлая"
            });

        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                if (System.IO.Directory.Exists(Directory))
                {
                    System.IO.Directory.Delete(Directory, recursive: true);
                }
            }
            catch (IOException)
            {
                // Временный каталог мог остаться занятым: уборка теста не влияет на результат.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}

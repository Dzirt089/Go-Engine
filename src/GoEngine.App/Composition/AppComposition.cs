using System.Collections;
using GoEngine.AI;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.Services.Updates;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Problems;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Composition;

/// <summary>Композиционный корень приложения: единственное место, где собираются зависимости.</summary>
/// <remarks>
/// <para>
/// Модели представления и виды получают зависимости конструктором и не знают про контейнер
/// (<c>backend.md</c>, п. 6): провайдер строит только этот класс, а виды регистрируются здесь
/// фабриками с явными зависимостями. <see cref="Resolve{T}"/> нужен точке входа головы
/// (окно и оболочка), а не конструкторам видов.
/// </para>
/// <para>
/// Платформенные значения (<c>App.Evaluator</c>, <c>App.ModelSizes</c>, <c>App.Sound</c>,
/// <c>App.UpdateInstaller</c>) читаются фабриками в момент разрешения: головы задают их после
/// старта, и снимок на этапе сборки провайдера оставил бы Android без модели и звука.
/// </para>
/// </remarks>
public static class AppComposition
{
    /// <summary>Защита от одновременной сборки провайдера: он один на процесс.</summary>
    private static readonly object Gate = new();

    /// <summary>Событие для проверки синхронизации: вызывается в начале <see cref="Dispose"/> до ожидания замка.</summary>
    internal static event Action? DisposeWaiting;

    /// <summary>Регистрации: создаются при первом обращении и дополняются головами.</summary>
    private static IServiceCollection? _services;

    /// <summary>Построенный провайдер; <c>null</c> — ещё не собран или уже освобождён.</summary>
    private static ServiceProvider? _provider;

    /// <summary>Регистрации композиционного корня: сюда голова добавляет платформенные зависимости.</summary>
    /// <remarks>
    /// Свойство внутреннее и после <see cref="Build"/> отдаёт только чтение: менять состав
    /// контейнера в обход <see cref="Configure"/> нельзя (G3#11).
    /// </remarks>
    internal static IServiceCollection Services
    {
        get
        {
            lock (Gate)
            {
                var services = ServicesCore();
                return _provider is null ? services : new ReadOnlyServiceCollection(services);
            }
        }
    }

    /// <summary>Добавляет платформенные регистрации головы.</summary>
    /// <param name="configure">Действие над коллекцией сервисов.</param>
    /// <exception cref="ArgumentNullException">Действие не задано.</exception>
    /// <exception cref="InvalidOperationException">Провайдер уже построен: регистрации после сборки не действуют.</exception>
    /// <remarks>
    /// Голова зовёт метод до запуска Avalonia: Desktop — в <c>Program.Main</c>, Android — при
    /// создании активности. Регистрации фонового пути применяются к уже готовой коллекции,
    /// поэтому сборка провайдера откладывается до <see cref="Build"/>.
    /// </remarks>
    public static void Configure(Action<IServiceCollection> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        lock (Gate)
        {
            if (_provider is not null)
            {
                throw new InvalidOperationException(
                    "Провайдер уже построен: платформенные регистрации добавляются до Build().");
            }

            configure(ServicesCore());
        }
    }

    /// <summary>Строит провайдер один раз; повторный вызов ничего не делает.</summary>
    /// <remarks>
    /// В Debug включаются <c>ValidateOnBuild</c> и <c>ValidateScopes</c>: пропущенная регистрация
    /// видна сразу в тестах, а не на живом запуске. Головы задают часть зависимостей через
    /// статические свойства <c>App</c>, поэтому фабрики читают их в момент разрешения.
    /// </remarks>
    public static void Build()
    {
        lock (Gate)
        {
            BuildCore();
        }
    }

    /// <summary>Возвращает зависимость из провайдера, при необходимости строя его.</summary>
    /// <typeparam name="T">Тип зависимости.</typeparam>
    /// <returns>Экземпляр из контейнера.</returns>
    /// <remarks>
    /// Путь конструкторов видов по умолчанию (разметка, дизайнер) и тестов. Если голова ещё
    /// не звала <see cref="Configure"/>, применяются регистрации по умолчанию, читающие текущие
    /// значения <c>App.*</c>: этого достаточно тестам без окна и дизайнеру.
    /// </remarks>
    public static T Resolve<T>()
        where T : notnull
    {
        lock (Gate)
        {
            BuildCore();

            // Разрешение под тем же замком, что и Dispose: иначе выход из приложения
            // успевал освободить провайдер между выборкой и GetRequiredService (G3#11).
            // Монитор реентрантен: фабрике, снова зовущей Resolve на этом же потоке,
            // повторный вход разрешён.
            return _provider!.GetRequiredService<T>();
        }
    }

    /// <summary>Освобождает провайдер при выходе из приложения.</summary>
    /// <remarks>
    /// Коллекция регистраций остаётся: повторная сборка (например, после пересоздания
    /// Android-активности) восстановит те же зависимости. Освобождать синглтоны нужно до
    /// завершения процесса, иначе открытые файлы лога и сети останутся за процессом.
    /// </remarks>
    public static void Dispose()
    {
        DisposeWaiting?.Invoke();

        lock (Gate)
        {
            _provider?.Dispose();
            _provider = null;
        }
    }

    /// <summary>Создаёт коллекцию регистраций по умолчанию.</summary>
    /// <returns>Коллекция сервисов приложения.</returns>
    private static IServiceCollection ServicesCore() => _services ??= CreateDefaultServices();

    /// <summary>Строит провайдер; вызывается под <see cref="Gate"/>.</summary>
    private static void BuildCore()
    {
        if (_provider is not null)
        {
            return;
        }

        var options = new ServiceProviderOptions();
#if DEBUG
        options.ValidateOnBuild = true;
        options.ValidateScopes = true;
#endif
        _provider = ServicesCore().BuildServiceProvider(options);
    }

    /// <summary>Регистрации по умолчанию: всё, что не зависит от платформы.</summary>
    /// <returns>Коллекция сервисов.</returns>
    /// <remarks>
    /// Настройки, тема и прогресс читаются с диска в момент разрешения: головы успевают
    /// подготовить каталоги данных, а тесты и дизайнер получают значения по умолчанию.
    /// </remarks>
    private static IServiceCollection CreateDefaultServices()
    {
        var services = new ServiceCollection();

        services.AddSingleton<DataRecoveryNotice>();
        services.AddSingleton(sp =>
        {
            var recovery = sp.GetRequiredService<DataRecoveryNotice>();
            return SettingsStore.Load(recovery: recovery);
        });
        services.AddSingleton(sp =>
        {
            var recovery = sp.GetRequiredService<DataRecoveryNotice>();
            return ThemeStore.Load(recovery: recovery);
        });
        services.AddSingleton(sp =>
        {
            var recovery = sp.GetRequiredService<DataRecoveryNotice>();
            return ProgressStore.Load(recovery: recovery);
        });

        // История партий — один журнал на приложение: в него пишет модель партии при завершении
        // игры, из него читает статистика при каждом открытии экрана.
        services.AddSingleton(_ => new GameHistoryStore());

        // Снимок незавершённой партии — один файл на приложение: оболочка читает его при старте
        // партии из настройки, модель партии пишет при подтверждённом выходе и очищает при
        // завершении или начале новой.
        services.AddSingleton(_ => new ActiveGameStore());

        services.AddSingleton<ILoggerFactory, AppLogLoggerFactory>();
        services.AddSingleton(typeof(ILogger<>), typeof(AppLogLogger<>));

        // Генератор случайности — явный экземпляр композиционного корня, а не Random.Shared:
        // скрытый глобальный источник должен быть виден в композиции и подменяться в тестах
        // (backend.md, п. 7). Экземпляр один на процесс и передаётся моделям через DI.
        services.AddSingleton(new Random());

        // Платформенные значения читаются здесь и сейчас: голова могла задать их после
        // Configure, но до первого разрешения модели (подготовка сети идёт в фоне).
        // Оценщик платформо-зависим: OnnxEvaluator создаёт голова (Desktop/Android) и кладёт
        // в App.Evaluator; без модели значение null — разбор честно говорит «оценка недоступна»,
        // а не падает (T-086 C2).
        services.AddSingleton<IPositionEvaluator>(_ => App.Evaluator!);
        services.AddSingleton<IReadOnlySet<int>>(_ => App.ModelSizes);
        services.AddSingleton<ISoundPlayer>(_ => App.Sound);
        services.AddSingleton<IUpdateInstaller>(_ => App.UpdateInstaller!);

        // Служба обновления может отсутствовать: голова не задала установщик или каталог.
        // Поэтому она регистрируется фабрикой, а потребитель берёт её через GetService —
        // отсутствие службы это состояние «проверка недоступна», а не сбой сборки.
        services.AddSingleton<UpdateService>(_ => App.CreateUpdateService()!);
        services.AddSingleton(sp => new UpdateViewModel(sp.GetService<UpdateService>()));

        services.AddSingleton<MainViewModel>();
        services.AddSingleton<ProblemViewModel>();
        services.AddSingleton(sp => new LessonViewModel(
            LessonLibrary.All,
            sp.GetRequiredService<StudyProgress>()));
        services.AddSingleton(sp => new ReviewViewModel(
            ReviewLibrary.All,
            sp.GetRequiredService<StudyProgress>(),
            sp.GetService<IPositionEvaluator>()));
        services.AddSingleton<ShellViewModel>();
        services.AddTransient(sp => new StatsViewModel(
            sp.GetRequiredService<GameHistoryStore>(),
            sp.GetRequiredService<StudyProgress>()));

        services.AddTransient(_ => new GlossaryViewModel());
        services.AddTransient(sp => new ShellView(
            sp.GetRequiredService<ShellViewModel>(),
            sp.GetRequiredService<StatsViewModel>()));
        services.AddTransient(sp => new MainWindow(sp.GetRequiredService<ShellViewModel>()));
        services.AddTransient(sp => new AboutWindow(sp.GetRequiredService<UpdateViewModel>()));
        services.AddTransient(sp => new SettingsWindow(sp.GetRequiredService<AppSettings>()));
        services.AddTransient(sp => new BoardView(
            sp.GetRequiredService<AppSettings>(),
            sp.GetRequiredService<MainViewModel>()));
        services.AddTransient(sp => new NetworkLobbyViewModel(
            sp.GetRequiredService<MainViewModel>(),
            sp.GetRequiredService<Random>()));
        services.AddTransient(sp => new NetworkLobbyView(sp.GetRequiredService<NetworkLobbyViewModel>()));

        return services;
    }

    /// <summary>Представление коллекции регистраций только для чтения после сборки.</summary>
    private sealed class ReadOnlyServiceCollection : IServiceCollection
    {
        private readonly IServiceCollection _inner;

        internal ReadOnlyServiceCollection(IServiceCollection inner) => _inner = inner;

        int ICollection<ServiceDescriptor>.Count => _inner.Count;

        bool ICollection<ServiceDescriptor>.IsReadOnly => true;

        ServiceDescriptor IList<ServiceDescriptor>.this[int index]
        {
            get => _inner[index];
            set => throw new NotSupportedException("Регистрации после Build() не изменяются.");
        }

        void ICollection<ServiceDescriptor>.Add(ServiceDescriptor item) =>
            throw new NotSupportedException("Регистрации после Build() не изменяются.");

        void ICollection<ServiceDescriptor>.Clear() =>
            throw new NotSupportedException("Регистрации после Build() не изменяются.");

        bool ICollection<ServiceDescriptor>.Contains(ServiceDescriptor item) => _inner.Contains(item);

        void ICollection<ServiceDescriptor>.CopyTo(ServiceDescriptor[] array, int arrayIndex) =>
            _inner.CopyTo(array, arrayIndex);

        bool ICollection<ServiceDescriptor>.Remove(ServiceDescriptor item) =>
            throw new NotSupportedException("Регистрации после Build() не изменяются.");

        int IList<ServiceDescriptor>.IndexOf(ServiceDescriptor item) =>
            ((IList<ServiceDescriptor>)_inner).IndexOf(item);

        void IList<ServiceDescriptor>.Insert(int index, ServiceDescriptor item) =>
            throw new NotSupportedException("Регистрации после Build() не изменяются.");

        void IList<ServiceDescriptor>.RemoveAt(int index) =>
            throw new NotSupportedException("Регистрации после Build() не изменяются.");

        IEnumerator<ServiceDescriptor> IEnumerable<ServiceDescriptor>.GetEnumerator() => _inner.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => _inner.GetEnumerator();
    }

    /// <summary>Фабрика логгеров поверх существующего <see cref="AppLog"/>.</summary>
    /// <remarks>
    /// <see cref="AppLog"/> сам владеет файловым провайдером и временем; здесь только адаптер
    /// <see cref="ILoggerFactory"/>, чтобы модели могли получать <see cref="ILogger{T}"/>
    /// конструктором, не теряя уже настроенный файл.
    /// </remarks>
    private sealed class AppLogLoggerFactory : ILoggerFactory
    {
        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => AppLog.For(categoryName);

        /// <inheritdoc />
        /// <remarks>Провайдеры уже подключены внутри <see cref="AppLog"/>: второй набор не нужен.</remarks>
        public void AddProvider(ILoggerProvider provider)
        {
            _ = provider;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            // Временем жизни файлового писателя владеет AppLog: Shutdown вызывает точка входа.
        }
    }

    /// <summary>Логгер типа поверх <see cref="AppLog"/>.</summary>
    /// <typeparam name="T">Тип, имя которого становится категорией.</typeparam>
    private sealed class AppLogLogger<T> : ILogger<T>
    {
        /// <summary>Общий логгер категории типа.</summary>
        private readonly ILogger _logger = AppLog.For<T>();

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => _logger.BeginScope(state);

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => _logger.IsEnabled(logLevel);

        /// <inheritdoc />
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            _logger.Log(logLevel, eventId, state, exception, formatter);
    }
}

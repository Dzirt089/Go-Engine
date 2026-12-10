using System.Reflection;
using Avalonia.Headless;
using Avalonia.Skia;
using Avalonia.Threading;
using GoEngine.App.Tests;

namespace GoEngine.App.Headless.Tests;

/// <summary>Одна проверка вида без окна: сессия headless-платформы на тест и уборка за ней.</summary>
/// <remarks>
/// <para>
/// Сессия поднимается и опускается вокруг тела проверки — так же, как это делает
/// <c>AvaloniaFact</c> в <c>Avalonia.Headless.XUnit</c>. Своя сессия нужна потому, что атрибут
/// <c>[assembly: AvaloniaTestApplication]</c> переключает на headless-платформу всю сборку:
/// она подменяет диспетчер интерфейса процессу целиком, и проверки вида без окна, которые
/// до неё работали на потоке xUnit, начинают падать с «Call from invalid thread». Здесь же
/// платформа живёт только внутри проверки.
/// </para>
/// <para>
/// После сессии состояние платформы возвращается в то, в котором сборка была до неё:
/// <c>Dispatcher.ResetForUnitTests</c> снимает привязку диспетчера к остановленному потоку,
/// а <c>SkiaPlatform.Initialize</c> возвращает рендер и шрифты, которые тестовая сборка
/// поставила один раз в <see cref="ShellStartTests.InitializeSkia"/>. Без второго шага
/// следующие проверки вида падают на «The given key 'fonts:SystemFonts' was not present».
/// Оба вызова — то же, что делает сама платформа при изоляции тестов, поэтому вынесены
/// в одно место: сброс диспетчера в Avalonia внутренний и вызывается отражением.
/// </para>
/// </remarks>
internal sealed class HeadlessSession : IDisposable
{
    private readonly HeadlessUnitTestSession _session;

    private HeadlessSession(HeadlessUnitTestSession session) => _session = session;

    /// <summary>Поднимает сессию headless-платформы с приложением стенда.</summary>
    /// <returns>Сессия: её закрывает тест.</returns>
    internal static HeadlessSession Start() =>
        new(HeadlessUnitTestSession.StartNew(typeof(HeadlessApp)));

    /// <summary>Выполняет тело проверки в потоке интерфейса headless-платформы.</summary>
    /// <param name="body">Тело проверки.</param>
    internal void Run(Action body)
    {
        ArgumentNullException.ThrowIfNull(body);

        _session.Dispatch(body, CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <summary>Выполняет асинхронное тело проверки в потоке интерфейса headless-платформы.</summary>
    /// <param name="body">Тело проверки.</param>
    /// <remarks>
    /// Ожидание внутри тела возвращается в цикл диспетчера: продолжение после <c>await</c>
    /// приходит в тот же поток, поэтому видам не нужны ручные публикации.
    /// </remarks>
    internal void Run(Func<Task> body)
    {
        ArgumentNullException.ThrowIfNull(body);

        _session.Dispatch(
            async () =>
            {
                await body();

                return true;
            },
            CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _session.Dispose();

        // Диспетчер остался бы привязан к остановленному потоку сессии — и любая следующая
        // проверка вида падала бы с «Call from invalid thread».
        typeof(Dispatcher)
            .GetMethod("ResetForUnitTests", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null);

        // Рендер и шрифты снимаются вместе с платформой: Skia поднимается заново, тем же
        // вызовом, что и в [ModuleInitializer] сборки.
        SkiaPlatform.Initialize();
    }
}
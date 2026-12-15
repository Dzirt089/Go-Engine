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
/// <para>
/// Обход гонки Avalonia.Headless 11.3.23: в <c>HeadlessUnitTestSession.StartNew</c>
/// <c>Task? task = null; task = Task.Run(() => { ... tcs.SetResult(new HeadlessUnitTestSession(..., task!, ...)); ... });</c>
/// — если лямбда прочитает <c>task</c> до присваивания результата <c>Task.Run</c>, то
/// <c>_dispatchTask</c> в сессии окажется <c>null</c>, и <c>Dispose()</c> упадёт
/// <c>NullReferenceException</c> на <c>_dispatchTask.Wait()</c>. Версия пакета зафиксирована,
/// поэтому после <c>StartNew</c> поле проверяется отражением; сломанная сессия гасится без
/// слепого <c>Dispose()</c> (отменой токена), и <c>StartNew</c> повторяется.
/// Исходник: <c>https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/src/Headless/Avalonia.Headless/HeadlessUnitTestSession.cs</c>.
/// </para>
/// <para>
/// Вторая гонка той же версии — в <c>Dispose()</c>: он делает <c>Cancel(); CompleteAdding();
/// _dispatchTask.Wait();</c>, а цикл диспетчера после проверки <c>!IsCancellationRequested</c>
/// может вызвать <c>Take</c> уже на закрытой пустой очереди и упасть
/// <c>InvalidOperationException</c> («The collection argument is empty…»), которую
/// <c>Wait()</c> пробрасывает. Поэтому перед <c>_session.Dispose()</c> токен отменяется, и
/// задача диспетчера дожидается завершения: цикл выходит штатно по
/// <c>OperationCanceledException</c>, а <c>CompleteAdding</c> уже не гоняется с <c>Take</c>.
/// </para>
/// </remarks>
internal sealed class HeadlessSession : IDisposable
{
    /// <summary>Сколько раз пробовать поднять сессию, если гонка <c>StartNew</c> оставила её без диспетчера.</summary>
    private const int MaxStartAttempts = 3;

    /// <summary>Сколько ждать выхода цикла диспетчера после отмены токена.</summary>
    /// <remarks>
    /// Обычно цикл выходит за доли миллисекунды: в очереди нет действий, а отмена будит
    /// <c>Take</c>. Таймаут страхует от зависшего действия в диспетчере: лучше понятная
    /// ошибка теста, чем вечное ожидание в <c>Dispose</c>.
    /// </remarks>
    private static readonly TimeSpan DispatchShutdownTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Приватное поле <c>_dispatchTask</c> сессии: по его <c>null</c> видно сломанную гонкой сессию.</summary>
    private static readonly FieldInfo DispatchTaskField = typeof(HeadlessUnitTestSession)
        .GetField("_dispatchTask", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>Приватное поле <c>_cancellationTokenSource</c>: им останавливается цикл диспетчера.</summary>
    private static readonly FieldInfo CancellationField = typeof(HeadlessUnitTestSession)
        .GetField("_cancellationTokenSource", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private readonly HeadlessUnitTestSession _session;

    private HeadlessSession(HeadlessUnitTestSession session) => _session = session;

    /// <summary>Поднимает сессию headless-платформы с приложением стенда.</summary>
    /// <returns>Сессия: её закрывает тест.</returns>
    /// <exception cref="InvalidOperationException">Гонка <c>StartNew</c> повторилась все попытки.</exception>
    internal static HeadlessSession Start()
    {
        for (var attempt = 1; ; attempt++)
        {
            var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));

            if (DispatchTaskField.GetValue(session) is not null)
            {
                return new HeadlessSession(session);
            }

            // Сессия с null вместо _dispatchTask бесполезна: её Dispatch повис бы без цикла
            // диспетчера, а Dispose падает до освобождения ресурсов. Не вызываем Dispose:
            // отменяем токен, чтобы фоновый цикл StartNew завершился сам.
            AbortBroken(session);

            if (attempt >= MaxStartAttempts)
            {
                throw new InvalidOperationException(
                    $"HeadlessUnitTestSession.StartNew не поднял диспетчер за {MaxStartAttempts} попытки: " +
                    "гонка Avalonia.Headless 11.3.23 (поле _dispatchTask осталось null).");
            }
        }
    }

    /// <summary>Гасит сессию, у которой гонка <c>StartNew</c> забрала <c>_dispatchTask</c>.</summary>
    /// <param name="session">Сломанная сессия.</param>
    /// <remarks>
    /// Достаточно отменить токен: цикл в <c>StartNew</c> либо увидит отмену на проверке условия,
    /// либо получит <c>OperationCanceledException</c> из <c>Take</c> и выйдет. <c>CompleteAdding</c>
    /// здесь не нужен и опасен: он может обогнать <c>Take</c> на пустой очереди и уронить цикл
    /// <c>InvalidOperationException</c> — та же гонка, что закрывается в <see cref="Dispose"/>.
    /// </remarks>
    private static void AbortBroken(HeadlessUnitTestSession session)
    {
        if (CancellationField.GetValue(session) is CancellationTokenSource cancellation)
        {
            cancellation.Cancel();
        }
    }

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
    /// <remarks>
    /// Сначала цикл диспетчера останавливается штатно (<see cref="StopDispatcher"/>), и только
    /// потом вызывается <c>_session.Dispose()</c>: иначе его <c>CompleteAdding()</c> гонится
    /// с <c>Take</c> на пустой очереди (гонка Avalonia.Headless 11.3.23).
    /// </remarks>
    public void Dispose()
    {
        StopDispatcher();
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

    /// <summary>Отменяет токен сессии и дожидается завершения цикла диспетчера.</summary>
    /// <remarks>
    /// <para>
    /// <c>HeadlessUnitTestSession.Dispose()</c> сам отменяет токен, но сразу закрывает очередь
    /// и ждёт задачу диспетчера. Если цикл уже проверил <c>IsCancellationRequested</c>, а
    /// <c>Take</c> вызвал после <c>CompleteAdding()</c> на пустой очереди, <c>Take</c> бросает
    /// <c>InvalidOperationException</c> мимо <c>catch (OperationCanceledException)</c>: задача
    /// падает, и <c>Wait()</c> в <c>Dispose()</c> пробрасывает <c>AggregateException</c>.
    /// Поэтому токен отменяется до закрытия очереди, а цикл дожидается выхода штатно.
    /// </para>
    /// <para>
    /// Ошибку уже упавшей задачи диспетчера не глотаем: <c>GetAwaiter().GetResult()</c>
    /// пробрасывает её наружу. При таймауте бросаем понятную ошибку, не вызывая
    /// <c>_session.Dispose()</c>, который мог бы повиснуть на <c>_dispatchTask.Wait()</c>.
    /// </para>
    /// </remarks>
    private void StopDispatcher()
    {
        if (CancellationField.GetValue(_session) is CancellationTokenSource cancellation)
        {
            cancellation.Cancel();
        }

        if (DispatchTaskField.GetValue(_session) is not Task dispatchTask)
        {
            return;
        }

        try
        {
            dispatchTask.WaitAsync(DispatchShutdownTimeout).GetAwaiter().GetResult();
        }
        catch (TimeoutException exception)
        {
            throw new InvalidOperationException(
                $"Цикл диспетчера headless-сессии не завершился за {DispatchShutdownTimeout.TotalSeconds:0} с после отмены токена: " +
                "закрытие сессии ожиданием задачи зависло бы.",
                exception);
        }
    }
}
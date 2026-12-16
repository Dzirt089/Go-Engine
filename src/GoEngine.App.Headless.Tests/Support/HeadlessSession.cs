using System.Reflection;
using System.Runtime.ExceptionServices;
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
/// <para>
/// Гонки, уборка платформы и отказ от <c>_session.Dispose()</c> у незавершённой сессии —
/// решение D-161 (<c>DECISIONS.md</c>). При обновлении Avalonia имена приватных полей сессии
/// нужно сверить заново.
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

        // Сломанная сессия могла успеть привязать диспетчер и поднять Skia до того, как
        // гонка StartNew оставила _dispatchTask пустым: без сброса повтор StartNew и следующие
        // проверки вида получили бы грязную платформу (D-161). Сброс один на путь.
        ResetPlatform();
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
    /// <para>
    /// Сначала цикл диспетчера останавливается штатно (<see cref="StopDispatcher"/>), и только
    /// потом вызывается <c>_session.Dispose()</c>: иначе его <c>CompleteAdding()</c> гонится
    /// с <c>Take</c> на пустой очереди (гонка Avalonia.Headless 11.3.23).
    /// </para>
    /// <para>
    /// Уборка платформы (<see cref="ResetPlatform"/>) идёт в <c>finally</c>: даже если
    /// <see cref="StopDispatcher"/> бросит исключение (задача диспетчера упала или не
    /// завершилась за таймаут), следующие headless-тесты обязаны получить чистую платформу
    /// (D-161). Исходное исключение при этом пробрасывается наружу.
    /// </para>
    /// <para>
    /// При таймауте <c>_session.Dispose()</c> не вызывается: цикл диспетчера не завершился,
    /// и ожидание задачи в <c>Dispose()</c> повисло бы. Такая сессия остаётся недоразобранной.
    /// Если же задача диспетчера уже упала (faulted), сессия завершилась: её
    /// <c>Dispose()</c> безопасен, а повторное исключение не подменяет исходное.
    /// </para>
    /// </remarks>
    public void Dispose()
    {
        Exception? failure = null;

        try
        {
            StopDispatcher();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            failure = exception;
        }

        try
        {
            if (failure is null)
            {
                _session.Dispose();
            }
            else if (IsDispatchTaskFaulted())
            {
                DisposeFaultedSession();
            }
        }
        finally
        {
            ResetPlatform();
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    /// <summary>Задача диспетчера уже упала: сессия завершилась, хоть и с ошибкой.</summary>
    /// <returns><c>true</c>, если задача диспетчера в состоянии faulted.</returns>
    private bool IsDispatchTaskFaulted() =>
        DispatchTaskField.GetValue(_session) is Task { IsFaulted: true };

    /// <summary>Освобождает сессию, задача диспетчера которой уже упала.</summary>
    /// <remarks>
    /// Такая сессия завершилась, поэтому <c>_session.Dispose()</c> не зависнет на ожидании
    /// задачи; но он повторит <c>_dispatchTask.Wait()</c> и бросит то же исключение в
    /// <see cref="AggregateException"/>. Исходную ошибку уже сохранил <see cref="Dispose"/> и
    /// пробросит её после уборки платформы, поэтому вторичное исключение не должно её
    /// подменить (D-161).
    /// </remarks>
    private void DisposeFaultedSession()
    {
        try
        {
            _session.Dispose();
        }
        catch (AggregateException)
        {
            // Исходное исключение задачи диспетчера пробрасывается из Dispose; ожидаемое
            // повторное AggregateException от _dispatchTask.Wait() не подменяет его.
        }
    }

    /// <summary>Возвращает платформу в состояние до сессии: диспетчер и Skia.</summary>
    /// <remarks>
    /// То же, что делает сама платформа при изоляции тестов, и тот же набор вызовов, что раньше
    /// стоял в конце <see cref="Dispose"/>: диспетчер снимается с остановленного потока (иначе
    /// следующие проверки вида падают с «Call from invalid thread»), Skia поднимается заново
    /// тем же вызовом, что в <c>[ModuleInitializer]</c> сборки (иначе нет шрифтов). Вынесено в
    /// одно место, чтобы уборка шла и при падении <see cref="StopDispatcher"/> (D-161).
    /// </remarks>
    private static void ResetPlatform()
    {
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
    /// пробрасывает её наружу. При таймауте бросаем понятную ошибку; <see cref="Dispose"/>
    /// не вызывает <c>_session.Dispose()</c> для такой незавершённой сессии, потому что он
    /// мог бы повиснуть на <c>_dispatchTask.Wait()</c> — сессия остаётся недоразобранной.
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
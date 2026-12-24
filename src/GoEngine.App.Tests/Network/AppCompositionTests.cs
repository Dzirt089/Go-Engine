using GoEngine.App.Composition;
using Microsoft.Extensions.DependencyInjection;

namespace GoEngine.App.Tests;

/// <summary>Проверки жизненного цикла композиционного корня: инкапсуляция и гонка Dispose.</summary>
public sealed class AppCompositionTests
{
    /// <summary>После сборки коллекция регистраций только для чтения: обойти Configure нельзя.</summary>
    [Fact]
    public void Регистрации_После_Сборки_Не_Меняются()
    {
        AppComposition.Build();
        var services = AppComposition.Services;

        Assert.True(services.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => services.AddSingleton(new MarkerService()));
        Assert.Throws<InvalidOperationException>(() => AppComposition.Configure(_ => { }));
    }

    /// <summary>Освобождение ждёт уже начатое разрешение, а не отбирает провайдер из-под него.</summary>
    [Fact]
    public async Task Dispose_Ждёт_Начатое_Разрешение()
    {
        AppComposition.Dispose();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposeWaiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim(false);
        void OnDisposeWaiting() => disposeWaiting.TrySetResult();

        AppComposition.DisposeWaiting += OnDisposeWaiting;
        try
        {
            AppComposition.Configure(services =>
                services.AddSingleton(_ => new BlockingService(entered, release)));

            var resolveTask = Task.Run(() => AppComposition.Resolve<BlockingService>());
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var disposeTask = Task.Run(AppComposition.Dispose);
            await disposeWaiting.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(disposeTask.IsCompleted, "Dispose завершился посреди разрешения зависимости");

            release.Set();
            var service = await resolveTask.WaitAsync(TimeSpan.FromSeconds(5));
            await disposeTask.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.NotNull(service);
        }
        finally
        {
            AppComposition.DisposeWaiting -= OnDisposeWaiting;
            release.Set();
        }
    }

    /// <summary>Генератор случайности создаёт композиционный корень, а не Random.Shared.</summary>
    [Fact]
    public void Random_Создаётся_Композиционным_Корнем()
    {
        AppComposition.Dispose();

        try
        {
            var random = AppComposition.Resolve<Random>();

            Assert.NotSame(Random.Shared, random);
            Assert.Same(random, AppComposition.Resolve<Random>());
        }
        finally
        {
            AppComposition.Dispose();
        }
    }

    private sealed class MarkerService
    {
    }

    private sealed class BlockingService
    {
        internal BlockingService(TaskCompletionSource entered, ManualResetEventSlim release)
        {
            entered.TrySetResult();
            release.Wait();
        }
    }
}

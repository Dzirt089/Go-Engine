using GoEngine.Multiplayer;
using Microsoft.Extensions.Time.Testing;

namespace GoEngine.Tests;

/// <summary>Тесты таймера хода: 90 секунд, пауза и продолжение.</summary>
public sealed class TurnTimerTests
{
    [Fact]
    public void Таймер_Истекает_Через_Заданное_Время()
    {
        var time = new FakeTimeProvider();
        using var timer = new TurnTimer(time);
        var expired = 0;
        timer.Expired += (_, _) => expired++;

        timer.Start(TimeSpan.FromSeconds(90));
        time.Advance(TimeSpan.FromSeconds(89));
        Assert.Equal(0, expired);

        time.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(1, expired);
        Assert.False(timer.IsRunning);
    }

    [Fact]
    public void Пауза_Останавливает_Отсчёт()
    {
        var time = new FakeTimeProvider();
        using var timer = new TurnTimer(time);
        var expired = 0;
        timer.Expired += (_, _) => expired++;
        timer.Start(TimeSpan.FromSeconds(90));
        time.Advance(TimeSpan.FromSeconds(30));

        timer.Pause();
        time.Advance(TimeSpan.FromSeconds(300));

        Assert.Equal(0, expired);
        Assert.True(timer.IsPaused);
    }

    [Fact]
    public void Продолжение_Идёт_С_Остатка()
    {
        var time = new FakeTimeProvider();
        using var timer = new TurnTimer(time);
        var expired = 0;
        timer.Expired += (_, _) => expired++;
        timer.Start(TimeSpan.FromSeconds(90));
        time.Advance(TimeSpan.FromSeconds(30));
        timer.Pause();

        timer.Resume();
        time.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal(0, expired);

        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, expired);
    }

    [Fact]
    public void Остановка_Не_Даёт_События()
    {
        var time = new FakeTimeProvider();
        using var timer = new TurnTimer(time);
        var expired = 0;
        timer.Expired += (_, _) => expired++;
        timer.Start(TimeSpan.FromSeconds(90));

        timer.Stop();
        time.Advance(TimeSpan.FromSeconds(100));

        Assert.Equal(0, expired);
        Assert.Equal(TimeSpan.Zero, timer.Remaining);
    }

    [Fact]
    public void Колбэк_Старого_Таймера_Не_Гасит_Новый_Ход()
    {
        // Регрессия G6#8/G3#2: отменённый таймер предыдущего хода мог вызвать колбэк
        // после Start нового хода и поднять устаревший Expired.
        var time = new ManualTimeProvider();
        using var timer = new TurnTimer(time);
        var expired = 0;
        timer.Expired += (_, _) => expired++;

        timer.Start(TimeSpan.FromSeconds(90));
        var previous = time.LastTimer!;
        timer.Start(TimeSpan.FromSeconds(90));
        var current = time.LastTimer!;

        previous.Fire();

        Assert.Equal(0, expired);
        Assert.True(timer.IsRunning);
        Assert.True(timer.Remaining > TimeSpan.Zero);

        current.Fire();

        Assert.Equal(1, expired);
    }

    /// <summary>Ручной источник времени: тест сам решает, когда сработает колбэк таймера.</summary>
    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        internal ManualTimer? LastTimer { get; private set; }

        public override DateTimeOffset GetUtcNow() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(callback, state);
            LastTimer = timer;
            return timer;
        }
    }

    /// <summary>Таймер, колбэк которого вызывается вручную, даже после Dispose.</summary>
    private sealed class ManualTimer : ITimer
    {
        private readonly TimerCallback _callback;
        private readonly object? _state;

        internal ManualTimer(TimerCallback callback, object? state)
        {
            _callback = callback;
            _state = state;
        }

        internal void Fire() => _callback(_state);

        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

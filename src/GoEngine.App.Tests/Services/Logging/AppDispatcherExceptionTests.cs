namespace GoEngine.App.Tests;

/// <summary>Исключение обработчика UI не завершает процесс: отчёт пишется, событие помечается обработанным.</summary>
public sealed class AppDispatcherExceptionTests
{
    [Fact]
    public void Обработчик_Диспетчера_Передаёт_Исключение_В_Отчёт_И_Помечает_Обработанным()
    {
        var handled = false;
        Exception? reportedException = null;
        string? reportedSource = null;
        var error = new InvalidOperationException("сбой обработчика свойства");

        App.HandleDispatcherUnhandledException(
            error,
            (exception, source) =>
            {
                reportedException = exception;
                reportedSource = source;
            },
            () => handled = true);

        Assert.Same(error, reportedException);
        Assert.Equal("Dispatcher.UIThread", reportedSource);
        Assert.True(handled);
    }

    [Fact]
    public void Обработчик_Диспетчера_Помечает_Исключение_Обработанным_Без_Ошибки()
    {
        var handled = false;

        App.HandleDispatcherUnhandledException(null, (_, _) => { }, () => handled = true);

        Assert.True(handled);
    }

    [Fact]
    public void Отказ_Отчёта_Не_Мешает_Пометить_Исключение_Обработанным()
    {
        var handled = false;

        App.HandleDispatcherUnhandledException(
            new InvalidOperationException("исходная ошибка"),
            (_, _) => throw new IOException("диск недоступен"),
            () => handled = true);

        Assert.True(handled);
    }

    [Fact]
    public void Обработчик_Диспетчера_Без_Отметки_Бросает()
    {
        Assert.Throws<ArgumentNullException>(() => App.HandleDispatcherUnhandledException(null, (_, _) => { }, null!));
    }
}

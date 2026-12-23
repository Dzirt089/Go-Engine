using GoEngine.App.Composition;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;

namespace GoEngine.App.Tests;

/// <summary>Проверки композиционного корня: провайдер собирается, модели получают зависимости.</summary>
/// <remarks>
/// Тесты идут без окна: проверяется состав контейнера, а не разметка. Провайдер один на процесс,
/// поэтому проверки не ослабляют друг друга — каждая берёт уже собранный экземпляр.
/// </remarks>
public sealed class CompositionTests
{
    /// <summary>Провайдер собирается и отдаёт оболочку.</summary>
    [Fact]
    public void Провайдер_Собирается_И_Резолвит_Оболочку()
    {
        AppComposition.Build();

        Assert.NotNull(AppComposition.Resolve<ShellViewModel>());
    }

    /// <summary>Оболочка — одиночка: обновление и разделы видят одно состояние.</summary>
    [Fact]
    public void Оболочка_Резолвится_Одним_Экземпляром()
    {
        var first = AppComposition.Resolve<ShellViewModel>();
        var second = AppComposition.Resolve<ShellViewModel>();

        Assert.Same(first, second);
    }

    /// <summary>Модель партии получает настройки из контейнера.</summary>
    [Fact]
    public void Партия_Получает_Настройки()
    {
        var game = AppComposition.Resolve<MainViewModel>();

        Assert.NotNull(game.Settings);
    }

    /// <summary>Модель задач получает встроенную библиотеку, а не пустой список.</summary>
    [Fact]
    public void Задачи_Получают_Библиотеку()
    {
        var problems = AppComposition.Resolve<ProblemViewModel>();

        Assert.NotEmpty(problems.Problems);
    }

    /// <summary>Вид оболочки создаётся фабрикой контейнера с явной моделью, без конструктора-локатора.</summary>
    [Fact]
    public void Вид_Оболочки_Создаётся_Контейнером()
    {
        var view = AppComposition.Resolve<ShellView>();

        Assert.Same(AppComposition.Resolve<ShellViewModel>(), view.Shell);
    }

    /// <summary>Словарь терминов — transient: каждое открытие получает новый экземпляр.</summary>
    [Fact]
    public void Словарь_Терминов_Создаётся_Заново()
    {
        var first = AppComposition.Resolve<GlossaryViewModel>();
        var second = AppComposition.Resolve<GlossaryViewModel>();

        Assert.NotSame(first, second);
    }
}

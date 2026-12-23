using System.Reflection;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;

namespace GoEngine.App.Tests;

/// <summary>Виды не собирают зависимости сами: конструктора-локатора по умолчанию нет.</summary>
/// <remarks>
/// Раньше <see cref="ShellView"/>, <see cref="BoardView"/> и <see cref="NetworkLobbyView"/>
/// в конструкторе без параметров брали модель из <c>AppComposition.Resolve</c>, а вид общего меню
/// сам читал настройки из файла. Контейнер — единственное место сборки, а вид получает зависимости
/// явно; поэтому параметлесный конструктор у этих видов отсутствует, а <see cref="MainWindow"/>
/// получает модель оболочки параметром.
/// </remarks>
public sealed class ViewConstructionTests
{
    [Theory]
    [InlineData(typeof(ShellView))]
    [InlineData(typeof(BoardView))]
    [InlineData(typeof(NetworkLobbyView))]
    [InlineData(typeof(AppMenuView))]
    public void Вид_Не_Имеет_Конструктора_Без_Зависимостей(Type view)
    {
        var constructors = view.GetConstructors(BindingFlags.Public | BindingFlags.Instance);

        Assert.DoesNotContain(constructors, static constructor => constructor.GetParameters().Length == 0);
    }

    [Fact]
    public void MainWindow_Получает_Модель_Оболочки_Параметром()
    {
        var constructors = typeof(MainWindow).GetConstructors(BindingFlags.Public | BindingFlags.Instance);

        Assert.Contains(
            constructors,
            static constructor => constructor.GetParameters() is [{ ParameterType: var parameter }]
                && parameter == typeof(ShellViewModel));
        Assert.DoesNotContain(constructors, static constructor => constructor.GetParameters().Length == 0);
    }

    [Fact]
    public void BoardView_Требует_Модель_Партии()
    {
        var constructor = typeof(BoardView).GetConstructor([typeof(AppSettings), typeof(MainViewModel)]);

        Assert.NotNull(constructor);
    }

    [Fact]
    public void NetworkLobbyView_Требует_Модель_Лобби()
    {
        var constructor = typeof(NetworkLobbyView).GetConstructor([typeof(NetworkLobbyViewModel)]);

        Assert.NotNull(constructor);
    }
}

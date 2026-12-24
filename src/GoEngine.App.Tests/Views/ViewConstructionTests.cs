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

        Assert.DoesNotContain(constructors, CanConstructWithoutArguments);
    }

    [Fact]
    public void MainWindow_Получает_Модель_Оболочки_Параметром()
    {
        var constructors = typeof(MainWindow).GetConstructors(BindingFlags.Public | BindingFlags.Instance);

        Assert.Contains(
            constructors,
            static constructor => constructor.GetParameters() is [{ ParameterType: var parameter, IsOptional: false }]
                && parameter == typeof(ShellViewModel));
        Assert.DoesNotContain(constructors, CanConstructWithoutArguments);
    }

    [Fact]
    public void Проверка_Ловит_Конструктор_С_Необязательными_Параметрами()
    {
        // B9: конструктор с одними необязательными параметрами вызывается без аргументов
        // и тоже является путём сборки вида в обход контейнера.
        var constructors = typeof(OptionalOnlyView).GetConstructors(BindingFlags.Public | BindingFlags.Instance);

        Assert.All(constructors, constructor => Assert.True(CanConstructWithoutArguments(constructor)));
    }

    /// <summary>Проверяет, можно ли вызвать конструктор без единого аргумента.</summary>
    /// <param name="constructor">Конструктор вида.</param>
    /// <returns><c>true</c>, если все параметры необязательные (в том числе если их нет).</returns>
    private static bool CanConstructWithoutArguments(ConstructorInfo constructor) =>
        constructor.GetParameters().All(static parameter => parameter.IsOptional);

    /// <summary>Синтетический вид с конструктором, у которого все параметры необязательные.</summary>
    private sealed class OptionalOnlyView
    {
        /// <summary>Создаёт вид; параметр необязательный, как у конструктора-локатора.</summary>
        /// <param name="width">Ширина; не используется.</param>
        public OptionalOnlyView(int width = 0) => _ = width;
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

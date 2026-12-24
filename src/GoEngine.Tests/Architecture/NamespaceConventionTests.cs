using GoEngine.AI;
using GoEngine.AI.Onnx;
using GoEngine.Core;
using GoEngine.Multiplayer;
using GoEngine.Problems;

namespace GoEngine.Tests;

/// <summary>Пространства имён: у движка один namespace на проект, папки его не дробят.</summary>
/// <remarks>
/// Папки делят код по областям (`Mcts`, `Sgf`, `Playouts`), но пространство имён у `Core`
/// и `AI` одно — иначе тип приходится искать с `using` и он «прячется» от читателя.
/// У `App` правило другое: там пространства имён повторяют папки (`Views`, `ViewModels`),
/// потому что на них ссылается XAML (`clr-namespace`). Тесты тоже живут одним namespace.
/// </remarks>
public sealed class NamespaceConventionTests
{
    [Fact]
    public void Core_Использует_Одно_Пространство_Имён()
    {
        var spaces = Namespaces(typeof(Board).Assembly);

        Assert.Equal(["GoEngine.Core"], spaces);
    }

    [Fact]
    public void AI_Использует_Одно_Пространство_Имён()
    {
        var spaces = Namespaces(typeof(MctsMoveSelector).Assembly);

        Assert.Equal(["GoEngine.AI"], spaces);
    }

    [Fact]
    public void Problems_Использует_Одно_Пространство_Имён()
    {
        var spaces = Namespaces(typeof(ProblemLibrary).Assembly);

        Assert.Equal(["GoEngine.Problems"], spaces);
    }

    [Fact]
    public void Multiplayer_Использует_Одно_Пространство_Имён()
    {
        var spaces = Namespaces(typeof(MultiplayerOptions).Assembly);

        Assert.Equal(["GoEngine.Multiplayer"], spaces);
    }

    [Fact]
    public void GoEngine_Onnx_Использует_Одно_Пространство_Имён()
    {
        var spaces = Namespaces(typeof(OnnxEvaluator).Assembly);

        Assert.Equal(["GoEngine.AI.Onnx"], spaces);
    }

    /// <summary>Внутренний тип в чужом namespace тоже нарушение: проверяются все типы сборки.</summary>
    [Fact]
    public void Пространства_Имён_Учитывают_Внутренние_Типы()
    {
        // ProblemPathResourceProbe объявлен внутренним в GoEngine.Problems специально для
        // архитектурных образцов; GetExportedTypes его не видел, а GetTypes обязан видеть.
        Assert.False(typeof(GoEngine.Problems.ProblemPathResourceProbe).IsVisible);
        Assert.Contains("GoEngine.Problems", Namespaces(typeof(LayerBoundaryTests).Assembly));
    }

    /// <summary>Собирает пространства имён всех типов сборки — публичных и внутренних.</summary>
    /// <remarks>
    /// Служебные типы компилятора (<c>&lt;Module&gt;</c>, <c>&lt;PrivateImplementationDetails&gt;</c>,
    /// синтезированные атрибуты и вложенные в них типы вроде <c>&lt;&gt;z__ReadOnlySingleElementList</c>)
    /// не объявлены в исходниках и живут вне пространств имён; их исключаем, иначе пустой
    /// namespace давал бы ложное нарушение. Внутренние типы авторского кода остаются в проверке.
    /// </remarks>
    private static string[] Namespaces(System.Reflection.Assembly assembly) =>
        assembly.GetTypes()
            .Where(static type => !IsCompilerGenerated(type))
            .Select(static type => type.Namespace ?? string.Empty)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>Проверяет, что тип или его объявляющий тип создан компилятором.</summary>
    /// <param name="type">Проверяемый тип.</param>
    /// <returns><c>true</c> для служебных типов без объявления в исходниках.</returns>
    private static bool IsCompilerGenerated(Type type)
    {
        for (var current = type; current is not null; current = current.DeclaringType)
        {
            if (current.Name == "<Module>"
                || current.Name.StartsWith('<')
                || current.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), inherit: false))
            {
                return true;
            }
        }

        return false;
    }
}

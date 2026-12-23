using System.Reflection;
using System.Reflection.Emit;
using GoEngine.AI;
using GoEngine.AI.Onnx;
using GoEngine.Core;
using GoEngine.Multiplayer;
using GoEngine.Problems;

namespace GoEngine.Tests;

/// <summary>Границы слоёв: слой не ссылается на слой выше себя (AGENTS.md, раздел 1).</summary>
/// <remarks>
/// <para>
/// Правило `Core` ← `AI` ← `Problems` ← `App` держалось на дисциплине и ревью. Этот тест
/// читает ссылки сборок, подписи публичных членов и тела методов: случайная зависимость
/// вверх по слоям или вызов файлового ввода-вывода падает на сборке, а не находится глазами
/// через месяц.
/// </para>
/// <para>
/// Подписи разворачиваются до вложенных типов (аргументы generic-типов, массивы, события):
/// иначе `IReadOnlyList&lt;Stream&gt;` или `EventHandler&lt;Stream&gt;` прошли бы мимо проверки.
/// Тела методов читаются по IL: токены вызовов и полей разбираются через <see cref="Module"/>
/// и кэшируются, потому что один и тот же токен встречается в сотнях методов.
/// </para>
/// </remarks>
public sealed class LayerBoundaryTests
{
    /// <summary>Библиотеки интерфейса: в Core, AI и Problems их быть не должно.</summary>
    private static readonly string[] UiAssemblies = ["Avalonia", "SkiaSharp"];

    /// <summary>Таблица кодов IL: строится один раз по полям <see cref="OpCodes"/>.</summary>
    private static readonly Dictionary<ushort, OpCode> OpCodeByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!)
        .ToDictionary(static opCode => unchecked((ushort)opCode.Value));

    /// <summary>Проверяет, что сборка не ссылается на другие проекты Go Engine, кроме названных.</summary>
    [Fact]
    public void Core_Ссылается_Только_На_Базовую_Библиотеку()
    {
        var engine = Referenced(typeof(Board).Assembly)
            .Where(static name => name.StartsWith("GoEngine.", StringComparison.Ordinal));

        Assert.Empty(engine);
    }

    [Fact]
    public void Core_Не_Ссылается_На_Библиотеки_Интерфейса()
    {
        var ui = Referenced(typeof(Board).Assembly).Where(IsUiAssembly);

        Assert.Empty(ui);
    }

    [Fact]
    public void AI_Ссылается_Только_На_Core()
    {
        var engine = Referenced(typeof(MctsMoveSelector).Assembly)
            .Where(static name => name.StartsWith("GoEngine.", StringComparison.Ordinal))
            .Where(static name => name != "GoEngine.Core");

        Assert.Empty(engine);
    }

    [Fact]
    public void AI_Не_Ссылается_На_Библиотеки_Интерфейса()
    {
        var ui = Referenced(typeof(MctsMoveSelector).Assembly).Where(IsUiAssembly);

        Assert.Empty(ui);
    }

    [Fact]
    public void Problems_Ссылается_Только_На_Core_И_AI()
    {
        var engine = Referenced(typeof(ProblemLibrary).Assembly)
            .Where(static name => name.StartsWith("GoEngine.", StringComparison.Ordinal))
            .Where(static name => name is not ("GoEngine.Core" or "GoEngine.AI"));

        Assert.Empty(engine);
    }

    [Fact]
    public void Problems_Не_Ссылается_На_Библиотеки_Интерфейса()
    {
        var ui = Referenced(typeof(ProblemLibrary).Assembly).Where(IsUiAssembly);

        Assert.Empty(ui);
    }

    [Fact]
    public void AI_Onnx_Ссылается_Только_На_Core_И_AI()
    {
        var engine = Referenced(typeof(OnnxEvaluator).Assembly)
            .Where(static name => name.StartsWith("GoEngine.", StringComparison.Ordinal))
            .Where(static name => name is not ("GoEngine.Core" or "GoEngine.AI"));

        Assert.Empty(engine);
    }

    [Fact]
    public void Multiplayer_Ссылается_Только_На_Core()
    {
        var engine = Referenced(typeof(MultiplayerOptions).Assembly)
            .Where(static name => name.StartsWith("GoEngine.", StringComparison.Ordinal))
            .Where(static name => name != "GoEngine.Core");

        Assert.Empty(engine);
    }

    [Fact]
    public void Multiplayer_Не_Ссылается_На_Библиотеки_Интерфейса()
    {
        var ui = Referenced(typeof(MultiplayerOptions).Assembly).Where(IsUiAssembly);

        Assert.Empty(ui);
    }

    [Fact]
    public void Core_Не_Работает_С_Файлами()
    {
        var files = FileAccessViolations(typeof(Board).Assembly);

        Assert.Empty(files);
    }

    [Fact]
    public void AI_Не_Работает_С_Файлами()
    {
        var files = FileAccessViolations(typeof(MctsMoveSelector).Assembly);

        Assert.Empty(files);
    }

    [Fact]
    public void Problems_Не_Работает_С_Файлами()
    {
        var files = FileAccessViolations(typeof(ProblemLibrary).Assembly);

        Assert.Empty(files);
    }

    /// <summary>Проверяет, что имя сборки относится к интерфейсу — по имени или префиксу.</summary>
    /// <param name="name">Простое имя сборки.</param>
    /// <returns><c>true</c>, если это Avalonia, SkiaSharp или их под-сборка.</returns>
    /// <remarks>
    /// Точное сравнение пропускало `Avalonia.Controls` и `Avalonia.Base`: главная сборка UI
    /// тянула с собой остальные, а тест молчал. Префикс с точкой ловит под-сборки и не берёт
    /// чужие имена вроде `AvaloniaLike`.
    /// </remarks>
    [Theory]
    [InlineData("Avalonia")]
    [InlineData("Avalonia.Controls")]
    [InlineData("Avalonia.Desktop")]
    [InlineData("SkiaSharp")]
    [InlineData("SkiaSharp.HarfBuzz")]
    public void Интерфейсная_Сборка_Узнаётся_ПоПрефиксу(string name)
    {
        Assert.True(IsUiAssembly(name));
    }

    /// <summary>Похожие имена не должны считаться библиотеками интерфейса.</summary>
    /// <param name="name">Постороннее имя сборки.</param>
    [Theory]
    [InlineData("AvaloniaLike")]
    [InlineData("SkiaSharp2")]
    [InlineData("GoEngine.Core")]
    public void Не_Интерфейсная_Сборка_Не_Считается_Интерфейсом(string name)
    {
        Assert.False(IsUiAssembly(name));
    }

    /// <summary>Аргумент generic-типа в сигнатуре обязан разворачиваться.</summary>
    [Fact]
    public void Типы_Сигнатур_Разворачивают_Аргумент_Generic()
    {
        Assert.Contains(typeof(System.IO.Stream), SignatureTypes(typeof(GenericProbe)));
    }

    /// <summary>Тип события тоже принадлежит сигнатуре и обязан читаться.</summary>
    [Fact]
    public void Типы_Сигнатур_Читают_Тип_События()
    {
        Assert.Contains(typeof(System.IO.Stream), SignatureTypes(typeof(EventProbe)));
    }

    /// <summary>Проверка IL ловит файловый вызов внутри тела метода, а не только в подписи.</summary>
    [Fact]
    public void Проверка_Il_Ловит_Вызов_Файлового_ВводаВывода()
    {
        var calls = IoCallsInType(typeof(IoProbe));

        Assert.Contains(calls, static call => call.Contains("System.IO.File.Exists", StringComparison.Ordinal));
    }

    private static bool IsUiAssembly(string name) =>
        UiAssemblies.Any(prefix => string.Equals(name, prefix, StringComparison.Ordinal)
            || name.StartsWith(prefix + ".", StringComparison.Ordinal));

    private static string[] Referenced(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(static name => name.Name ?? string.Empty)
            .Where(static name => name.Length > 0)
            .ToArray();

    /// <summary>Собирает нарушения I/O по подписям и телам методов сборки.</summary>
    /// <param name="assembly">Проверяемая сборка.</param>
    /// <returns>Список нарушений или пустой массив.</returns>
    private static string[] FileAccessViolations(Assembly assembly)
    {
        var signature = FileTypesInPublicApi(assembly);
        var bodies = IoCallsInBodies(assembly)
            .Where(static call => !IsAllowedResourceRead(call))
            .Select(static call => $"{call.Location} -> {call.Target}");

        return signature
            .Concat(bodies)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Собирает типы ввода-вывода, которые видны в публичных членах сборки.</summary>
    /// <param name="assembly">Проверяемая сборка.</param>
    /// <returns>Имена типов <c>System.IO</c>.</returns>
    private static string[] FileTypesInPublicApi(Assembly assembly) =>
        assembly.GetExportedTypes()
            .SelectMany(SignatureTypes)
            .Where(static type => IsIoNamespace(type.Namespace))
            .Select(static type => type.FullName ?? type.Name)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>Перечисляет типы, встречающиеся в подписях публичных членов типа.</summary>
    /// <param name="type">Тип, чьи подписи читаются.</param>
    /// <returns>Все типы сигнатур, включая аргументы generic-типов и типы событий.</returns>
    private static IEnumerable<Type> SignatureTypes(Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var member in type.GetMembers(flags))
        {
            foreach (var raw in MemberTypes(member))
            {
                foreach (var nested in FlattenTypes(raw))
                {
                    yield return nested;
                }
            }
        }
    }

    /// <summary>Перечисляет типы одного члена без разворачивания вложенности.</summary>
    /// <param name="member">Член типа.</param>
    /// <returns>Типы его подписи.</returns>
    private static IEnumerable<Type> MemberTypes(MemberInfo member)
    {
        switch (member)
        {
            case MethodInfo method:
                yield return method.ReturnType;

                foreach (var parameter in method.GetParameters())
                {
                    yield return parameter.ParameterType;
                }

                break;

            case ConstructorInfo constructor:
                foreach (var parameter in constructor.GetParameters())
                {
                    yield return parameter.ParameterType;
                }

                break;

            case PropertyInfo property:
                yield return property.PropertyType;

                foreach (var parameter in property.GetIndexParameters())
                {
                    yield return parameter.ParameterType;
                }

                break;

            case FieldInfo field:
                yield return field.FieldType;
                break;

            case EventInfo { EventHandlerType: { } handler }:
                yield return handler;
                break;
        }
    }

    /// <summary>Разворачивает тип до элементов массивов, указателей и аргументов generic-типов.</summary>
    /// <param name="type">Тип из сигнатуры.</param>
    /// <returns>Сам тип и все вложенные типы.</returns>
    private static IEnumerable<Type> FlattenTypes(Type type)
    {
        if (type.HasElementType && type.GetElementType() is { } element)
        {
            foreach (var nested in FlattenTypes(element))
            {
                yield return nested;
            }

            yield break;
        }

        yield return type;

        if (!type.IsGenericType)
        {
            yield break;
        }

        foreach (var argument in type.GetGenericArguments())
        {
            foreach (var nested in FlattenTypes(argument))
            {
                yield return nested;
            }
        }
    }

    /// <summary>Проверяет, что пространство имён относится к файловому вводу-выводу.</summary>
    /// <param name="nameSpace">Пространство имён типа.</param>
    /// <returns><c>true</c> для <c>System.IO</c> и его под-пространств.</returns>
    private static bool IsIoNamespace(string? nameSpace) =>
        nameSpace is not null
        && (nameSpace == "System.IO" || nameSpace.StartsWith("System.IO.", StringComparison.Ordinal));

    /// <summary>Собирает вызовы и ссылки на <c>System.IO</c> в телах методов сборки.</summary>
    /// <param name="assembly">Проверяемая сборка.</param>
    /// <returns>Найденные обращения.</returns>
    private static IoCall[] IoCallsInBodies(Assembly assembly)
    {
        var cache = new Dictionary<(Module, int), TokenTarget?>();
        List<IoCall> calls = [];

        foreach (var type in assembly.GetTypes())
        {
            CollectTypeIoCalls(type, cache, calls);
        }

        return [.. calls];
    }

    /// <summary>Собирает обращения к <c>System.IO</c> в телах методов одного типа.</summary>
    /// <param name="type">Проверяемый тип.</param>
    /// <returns>Строки вида «тип.метод -> тип.член».</returns>
    private static string[] IoCallsInType(Type type)
    {
        var cache = new Dictionary<(Module, int), TokenTarget?>();
        List<IoCall> calls = [];

        CollectTypeIoCalls(type, cache, calls);

        return calls
            .Select(static call => $"{call.Location} -> {call.Target}")
            .ToArray();
    }

    /// <summary>Обходит методы и конструкторы типа.</summary>
    /// <param name="type">Проверяемый тип.</param>
    /// <param name="cache">Кэш разобранных токенов.</param>
    /// <param name="calls">Список найденных обращений.</param>
    private static void CollectTypeIoCalls(
        Type type,
        Dictionary<(Module, int), TokenTarget?> cache,
        List<IoCall> calls)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var method in type.GetMethods(flags))
        {
            CollectMethodIoCalls(type, method, cache, calls);
        }

        foreach (var constructor in type.GetConstructors(flags))
        {
            CollectMethodIoCalls(type, constructor, cache, calls);
        }
    }

    /// <summary>Разбирает IL метода и находит обращения к <c>System.IO</c>.</summary>
    /// <param name="owner">Тип, которому принадлежит метод.</param>
    /// <param name="method">Проверяемый метод.</param>
    /// <param name="cache">Кэш разобранных токенов.</param>
    /// <param name="calls">Список найденных обращений.</param>
    private static void CollectMethodIoCalls(
        Type owner,
        MethodBase method,
        Dictionary<(Module, int), TokenTarget?> cache,
        List<IoCall> calls)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();

        if (il is null)
        {
            return;
        }

        var module = method.Module;
        var typeArguments = TypeArguments(owner);
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        var position = 0;

        while (position < il.Length)
        {
            ushort value = il[position++];

            if (value == 0xFE)
            {
                value = (ushort)(0xFE00 | il[position++]);
            }

            if (!OpCodeByValue.TryGetValue(value, out var opCode))
            {
                throw new InvalidOperationException(
                    $"Неизвестный код IL {value:X4} в методе {method.DeclaringType?.FullName}.{method.Name}.");
            }

            switch (opCode.OperandType)
            {
                case OperandType.InlineNone:
                    break;

                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    position += 1;
                    break;

                case OperandType.InlineVar:
                    position += 2;
                    break;

                case OperandType.InlineBrTarget:
                case OperandType.InlineI:
                case OperandType.InlineSig:
                case OperandType.ShortInlineR:
                case OperandType.InlineString:
                    position += 4;
                    break;

                case OperandType.InlineI8:
                case OperandType.InlineR:
                    position += 8;
                    break;

                case OperandType.InlineSwitch:
                    var count = BitConverter.ToInt32(il, position);
                    position += 4 + (count * 4);
                    break;

                case OperandType.InlineMethod:
                case OperandType.InlineField:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                    var token = BitConverter.ToInt32(il, position);
                    position += 4;
                    var target = ResolveTarget(module, token, opCode.OperandType, typeArguments, methodArguments, cache);

                    if (target is { } resolved && IsIoNamespace(resolved.Namespace))
                    {
                        calls.Add(new IoCall(owner, method, resolved.TypeName, resolved.MemberName));
                    }

                    break;

                default:
                    throw new InvalidOperationException(
                        $"Необработанный операнд {opCode.OperandType} в методе {method.DeclaringType?.FullName}.{method.Name}.");
            }
        }
    }

    /// <summary>Возвращает аргументы generic-типа для разбора токенов его методов.</summary>
    /// <param name="type">Тип метода.</param>
    /// <returns>Аргументы или <c>null</c>, если тип не generic.</returns>
    private static Type[]? TypeArguments(Type type)
    {
        if (!type.IsGenericType)
        {
            return null;
        }

        var arguments = type.GetGenericArguments();

        return arguments.Length > 0 ? arguments : null;
    }

    /// <summary>Разрешает токен IL в имя типа и члена с кэшированием.</summary>
    /// <param name="module">Модуль метода.</param>
    /// <param name="token">Токен метаданных.</param>
    /// <param name="operandType">Вид операнда.</param>
    /// <param name="typeArguments">Аргументы generic-типа.</param>
    /// <param name="methodArguments">Аргументы generic-метода.</param>
    /// <param name="cache">Кэш по модулю и токену.</param>
    /// <returns>Цель обращения или <c>null</c>, если токен не указывает на член.</returns>
    private static TokenTarget? ResolveTarget(
        Module module,
        int token,
        OperandType operandType,
        Type[]? typeArguments,
        Type[]? methodArguments,
        Dictionary<(Module, int), TokenTarget?> cache)
    {
        var key = (module, token);

        if (cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        MemberInfo? member = operandType switch
        {
            OperandType.InlineMethod => module.ResolveMethod(token, typeArguments, methodArguments),
            OperandType.InlineField => module.ResolveField(token, typeArguments, methodArguments),
            OperandType.InlineType => module.ResolveType(token, typeArguments, methodArguments),
            _ => module.ResolveMember(token, typeArguments, methodArguments)
        };

        TokenTarget? target = member switch
        {
            MethodBase resolvedMethod when resolvedMethod.DeclaringType is { } declaring =>
                new TokenTarget(declaring.Namespace, declaring.FullName ?? declaring.Name, resolvedMethod.Name),
            FieldInfo resolvedField when resolvedField.DeclaringType is { } declaring =>
                new TokenTarget(declaring.Namespace, declaring.FullName ?? declaring.Name, resolvedField.Name),
            Type resolvedType =>
                new TokenTarget(resolvedType.Namespace, resolvedType.FullName ?? resolvedType.Name, resolvedType.Name),
            _ => null
        };

        cache[key] = target;

        return target;
    }

    /// <summary>Разрешает чтение встроенных ресурсов сборки в слое Problems через потоки.</summary>
    /// <param name="call">Найденное обращение к <c>System.IO</c>.</param>
    /// <returns><c>true</c>, если это допустимое чтение встроенного ресурса.</returns>
    /// <remarks>
    /// Встроенный набор задач, уроков и разборов лежит ресурсами сборки: его читает
    /// <c>LoadEmbedded</c> через <c>Stream</c>/<c>StreamReader</c>. Это не файловый ввод-вывод,
    /// поэтому разрешение узкое: только этот метод и только потоковые типы чтения.
    /// </remarks>
    private static bool IsAllowedResourceRead(IoCall call)
    {
        if (call.Owner.Namespace != "GoEngine.Problems" || call.Method.Name != "LoadEmbedded")
        {
            return false;
        }

        return call.TargetType is "System.IO.Stream" or "System.IO.StreamReader" or "System.IO.TextReader";
    }

    /// <summary>Найденное в IL обращение к члену или типу.</summary>
    /// <param name="Owner">Тип, чей метод содержит обращение.</param>
    /// <param name="Method">Метод, в теле которого найдено обращение.</param>
    /// <param name="TargetType">Полное имя типа цели.</param>
    /// <param name="TargetMember">Имя члена цели.</param>
    private sealed record IoCall(Type Owner, MethodBase Method, string TargetType, string TargetMember)
    {
        /// <summary>Место обращения: тип и метод.</summary>
        public string Location => $"{Owner.FullName}.{Method.Name}";

        /// <summary>Цель обращения: тип и член.</summary>
        public string Target => $"{TargetType}.{TargetMember}";
    }

    /// <summary>Цель токена IL для кэша.</summary>
    /// <param name="Namespace">Пространство имён типа цели.</param>
    /// <param name="TypeName">Полное имя типа цели.</param>
    /// <param name="MemberName">Имя члена цели.</param>
    private readonly record struct TokenTarget(string? Namespace, string TypeName, string MemberName);

    /// <summary>Образец сигнатуры с generic-аргументом из <c>System.IO</c>.</summary>
    private sealed class GenericProbe
    {
        /// <summary>Свойство со списком потоков: тест разворачивает аргумент generic-типа.</summary>
        public IReadOnlyList<System.IO.Stream>? Streams { get; }
    }

    /// <summary>Образец сигнатуры с событием из <c>System.IO</c>.</summary>
    private sealed class EventProbe
    {
        /// <summary>Событие с потоком: тест читает тип обработчика события.</summary>
        public event EventHandler<System.IO.Stream>? StreamArrived
        {
            add { _ = value; }
            remove { _ = value; }
        }
    }

    /// <summary>Образец нарушения: файловый вызов прячется в теле метода.</summary>
    private sealed class IoProbe
    {
        /// <summary>Проверяет наличие файла — нарушение границы слоя.</summary>
        /// <param name="path">Путь к файлу.</param>
        /// <returns>Существует ли файл.</returns>
        public static bool Exists(string path) => System.IO.File.Exists(path);
    }
}

using System.Reflection;
using System.Reflection.Emit;
using GoEngine.App.Composition;
using GoEngine.App.Views;

namespace GoEngine.App.Tests;

/// <summary>Запрет сервис-локатора в видах и моделях представления (backend.md, п. 6).</summary>
/// <remarks>
/// Зависимости приходят конструктором: <see cref="IServiceProvider"/> и вызовы
/// <see cref="AppComposition.Resolve{T}"/> в видах и моделях прячут сборку зависимостей.
/// Платформенные статические свойства <c>App.*</c> этим тестом не запрещаются: по backend.md
/// их задают головы, а фабрики читают в момент разрешения.
/// </remarks>
public sealed class ServiceLocatorBoundaryTests
{
    /// <summary>Описание кодов IL: нужно, чтобы пропускать операнды и находить вызовы.</summary>
    private static readonly Dictionary<ushort, OpCode> OpCodeByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!)
        .ToDictionary(static opCode => unchecked((ushort)opCode.Value));

    [Fact]
    public void Виды_И_Модели_Не_Пользуются_Сервис_Локатором()
    {
        var uiTypes = typeof(ShellView).Assembly.GetTypes()
            .Where(static type => IsUiType(type))
            .ToArray();

        Assert.Empty(ServiceLocatorViolations(uiTypes));
    }

    [Fact]
    public void Проверка_Локатора_Ловит_Провайдер_И_Вызовы()
    {
        var violations = ServiceLocatorViolations([typeof(LocatorProbe)]);

        Assert.Contains(violations, static violation => violation.Contains("AppComposition.Resolve", StringComparison.Ordinal));
        Assert.Contains(violations, static violation => violation.Contains("IServiceProvider.GetService", StringComparison.Ordinal));
        Assert.Contains(violations, static violation => violation.Contains("Provider", StringComparison.Ordinal));
    }

    [Fact]
    public void Проверка_Локатора_Ловит_Вызовы_В_Async_Методе_И_Лямбде()
    {
        // Регрессия F4: код async-метода живёт в MoveNext сгенерированной state machine,
        // а лямбды — в compiler-generated классах; пропуск этих типов и методов делал проверку слепой.
        var violations = ServiceLocatorViolations([typeof(LocatorProbe)]);

        Assert.Contains(
            violations,
            static violation => violation.Contains("<ResolveAsync>d__", StringComparison.Ordinal)
                && violation.Contains("MoveNext", StringComparison.Ordinal)
                && violation.Contains("AppComposition.Resolve", StringComparison.Ordinal));
        Assert.Contains(
            violations,
            static violation => violation.Contains("FromCapturedProviderLambda", StringComparison.Ordinal)
                && violation.Contains("IServiceProvider.GetService", StringComparison.Ordinal));
    }

    [Fact]
    public void Проверка_Локатора_Падает_На_Неизвестном_Опкоде()
    {
        // Регрессия F4: неизвестный опкод раньше обрывал разбор IL молча, и метод выпадал из проверки.
        var method = typeof(LocatorProbe).GetMethod(
            nameof(LocatorProbe.Resolve),
            BindingFlags.Public | BindingFlags.Static)!;

        var exception = Assert.Throws<InvalidOperationException>(
            () => CallViolations(typeof(LocatorProbe), method, [0xFE, 0xFF], method.Module, null, null).ToArray());

        Assert.Contains("опкод", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("FEFF", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Проверка_Локатора_Ловит_Вызовы_В_Типе_С_Именем_XamlClosure()
    {
        // Регрессия F4: пропуск всего типа XamlClosure_* скрывал бы нарушение в его коде;
        // исключением должна быть только служебная сигнатура разметки, а не весь тип.
        var violations = ServiceLocatorViolations([typeof(XamlClosure_Probe)]);

        Assert.Contains(
            violations,
            static violation => violation.Contains("XamlClosure_Probe.Resolve", StringComparison.Ordinal)
                && violation.Contains("AppComposition.Resolve", StringComparison.Ordinal));
    }

    /// <summary>Проверяет, что пространство имён относится к видам или моделям представления.</summary>
    /// <param name="nameSpace">Пространство имён типа.</param>
    /// <returns><c>true</c> для <c>GoEngine.App.Views</c> и <c>GoEngine.App.ViewModels</c>.</returns>
    private static bool IsUiNamespace(string? nameSpace) =>
        nameSpace is not null
        && (nameSpace == "GoEngine.App.Views"
            || nameSpace.StartsWith("GoEngine.App.Views.", StringComparison.Ordinal)
            || nameSpace == "GoEngine.App.ViewModels"
            || nameSpace.StartsWith("GoEngine.App.ViewModels.", StringComparison.Ordinal));

    /// <summary>Проверяет, что тип объявлен в видах или моделях либо вложен в такой тип.</summary>
    /// <param name="type">Проверяемый тип.</param>
    /// <returns><c>true</c>, если тип или один из объемлющих типов принадлежит интерфейсному слою.</returns>
    /// <remarks>
    /// У compiler-generated вложенных типов (state machine async-метода, замыкание лямбды)
    /// <see cref="Type.Namespace"/> может не заполняться, поэтому пространство имён ищется
    /// по цепочке <see cref="Type.DeclaringType"/>.
    /// </remarks>
    private static bool IsUiType(Type type)
    {
        for (var current = type; current is not null; current = current.DeclaringType)
        {
            if (IsUiNamespace(current.Namespace))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Собирает нарушения запрета сервис-локатора в заданных типах.</summary>
    /// <param name="types">Проверяемые типы.</param>
    /// <returns>Список нарушений или пустой массив.</returns>
    /// <remarks>
    /// Вложенные типы обходятся вместе с исходными: код async-методов и лямбд компилятор
    /// переносит в сгенерированные state machine и классы замыканий, и пропуск этих типов
    /// скрывал бы вызовы контейнера (регрессия F4).
    /// </remarks>
    private static string[] ServiceLocatorViolations(IEnumerable<Type> types)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        List<string> violations = [];

        foreach (var type in types.SelectMany(IncludeNestedTypes))
        {
            if (ContainsServiceType(type.BaseType) || type.GetInterfaces().Any(ContainsServiceType))
            {
                violations.Add($"{type.FullName}: тип зависит от контейнера");
            }

            foreach (var field in type.GetFields(flags))
            {
                if (ContainsServiceType(field.FieldType))
                {
                    violations.Add($"{type.FullName}.{field.Name}: поле контейнера");
                }
            }

            foreach (var property in type.GetProperties(flags))
            {
                if (ContainsServiceType(property.PropertyType)
                    || property.GetIndexParameters().Any(static parameter => ContainsServiceType(parameter.ParameterType)))
                {
                    violations.Add($"{type.FullName}.{property.Name}: свойство контейнера");
                }
            }

            foreach (var method in type.GetMethods(flags))
            {
                if (IsXamlInfrastructure(method))
                {
                    continue;
                }

                if (!IsXamlClosureBuilder(method)
                    && (ContainsServiceType(method.ReturnType)
                        || method.GetParameters().Any(static parameter => ContainsServiceType(parameter.ParameterType))))
                {
                    violations.Add($"{type.FullName}.{method.Name}: сигнатура контейнера");
                }

                violations.AddRange(CallViolations(type, method));
            }

            foreach (var constructor in type.GetConstructors(flags))
            {
                if (IsXamlInfrastructure(constructor))
                {
                    continue;
                }

                if (constructor.GetParameters().Any(static parameter => ContainsServiceType(parameter.ParameterType)))
                {
                    violations.Add($"{type.FullName}.{constructor.Name}: параметр контейнера");
                }

                violations.AddRange(CallViolations(type, constructor));
            }
        }

        return [.. violations.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>Перечисляет тип и все вложенные в него типы на любую глубину.</summary>
    /// <param name="type">Исходный тип.</param>
    /// <returns>Тип и его вложенные типы.</returns>
    private static IEnumerable<Type> IncludeNestedTypes(Type type)
    {
        yield return type;

        foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
        {
            foreach (var descendant in IncludeNestedTypes(nested))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>Проверяет, что метод сгенерирован компилятором разметки Avalonia.</summary>
    /// <param name="method">Проверяемый метод или конструктор.</param>
    /// <returns><c>true</c> для служебных методов разметки.</returns>
    /// <remarks>
    /// Компилятор Avalonia XAML генерирует <c>!XamlIlPopulate(IServiceProvider, …)</c> для каждого
    /// вида и <c>CreateContext(IServiceProvider)</c> в классах <c>XamlClosure_N</c>: это
    /// инфраструктура разметки, а не сервис-локатор в коде вида. Пропуск всего типа
    /// <c>XamlClosure_N</c> скрывал бы нарушение в остальных его методах, поэтому исключаются
    /// только методы с ожидаемой сигнатурой. Остальные compiler-generated методы (лямбды
    /// <c>&lt;...&gt;b__…</c> и <c>MoveNext</c> async-методов) обязаны проверяться: иначе вызов
    /// контейнера в них остаётся незамеченным (регрессия F4).
    /// </remarks>
    private static bool IsXamlInfrastructure(MethodBase method) =>
        method.Name.StartsWith('!') || IsXamlClosureCreateContext(method);

    /// <summary>Проверяет, что метод создаёт контекст замыкания разметки.</summary>
    /// <param name="method">Проверяемый метод.</param>
    /// <returns><c>true</c> для <c>CreateContext(IServiceProvider)</c> внутри <c>XamlClosure_N</c>.</returns>
    private static bool IsXamlClosureCreateContext(MethodBase method) =>
        string.Equals(method.Name, "CreateContext", StringComparison.Ordinal)
        && HasXamlClosureSignature(method);

    /// <summary>Проверяет, что метод — построитель разметки из замыкания.</summary>
    /// <param name="method">Проверяемый метод.</param>
    /// <returns><c>true</c> для <c>Build_N(IServiceProvider)</c> внутри <c>XamlClosure_N</c>.</returns>
    /// <remarks>
    /// Сигнатура такого метода содержит <see cref="IServiceProvider"/>, но это сервисы
    /// компилятора разметки, а не зависимости вида; сам код метода остаётся под проверкой вызовов.
    /// </remarks>
    private static bool IsXamlClosureBuilder(MethodBase method) =>
        method.Name.StartsWith("Build_", StringComparison.Ordinal)
        && HasXamlClosureSignature(method);

    /// <summary>Проверяет сигнатуру служебного метода замыкания разметки.</summary>
    /// <param name="method">Проверяемый метод.</param>
    /// <returns><c>true</c> для статического метода <c>XamlClosure_N</c> с единственным
    /// <see cref="IServiceProvider"/> и непустым результатом.</returns>
    private static bool HasXamlClosureSignature(MethodBase method)
    {
        if (!method.IsStatic || method is not MethodInfo info || info.ReturnType == typeof(void))
        {
            return false;
        }

        var parameters = method.GetParameters();

        if (parameters.Length != 1 || parameters[0].ParameterType != typeof(IServiceProvider))
        {
            return false;
        }

        for (var current = method.DeclaringType; current is not null; current = current.DeclaringType)
        {
            if (current.Name.StartsWith("XamlClosure_", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Ищет <see cref="IServiceProvider"/> и типы DI в сигнатуре.</summary>
    /// <param name="type">Тип сигнатуры или <c>null</c>.</param>
    /// <returns><c>true</c>, если тип относится к контейнеру зависимостей.</returns>
    private static bool ContainsServiceType(Type? type)
    {
        if (type is null)
        {
            return false;
        }

        if (type == typeof(IServiceProvider))
        {
            return true;
        }

        if (type.Namespace is { } nameSpace
            && (nameSpace == "Microsoft.Extensions.DependencyInjection"
                || nameSpace.StartsWith("Microsoft.Extensions.DependencyInjection.", StringComparison.Ordinal)))
        {
            return true;
        }

        if (type.HasElementType && type.GetElementType() is { } element)
        {
            return ContainsServiceType(element);
        }

        return type.IsGenericType && type.GetGenericArguments().Any(ContainsServiceType);
    }

    /// <summary>Ищет в IL метода вызовы композиционного корня и контейнера.</summary>
    /// <param name="owner">Тип метода.</param>
    /// <param name="method">Проверяемый метод или конструктор.</param>
    /// <returns>Найденные нарушения.</returns>
    private static IEnumerable<string> CallViolations(Type owner, MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();

        if (il is null)
        {
            yield break;
        }

        var typeArguments = owner.IsGenericType ? owner.GetGenericArguments() : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;

        foreach (var violation in CallViolations(owner, method, il, method.Module, typeArguments, methodArguments))
        {
            yield return violation;
        }
    }

    /// <summary>Разбирает заданный IL метода в поисках вызовов контейнера.</summary>
    /// <param name="owner">Тип метода.</param>
    /// <param name="method">Проверяемый метод или конструктор.</param>
    /// <param name="il">Байты IL метода.</param>
    /// <param name="module">Модуль метода для разрешения токенов.</param>
    /// <param name="typeArguments">Аргументы обобщённого типа или <c>null</c>.</param>
    /// <param name="methodArguments">Аргументы обобщённого метода или <c>null</c>.</param>
    /// <returns>Найденные нарушения.</returns>
    /// <exception cref="InvalidOperationException">В IL встретился неизвестный опкод или
    /// операнд: молча пропускать метод проверка не имеет права.</exception>
    /// <remarks>
    /// Вынесено отдельным методом, чтобы проверять разбор на заранее подготовленном IL,
    /// в том числе на неизвестном опкоде: молчаливый пропуск метода ослабил бы границу.
    /// </remarks>
    private static IEnumerable<string> CallViolations(
        Type owner,
        MethodBase method,
        byte[] il,
        Module module,
        Type[]? typeArguments,
        Type[]? methodArguments)
    {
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
                    $"Неизвестный опкод 0x{value:X4} в IL метода {owner.FullName}.{method.Name}: проверка сервис-локатора не может продолжить разбор.");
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
                    var token = BitConverter.ToInt32(il, position);
                    position += 4;
                    var target = module.ResolveMethod(token, typeArguments, methodArguments);

                    if (target is not null && IsForbiddenCall(target))
                    {
                        yield return $"{owner.FullName}.{method.Name} -> {target.DeclaringType?.FullName}.{target.Name}";
                    }

                    break;

                case OperandType.InlineField:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                    position += 4;
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Неизвестный операнд {opCode.OperandType} опкода {opCode.Name} в IL метода {owner.FullName}.{method.Name}: проверка сервис-локатора не может продолжить разбор.");
            }
        }
    }

    /// <summary>Проверяет, что вызов получает зависимость в обход конструктора.</summary>
    /// <param name="target">Цель вызова.</param>
    /// <returns><c>true</c> для <c>AppComposition</c> и методов <c>IServiceProvider</c>.</returns>
    private static bool IsForbiddenCall(MethodBase target)
    {
        var declaring = target.DeclaringType;

        if (declaring?.FullName == "GoEngine.App.Composition.AppComposition")
        {
            return true;
        }

        if (target.Name is "GetService" or "GetRequiredService"
            && (declaring?.FullName == "System.IServiceProvider"
                || declaring?.Namespace is { } nameSpace
                && (nameSpace == "Microsoft.Extensions.DependencyInjection"
                    || nameSpace.StartsWith("Microsoft.Extensions.DependencyInjection.", StringComparison.Ordinal))))
        {
            return true;
        }

        return false;
    }

    /// <summary>Образец нарушения: получение зависимости из контейнера и провайдера.</summary>
    private sealed class LocatorProbe
    {
        /// <summary>Провайдер в сигнатуре свойства — нарушение.</summary>
        public IServiceProvider? Provider { get; }

        /// <summary>Разрешает оболочку через композиционный корень — нарушение.</summary>
        /// <returns>Оболочка.</returns>
        public static object Resolve() => AppComposition.Resolve<ShellView>();

        /// <summary>Берёт сервис из провайдера — нарушение.</summary>
        /// <param name="provider">Провайдер зависимостей.</param>
        /// <returns>Сервис или <c>null</c>.</returns>
        public static object? FromProvider(IServiceProvider provider) => provider.GetService(typeof(object));

        /// <summary>Разрешает оболочку после await — нарушение в state machine.</summary>
        /// <returns>Оболочка.</returns>
        public static async Task<object> ResolveAsync()
        {
            await Task.Yield();
            return AppComposition.Resolve<ShellView>();
        }

        /// <summary>Возвращает лямбду, берущую сервис из провайдера, — нарушение в замыкании.</summary>
        /// <param name="provider">Провайдер зависимостей.</param>
        /// <returns>Функция, вызывающая <see cref="IServiceProvider.GetService(Type)"/>.</returns>
        public static Func<object?> FromCapturedProviderLambda(IServiceProvider provider) =>
            () => provider.GetService(typeof(object));
    }

    /// <summary>Образец нарушения во вложенном типе с именем замыкания разметки.</summary>
    private sealed class XamlClosure_Probe
    {
        /// <summary>Разрешает оболочку через композиционный корень — нарушение.</summary>
        /// <returns>Оболочка.</returns>
        public static object Resolve() => AppComposition.Resolve<ShellView>();
    }
}

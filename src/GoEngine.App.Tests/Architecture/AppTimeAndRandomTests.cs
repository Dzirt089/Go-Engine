using System.Reflection;
using System.Reflection.Emit;

namespace GoEngine.App.Tests;

/// <summary>Время и случайность в сборке App: только TimeProvider и явный Random из композиции.</summary>
/// <remarks>
/// <see cref="GoEngine.Tests"/> не ссылается на App по архитектурной границе, поэтому проверка
/// сборки App живёт здесь. Ловятся <c>DateTime.Now/UtcNow/Today</c>, <c>DateTimeOffset</c>,
/// <c>Stopwatch</c>, <c>Random.Shared</c> и <c>new Random()</c> вне композиционного корня.
/// </remarks>
public sealed class AppTimeAndRandomTests
{
    private const string CompositionRoot = "GoEngine.App.Composition.AppComposition";

    private static readonly Dictionary<ushort, OpCode> OpCodeByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!)
        .ToDictionary(static opCode => unchecked((ushort)opCode.Value));

    /// <summary>App не читает время напрямую и не берёт общий Random.</summary>
    [Fact]
    public void App_Не_Читает_Время_И_Не_Берёт_Random_Shared()
    {
        var violations = CallsInAssembly(typeof(GoEngine.App.Composition.AppComposition).Assembly)
            .Where(static call => IsTimeCall(call) || IsRandomShared(call))
            .Select(static call => $"{call.Owner} -> {call.TargetType}.{call.TargetMember}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(violations);
    }

    /// <summary>Безseed-овый Random создаётся только в композиционном корне; seeded допустим явно.</summary>
    /// <remarks>
    /// <c>CalibrationRunner</c> создаёт <c>new Random(seed)</c> с явным seed партии — прогон
    /// воспроизводим, поэтому такой конструктор не скрытый источник случайности. Запрещены
    /// <c>Random.Shared</c> и <c>new Random()</c> без seed вне композиционного корня.
    /// </remarks>
    [Fact]
    public void App_Создаёт_Random_Только_В_Корне_Композиции()
    {
        var violations = CallsInAssembly(typeof(GoEngine.App.Composition.AppComposition).Assembly)
            .Where(static call => call.TargetType == "System.Random"
                && call.TargetMember == ".ctor"
                && call.TargetParameters.Length == 0
                && call.Owner != CompositionRoot)
            .Select(static call => $"{call.Owner} -> {call.TargetType}.{call.TargetMember}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(violations);
    }

    /// <summary>Сканер ловит запрещённые вызовы времени и Random в образце.</summary>
    [Fact]
    public void Проверка_Времени_И_Random_Ловит_Запрещённые_Вызовы()
    {
        var calls = CallsInTypes(typeof(Probe));

        Assert.Contains(calls, static call => call.TargetType == "System.DateTime" && call.TargetMember == "get_UtcNow");
        Assert.Contains(calls, static call => call.TargetType == "System.Random" && call.TargetMember == "get_Shared");
        Assert.Contains(calls, static call => call.TargetType == "System.Random"
            && call.TargetMember == ".ctor"
            && call.TargetParameters.Length == 0);
        Assert.Contains(calls, static call => call.TargetType == "System.Random"
            && call.TargetMember == ".ctor"
            && call.TargetParameters == "System.Int32");
        Assert.Contains(calls, static call => call.TargetType == "System.Diagnostics.Stopwatch");
    }

    /// <summary>В сборке App нет собственного нативного кода.</summary>
    [Fact]
    public void App_Не_Содержит_Нативного_Кода()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var violations = typeof(GoEngine.App.Composition.AppComposition).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(flags).Cast<MethodBase>().Concat(type.GetConstructors(flags)))
            .Where(static method => (method.Attributes & MethodAttributes.PinvokeImpl) != 0
                || (method.MethodImplementationFlags & MethodImplAttributes.InternalCall) != 0
                || (method.MethodImplementationFlags & MethodImplAttributes.Native) != 0)
            .Select(static method => $"{method.DeclaringType?.FullName}.{method.Name}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(violations);
    }

    private static bool IsTimeCall(Call call) => call.TargetType switch
    {
        "System.DateTime" or "System.DateTimeOffset" => call.TargetMember is "get_Now" or "get_UtcNow" or "get_Today",
        "System.Diagnostics.Stopwatch" => true,
        _ => false
    };

    private static bool IsRandomShared(Call call) =>
        call.TargetType == "System.Random" && call.TargetMember == "get_Shared";

    private static Call[] CallsInAssembly(Assembly assembly) => CallsInTypes([.. assembly.GetTypes()]);

    private static Call[] CallsInTypes(params Type[] types)
    {
        var cache = new Dictionary<(Module, int), Target?>();
        List<Call> calls = [];

        foreach (var type in types)
        {
            CollectTypeCalls(type, cache, calls);
        }

        return [.. calls];
    }

    private static void CollectTypeCalls(
        Type type,
        Dictionary<(Module, int), Target?> cache,
        List<Call> calls)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var method in type.GetMethods(flags))
        {
            CollectMethodCalls(type, method, cache, calls);
        }

        List<MethodBase> constructors = [.. type.GetConstructors(flags)];

        if (type.TypeInitializer is { } initializer && !constructors.Contains(initializer))
        {
            constructors.Add(initializer);
        }

        foreach (var constructor in constructors)
        {
            CollectMethodCalls(type, constructor, cache, calls);
        }
    }

    private static void CollectMethodCalls(
        Type owner,
        MethodBase method,
        Dictionary<(Module, int), Target?> cache,
        List<Call> calls)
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
        var ownerName = owner.FullName ?? owner.Name;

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

                    if (target is { } resolved)
                    {
                        calls.Add(new Call(ownerName, resolved.TypeName, resolved.MemberName, resolved.ParameterList));
                    }

                    break;

                default:
                    throw new InvalidOperationException(
                        $"Необработанный операнд {opCode.OperandType} в методе {method.DeclaringType?.FullName}.{method.Name}.");
            }
        }
    }

    private static Type[]? TypeArguments(Type type)
    {
        if (!type.IsGenericType)
        {
            return null;
        }

        var arguments = type.GetGenericArguments();

        return arguments.Length > 0 ? arguments : null;
    }

    private static Target? ResolveTarget(
        Module module,
        int token,
        OperandType operandType,
        Type[]? typeArguments,
        Type[]? methodArguments,
        Dictionary<(Module, int), Target?> cache)
    {
        var cacheable = typeArguments is null && methodArguments is null;
        var key = (module, token);

        if (cacheable && cache.TryGetValue(key, out var cached))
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

        Target? target = member switch
        {
            MethodBase resolvedMethod when resolvedMethod.DeclaringType is { } declaring =>
                new Target(
                    declaring.FullName ?? declaring.Name,
                    resolvedMethod.Name,
                    string.Join(", ", resolvedMethod.GetParameters().Select(static p => p.ParameterType.FullName ?? p.ParameterType.Name))),
            FieldInfo resolvedField when resolvedField.DeclaringType is { } declaring =>
                new Target(declaring.FullName ?? declaring.Name, resolvedField.Name, string.Empty),
            _ => null
        };

        if (cacheable)
        {
            cache[key] = target;
        }

        return target;
    }

    private sealed record Call(string Owner, string TargetType, string TargetMember, string TargetParameters);

    private readonly record struct Target(string TypeName, string MemberName, string ParameterList);

    private static class Probe
    {
        public static DateTime Utc() => DateTime.UtcNow;

        public static Random Shared() => Random.Shared;

        public static Random Create() => new();

        public static Random CreateSeeded() => new(7);

        public static System.Diagnostics.Stopwatch Watch() => System.Diagnostics.Stopwatch.StartNew();
    }
}

using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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

    /// <summary>Сборки движка, для которых проверяются общие машинные правила.</summary>
    private static readonly Assembly[] EngineAssemblies =
    [
        typeof(Board).Assembly,
        typeof(MctsMoveSelector).Assembly,
        typeof(ProblemLibrary).Assembly,
        typeof(MultiplayerOptions).Assembly,
        typeof(OnnxEvaluator).Assembly
    ];

    /// <summary>Префикс сборок логирования: в Core и AI логов быть не должно.</summary>
    private const string LoggingAssemblyPrefix = "Microsoft.Extensions.Logging";

    /// <summary>Граница «буфер» в публичном API: векторы признаков и логитов модели.</summary>
    private static readonly Type BufferElementType = typeof(float);

    /// <summary>Таблица кодов IL: строится один раз по полям <see cref="OpCodes"/>.</summary>
    private static readonly Dictionary<ushort, OpCode> OpCodeByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!)
        .ToDictionary(static opCode => unchecked((ushort)opCode.Value));

    /// <summary>Core ссылается только на BCL (System.*, mscorlib, netstandard, System.Private.CoreLib).</summary>
    [Fact]
    public void Core_Ссылается_Только_На_Базовую_Библиотеку()
    {
        Assert.Empty(UnexpectedReferences(typeof(Board).Assembly));
    }

    /// <summary>Проверка белого списка ловит ссылку на сборку вне разрешённых.</summary>
    [Fact]
    public void Проверка_Ссылок_Ловит_Сборку_Вне_Белого_Списка()
    {
        var violations = UnexpectedReferences(typeof(LayerBoundaryTests).Assembly, "GoEngine.Core");

        Assert.Contains(violations, static name => name.StartsWith("xunit", StringComparison.Ordinal));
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
        Assert.Empty(UnexpectedReferences(typeof(MctsMoveSelector).Assembly, "GoEngine.Core"));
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
        Assert.Empty(UnexpectedReferences(typeof(ProblemLibrary).Assembly, "GoEngine.Core", "GoEngine.AI"));
    }

    [Fact]
    public void Problems_Не_Ссылается_На_Библиотеки_Интерфейса()
    {
        var ui = Referenced(typeof(ProblemLibrary).Assembly).Where(IsUiAssembly);

        Assert.Empty(ui);
    }

    [Fact]
    public void AI_Onnx_Ссылается_Только_На_Core_AI_И_ONNX_Runtime()
    {
        Assert.Empty(UnexpectedReferences(
            typeof(OnnxEvaluator).Assembly,
            "GoEngine.Core",
            "GoEngine.AI",
            "Microsoft.ML.OnnxRuntime"));
    }

    [Fact]
    public void Multiplayer_Ссылается_Только_На_Core()
    {
        Assert.Empty(UnexpectedReferences(typeof(MultiplayerOptions).Assembly, "GoEngine.Core"));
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

    /// <summary>Внутренний член с потоком в сигнатуре обязан попадать в проверку.</summary>
    [Fact]
    public void Типы_Сигнатур_Ловят_Внутренний_Член()
    {
        Assert.Contains(typeof(System.IO.Stream), SignatureTypes(typeof(InternalMemberProbe)));
    }

    /// <summary>Неэкспортируемый тип с потоком в сигнатуре обязан попадать в проверку сборки.</summary>
    [Fact]
    public void Сигнатуры_Сборки_Ловят_Внутренний_Тип()
    {
        Assert.False(typeof(InternalSignatureProbe).IsVisible);
        Assert.Contains("System.IO.Stream", FileTypesInPublicApi(typeof(InternalSignatureProbe).Assembly));
    }

    /// <summary>Типы сигнатур обязаны обходиться по базовым типам и интерфейсам.</summary>
    [Fact]
    public void Типы_Сигнатур_Читают_Интерфейсы()
    {
        Assert.Contains(typeof(System.IO.Stream), SignatureTypes(typeof(InterfaceProbe)));
    }

    /// <summary>Generic-аргумент с потоком в теле метода обязан ловиться проверкой IL.</summary>
    [Fact]
    public void Проверка_Il_Ловит_Generic_Аргумент_С_Потоком()
    {
        var calls = IoCallsInType(typeof(StreamListProbe));

        Assert.Contains(calls, static call => call.Contains("System.IO.Stream", StringComparison.Ordinal));
    }

    /// <summary>Кэш IL не должен путать один токен в разных generic-контекстах.</summary>
    [Fact]
    public void Проверка_Il_Учитывает_Generic_Контекст_Токена()
    {
        var calls = IoCallsInTypes(
            typeof(GenericBodyProbe<>).MakeGenericType(typeof(string)),
            typeof(GenericBodyProbe<>).MakeGenericType(typeof(System.IO.Stream)));

        Assert.Contains(calls, static call => call.Contains("System.IO.Stream", StringComparison.Ordinal));
    }

    /// <summary>Чтение файла по пути под именем LoadEmbedded не является чтением ресурса.</summary>
    [Fact]
    public void LoadEmbedded_С_Путём_Является_Нарушением()
    {
        var violations = FileAccessViolations(typeof(GoEngine.Problems.ProblemPathResourceProbe).Assembly);

        Assert.Contains(
            violations,
            static violation => violation.Contains("GoEngine.Problems.ProblemPathResourceProbe.LoadEmbedded", StringComparison.Ordinal)
                && violation.Contains("System.IO.StreamReader..ctor(System.String)", StringComparison.Ordinal));
    }

    /// <summary>Чтение встроенного ресурса через StreamReader(Stream) остаётся разрешённым.</summary>
    [Fact]
    public void LoadEmbedded_С_Потоком_Разрешён()
    {
        var violations = FileAccessViolations(typeof(GoEngine.Problems.ProblemStreamResourceProbe).Assembly);

        Assert.DoesNotContain(
            violations,
            static violation => violation.Contains("ProblemStreamResourceProbe.LoadEmbedded", StringComparison.Ordinal));
    }

    /// <summary>Core не пишет логи и не тянет логирующие сборки (стоп-лист, AGENTS.md).</summary>
    [Fact]
    public void Core_Не_Пишет_Логи_И_Не_Ссылается_На_Логгеры()
    {
        var violations = LoggingViolations(typeof(Board).Assembly);

        Assert.Empty(violations);
    }

    /// <summary>AI не пишет логи и не тянет логирующие сборки (стоп-лист, AGENTS.md).</summary>
    [Fact]
    public void AI_Не_Пишет_Логи_И_Не_Ссылается_На_Логгеры()
    {
        var violations = LoggingViolations(typeof(MctsMoveSelector).Assembly);

        Assert.Empty(violations);
    }

    /// <summary>Problems не пишет логи и не тянет логирующие сборки.</summary>
    [Fact]
    public void Problems_Не_Пишет_Логи_И_Не_Ссылается_На_Логгеры()
    {
        var violations = LoggingViolations(typeof(ProblemLibrary).Assembly);

        Assert.Empty(violations);
    }

    /// <summary>Multiplayer не пишет логи и не тянет логирующие сборки.</summary>
    [Fact]
    public void Multiplayer_Не_Пишет_Логи_И_Не_Ссылается_На_Логгеры()
    {
        var violations = LoggingViolations(typeof(MultiplayerOptions).Assembly);

        Assert.Empty(violations);
    }

    /// <summary>Core не читает время напрямую и не создаёт Random в обход инъекции.</summary>
    [Fact]
    public void Core_Не_Читает_Время_И_Не_Создаёт_Random()
    {
        var violations = TimeAndRandomViolations(typeof(Board).Assembly);

        Assert.Empty(violations);
    }

    /// <summary>AI не читает время напрямую и не создаёт Random в обход инъекции.</summary>
    [Fact]
    public void AI_Не_Читает_Время_И_Не_Создаёт_Random()
    {
        var violations = TimeAndRandomViolations(typeof(MctsMoveSelector).Assembly);

        Assert.Empty(violations);
    }

    /// <summary>Problems не читает время напрямую и не создаёт Random в обход инъекции.</summary>
    [Fact]
    public void Problems_Не_Читает_Время_И_Не_Создаёт_Random()
    {
        var violations = TimeAndRandomViolations(typeof(ProblemLibrary).Assembly);

        Assert.Empty(violations);
    }

    /// <summary>Multiplayer не читает время напрямую и не создаёт Random в обход инъекции.</summary>
    [Fact]
    public void Multiplayer_Не_Читает_Время_И_Не_Создаёт_Random()
    {
        var violations = TimeAndRandomViolations(typeof(MultiplayerOptions).Assembly);

        Assert.Empty(violations);
    }

    /// <summary>AI.Onnx не читает время напрямую и не создаёт Random в обход инъекции.</summary>
    [Fact]
    public void AI_Onnx_Не_Читает_Время_И_Не_Создаёт_Random()
    {
        var violations = TimeAndRandomViolations(typeof(OnnxEvaluator).Assembly);

        Assert.Empty(violations);
    }

    /// <summary>Сканер нативного кода ловит P/Invoke и InternalCall без IL-тела.</summary>
    [Fact]
    public void Проверка_Нативного_Кода_Ловит_PInvoke_И_InternalCall()
    {
        var violations = NativeViolations([typeof(PInvokeProbe), typeof(InternalCallProbe)]);

        Assert.Contains(violations, static violation => violation.Contains("PInvokeProbe.GetCurrentProcessId", StringComparison.Ordinal));
        Assert.Contains(violations, static violation => violation.Contains("InternalCallProbe.NativeCall", StringComparison.Ordinal));
    }

    /// <summary>В слоях движка нет нативного кода: платформенные вызовы живут в головах.</summary>
    [Fact]
    public void Слои_Движка_Не_Содержат_Нативного_Кода()
    {
        var violations = EngineAssemblies
            .SelectMany(static assembly => NativeViolations(assembly.GetTypes()))
            .ToArray();

        Assert.Empty(violations);
    }

    /// <summary>Публичный API слоёв не отдаёт изменяемые List&lt;T&gt;, только IReadOnlyList.</summary>
    [Fact]
    public void Слои_Не_Отдают_List_Из_Публичного_API()
    {
        var violations = EngineAssemblies
            .SelectMany(static assembly => ListApiViolations(VisibleApiTypes(assembly)))
            .ToArray();

        Assert.Empty(violations);
    }

    /// <summary>Публичный API слоёв не отдаёт массивы, кроме params и буферов float.</summary>
    [Fact]
    public void Слои_Не_Отдают_Массивы_Из_Публичного_API_Кроме_Буферов_И_Params()
    {
        var violations = EngineAssemblies
            .SelectMany(static assembly => ArrayApiViolations(VisibleApiTypes(assembly)))
            .ToArray();

        Assert.Empty(violations);
    }

    /// <summary>Публичные поля-состояния запрещены; константы допустимы.</summary>
    [Fact]
    public void Слои_Не_Открывают_Публичные_Поля()
    {
        var violations = EngineAssemblies
            .SelectMany(static assembly => PublicFieldViolations(VisibleApiTypes(assembly)))
            .ToArray();

        Assert.Empty(violations);
    }

    /// <summary>В слоях движка нет enum: доменные перечисления строятся на Enumeration.</summary>
    [Fact]
    public void Слои_Не_Объявляют_Enum()
    {
        var violations = EngineAssemblies
            .SelectMany(static assembly => EnumViolations(assembly.GetTypes()))
            .ToArray();

        Assert.Empty(violations);
    }

    /// <summary>Доменные типы остаются Enumeration, а не enum.</summary>
    /// <param name="type">Проверяемый доменный тип.</param>
    [Theory]
    [InlineData(typeof(StoneColor))]
    [InlineData(typeof(MoveType))]
    [InlineData(typeof(GameStatus))]
    [InlineData(typeof(DifficultyLevel))]
    public void Доменный_Тип_Не_Является_Enum(Type type)
    {
        Assert.False(type.IsEnum);
    }

    /// <summary>Доска и слои не держат многомерные массивы, кроме таблицы Zobrist в Core.</summary>
    [Fact]
    public void Слои_Не_Держат_Многомерные_Массивы_Кроме_Таблицы_Zobrist()
    {
        var violations = EngineAssemblies
            .SelectMany(static assembly => MultiDimensionalArrayViolations(assembly.GetTypes()))
            .ToArray();

        Assert.Empty(violations);
    }

    /// <summary>Проверка логов ловит вывод в консоль в теле метода.</summary>
    [Fact]
    public void Проверка_Логов_Ловит_Вывод_В_Консоль()
    {
        var calls = MatchingCallsInTypes(IsLoggingCall, typeof(ConsoleLoggingProbe));

        Assert.Contains(calls, static call => call.Contains("System.Console.WriteLine", StringComparison.Ordinal));
    }

    /// <summary>Сборка логирования узнаётся по имени или префиксу, но не по похожему имени.</summary>
    /// <param name="name">Простое имя сборки.</param>
    /// <param name="expected">Ожидаемый признак логирующей сборки.</param>
    [Theory]
    [InlineData("Microsoft.Extensions.Logging", true)]
    [InlineData("Microsoft.Extensions.Logging.Abstractions", true)]
    [InlineData("Microsoft.Extensions.Logging.Console", true)]
    [InlineData("Microsoft.Extensions.LoggingLike", false)]
    [InlineData("GoEngine.Core", false)]
    public void Сборка_Логгеров_Узнаётся_ПоПрефиксу(string name, bool expected)
    {
        Assert.Equal(expected, IsLoggingAssembly(name));
    }

    /// <summary>Проверка времени ловит DateTime и Stopwatch в теле метода.</summary>
    [Fact]
    public void Проверка_Времени_Ловит_DateTime_И_Stopwatch()
    {
        var calls = MatchingCallsInTypes(IsTimeOrRandomCall, typeof(TimeProbe));

        Assert.Contains(calls, static call => call.Contains("System.DateTime.get_Now", StringComparison.Ordinal));
        Assert.Contains(calls, static call => call.Contains("System.DateTime.get_UtcNow", StringComparison.Ordinal));
        Assert.Contains(calls, static call => call.Contains("System.Diagnostics.Stopwatch.StartNew", StringComparison.Ordinal));
        Assert.Contains(calls, static call => call.Contains("System.Diagnostics.Stopwatch..ctor", StringComparison.Ordinal));
    }

    /// <summary>Проверка случайности ловит new Random() и Random.Shared.</summary>
    [Fact]
    public void Проверка_Случайности_Ловит_Random()
    {
        var calls = MatchingCallsInTypes(IsTimeOrRandomCall, typeof(RandomProbe));

        Assert.Contains(calls, static call => call.Contains("System.Random..ctor", StringComparison.Ordinal));
        Assert.Contains(calls, static call => call.Contains("System.Random.get_Shared", StringComparison.Ordinal));
    }

    /// <summary>Проверка API ловит List в сигнатуре.</summary>
    [Fact]
    public void Проверка_API_Ловит_List_В_Сигнатуре()
    {
        var violations = ListApiViolations([typeof(ListApiProbe)]);

        Assert.Contains(violations, static violation => violation.Contains("ListApiProbe.Names", StringComparison.Ordinal));
    }

    /// <summary>Проверка API ловит массив, но пропускает params и буфер float.</summary>
    [Fact]
    public void Проверка_API_Ловит_Массив_И_Пропускает_Params_И_Буфер()
    {
        var violations = ArrayApiViolations([typeof(ArrayApiProbe)]);

        Assert.Contains(violations, static violation => violation.Contains("ArrayApiProbe.Names", StringComparison.Ordinal));
        Assert.DoesNotContain(violations, static violation => violation.Contains("ArrayApiProbe.Count", StringComparison.Ordinal));
        Assert.DoesNotContain(violations, static violation => violation.Contains("ArrayApiProbe.Buffer", StringComparison.Ordinal));
    }

    /// <summary>Проверка полей ловит публичное поле-состояние, но не константу.</summary>
    [Fact]
    public void Проверка_Полей_Ловит_Публичное_Поле_Но_Не_Константу()
    {
        var violations = PublicFieldViolations([typeof(PublicFieldProbe)]);

        Assert.Contains(violations, static violation => violation.Contains("PublicFieldProbe.Value", StringComparison.Ordinal));
        Assert.DoesNotContain(violations, static violation => violation.Contains("PublicFieldProbe.Allowed", StringComparison.Ordinal));
    }

    /// <summary>Проверка enum ловит перечисление-образец.</summary>
    [Fact]
    public void Проверка_Enum_Ловит_Перечисление()
    {
        var violations = EnumViolations([typeof(EnumProbe)]);

        Assert.Contains(violations, static violation => violation.Contains("EnumProbe", StringComparison.Ordinal));
    }

    /// <summary>Проверка многомерных массивов ловит образец и не трогает обычную таблицу.</summary>
    [Fact]
    public void Проверка_Многомерных_Массивов_Ловит_Образец()
    {
        var violations = MultiDimensionalArrayViolations([typeof(MultiDimensionalArrayProbe)]);

        Assert.Contains(violations, static violation => violation.Contains("MultiDimensionalArrayProbe.Grid", StringComparison.Ordinal));
    }

    private static bool IsUiAssembly(string name) =>
        UiAssemblies.Any(prefix => string.Equals(name, prefix, StringComparison.Ordinal)
            || name.StartsWith(prefix + ".", StringComparison.Ordinal));

    /// <summary>Проверяет, что сборка относится к базовой библиотеке .NET.</summary>
    /// <param name="name">Простое имя сборки.</param>
    /// <returns><c>true</c> для System.*, mscorlib, netstandard и System.Private.CoreLib.</returns>
    private static bool IsBaseLibraryAssembly(string name) =>
        name is "mscorlib" or "netstandard" or "System.Private.CoreLib"
        || name == "System"
        || name.StartsWith("System.", StringComparison.Ordinal);

    /// <summary>Собирает ссылки на сборки вне белого списка слоя.</summary>
    /// <param name="assembly">Проверяемая сборка.</param>
    /// <param name="allowed">Разрешённые сборки помимо базовой библиотеки.</param>
    /// <returns>Имена запрещённых ссылок.</returns>
    private static string[] UnexpectedReferences(Assembly assembly, params string[] allowed)
    {
        HashSet<string> allowedSet = [.. allowed];

        return [.. Referenced(assembly)
            .Where(name => !IsBaseLibraryAssembly(name) && !allowedSet.Contains(name))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
    }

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

    /// <summary>Собирает типы ввода-вывода в сигнатурах всех типов и членов сборки.</summary>
    /// <param name="assembly">Проверяемая сборка.</param>
    /// <returns>Имена типов <c>System.IO</c>.</returns>
    /// <remarks>
    /// Проверяются все типы, включая внутренние и вложенные: граница слоя не зависит от видимости,
    /// иначе файловый тип прятался бы в приватном помощнике.
    /// </remarks>
    private static string[] FileTypesInPublicApi(Assembly assembly) =>
        assembly.GetTypes()
            .SelectMany(SignatureTypes)
            .Where(static type => IsIoNamespace(type.Namespace))
            .Select(static type => type.FullName ?? type.Name)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>Перечисляет типы, встречающиеся в подписях членов типа и его предков.</summary>
    /// <param name="type">Тип, чьи подписи читаются.</param>
    /// <returns>Все типы сигнатур, включая аргументы generic-типов, события, базовые типы и интерфейсы.</returns>
    private static IEnumerable<Type> SignatureTypes(Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var visited = new HashSet<Type>();
        var pending = new Stack<Type>();
        pending.Push(type);

        while (pending.Count > 0)
        {
            var current = pending.Pop();

            if (!visited.Add(current))
            {
                continue;
            }

            foreach (var nested in FlattenTypes(current))
            {
                yield return nested;
            }

            if (current.BaseType is { } baseType)
            {
                pending.Push(baseType);
            }

            foreach (var implemented in current.GetInterfaces())
            {
                pending.Push(implemented);
            }

            foreach (var member in current.GetMembers(flags))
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
            CollectTypeCalls(type, cache, calls, IsIoCall);
        }

        return [.. calls];
    }

    /// <summary>Собирает обращения к <c>System.IO</c> в телах методов одного типа.</summary>
    /// <param name="type">Проверяемый тип.</param>
    /// <returns>Строки вида «тип.метод -> тип.член».</returns>
    private static string[] IoCallsInType(Type type) => IoCallsInTypes(type);

    /// <summary>Собирает обращения к <c>System.IO</c> в телах методов типов с общим кэшем.</summary>
    /// <param name="types">Проверяемые типы.</param>
    /// <returns>Строки вида «тип.метод -> тип.член».</returns>
    private static string[] IoCallsInTypes(params Type[] types)
    {
        var cache = new Dictionary<(Module, int), TokenTarget?>();
        List<IoCall> calls = [];

        foreach (var type in types)
        {
            CollectTypeCalls(type, cache, calls, IsIoCall);
        }

        return calls
            .Select(static call => $"{call.Location} -> {call.Target}")
            .ToArray();
    }

    /// <summary>Признак цели IL: вызов или ссылка на пространство имён <c>System.IO</c>.</summary>
    /// <param name="target">Разрешённая цель токена.</param>
    /// <returns><c>true</c>, если цель относится к файловому вводу-выводу.</returns>
    private static bool IsIoCall(TokenTarget target) =>
        target.TargetNamespaces.Any(static nameSpace => IsIoNamespace(nameSpace));

    /// <summary>Собирает цели вызовов в IL всех типов сборки по предикату.</summary>
    /// <param name="assembly">Проверяемая сборка.</param>
    /// <param name="matches">Предикат цели.</param>
    /// <returns>Строки вида «тип.член».</returns>
    private static string[] MatchingCallsInAssembly(Assembly assembly, Func<TokenTarget, bool> matches)
    {
        var cache = new Dictionary<(Module, int), TokenTarget?>();
        List<IoCall> calls = [];

        foreach (var type in assembly.GetTypes())
        {
            CollectTypeCalls(type, cache, calls, matches);
        }

        return [.. calls.Select(static call => call.Target)];
    }

    /// <summary>Собирает цели вызовов в IL заданных типов по предикату.</summary>
    /// <param name="matches">Предикат цели.</param>
    /// <param name="types">Проверяемые типы.</param>
    /// <returns>Строки вида «тип.член».</returns>
    private static string[] MatchingCallsInTypes(Func<TokenTarget, bool> matches, params Type[] types)
    {
        var cache = new Dictionary<(Module, int), TokenTarget?>();
        List<IoCall> calls = [];

        foreach (var type in types)
        {
            CollectTypeCalls(type, cache, calls, matches);
        }

        return [.. calls.Select(static call => call.Target)];
    }

    /// <summary>Обходит методы, конструкторы и статический инициализатор типа.</summary>
    /// <param name="type">Проверяемый тип.</param>
    /// <param name="cache">Кэш разобранных токенов.</param>
    /// <param name="calls">Список найденных обращений.</param>
    /// <param name="matches">Предикат цели обращения.</param>
    private static void CollectTypeCalls(
        Type type,
        Dictionary<(Module, int), TokenTarget?> cache,
        List<IoCall> calls,
        Func<TokenTarget, bool> matches)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var method in type.GetMethods(flags))
        {
            CollectMethodCalls(type, method, cache, calls, matches);
        }

        List<MethodBase> constructors = [.. type.GetConstructors(flags)];

        if (type.TypeInitializer is { } initializer && !constructors.Contains(initializer))
        {
            constructors.Add(initializer);
        }

        foreach (var constructor in constructors)
        {
            CollectMethodCalls(type, constructor, cache, calls, matches);
        }
    }

    /// <summary>Разбирает IL метода и находит обращения, подходящие под предикат.</summary>
    /// <param name="owner">Тип, которому принадлежит метод.</param>
    /// <param name="method">Проверяемый метод.</param>
    /// <param name="cache">Кэш разобранных токенов.</param>
    /// <param name="calls">Список найденных обращений.</param>
    /// <param name="matches">Предикат цели обращения.</param>
    private static void CollectMethodCalls(
        Type owner,
        MethodBase method,
        Dictionary<(Module, int), TokenTarget?> cache,
        List<IoCall> calls,
        Func<TokenTarget, bool> matches)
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

                    if (target is { } resolved && matches(resolved))
                    {
                        calls.Add(new IoCall(owner, method, resolved.TypeName, resolved.MemberName, resolved.ParameterList));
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
        // Токен в generic-типе или generic-методе разрешается с подстановкой аргументов:
        // один и тот же токен в разных контекстах даёт разные типы, поэтому такие токены не кэшируем.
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

        TokenTarget? target = member switch
        {
            MethodBase resolvedMethod when resolvedMethod.DeclaringType is { } declaring =>
                BuildMethodTarget(declaring, resolvedMethod),
            FieldInfo resolvedField when resolvedField.DeclaringType is { } declaring =>
                BuildFieldTarget(declaring, resolvedField),
            Type resolvedType =>
                BuildTypeTarget(resolvedType),
            _ => null
        };

        if (cacheable)
        {
            cache[key] = target;
        }

        return target;
    }

    /// <summary>Описывает цель-метод с параметрами и всеми типами сигнатуры.</summary>
    /// <param name="declaring">Объявляющий тип.</param>
    /// <param name="method">Метод или конструктор.</param>
    /// <returns>Цель для кэша и проверки.</returns>
    private static TokenTarget BuildMethodTarget(Type declaring, MethodBase method)
    {
        List<string> namespaces = [];
        AddNamespaces(declaring, namespaces);

        var parameters = method.GetParameters();
        var parameterList = string.Join(", ", parameters.Select(static parameter => parameter.ParameterType.FullName ?? parameter.ParameterType.Name));

        return new TokenTarget(
            declaring.Namespace,
            declaring.FullName ?? declaring.Name,
            method.Name,
            "(" + parameterList + ")",
            [.. namespaces.Distinct(StringComparer.Ordinal)]);
    }

    /// <summary>Описывает цель-поле с типом поля.</summary>
    /// <param name="declaring">Объявляющий тип.</param>
    /// <param name="field">Поле.</param>
    /// <returns>Цель для кэша и проверки.</returns>
    private static TokenTarget BuildFieldTarget(Type declaring, FieldInfo field)
    {
        List<string> namespaces = [];
        AddNamespaces(declaring, namespaces);
        AddNamespaces(field.FieldType, namespaces);

        return new TokenTarget(
            declaring.Namespace,
            declaring.FullName ?? declaring.Name,
            field.Name,
            string.Empty,
            [.. namespaces.Distinct(StringComparer.Ordinal)]);
    }

    /// <summary>Описывает цель-тип с его generic-аргументами.</summary>
    /// <param name="type">Тип.</param>
    /// <returns>Цель для кэша и проверки.</returns>
    private static TokenTarget BuildTypeTarget(Type type)
    {
        List<string> namespaces = [];
        AddNamespaces(type, namespaces);

        return new TokenTarget(
            type.Namespace,
            type.FullName ?? type.Name,
            type.Name,
            string.Empty,
            [.. namespaces.Distinct(StringComparer.Ordinal)]);
    }

    /// <summary>Добавляет пространства имён типа и всех его generic-аргументов.</summary>
    /// <param name="type">Тип.</param>
    /// <param name="namespaces">Список пространств имён.</param>
    private static void AddNamespaces(Type type, List<string> namespaces)
    {
        foreach (var nested in FlattenTypes(type))
        {
            if (nested.Namespace is { } nameSpace)
            {
                namespaces.Add(nameSpace);
            }
        }
    }

    /// <summary>Разрешает чтение встроенных ресурсов сборки в слое Problems через потоки.</summary>
    /// <param name="call">Найденное обращение к <c>System.IO</c>.</param>
    /// <returns><c>true</c>, если это допустимое чтение встроенного ресурса.</returns>
    /// <remarks>
    /// Встроенный набор задач, уроков и разборов лежит ресурсами сборки: его читает
    /// <c>LoadEmbedded</c> через <c>Stream</c>/<c>StreamReader</c>. Это не файловый ввод-вывод,
    /// поэтому разрешение узкое: только этот метод и только потоковые члены чтения. Конструктор
    /// <c>StreamReader(string path)</c> читает файл и сюда не входит.
    /// </remarks>
    private static bool IsAllowedResourceRead(IoCall call)
    {
        if (call.Owner.Namespace != "GoEngine.Problems" || call.Method.Name != "LoadEmbedded")
        {
            return false;
        }

        return call.Target switch
        {
            "System.IO.StreamReader..ctor(System.IO.Stream)" => true,
            "System.IO.StreamReader.ReadToEnd()" => true,
            "System.IO.StreamReader.ReadToEndAsync()" => true,
            "System.IO.StreamReader.Dispose()" => true,
            "System.IO.TextReader.ReadToEnd()" => true,
            "System.IO.TextReader.ReadToEndAsync()" => true,
            "System.IO.TextReader.Dispose()" => true,
            "System.IO.Stream.Dispose()" => true,
            _ => false
        };
    }

    /// <summary>Проверяет, что имя сборки относится к логированию — по имени или префиксу.</summary>
    /// <param name="name">Простое имя сборки.</param>
    /// <returns><c>true</c>, если это сборка <c>Microsoft.Extensions.Logging</c> или её часть.</returns>
    private static bool IsLoggingAssembly(string name) =>
        string.Equals(name, LoggingAssemblyPrefix, StringComparison.Ordinal)
        || name.StartsWith(LoggingAssemblyPrefix + ".", StringComparison.Ordinal);

    /// <summary>Проверяет, что пространство имён относится к логированию.</summary>
    /// <param name="nameSpace">Пространство имён типа.</param>
    /// <returns><c>true</c> для <c>Microsoft.Extensions.Logging</c> и его частей.</returns>
    private static bool IsLoggingNamespace(string? nameSpace) =>
        nameSpace is not null
        && (string.Equals(nameSpace, LoggingAssemblyPrefix, StringComparison.Ordinal)
            || nameSpace.StartsWith(LoggingAssemblyPrefix + ".", StringComparison.Ordinal));

    /// <summary>Признак лог-цели: типы логирования, консоль или трассировка.</summary>
    /// <param name="target">Разрешённая цель токена.</param>
    /// <returns><c>true</c>, если обращение пишет лог в обход <c>App</c>.</returns>
    private static bool IsLoggingCall(TokenTarget target) =>
        IsLoggingNamespace(target.Namespace)
        || target.TargetNamespaces.Any(static nameSpace => IsLoggingNamespace(nameSpace))
        || target.TypeName is "System.Console" or "System.Diagnostics.Trace" or "System.Diagnostics.Debug";

    /// <summary>Признак нарушения времени и случайности в Core/AI.</summary>
    /// <param name="target">Разрешённая цель токена.</param>
    /// <returns><c>true</c>, если обращение читает часы или создаёт <see cref="Random"/>.</returns>
    private static bool IsTimeOrRandomCall(TokenTarget target) => target.TypeName switch
    {
        "System.DateTime" or "System.DateTimeOffset" => target.MemberName is "get_Now" or "get_UtcNow" or "get_Today",
        "System.Diagnostics.Stopwatch" => true,
        "System.Random" => target.MemberName is ".ctor" or "get_Shared",
        _ => false
    };

    /// <summary>Собирает нарушения запрета логов в сборке.</summary>
    /// <param name="assembly">Проверяемая сборка.</param>
    /// <returns>Список нарушений или пустой массив.</returns>
    private static string[] LoggingViolations(Assembly assembly)
    {
        var references = Referenced(assembly)
            .Where(IsLoggingAssembly)
            .Select(static name => $"ссылка на сборку {name}");

        var signatures = assembly.GetTypes()
            .SelectMany(SignatureTypes)
            .Where(static type => IsLoggingNamespace(type.Namespace))
            .Select(static type => $"сигнатура {type.FullName}");

        var calls = MatchingCallsInAssembly(assembly, IsLoggingCall)
            .Select(static call => $"вызов {call}");

        return references
            .Concat(signatures)
            .Concat(calls)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Собирает нарушения запрета времени и Random в сборке.</summary>
    /// <param name="assembly">Проверяемая сборка.</param>
    /// <returns>Список нарушений или пустой массив.</returns>
    private static string[] TimeAndRandomViolations(Assembly assembly) =>
        [.. MatchingCallsInAssembly(assembly, IsTimeOrRandomCall)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    /// <summary>Перечисляет видимые извне типы сборки — её публичный API.</summary>
    /// <param name="assembly">Проверяемая сборка.</param>
    /// <returns>Типы, доступные вызывающему коду.</returns>
    private static IEnumerable<Type> VisibleApiTypes(Assembly assembly) =>
        assembly.GetTypes().Where(static type => type.IsVisible);

    /// <summary>Перечисляет сигнатуры публичных и защищённых членов типов.</summary>
    /// <param name="types">Проверяемые типы.</param>
    /// <returns>Пары «место в API, тип сигнатуры, params-признак».</returns>
    private static IEnumerable<(string Location, Type Type, bool IsParams)> ApiSignatureEntries(IEnumerable<Type> types)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var type in types)
        {
            foreach (var method in type.GetMethods(flags))
            {
                if (!IsApiMember(method))
                {
                    continue;
                }

                yield return ($"{type.FullName}.{method.Name}", method.ReturnType, false);

                foreach (var parameter in method.GetParameters())
                {
                    yield return ($"{type.FullName}.{method.Name}", parameter.ParameterType, IsParamsParameter(parameter));
                }
            }

            foreach (var constructor in type.GetConstructors(flags))
            {
                if (!IsApiMember(constructor))
                {
                    continue;
                }

                foreach (var parameter in constructor.GetParameters())
                {
                    yield return ($"{type.FullName}.{constructor.Name}", parameter.ParameterType, IsParamsParameter(parameter));
                }
            }

            foreach (var property in type.GetProperties(flags))
            {
                if (!IsApiMember(property.GetMethod) && !IsApiMember(property.SetMethod))
                {
                    continue;
                }

                yield return ($"{type.FullName}.{property.Name}", property.PropertyType, false);

                foreach (var parameter in property.GetIndexParameters())
                {
                    yield return ($"{type.FullName}.{property.Name}", parameter.ParameterType, IsParamsParameter(parameter));
                }
            }

            foreach (var field in type.GetFields(flags))
            {
                if (field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly)
                {
                    yield return ($"{type.FullName}.{field.Name}", field.FieldType, false);
                }
            }

            foreach (var @event in type.GetEvents(flags))
            {
                if (@event.AddMethod is not null && IsApiMember(@event.AddMethod))
                {
                    yield return ($"{type.FullName}.{@event.Name}", @event.EventHandlerType ?? typeof(object), false);
                }
            }
        }
    }

    /// <summary>Проверяет, что член доступен наследникам или внешнему коду.</summary>
    /// <param name="member">Метод или конструктор.</param>
    /// <returns><c>true</c> для public/protected/internal-protected.</returns>
    private static bool IsApiMember(MethodBase? member) =>
        member is not null && (member.IsPublic || member.IsFamily || member.IsFamilyOrAssembly);

    /// <summary>Проверяет, что параметр объявлен через <c>params</c>.</summary>
    /// <param name="parameter">Параметр метода.</param>
    /// <returns><c>true</c>, если у параметра есть <see cref="ParamArrayAttribute"/>.</returns>
    private static bool IsParamsParameter(ParameterInfo parameter) =>
        parameter.IsDefined(typeof(ParamArrayAttribute), inherit: false);

    /// <summary>Ищет <c>List&lt;T&gt;</c> в типе, включая аргументы generic-типов.</summary>
    /// <param name="type">Тип сигнатуры.</param>
    /// <returns><c>true</c>, если встречается изменяемый список.</returns>
    private static bool ContainsList(Type type)
    {
        if (type.HasElementType && type.GetElementType() is { } element)
        {
            return ContainsList(element);
        }

        if (!type.IsGenericType)
        {
            return false;
        }

        return type.GetGenericTypeDefinition() == typeof(List<>)
            || type.GetGenericArguments().Any(ContainsList);
    }

    /// <summary>Ищет массив, не являющийся допустимым буфером float.</summary>
    /// <param name="type">Тип сигнатуры.</param>
    /// <returns><c>true</c>, если массив нарушает контракт публичного API.</returns>
    private static bool ContainsDisallowedArray(Type type)
    {
        if (type.IsArray)
        {
            return type.GetArrayRank() > 1 || type.GetElementType() != BufferElementType;
        }

        if (type.HasElementType && type.GetElementType() is { } element)
        {
            return ContainsDisallowedArray(element);
        }

        return type.IsGenericType && type.GetGenericArguments().Any(ContainsDisallowedArray);
    }

    /// <summary>Собирает публичные сигнатуры с <c>List&lt;T&gt;</c>.</summary>
    /// <param name="types">Проверяемые типы.</param>
    /// <returns>Список нарушений или пустой массив.</returns>
    private static string[] ListApiViolations(IEnumerable<Type> types) =>
        [.. ApiSignatureEntries(types)
            .Where(static entry => ContainsList(entry.Type))
            .Select(static entry => $"{entry.Location} -> {entry.Type.FullName ?? entry.Type.Name}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    /// <summary>Собирает публичные сигнатуры с недопустимыми массивами.</summary>
    /// <param name="types">Проверяемые типы.</param>
    /// <returns>Список нарушений или пустой массив.</returns>
    /// <remarks>
    /// Массив в <c>params</c> и буфер <c>float[]</c> признаков KataGo — осознанные части API:
    /// признак <c>params</c> виден в метаданных, а буфер не является коллекцией доменных значений.
    /// </remarks>
    private static string[] ArrayApiViolations(IEnumerable<Type> types) =>
        [.. ApiSignatureEntries(types)
            .Where(static entry => !entry.IsParams && ContainsDisallowedArray(entry.Type))
            .Select(static entry => $"{entry.Location} -> {entry.Type.FullName ?? entry.Type.Name}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    /// <summary>Собирает публичные поля-состояния (константы не считаются).</summary>
    /// <param name="types">Проверяемые типы.</param>
    /// <returns>Список нарушений или пустой массив.</returns>
    private static string[] PublicFieldViolations(IEnumerable<Type> types)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        List<string> violations = [];

        foreach (var type in types)
        {
            foreach (var field in type.GetFields(flags))
            {
                if ((field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly) && !field.IsLiteral)
                {
                    violations.Add($"{type.FullName}.{field.Name}");
                }
            }
        }

        return [.. violations.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>Собирает объявленные enum-типы.</summary>
    /// <param name="types">Проверяемые типы.</param>
    /// <returns>Полные имена перечислений.</returns>
    private static string[] EnumViolations(IEnumerable<Type> types) =>
        [.. types
            .Where(static type => type.IsEnum)
            .Select(static type => type.FullName ?? type.Name)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    /// <summary>Собирает методы с нативной реализацией (P/Invoke, InternalCall, Native).</summary>
    /// <param name="types">Проверяемые типы.</param>
    /// <returns>Полные имена типов и методов.</returns>
    /// <remarks>
    /// У таких методов нет IL-тела, поэтому сканер вызовов по IL их не видел; проверка идёт
    /// по метаданным метода. В слоях движка платформенный код запрещён: он живёт в головах.
    /// </remarks>
    private static string[] NativeViolations(IEnumerable<Type> types)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        List<string> violations = [];

        foreach (var type in types)
        {
            foreach (var method in type.GetMethods(flags))
            {
                if (IsNativeMethod(method))
                {
                    violations.Add($"{type.FullName}.{method.Name}");
                }
            }

            foreach (var constructor in type.GetConstructors(flags))
            {
                if (IsNativeMethod(constructor))
                {
                    violations.Add($"{type.FullName}.{constructor.Name}");
                }
            }
        }

        return [.. violations.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>Проверяет, что метод реализован нативно, без IL-тела.</summary>
    /// <param name="method">Метод или конструктор.</param>
    /// <returns><c>true</c> для P/Invoke, InternalCall или Native.</returns>
    private static bool IsNativeMethod(MethodBase method) =>
        (method.Attributes & MethodAttributes.PinvokeImpl) != 0
        || (method.MethodImplementationFlags & MethodImplAttributes.InternalCall) != 0
        || (method.MethodImplementationFlags & MethodImplAttributes.Native) != 0;

    /// <summary>Собирает многомерные массивы в полях и сигнатурах, кроме таблицы Zobrist.</summary>
    /// <param name="types">Проверяемые типы.</param>
    /// <returns>Список нарушений или пустой массив.</returns>
    /// <remarks>
    /// Исключение — <c>PositionHash.Zobrist</c>: таблица «цвет × точка» для хеша позиции,
    /// а не представление доски. Доска хранит плоский <c>StoneColor[]</c> (AGENTS.md, п. 3).
    /// </remarks>
    private static string[] MultiDimensionalArrayViolations(IEnumerable<Type> types)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        List<string> violations = [];

        foreach (var type in types)
        {
            if (type.FullName == "GoEngine.Core.PositionHash")
            {
                continue;
            }

            foreach (var member in type.GetMembers(flags))
            {
                if (MemberTypes(member).Any(ContainsMultiDimensionalArray))
                {
                    violations.Add($"{type.FullName}.{member.Name}");
                }
            }
        }

        return [.. violations.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>Ищет многомерный массив в типе, включая аргументы generic-типов.</summary>
    /// <param name="type">Тип сигнатуры.</param>
    /// <returns><c>true</c>, если встречается массив ранга больше единицы.</returns>
    private static bool ContainsMultiDimensionalArray(Type type)
    {
        if (type.IsArray)
        {
            return type.GetArrayRank() > 1
                || (type.GetElementType() is { } element && ContainsMultiDimensionalArray(element));
        }

        if (type.HasElementType && type.GetElementType() is { } elementType)
        {
            return ContainsMultiDimensionalArray(elementType);
        }

        return type.IsGenericType && type.GetGenericArguments().Any(ContainsMultiDimensionalArray);
    }

    /// <summary>Найденное в IL обращение к члену или типу.</summary>
    /// <param name="Owner">Тип, чей метод содержит обращение.</param>
    /// <param name="Method">Метод, в теле которого найдено обращение.</param>
    /// <param name="TargetType">Полное имя типа цели.</param>
    /// <param name="TargetMember">Имя члена цели.</param>
    /// <param name="ParameterList">Список типов параметров в скобках или пустая строка.</param>
    private sealed record IoCall(
        Type Owner,
        MethodBase Method,
        string TargetType,
        string TargetMember,
        string ParameterList)
    {
        /// <summary>Место обращения: тип и метод.</summary>
        public string Location => $"{Owner.FullName}.{Method.Name}";

        /// <summary>Описание сигнатуры цели: член и параметры.</summary>
        public string Signature => $"{TargetMember}{ParameterList}";

        /// <summary>Цель обращения: тип и сигнатура члена.</summary>
        public string Target => $"{TargetType}.{Signature}";
    }

    /// <summary>Цель токена IL для кэша.</summary>
    /// <param name="Namespace">Пространство имён объявляющего типа.</param>
    /// <param name="TypeName">Полное имя типа цели.</param>
    /// <param name="MemberName">Имя члена цели.</param>
    /// <param name="ParameterList">Список типов параметров в скобках или пустая строка.</param>
    /// <param name="TargetNamespaces">Пространства имён всех типов цели, включая generic-аргументы.</param>
    private readonly record struct TokenTarget(
        string? Namespace,
        string TypeName,
        string MemberName,
        string ParameterList,
        string[] TargetNamespaces);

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

    /// <summary>Образец внутреннего члена с потоком в сигнатуре.</summary>
    private sealed class InternalMemberProbe
    {
        /// <summary>Поток во внутреннем свойстве.</summary>
        internal System.IO.Stream? Stream { get; set; }
    }

    /// <summary>Образец интерфейса с потоком в сигнатуре.</summary>
    private interface IStreamProvider
    {
        /// <summary>Возвращает поток.</summary>
        /// <returns>Поток или <c>null</c>.</returns>
        System.IO.Stream? GetStream();
    }

    /// <summary>Образец реализации интерфейса с потоком.</summary>
    private sealed class InterfaceProbe : IStreamProvider
    {
        /// <inheritdoc />
        System.IO.Stream? IStreamProvider.GetStream() => null;
    }

    /// <summary>Образец generic-вызова с потоком в теле метода.</summary>
    private sealed class StreamListProbe
    {
        /// <summary>Создаёт список потоков — нарушение границы слоя.</summary>
        /// <returns>Количество элементов.</returns>
        public static int Count()
        {
            List<System.IO.Stream> streams = [];
            return streams.Count;
        }
    }

    /// <summary>Образец generic-типа, чей метод создаёт список с аргументом типа.</summary>
    /// <typeparam name="T">Аргумент списка.</typeparam>
    private sealed class GenericBodyProbe<T>
    {
        /// <summary>Создаёт список с аргументом типа.</summary>
        /// <returns>Количество элементов.</returns>
        public static int Count()
        {
            List<T> items = [];
            return items.Count;
        }
    }

    /// <summary>Образец нарушения: логирование в консоль в теле метода.</summary>
    private sealed class ConsoleLoggingProbe
    {
        /// <summary>Пишет строку в консоль.</summary>
        public static void Log()
        {
            Console.WriteLine("лог");
        }
    }

    /// <summary>Образец нарушения: чтение часов и Stopwatch.</summary>
    private sealed class TimeProbe
    {
        /// <summary>Читает локальное время.</summary>
        /// <returns>Текущее время.</returns>
        public static DateTime LocalNow() => DateTime.Now;

        /// <summary>Читает время в UTC.</summary>
        /// <returns>Текущее UTC-время.</returns>
        public static DateTime UtcNow() => DateTime.UtcNow;

        /// <summary>Запускает секундомер.</summary>
        /// <returns>Запущенный секундомер.</returns>
        public static System.Diagnostics.Stopwatch Start() => System.Diagnostics.Stopwatch.StartNew();

        /// <summary>Создаёт секундомер.</summary>
        /// <returns>Новый секундомер.</returns>
        public static System.Diagnostics.Stopwatch Create() => new();
    }

    /// <summary>Образец нарушения: создание и чтение общего <see cref="Random"/>.</summary>
    private sealed class RandomProbe
    {
        /// <summary>Создаёт генератор без seed.</summary>
        /// <returns>Новый генератор.</returns>
        public static Random Create() => new();

        /// <summary>Читает общий генератор.</summary>
        /// <returns>Общий экземпляр.</returns>
        public static Random Shared() => Random.Shared;
    }

    /// <summary>Образец нарушения: P/Invoke без IL-тела.</summary>
    private sealed class PInvokeProbe
    {
        /// <summary>Нативный вызов, который архитектурный тест обязан увидеть без тела метода.</summary>
        /// <returns>Идентификатор процесса.</returns>
#pragma warning disable SYSLIB1054
        [DllImport("kernel32.dll", EntryPoint = "GetCurrentProcessId")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern uint GetCurrentProcessId();
#pragma warning restore SYSLIB1054
    }

    /// <summary>Образец нарушения: extern-метод без DllImport (InternalCall).</summary>
    private sealed class InternalCallProbe
    {
        /// <summary>Внутренний вызов среды выполнения.</summary>
        [MethodImpl(MethodImplOptions.InternalCall)]
        private static extern void NativeCall();
    }

    /// <summary>Образец нарушения: <c>List&lt;T&gt;</c> в публичной сигнатуре.</summary>
    private sealed class ListApiProbe
    {
        /// <summary>Возвращает изменяемый список.</summary>
        /// <returns>Список имён.</returns>
        public static List<string> Names() => [];
    }

    /// <summary>Образец сигнатур с массивом, <c>params</c> и буфером.</summary>
    private sealed class ArrayApiProbe
    {
        /// <summary>Возвращает массив строк — нарушение.</summary>
        /// <returns>Имена.</returns>
        public static string[] Names() => [];

        /// <summary>Принимает <c>params</c>-массив — допустимо.</summary>
        /// <param name="values">Значения.</param>
        /// <returns>Количество значений.</returns>
        public static int Count(params string[] values) => values.Length;

        /// <summary>Возвращает буфер float — допустимо.</summary>
        /// <returns>Буфер.</returns>
        public static float[] Buffer() => [];
    }

    /// <summary>Образец публичного поля и константы.</summary>
    private sealed class PublicFieldProbe
    {
        /// <summary>Публичное поле-состояние — нарушение.</summary>
        public int Value = 1;

        /// <summary>Константа — допустимое поле.</summary>
        public const int Allowed = 1;
    }

    /// <summary>Образец enum для проверки запрета доменных перечислений.</summary>
    private enum EnumProbe
    {
        /// <summary>Единственное значение образца.</summary>
        Value
    }

    /// <summary>Образец нарушения: многомерный массив в сигнатуре.</summary>
    private sealed class MultiDimensionalArrayProbe
    {
        private int[,] _grid = new int[2, 2];

        /// <summary>Возвращает сетку — нарушение.</summary>
        /// <returns>Двумерный массив.</returns>
        public int[,] Grid() => _grid;
    }
}

/// <summary>Неэкспортируемый тип с потоком в сигнатуре для проверки сборки.</summary>
internal sealed class InternalSignatureProbe
{
    /// <summary>Поток в публичном свойстве внутреннего типа.</summary>
    public System.IO.Stream? Stream { get; }
}

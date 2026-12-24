using System.Reflection;
using GoEngine.AI;
using GoEngine.AI.Onnx;

namespace GoEngine.Tests;

/// <summary>Регрессии аудита раунда 3: политика оценки и перевод нативных отказов ONNX.</summary>
public sealed class AuditR3OnnxTests
{
    [Fact]
    public void PositionEvaluation_Политика_Не_Изменяется_Через_IList()
    {
        var policy = new double[] { 0.25, 0.75 };
        var evaluation = new PositionEvaluation(policy, 0.5, 2);

        Assert.Throws<NotSupportedException>(() => ((IList<double>)evaluation.Policy)[0] = 0.5);
    }

    [Fact]
    public void ModelSession_Нативный_Отказ_Разворачивает_Внутреннюю_Причину()
    {
        var exception = new TypeInitializationException(
            "Microsoft.ML.OnnxRuntime.InferenceSession",
            new BadImageFormatException("повреждена нативная библиотека"));
        var method = typeof(ModelSession).GetMethod(
            "NativeFailureMessage",
            BindingFlags.Static | BindingFlags.NonPublic);

        Assert.NotNull(method);

        var message = (string)method.Invoke(null, [exception])!;

        Assert.Contains("повреждена нативная библиотека", message, StringComparison.Ordinal);
    }
}

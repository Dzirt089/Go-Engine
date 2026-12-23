using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using GoEngine.App.Tests;

namespace GoEngine.App.Headless.Tests;

/// <summary>Экран теста без окна: вид живёт в headless-верхнем уровне и получает настоящий ввод.</summary>
/// <remarks>
/// <para>
/// Оконной системы здесь нет: <c>Window.Show()</c> на платформе <c>Avalonia.Headless</c> создаёт
/// виртуальный верхний уровень (<c>HeadlessWindowImpl</c>) — окно целиком в памяти, без ручки
/// операционной системы. Поэтому ввод можно подавать настоящий, а не поднимать события вручную,
/// и при этом на экране ничего не появляется (<c>AGENTS.md</c>, п. 14).
/// </para>
/// <para>
/// Размеры телефона и настольного окна те же, что у проверок вида без headless: раскладку
/// выбирает ширина вида, и расхождение размеров проверяло бы не тот экран, который видит игрок.
/// </para>
/// </remarks>
internal static class HeadlessScreen
{
    /// <summary>Размер телефона: узкая раскладка.</summary>
    internal const double PhoneWidth = 380;

    /// <summary>Высота телефона.</summary>
    internal const double PhoneHeight = 780;

    /// <summary>Размер настольного окна: ширина окна партии по умолчанию.</summary>
    internal const double WindowWidth = 920;

    /// <summary>Высота настольного окна.</summary>
    internal const double WindowHeight = 720;

    /// <summary>Показывает вид на виртуальном верхнем уровне и доводит разметку до готовности.</summary>
    /// <param name="content">Вид или элемент, который проверяется.</param>
    /// <param name="width">Ширина верхнего уровня.</param>
    /// <param name="height">Высота верхнего уровня.</param>
    /// <returns>Верхний уровень: его закрывает сам тест.</returns>
    /// <remarks>
    /// <c>Show()</c> запускает укладку: без него у элементов нет границ, попадание указателя
    /// не считается, а <c>CaptureRenderedFrame</c> возвращает пустоту — проверять нечего.
    /// </remarks>
    internal static Window Show(Control content, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(content);

        var window = new Window
        {
            Content = content,
            Width = width,
            Height = height,
            // Тень и подпись окна в памяти не нужны: они бы только тянули лишний кадр.
            SystemDecorations = SystemDecorations.None
        };

        window.Show();
        window.UpdateLayout();
        Pump();

        return window;
    }

    /// <summary>Щёлкает левой кнопкой по центру элемента — так же, как это делает игрок.</summary>
    /// <param name="top">Верхний уровень, в координатах которого считается щелчок.</param>
    /// <param name="target">Элемент, по которому щёлкают.</param>
    internal static void Click(TopLevel top, Control target)
    {
        ArgumentNullException.ThrowIfNull(top);
        ArgumentNullException.ThrowIfNull(target);

        ClickAt(top, target, new Point(target.Bounds.Width / 2, target.Bounds.Height / 2));
    }

    /// <summary>Щёлкает левой кнопкой по точке внутри элемента.</summary>
    /// <param name="top">Верхний уровень, в координатах которого считается щелчок.</param>
    /// <param name="target">Элемент, по которому щёлкают.</param>
    /// <param name="local">Точка в координатах элемента.</param>
    /// <exception cref="InvalidOperationException">Элемент не попал в дерево вида.</exception>
    internal static void ClickAt(TopLevel top, Control target, Point local)
    {
        ArgumentNullException.ThrowIfNull(top);
        ArgumentNullException.ThrowIfNull(target);

        var point = ToTop(top, target, local);

        top.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        top.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
        Pump();
    }

    /// <summary>Нажимает кнопку мыши в точке внутри элемента, не отпуская её.</summary>
    /// <param name="top">Верхний уровень.</param>
    /// <param name="target">Элемент, по которому нажимают.</param>
    /// <param name="local">Точка в координатах элемента.</param>
    /// <param name="button">Кнопка мыши; по умолчанию левая.</param>
    /// <param name="modifiers">Удерживаемые кнопки и клавиши; нужны для второй кнопки при активном перетаскивании.</param>
    internal static void PressAt(
        TopLevel top,
        Control target,
        Point local,
        MouseButton button = MouseButton.Left,
        RawInputModifiers modifiers = RawInputModifiers.None)
    {
        ArgumentNullException.ThrowIfNull(top);
        ArgumentNullException.ThrowIfNull(target);

        top.MouseDown(ToTop(top, target, local), button, modifiers);
        Pump();
    }

    /// <summary>Двигает указатель при нажатой кнопке в точку внутри элемента.</summary>
    /// <param name="top">Верхний уровень.</param>
    /// <param name="target">Элемент, в координатах которого задана точка.</param>
    /// <param name="local">Точка в координатах элемента.</param>
    internal static void MoveTo(TopLevel top, Control target, Point local)
    {
        ArgumentNullException.ThrowIfNull(top);
        ArgumentNullException.ThrowIfNull(target);

        top.MouseMove(ToTop(top, target, local), RawInputModifiers.None);
        Pump();
    }

    /// <summary>Отпускает кнопку мыши в точке внутри элемента.</summary>
    /// <param name="top">Верхний уровень.</param>
    /// <param name="target">Элемент, в координатах которого задана точка.</param>
    /// <param name="local">Точка в координатах элемента.</param>
    /// <param name="button">Кнопка мыши; по умолчанию левая.</param>
    /// <param name="modifiers">Удерживаемые кнопки и клавиши после отпускания.</param>
    internal static void ReleaseAt(
        TopLevel top,
        Control target,
        Point local,
        MouseButton button = MouseButton.Left,
        RawInputModifiers modifiers = RawInputModifiers.None)
    {
        ArgumentNullException.ThrowIfNull(top);
        ArgumentNullException.ThrowIfNull(target);

        top.MouseUp(ToTop(top, target, local), button, modifiers);
        Pump();
    }

    /// <summary>Переводит точку элемента в координаты верхнего уровня.</summary>
    /// <param name="top">Верхний уровень.</param>
    /// <param name="target">Элемент в дереве вида.</param>
    /// <param name="local">Точка в координатах элемента.</param>
    /// <returns>Точка в координатах верхнего уровня.</returns>
    /// <exception cref="InvalidOperationException">Элемент не попал в дерево вида.</exception>
    private static Point ToTop(TopLevel top, Control target, Point local) =>
        target.TranslatePoint(local, top)
        ?? throw new InvalidOperationException($"Элемент {target.GetType().Name} не попал в дерево вида: ввод невозможен.");

    /// <summary>Доводит очередь диспетчера до пустоты: укладка и продолжения после щелчка.</summary>
    internal static void Pump() => Dispatcher.UIThread.RunJobs();

    /// <summary>Ждёт, пока условие выполнится: фоновый ответ соперника приходит не сразу.</summary>
    /// <param name="condition">Условие готовности.</param>
    /// <param name="because">Что именно не дождались.</param>
    /// <returns>Задача ожидания; по истечении срока тест падает с понятной причиной.</returns>
    /// <remarks>
    /// Ожидание — только для фонового поиска хода: он идёт в <c>Task.Run</c> и публикует
    /// продолжение в UI-поток, поэтому одного <c>Pump()</c> недостаточно. Срок конечный:
    /// зависший поиск обязан уронить проверку, а не подвесить прогон.
    /// </remarks>
    internal static async Task WaitAsync(Func<bool> condition, string because)
    {
        ArgumentNullException.ThrowIfNull(condition);

        for (var attempt = 0; attempt < 400; attempt++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
            Pump();
        }

        Assert.Fail($"не дождались: {because}");
    }
}
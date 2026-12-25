using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace GoEngine.App.Views;

/// <summary>Экран загрузки: показывает, что приложение готовится, а не зависло.</summary>
/// <remarks>
/// <para>
/// Жалоба пользователя 2026-10-10: при первом запуске «несколько (3–7) секунд белый/чёрный
/// экран… люди думают, что игра зависла». Экран показывается окном (настольные системы)
/// или главным видом (телефон) до того, как создана оболочка: он лёгкий и появляется сразу,
/// а нейросеть грузится в фоне.
/// </para>
/// <para>
/// Вид ничего не решает: он показывает строку, которую ему дали (<see cref="Show"/>), и крутит
/// полосу. Кто и когда грузит модели, знает голова — библиотека интерфейса про ONNX не знает
/// (D-034). По макету loading на телефоне знак и заголовок меньше: класс раскладки ставит
/// <see cref="ApplyLayout"/> по ширине вида.
/// </para>
/// </remarks>
public sealed partial class LoadingView : UserControl
{
    /// <summary>Ширина, ниже которой экран получает телефонные размеры знака и заголовка.</summary>
    private const double CompactWidth = 600;

    private readonly Border? _mark;
    private readonly TextBlock? _title;
    private readonly TextBlock? _status;

    /// <summary>Создаёт экран загрузки.</summary>
    public LoadingView()
    {
        AvaloniaXamlLoader.Load(this);

        _mark = this.FindControl<Border>("StoneMark");
        _title = this.FindControl<TextBlock>("TitleText");
        _status = this.FindControl<TextBlock>("StatusText");

        SizeChanged += OnSizeChanged;
    }

    /// <summary>Показывает, что происходит прямо сейчас.</summary>
    /// <param name="message">Строка состояния: её видит игрок.</param>
    public void Show(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        if (_status is not null)
        {
            _status.Text = message;
        }
    }

    /// <summary>Перестраивает размеры знака и заголовка по ширине вида.</summary>
    /// <param name="width">Ширина вида.</param>
    /// <param name="height">Высота вида.</param>
    /// <remarks>
    /// Макет loading: на столе знак 64 и заголовок 30, на телефоне — 56 и 26.
    /// Компактный вариант — только узкий портретный экран: настольное окно загрузки
    /// 420×300 тоже уже 600 точек, но оно альбомное и обязано показывать макетный
    /// desktop-вид, как на превью 1440×900.
    /// </remarks>
    public void ApplyLayout(double width, double height)
    {
        var compact = width > 0 && height > width && width < CompactWidth;

        if (_mark is not null)
        {
            _mark.Width = compact ? 56 : 64;
            _mark.Height = compact ? 56 : 64;
        }

        if (_title is not null)
        {
            _title.FontSize = compact ? 26 : 30;
        }
    }

    /// <summary>Применяет размеры к новому размеру вида.</summary>
    /// <param name="sender">Вид.</param>
    /// <param name="e">Новый размер.</param>
    private void OnSizeChanged(object? sender, SizeChangedEventArgs e) =>
        ApplyLayout(e.NewSize.Width, e.NewSize.Height);
}

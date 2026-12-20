using GoEngine.Core;

namespace GoEngine.App.Controls;

/// <summary>Запрос от доски: игрок отпустил камень на точке.</summary>
/// <remarks>
/// Доска не решает, легален ли ход и чей он: она только сообщает точку. Правила проверяет партия
/// в <c>Core</c>, а обрабатывает запрос вид.
/// Признака «правой кнопкой помечают мёртвого» здесь больше нет: мёртвые группы определяет
/// программа, и щелчок по доске их не меняет (решение 2026-10-10, D-084).
/// </remarks>
public sealed class MoveRequestedEventArgs : EventArgs
{
    /// <summary>Создаёт аргументы события.</summary>
    /// <param name="point">Точка, на которой игрок отпустил камень.</param>
    public MoveRequestedEventArgs(Point point) => Point = point;

    /// <summary>Точка, на которой игрок отпустил камень.</summary>
    public Point Point { get; }
}

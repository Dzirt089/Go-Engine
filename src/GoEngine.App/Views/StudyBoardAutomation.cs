using Avalonia.Automation;
using GoEngine.App.Controls;
using GoEngine.App.Rendering;
using GoEngine.Core;

namespace GoEngine.App.Views;

/// <summary>Доступное имя, подсказка и состояние курсора учебных досок.</summary>
/// <remarks>
/// G1#4: доски задач, уроков и разбора не имели доступного имени и подсказки, а курсор
/// клавиатуры не назывался диктором. Имена и подсказка ставятся один раз, состояние курсора
/// обновляется при движении по доске и смене позиции — тем же способом и теми же словами,
/// что в партии (<see cref="BoardView"/>).
/// </remarks>
internal static class StudyBoardAutomation
{
    /// <summary>Ставит доске доступное имя и подсказку о клавишах.</summary>
    /// <param name="board">Доска вида.</param>
    /// <param name="name">Доступное имя: «Доска задачи», «Доска урока» и т. п.</param>
    internal static void Initialize(BoardControl board, string name)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        AutomationProperties.SetName(board, name);
        AutomationProperties.SetHelpText(board, BoardView.BoardHelpText);
    }

    /// <summary>Обновляет состояние доски для диктора: координата и камень в точке курсора.</summary>
    /// <param name="boardControl">Доска вида.</param>
    /// <param name="boardState">Текущая позиция.</param>
    internal static void RefreshCursor(BoardControl boardControl, Board boardState)
    {
        ArgumentNullException.ThrowIfNull(boardControl);
        ArgumentNullException.ThrowIfNull(boardState);

        if (boardControl.CursorPoint is { } point
            && point.X < boardState.Size.Value
            && point.Y < boardState.Size.Value)
        {
            var label = BoardCoordinates.Label(point, boardState.Size);
            var stone = boardState.At(point);
            var state = stone == StoneColor.Black
                ? "чёрный камень"
                : stone == StoneColor.White
                    ? "белый камень"
                    : "пустая точка";

            AutomationProperties.SetItemStatus(boardControl, $"Курсор: {label}, {state}");
        }
        else
        {
            AutomationProperties.SetItemStatus(boardControl, "Курсор не выбран");
        }
    }
}

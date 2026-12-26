using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace GoEngine.App.Views;

/// <summary>Фокус модального подтверждения: захват, удержание внутри и возврат инициатору.</summary>
/// <remarks>
/// G1#6: подтверждения только показывали оверлей, и Tab продолжал обходить фоновые кнопки,
/// а после закрытия фокус терялся. Здесь запоминается элемент с фокусом до открытия, фокус
/// переводится на первую кнопку подтверждения, а при закрытии возвращается инициатору.
/// Цикличность обхода задаёт разметка (<c>KeyboardNavigation.TabNavigation="Cycle"</c>),
/// а фон на время вопроса отключает сам вид.
/// </remarks>
internal sealed class ModalFocus
{
    /// <summary>Элемент с фокусом до открытия подтверждения.</summary>
    private Control? _previous;

    /// <summary>Показывает подтверждение и переводит фокус на первую кнопку.</summary>
    /// <param name="overlay">Слой подтверждения.</param>
    /// <param name="first">Первая кнопка подтверждения.</param>
    internal void Show(Border? overlay, Control? first)
    {
        if (overlay is null)
        {
            return;
        }

        _previous = TopLevel.GetTopLevel(overlay)?.FocusManager?.GetFocusedElement() as Control;
        overlay.IsVisible = true;

        if (first is not null)
        {
            // Вложенные UserControl (SettingsView, AboutView) получают визуальное дерево только
            // после первого прохода раскладки видимого слоя: до него кнопка ещё не привязана
            // к TopLevel, Focus() молча возвращает false, и фокус остаётся на фоне (на 920×720
            // «Настройки» оставляли фокус на шестерёнке, в «О программе» фокус терялся и Esc
            // не срабатывал). Синхронная раскладка делает фокус детерминированным.
            if (overlay.IsAttachedToVisualTree())
            {
                overlay.UpdateLayout();
            }

            first.Focus(NavigationMethod.Tab);
        }
    }

    /// <summary>Прячет подтверждение и возвращает фокус инициатору, если он ещё на экране.</summary>
    /// <param name="overlay">Слой подтверждения.</param>
    internal void Hide(Border? overlay)
    {
        if (overlay is null)
        {
            return;
        }

        overlay.IsVisible = false;

        var previous = _previous;
        _previous = null;

        if (previous is not null && previous.IsAttachedToVisualTree() && previous.IsEffectivelyEnabled)
        {
            previous.Focus(NavigationMethod.Unspecified);
        }
    }
}

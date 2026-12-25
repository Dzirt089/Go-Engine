using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Views;

/// <summary>Окно «О программе»: общий вид сведений о программе в настольном окне.</summary>
/// <remarks>
/// Вся логика — в <see cref="AboutView"/>; здесь только оконная обвязка и клавиатурное закрытие.
/// На телефоне окон нет, и тот же вид показывает оболочка модальным оверлеем раздела «Меню»
/// (<see cref="ShellView"/>).
/// </remarks>
public sealed partial class AboutWindow : Window
{
    /// <summary>Создаёт окно «О программе» с готовой моделью обновления.</summary>
    /// <param name="updates">Модель обновления, которую показывают общий вид и кнопки обновления.</param>
    /// <exception cref="ArgumentNullException">Модель обновления не задана.</exception>
    public AboutWindow(UpdateViewModel updates)
    {
        ArgumentNullException.ThrowIfNull(updates);

        AvaloniaXamlLoader.Load(this);

        if (this.FindControl<AboutView>("AboutArea") is not { } about)
        {
            throw new DomainException("В окне «О программе» нет экрана сведений: разметка повреждена.");
        }

        about.Attach(updates);
        about.CloseRequested += OnCloseRequested;

        // Клавиатурное закрытие диалога: раньше футерная кнопка «Закрыть» была IsDefault/IsCancel.
        // Теперь кнопка живёт в карточке AboutView, поэтому свойства ставит окно-хозяин: Esc и Enter
        // должны закрывать окно так же, как в остальных диалогах приложения.
        if (about.FindControl<Button>("CloseButton") is { } closeButton)
        {
            closeButton.IsDefault = true;
            closeButton.IsCancel = true;
        }
    }

    /// <summary>Закрывает окно по кнопке «Закрыть» карточки.</summary>
    /// <param name="sender">Карточка «О программе».</param>
    /// <param name="e">Признак запроса закрытия; не используется.</param>
    private void OnCloseRequested(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;

        Close();
    }
}

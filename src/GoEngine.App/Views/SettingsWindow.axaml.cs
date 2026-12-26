using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using GoEngine.App.Services;
using GoEngine.Core;

namespace GoEngine.App.Views;

/// <summary>Окно настроек партии: вид «Звук ходов» и «Материал доски» в настольном окне.</summary>
/// <remarks>
/// Вся логика выбора — в <see cref="SettingsView"/>; здесь только оконная обвязка: показать
/// и закрыться с результатом. Так один и тот же код работает и в окне, и на телефоне.
/// </remarks>
public sealed partial class SettingsWindow : Window
{
    private readonly SettingsView _view;

    /// <summary>Создаёт окно настроек со значениями по умолчанию.</summary>
    public SettingsWindow() : this(AppSettings.Default)
    {
    }

    /// <summary>Создаёт окно настроек с текущими значениями.</summary>
    /// <param name="current">Текущие настройки партии.</param>
    public SettingsWindow(AppSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);

        AvaloniaXamlLoader.Load(this);

        _view = this.FindControl<SettingsView>("SettingsArea")
            ?? throw new DomainException("В окне настроек нет вида настроек: разметка повреждена.");

        _view.Initialize(current);

        // Два выхода из окна, как у любого диалога настроек: «Сохранить» закрывает с согласием,
        // «Отмена» — без него. Крестик окна значит «Отмена»: по умолчанию ShowDialog<bool>
        // возвращает false, и ничего не применяется (правило H1b, жалоба 2026-10-03).
        _view.Accepted += (_, _) => Close(true);
        _view.Cancelled += (_, _) => Close(false);
    }

    /// <summary>Вид настроек окна: хозяин читает выбранные значения того же вида, что в партии.</summary>
    /// <remarks>
    /// Внутренний, а не публичный: снаружи окно обязано оставаться окном настроек, а не ссылкой
    /// на своё содержимое.
    /// </remarks>
    internal SettingsView Settings => _view;

    /// <summary>Настройки, выбранные в окне.</summary>
    public AppSettings Selected => _view.Selected;
}

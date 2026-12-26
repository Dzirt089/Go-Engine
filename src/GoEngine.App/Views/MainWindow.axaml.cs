using System;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using GoEngine.App.Rendering;
using GoEngine.App.Services;
using GoEngine.App.Services.Logging;
using GoEngine.App.ViewModels;
using GoEngine.Core;
using Microsoft.Extensions.Logging;

namespace GoEngine.App.Views;

/// <summary>Главное окно приложения: хост оболочки с главным экраном, партией и обучением.</summary>
/// <remarks>
/// Доска и панель живут в <see cref="BoardView"/>: тот же вид использует мобильная версия
/// (`GoEngine.App.Android`). Нативного меню окна больше нет: навигация идёт с карточек
/// главного экрана (<see cref="HomeView"/>) и стрелками «Назад» в шапках экранов, а настройки
/// партии открываются поверх доски (<see cref="BoardView.ShowSettingsModal"/>).
/// </remarks>
public sealed partial class MainWindow : Window
{
    /// <summary>Оболочка режимов, созданная с явной моделью.</summary>
    private readonly ShellView _shell;

    /// <summary>Создаёт окно с готовой моделью оболочки.</summary>
    /// <param name="shell">Модель оболочки: режимы, партия, обучение и обновление.</param>
    /// <exception cref="ArgumentNullException">Модель оболочки не задана.</exception>
    /// <exception cref="DomainException">В разметке окна нет хоста оболочки.</exception>
    /// <remarks>
    /// Своей копии настроек у окна нет: их единственный источник — модель представления партии.
    /// Пока копия была, диалог настроек показывал «25 кю», когда панель играла «10 кю»
    /// (жалоба пользователя 2026-10-03 «не синхронизирован уровень AI»). Оболочка создаётся
    /// здесь с явной моделью: разметка окна больше не вызывает конструктор вида без параметров.
    /// </remarks>
    public MainWindow(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);

        AvaloniaXamlLoader.Load(this);

        _shell = new ShellView(shell);

        if (this.FindControl<ContentControl>("ModeShellHost") is not { } host)
        {
            throw new DomainException("В окне нет места для оболочки режимов: разметка окна повреждена.");
        }

        host.Content = _shell;

        DataContext = ViewModel;
    }

    /// <summary>Модель представления партии.</summary>
    public MainViewModel ViewModel => Board.ViewModel;

    /// <summary>Оболочка режимов: в ней живут виды партии и задач.</summary>
    private ShellView Shell => _shell;

    /// <summary>Доска с панелью статуса — внутри оболочки режимов.</summary>
    private BoardView Board => Shell.GameArea
        ?? throw new DomainException("В оболочке нет вида партии: разметка окна повреждена.");
}

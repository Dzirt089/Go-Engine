using Avalonia;
using Avalonia.Controls;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;

namespace GoEngine.App.Headless.Tests;

/// <summary>Прокрутка условия задачи возвращается к началу при смене задачи.</summary>
/// <remarks>
/// Регрессия аудита режимов обучения и <c>docs/03-application.md:196</c>: при переходе к другой
/// задаче <c>Conditions</c> сохраняла смещение прошлой задачи, и условие открывалось с середины.
/// </remarks>
public sealed class ProblemScrollHeadlessTests
{
    [Fact]
    public void Смена_Задачи_Возвращает_Прокрутку_Условия_К_Началу()
    {
        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var model = new ProblemViewModel();
            var view = new ProblemView(model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.PhoneWidth, HeadlessScreen.PhoneHeight);

            try
            {
                var scroll = view.FindControl<ScrollViewer>("Conditions")!;
                var panel = Assert.IsType<StackPanel>(scroll.Content);

                // Условие встроенной задачи короче панели: добавляем высокий блок, чтобы
                // прокрутка была возможна и смещение не сбрасывалось само.
                panel.Children.Add(new Border { Height = 1200 });
                window.UpdateLayout();
                HeadlessScreen.Pump();

                scroll.Offset = new Vector(0, 400);
                HeadlessScreen.Pump();
                Assert.True(scroll.Offset.Y > 0, "условие задачи не прокрутилось");

                model.Next();
                HeadlessScreen.Pump();

                Assert.Equal(1, model.SelectedIndex);
                Assert.Equal(0, scroll.Offset.Y);
            }
            finally
            {
                window.Close();
            }
        });
    }
}

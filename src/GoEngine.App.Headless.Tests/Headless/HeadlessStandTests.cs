using Avalonia.Headless;
using GoEngine.App.Controls;
using GoEngine.App.Tests;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Стенд UI-тестов без окна: приложение и настоящий рендер, но не оконная система.</summary>
/// <remarks>
/// Проверки стенда стоят отдельно от проверок вида: если платформа поднимется не так, как
/// ожидается, падать должно здесь — с причиной «платформа», а не в тестах про чипы и камень.
/// </remarks>
public sealed class HeadlessStandTests
{
    [Fact]
    public void Верхний_Уровень_Стенда_Принадлежит_Headless_Платформе()
    {
        var board = new BoardControl { Board = new Board(BoardSize.Size9) };

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(board, 400, 400);

            try
            {
                // Оконной системы нет: реализация верхнего уровня приходит из сборки
                // headless-платформы, значит ручки окна операционной системы не существует
                // и экран не занимается.
                Assert.NotNull(window.PlatformImpl);
                Assert.Same(
                    typeof(AvaloniaHeadlessPlatform).Assembly,
                    window.PlatformImpl!.GetType().Assembly);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Стенд_Рисует_Кадр_Настоящим_Skia()
    {
        var board = new BoardControl { Board = new Board(BoardSize.Size9) };

        using var session = HeadlessSession.Start();

        session.Run(() =>
        {
            var window = HeadlessScreen.Show(board, 400, 400);

            try
            {
                // UseHeadlessDrawing = false: кадр рисует Skia, а не заглушка платформы.
                // Пустой кадр означал бы, что проверки отрисовки ничего не проверяют.
                Assert.NotNull(window.CaptureRenderedFrame());
            }
            finally
            {
                window.Close();
            }
        });
    }
}
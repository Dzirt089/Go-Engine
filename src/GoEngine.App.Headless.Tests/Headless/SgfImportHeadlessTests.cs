using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.Tests;
using GoEngine.App.ViewModels;
using GoEngine.App.Views;
using GoEngine.Core;

namespace GoEngine.App.Headless.Tests;

/// <summary>Импорт SGF разбирает файл вне UI-потока и обновляет вид в UI-потоке.</summary>
/// <remarks>
/// G2#7 (UI-часть): <c>SgfStore.LoadTree</c> вызывался прямо в обработчике UI, и большой файл
/// подвешивал интерфейс. Лимиты парсера — отдельная задача; здесь проверяется, что разбор идёт
/// в фоне, а доска и подсказка обновляются уже на UI-потоке.
/// </remarks>
public sealed class SgfImportHeadlessTests
{
    [Fact]
    public void Разбор_SGF_Идёт_Вне_UI_Потока_А_Вид_Обновляется()
    {
        var settings = AppSettings.From(BoardSize.Size9, DifficultyLevel.Kyu30, StoneColor.Black, Komi.For9x9);
        var model = new MainViewModel(settings, new Random(TestViewModel.Seed));
        const string sgf = "(;FF[4]GM[1]CA[UTF-8]SZ[9]KM[5.5];B[ee];W[dd])";

        using var session = HeadlessSession.Start();

        session.Run(async () =>
        {
            var uiThreadId = Environment.CurrentManagedThreadId;
            var view = new BoardView(settings, viewModel: model);
            var window = HeadlessScreen.Show(view, HeadlessScreen.WindowWidth, HeadlessScreen.WindowHeight);

            try
            {
                using var stream = new RecordingStream(Encoding.UTF8.GetBytes(sgf));

                await view.LoadGameFromStreamAsync(stream, "test.sgf");

                Assert.NotNull(stream.ReadThreadId);
                Assert.NotEqual(uiThreadId, stream.ReadThreadId);
                Assert.Equal(StoneColor.Black, model.Board.At(new Point(4, 4)));
                Assert.Equal(StoneColor.White, model.Board.At(new Point(3, 3)));

                var hint = view.FindControl<TextBlock>("Hint")!;
                Assert.Contains("Партия загружена: test.sgf", hint.Text ?? string.Empty, StringComparison.Ordinal);
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Поток, который запоминает поток чтения и отдаёт содержимое файла.</summary>
    private sealed class RecordingStream : Stream
    {
        private readonly MemoryStream _inner;

        /// <summary>Создаёт поток с содержимым файла.</summary>
        /// <param name="bytes">Содержимое SGF.</param>
        internal RecordingStream(byte[] bytes) => _inner = new MemoryStream(bytes);

        /// <summary>Поток, в котором впервые читали содержимое.</summary>
        internal int? ReadThreadId { get; private set; }

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => _inner.Length;

        /// <inheritdoc />
        public override long Position { get => _inner.Position; set => throw new NotSupportedException(); }

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count)
        {
            ReadThreadId ??= Environment.CurrentManagedThreadId;
            return _inner.Read(buffer, offset, count);
        }

        /// <inheritdoc />
        public override int Read(Span<byte> buffer)
        {
            ReadThreadId ??= Environment.CurrentManagedThreadId;
            return _inner.Read(buffer);
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

using System.Globalization;
using GoEngine.AI;
using GoEngine.App.Services;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>QA-сценарии «имитации человека» для партий на 8 кю на 9×9, 13×13 и 19×19.</summary>
/// <remarks>
/// <para>
/// Проверяется путь пользователя из стратегии QA (раздел 3): партия с AI уровня
/// <see cref="DifficultyLevel.Kyu8"/> с человекоподобными ходами, отмена и возврат каждые
/// несколько ходов, предпросмотр территории, согласованность счёта и правил.
/// </para>
/// <para>
/// Модель создаётся через <see cref="TestViewModel"/> с <see cref="FakeEvaluator"/>: уровни
/// с нейросетью идут калиброванным путём MCTS с оценкой, но считают быстро и детерминированно.
/// Как и в остальных тестах модели представления, каталог моделей задаётся временно.
/// </para>
/// </remarks>
public sealed class HumanLikeGameplayQaTests
{
    /// <summary>Минимум суммарных полуходов партии в сценарии.</summary>
    private const int MinMoves = 50;

    /// <summary>Через сколько полуходов проверяются отмена и возврат (~8–12 по стратегии).</summary>
    private const int UndoInterval = 10;

    /// <summary>Сколько первых ходов игрока приходятся на дебютные точки.</summary>
    private const int OpeningPlayerMoves = 6;

    /// <summary>Первый ход, после которого проверяется предпросмотр территории.</summary>
    private const int FirstTerritoryMove = 12;

    /// <summary>Шаг между проверками предпросмотра территории.</summary>
    private const int TerritoryInterval = 16;

    /// <summary>Предел ожидания хода AI в тесте, секунд.</summary>
    private const int AiTimeoutSeconds = 30;

    /// <summary>Строка статуса идущей партии.</summary>
    private const string InProgressStatus = "Идёт";

    /// <summary>Строка статуса партии, завершённой по согласию сторон.</summary>
    private const string AgreementStatus = "Завершена по согласию сторон";

    /// <summary>Строка статуса партии, завершённой двумя пасами.</summary>
    private const string TwoPassesStatus = "Завершена двумя пасами";

    [Theory]
    [InlineData(9)]
    [InlineData(13)]
    [InlineData(19)]
    public void Уровень_8_Кю_С_Моделью_Доступен_И_Идёт_По_Пути_Нейросети(int side)
    {
        WithModelsDirectory(() =>
        {
            var size = new BoardSize((byte)side);
            var model = CreateKyu8(size);

            Assert.True(model.HasModelFor(size));
            Assert.False(model.HasLevelHint);
            Assert.Equal(DifficultyLevel.Kyu8, model.CurrentLevel);
            Assert.Equal("8 кю", model.Level);
            Assert.Equal(LevelChooser.Available(size, true), model.LevelOptions);
            Assert.Contains(DifficultyLevel.Kyu8, model.LevelOptions);
            Assert.Equal(model.LevelOptions.ToList().IndexOf(DifficultyLevel.Kyu8), model.SelectedLevelIndex);
            Assert.Equal(LevelChooser.Describe(DifficultyLevel.Kyu8, size, true), model.LevelDescription);
            Assert.Contains("нейросеть", model.LevelDescription, StringComparison.Ordinal);

            var selector = AiFactory.Create(
                DifficultyLevel.Kyu8,
                new Random(TestViewModel.Seed),
                size,
                new FakeEvaluator(),
                "models");

            Assert.True(Assert.IsType<MctsMoveSelector>(selector).UsesNetwork);
        });
    }

    [Theory]
    [InlineData(9)]
    [InlineData(13)]
    [InlineData(19)]
    public async Task Партия_8_Кю_Идёт_Человекоподобно_С_Отменой_Территорией_Счётом_И_Завершением(int side)
    {
        await WithModelsDirectoryAsync(async () =>
        {
            var size = new BoardSize((byte)side);
            var model = CreateKyu8(size);

            Assert.True(model.HasModelFor(size));
            Assert.Contains(DifficultyLevel.Kyu8, model.LevelOptions);
            Assert.Equal(DifficultyLevel.Kyu8, model.CurrentLevel);
            Assert.Equal("8 кю", model.Level);
            Assert.Equal(LevelChooser.Describe(DifficultyLevel.Kyu8, size, true), model.LevelDescription);

            model.StartGame();

            Assert.Equal(InProgressStatus, model.Status);
            Assert.Equal("0", model.MoveNumber);
            Assert.Equal("Чёрные", model.ToMove);
            Assert.False(model.HasOutcome);
            Assert.False(model.CanUndo);
            Assert.False(model.CanRedo);

            // До первых ходов отменять и возвращать нечего: вызовы не меняют состояние.
            Assert.False(await model.UndoAsync().WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));
            Assert.False(await model.RedoAsync().WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));
            Assert.Equal("0", model.MoveNumber);
            Assert.Equal("Чёрные", model.ToMove);

            var opening = OpeningPoints(size);
            var openingIndex = 0;
            var playerPlacements = 0;
            var movesSinceUndo = 0;
            var undoChecks = 0;
            var territoryChecks = 0;
            var nextTerritoryMove = FirstTerritoryMove;
            Point? lastPlayerPoint = null;

            while (model.IsGameInProgress
                && int.Parse(model.MoveNumber, CultureInfo.InvariantCulture) < MinMoves)
            {
                var beforeNumber = int.Parse(model.MoveNumber, CultureInfo.InvariantCulture);
                var boardBefore = model.Board;
                var point = ChooseHumanLikePoint(
                    model,
                    StoneColor.Black,
                    opening,
                    ref openingIndex,
                    playerPlacements,
                    lastPlayerPoint);

                if (point is null)
                {
                    // Легальных постановок для игрока не осталось — человек пасует.
                    Assert.True(await model.PassAsync().WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));
                    if (!model.IsGameInProgress)
                    {
                        break;
                    }

                    Assert.Equal(beforeNumber + 2, int.Parse(model.MoveNumber, CultureInfo.InvariantCulture));
                    Assert.Equal("Чёрные", model.ToMove);
                    movesSinceUndo += 2;
                    continue;
                }

                // Выбранная точка обязана быть пустой и легальной: политика не подгоняет правила.
                Assert.True(boardBefore.IsEmpty(point.Value), $"точка {point.Value} уже занята");
                Assert.True(
                    boardBefore.IsLegal(Move.Play(point.Value, StoneColor.Black)).IsSuccess,
                    $"ход {point.Value} нелегален");
                Assert.True(model.CanPlayMove);
                Assert.False(model.IsThinking);

                var played = await model.PlayMoveAsync(point.Value).WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds));

                Assert.True(played, $"ход {point.Value} на {side}×{side} отклонён на номере {beforeNumber}");
                lastPlayerPoint = point;
                playerPlacements++;
                Assert.False(model.IsThinking);

                if (model.IsGameInProgress)
                {
                    // Ход игрока и ответ AI: номер вырос на два, очередь снова у чёрных.
                    Assert.Equal(beforeNumber + 2, int.Parse(model.MoveNumber, CultureInfo.InvariantCulture));
                    Assert.Equal("Чёрные", model.ToMove);
                    Assert.Equal(StoneColor.Black, model.ToMoveColor);
                    Assert.False(model.HasOutcome);
                    Assert.Equal(InProgressStatus, model.Status);
                    movesSinceUndo += 2;
                }
                else
                {
                    Assert.True(model.HasOutcome);
                    break;
                }

                var afterNumber = int.Parse(model.MoveNumber, CultureInfo.InvariantCulture);

                if (afterNumber >= nextTerritoryMove)
                {
                    CheckScoreConsistency(model, size);
                    CheckTerritoryPreview(model, size);
                    territoryChecks++;
                    nextTerritoryMove += TerritoryInterval;
                }

                if (movesSinceUndo >= UndoInterval && model.CanUndo)
                {
                    await CheckUndoRedoAsync(model, size, afterNumber);
                    movesSinceUndo = 0;
                    undoChecks++;
                }
            }

            var playedMoves = int.Parse(model.MoveNumber, CultureInfo.InvariantCulture);

            // На 9×9, 13×13 и 19×19 партия с этим зерном не заканчивается раньше 50 полуходов:
            // лимит ходов 4×Area, два паса подряд невозможны, пока игрок ставит камни.
            Assert.Equal(MinMoves, playedMoves);
            Assert.True(model.IsGameInProgress, $"на {side}×{side} партия окончилась раньше 50 ходов");
            Assert.True(undoChecks >= 4, $"отмена/возврат проверены {undoChecks} раз на {side}×{side}");
            Assert.True(territoryChecks >= 3, $"территория проверена {territoryChecks} раз на {side}×{side}");
            Console.WriteLine($"QA 8 кю {side}×{side}: сыграно ходов = {playedMoves}, проверок отмены = {undoChecks}, территории = {territoryChecks}");

            // Завершение партии по согласию: позиция не меняется, итог и счёт согласованы.
            CheckScoreConsistency(model, size);
            var boardBeforeFinish = BoardFingerprint(model.Board);
            var moveNumberBeforeFinish = model.MoveNumber;
            Assert.True(model.CanFinishGame);

            Assert.True(await model.FinishGameAsync().WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));

            Assert.Equal(AgreementStatus, model.Status);
            Assert.Equal(moveNumberBeforeFinish, model.MoveNumber);
            Assert.Equal(boardBeforeFinish, BoardFingerprint(model.Board));
            Assert.True(model.HasOutcome);
            Assert.False(string.IsNullOrWhiteSpace(model.Outcome));
            Assert.False(model.CanFinishGame);
            Assert.False(model.CanPass);
            CheckScoreConsistency(model, size);
            CheckTerritoryPreview(model, size);

            // После конца партии ход и пас отклоняются, состояние не меняется.
            var endBoard = BoardFingerprint(model.Board);
            var endMoveNumber = model.MoveNumber;
            var endScore = model.Score;
            var legalAfterEnd = LegalMoves.For(model.Board, StoneColor.Black);
            Assert.NotEmpty(legalAfterEnd);
            Assert.False(await model.PlayMoveAsync(legalAfterEnd[0].Point).WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));
            Assert.False(await model.PassAsync().WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));
            Assert.False(await model.FinishGameAsync().WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));
            Assert.Equal(endBoard, BoardFingerprint(model.Board));
            Assert.Equal(endMoveNumber, model.MoveNumber);
            Assert.Equal(endScore, model.Score);
            Assert.Equal(AgreementStatus, model.Status);

            // «Новая партия» возвращает чистую доску и сбрасывает итог с разметкой.
            model.ShowTerritory = true;
            model.StartNewGame();

            Assert.Equal(InProgressStatus, model.Status);
            Assert.Equal("0", model.MoveNumber);
            Assert.Equal("Чёрные", model.ToMove);
            Assert.False(model.HasOutcome);
            Assert.False(model.HasTerritory);
            Assert.Null(model.Territory);
            Assert.Equal(DifficultyLevel.Kyu8, model.CurrentLevel);
            Assert.True(model.Board.EmptyPoints().Count() == size.Area);
        });
    }

    [Fact]
    public async Task Правила_В_Интерфейсе_Плен_Самоубийство_Ко_И_Занятая_Точка()
    {
        await WithModelsDirectoryAsync(async () =>
        {
            // Пленные: белый камень (0,0) снят ходом чёрных (0,1).
            var capture = CreateKyu8(BoardSize.Size9, StoneColor.White);
            var captured = capture.LoadGame(new SgfGame(
                BoardSize.Size9,
                Komi.For9x9,
                [
                    Move.Play(new Point(1, 0), StoneColor.Black),
                    Move.Play(new Point(0, 0), StoneColor.White),
                    Move.Play(new Point(8, 8), StoneColor.Black),
                    Move.Play(new Point(8, 0), StoneColor.White),
                    Move.Play(new Point(0, 1), StoneColor.Black)
                ],
                null));

            Assert.True(captured.IsSuccess, captured.Error);
            Assert.Equal("Белые", capture.ToMove);
            Assert.Equal(1, capture.CapturedWhite);
            Assert.Equal(0, capture.CapturedBlack);
            Assert.Equal(StoneColor.Empty, capture.Board.At(new Point(0, 0)));
            Assert.Contains("Пленные: чёрные 1 : 0 белые", capture.PrisonersLine, StringComparison.Ordinal);
            CheckScoreConsistency(capture, BoardSize.Size9);

            // Самоубийство и занятая точка: ход отклоняется, состояние не меняется.
            var model = CreateKyu8(BoardSize.Size9, StoneColor.Black);
            var loaded = model.LoadGame(new SgfGame(
                BoardSize.Size9,
                Komi.For9x9,
                [
                    Move.Play(new Point(4, 4), StoneColor.Black),
                    Move.Play(new Point(1, 0), StoneColor.White),
                    Move.Play(new Point(5, 5), StoneColor.Black),
                    Move.Play(new Point(0, 1), StoneColor.White)
                ],
                null));

            Assert.True(loaded.IsSuccess, loaded.Error);
            Assert.Equal("Чёрные", model.ToMove);
            Assert.Equal("4", model.MoveNumber);
            Assert.False(model.Board.IsLegal(Move.Play(new Point(0, 0), StoneColor.Black)).IsSuccess);

            var beforeBoard = BoardFingerprint(model.Board);
            var beforeScore = model.Score;
            var beforeRows = RowsFingerprint(model.DetailsScoreRows);

            Assert.False(await model.PlayMoveAsync(new Point(0, 0)).WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));
            Assert.Equal(beforeBoard, BoardFingerprint(model.Board));
            Assert.Equal("4", model.MoveNumber);
            Assert.Equal("Чёрные", model.ToMove);
            Assert.Equal(beforeScore, model.Score);
            Assert.Equal(beforeRows, RowsFingerprint(model.DetailsScoreRows));

            Assert.False(await model.PlayMoveAsync(new Point(4, 4)).WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));
            Assert.Equal(beforeBoard, BoardFingerprint(model.Board));
            Assert.Equal("4", model.MoveNumber);
            Assert.Equal("Чёрные", model.ToMove);
            CheckScoreConsistency(model, BoardSize.Size9);

            // Ко/суперко: белый захват (2,1) снял чёрный камень (2,2); обратный захват (2,2)
            // повторяет позицию после 7-го хода и запрещён правилом суперко.
            var ko = CreateKyu8(BoardSize.Size9, StoneColor.Black);
            var koLoaded = ko.LoadGame(new SgfGame(
                BoardSize.Size9,
                Komi.For9x9,
                [
                    Move.Play(new Point(2, 2), StoneColor.Black),
                    Move.Play(new Point(1, 2), StoneColor.White),
                    Move.Play(new Point(1, 1), StoneColor.Black),
                    Move.Play(new Point(3, 2), StoneColor.White),
                    Move.Play(new Point(3, 1), StoneColor.Black),
                    Move.Play(new Point(2, 3), StoneColor.White),
                    Move.Play(new Point(2, 0), StoneColor.Black),
                    Move.Play(new Point(2, 1), StoneColor.White)
                ],
                null));

            Assert.True(koLoaded.IsSuccess, koLoaded.Error);
            Assert.Equal("Чёрные", ko.ToMove);
            Assert.Equal("8", ko.MoveNumber);
            Assert.Equal(StoneColor.Empty, ko.Board.At(new Point(2, 2)));
            Assert.Equal(StoneColor.White, ko.Board.At(new Point(2, 1)));
            Assert.False(ko.Board.IsLegal(Move.Play(new Point(2, 2), StoneColor.Black)).IsSuccess);

            var koBoard = BoardFingerprint(ko.Board);
            var koScore = ko.Score;

            Assert.False(await ko.PlayMoveAsync(new Point(2, 2)).WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));
            Assert.Equal(koBoard, BoardFingerprint(ko.Board));
            Assert.Equal("8", ko.MoveNumber);
            Assert.Equal("Чёрные", ko.ToMove);
            Assert.Equal(koScore, ko.Score);
            CheckScoreConsistency(ko, BoardSize.Size9);
        });
    }

    [Fact]
    public async Task Два_Паса_На_8_Кю_Завершают_Партию_И_Блокируют_Дальнейшие_Ходы()
    {
        await WithModelsDirectoryAsync(async () =>
        {
            var model = CreateKyu8(BoardSize.Size9, StoneColor.White);
            var loaded = model.LoadGame(new SgfGame(
                BoardSize.Size9,
                Komi.For9x9,
                [
                    Move.Play(new Point(4, 4), StoneColor.Black),
                    Move.Play(new Point(5, 5), StoneColor.White),
                    Move.Pass(StoneColor.Black)
                ],
                null));

            Assert.True(loaded.IsSuccess, loaded.Error);
            Assert.Equal("Белые", model.ToMove);
            Assert.Equal("3", model.MoveNumber);

            Assert.True(await model.PassAsync().WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));

            Assert.Equal(TwoPassesStatus, model.Status);
            Assert.Equal("4", model.MoveNumber);
            Assert.True(model.HasOutcome);
            Assert.Equal("Победа белых", model.ResultHeadline);
            Assert.Equal("Победили белые", model.Outcome);
            Assert.Equal("Чёрные 0 : 5.5 Белые", model.Score);
            CheckScoreConsistency(model, BoardSize.Size9);

            var board = BoardFingerprint(model.Board);
            var score = model.Score;
            Assert.False(await model.PlayMoveAsync(new Point(0, 0)).WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));
            Assert.False(await model.PassAsync().WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds)));
            Assert.Equal(board, BoardFingerprint(model.Board));
            Assert.Equal("4", model.MoveNumber);
            Assert.Equal(score, model.Score);
            Assert.Equal(TwoPassesStatus, model.Status);
        });
    }

    [Fact]
    public void Территория_Простой_Позиции_Показывает_Окружённый_Угол()
    {
        var model = TestViewModel.Create(StoneColor.White, DifficultyLevel.Kyu30);
        var loaded = model.LoadGame(new SgfGame(
            BoardSize.Size9,
            Komi.For9x9,
            [
                Move.Play(new Point(1, 0), StoneColor.Black),
                Move.Play(new Point(7, 7), StoneColor.White),
                Move.Play(new Point(0, 1), StoneColor.Black),
                Move.Play(new Point(6, 7), StoneColor.White),
                Move.Play(new Point(1, 1), StoneColor.Black)
            ],
            null));

        Assert.True(loaded.IsSuccess, loaded.Error);
        Assert.False(model.HasTerritory);
        Assert.Null(model.Territory);

        var beforeBoard = BoardFingerprint(model.Board);
        var beforeMoveNumber = model.MoveNumber;
        var beforeToMove = model.ToMove;
        var beforeScore = model.Score;
        var beforeRows = RowsFingerprint(model.DetailsScoreRows);

        model.ShowTerritory = true;

        try
        {
            var territory = model.Territory;

            Assert.NotNull(territory);
            Assert.Equal(BoardSize.Size9.Area, territory!.Count);

            // Точка (0,0) окружена чёрными (1,0), (0,1), (1,1); остальная доска спорная.
            Assert.Equal(StoneColor.Black, territory[0]);
            Assert.Equal(StoneColor.Black, territory[1]);
            Assert.Equal(StoneColor.White, territory[(7 * 9) + 7]);
            Assert.Equal(StoneColor.Empty, territory[(4 * 9) + 4]);
            Assert.Equal(1, CountEmptyOwned(territory, model.Board, StoneColor.Black));
            Assert.Equal(0, CountEmptyOwned(territory, model.Board, StoneColor.White));
            Assert.Equal(4, territory.Count(owner => owner == StoneColor.Black));
            Assert.Equal(2, territory.Count(owner => owner == StoneColor.White));
            Assert.Equal("Чёрные 1 : 5.5 Белые", model.Score);
            CheckScoreConsistency(model, BoardSize.Size9);

            Assert.Equal(beforeBoard, BoardFingerprint(model.Board));
            Assert.Equal(beforeMoveNumber, model.MoveNumber);
            Assert.Equal(beforeToMove, model.ToMove);
            Assert.Equal(beforeScore, model.Score);
            Assert.Equal(beforeRows, RowsFingerprint(model.DetailsScoreRows));
        }
        finally
        {
            model.ShowTerritory = false;
        }

        Assert.False(model.HasTerritory);
        Assert.Null(model.Territory);
        Assert.Equal(beforeBoard, BoardFingerprint(model.Board));
        Assert.Equal(beforeMoveNumber, model.MoveNumber);
        Assert.Equal(beforeToMove, model.ToMove);
        Assert.Equal(beforeScore, model.Score);
        Assert.Equal(beforeRows, RowsFingerprint(model.DetailsScoreRows));
    }

    /// <summary>Создаёт модель партии 8 кю с подставной нейросетью для всех трёх досок.</summary>
    /// <param name="size">Размер доски.</param>
    /// <param name="color">Цвет игрока; по умолчанию чёрные.</param>
    /// <returns>Модель представления партии.</returns>
    private static MainViewModel CreateKyu8(BoardSize size, StoneColor? color = null) =>
        TestViewModel.Create(
            color ?? StoneColor.Black,
            DifficultyLevel.Kyu8,
            modelSizes: new HashSet<int> { 9, 13, 19 },
            size: size);

    /// <summary>Дебютные точки: углы и звёздные точки, затем 3-4/4-3/4-4/3-3.</summary>
    /// <param name="size">Размер доски.</param>
    /// <returns>Точки в детерминированном порядке обхода углов.</returns>
    private static IReadOnlyList<Point> OpeningPoints(BoardSize size)
    {
        var side = size.Value;
        var star = side == 9 ? 2 : 3;
        List<Point> points = [];
        HashSet<Point> seen = [];

        void Add(int x, int y)
        {
            var point = new Point((byte)x, (byte)y);

            if (point.IsOnBoard(size) && seen.Add(point))
            {
                points.Add(point);
            }
        }

        // Звёздные точки: на 9×9 — 3-3, на 13×13 и 19×19 — 4-4.
        Add(star, star);
        Add(side - 1 - star, star);
        Add(star, side - 1 - star);
        Add(side - 1 - star, side - 1 - star);

        // Угловые точки 3-4, 4-3, 4-4 и 3-3, зеркально по четырём углам.
        (int Dx, int Dy)[] offsets = [(2, 3), (3, 2), (3, 3), (2, 2)];

        foreach (var (cornerX, cornerY) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
        {
            foreach (var (dx, dy) in offsets)
            {
                var x = cornerX == 0 ? dx : side - 1 - dx;
                var y = cornerY == 0 ? dy : side - 1 - dy;
                Add(x, y);
            }
        }

        Add(side / 2, side / 2);

        return points.AsReadOnly();
    }

    /// <summary>Выбирает человекоподобный легальный ход игрока.</summary>
    /// <param name="model">Модель представления.</param>
    /// <param name="color">Цвет игрока.</param>
    /// <param name="opening">Дебютные точки по порядку.</param>
    /// <param name="openingIndex">Индекс следующей дебютной точки.</param>
    /// <param name="playerPlacements">Сколько камней игрок уже поставил.</param>
    /// <param name="lastPlayerPoint">Точка последнего хода игрока или <c>null</c>.</param>
    /// <returns>Пустая легальная точка или <c>null</c>, если легальных постановок нет.</returns>
    private static Point? ChooseHumanLikePoint(
        MainViewModel model,
        StoneColor color,
        IReadOnlyList<Point> opening,
        ref int openingIndex,
        int playerPlacements,
        Point? lastPlayerPoint)
    {
        var board = model.Board;
        var legal = LegalMoves.For(board, color);

        if (legal.Count == 0)
        {
            return null;
        }

        HashSet<Point> legalPoints = [.. legal.Select(move => move.Point)];

        if (playerPlacements < OpeningPlayerMoves)
        {
            while (openingIndex < opening.Count)
            {
                var candidate = opening[openingIndex++];

                if (legalPoints.Contains(candidate))
                {
                    return candidate;
                }
            }
        }

        // Свои глаза не заполняем: точка, у которой все соседи по стороне — свои камни.
        List<Point> candidates = [.. legalPoints.Where(point => !IsOwnEyeFill(board, point, color))];

        if (candidates.Count == 0)
        {
            candidates = [.. legalPoints];
        }

        var center = new Point((byte)(board.Size.Value / 2), (byte)(board.Size.Value / 2));
        var anchor = model.LastMove ?? lastPlayerPoint ?? center;
        Point[] stones = [.. board.AllPoints().Where(point => board.At(point) != StoneColor.Empty)];
        Point? ownLast = lastPlayerPoint;

        return candidates
            .OrderByDescending(point => HasAdjacentStone(board, point))
            .ThenBy(point => Distance(point, anchor))
            .ThenBy(point => ownLast is { } last ? Distance(point, last) : 0)
            .ThenBy(point => stones.Length == 0 ? int.MaxValue : stones.Min(stone => Distance(point, stone)))
            .ThenBy(point => point.Y)
            .ThenBy(point => point.X)
            .First();
    }

    /// <summary>Проверяет, что все соседи точки по стороне — свои камни (заполнение своего глаза).</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="point">Проверяемая точка.</param>
    /// <param name="color">Цвет игрока.</param>
    /// <returns><c>true</c>, если у точки есть соседи и все они цвета игрока.</returns>
    private static bool IsOwnEyeFill(Board board, Point point, StoneColor color)
    {
        var hasNeighbor = false;

        foreach (var neighbor in point.Neighbors(board.Size))
        {
            hasNeighbor = true;

            if (board.At(neighbor) != color)
            {
                return false;
            }
        }

        return hasNeighbor;
    }

    /// <summary>Есть ли у точки соседний камень по стороне.</summary>
    /// <param name="board">Позиция.</param>
    /// <param name="point">Точка.</param>
    /// <returns><c>true</c>, если хотя бы один сосед занят камнем.</returns>
    private static bool HasAdjacentStone(Board board, Point point)
    {
        foreach (var neighbor in point.Neighbors(board.Size))
        {
            if (board.At(neighbor) != StoneColor.Empty)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Манхэттенское расстояние между точками.</summary>
    /// <param name="first">Первая точка.</param>
    /// <param name="second">Вторая точка.</param>
    /// <returns>Сумма модулей разностей координат.</returns>
    private static int Distance(Point first, Point second) =>
        Math.Abs(first.X - second.X) + Math.Abs(first.Y - second.Y);

    /// <summary>Проверяет отмену и возврат пары ходов (игрок + AI) относительно снимка.</summary>
    /// <param name="model">Модель представления.</param>
    /// <param name="size">Размер доски.</param>
    /// <param name="beforeMoves">Номер хода до отмены.</param>
    /// <returns>Задача проверки.</returns>
    private static async Task CheckUndoRedoAsync(MainViewModel model, BoardSize size, int beforeMoves)
    {
        Assert.True(model.CanUndo);
        Assert.False(model.CanRedo);

        var snapshotBoard = BoardFingerprint(model.Board);
        var snapshotMoveNumber = model.MoveNumber;
        var snapshotToMove = model.ToMove;
        var snapshotScore = model.Score;
        var snapshotRows = RowsFingerprint(model.DetailsScoreRows);
        var snapshotStatus = model.Status;

        var undone = await model.UndoAsync().WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds));

        Assert.True(undone);
        Assert.False(model.IsThinking);
        Assert.Equal(beforeMoves - 2, int.Parse(model.MoveNumber, CultureInfo.InvariantCulture));
        Assert.Equal(snapshotToMove, model.ToMove);
        Assert.Equal("Чёрные", model.ToMove);
        Assert.Equal(snapshotStatus, model.Status);
        Assert.Equal(beforeMoves > 2, model.CanUndo);
        Assert.True(model.CanRedo);
        Assert.NotEqual(snapshotBoard, BoardFingerprint(model.Board));
        CheckScoreConsistency(model, size);

        var undoneBoard = BoardFingerprint(model.Board);

        var redone = await model.RedoAsync().WaitAsync(TimeSpan.FromSeconds(AiTimeoutSeconds));

        Assert.True(redone);
        Assert.False(model.IsThinking);
        Assert.Equal(snapshotMoveNumber, model.MoveNumber);
        Assert.Equal(snapshotToMove, model.ToMove);
        Assert.Equal(snapshotScore, model.Score);
        Assert.Equal(snapshotRows, RowsFingerprint(model.DetailsScoreRows));
        Assert.Equal(snapshotStatus, model.Status);
        Assert.Equal(snapshotBoard, BoardFingerprint(model.Board));
        Assert.NotEqual(undoneBoard, snapshotBoard);
        Assert.False(model.CanRedo);
        Assert.True(model.CanUndo);
    }

    /// <summary>Проверяет предпросмотр территории и неизменность состояния при переключении.</summary>
    /// <param name="model">Модель представления.</param>
    /// <param name="size">Размер доски.</param>
    private static void CheckTerritoryPreview(MainViewModel model, BoardSize size)
    {
        Assert.False(model.HasTerritory);
        Assert.Null(model.Territory);

        var boardBefore = model.Board;
        var boardFingerprint = BoardFingerprint(boardBefore);
        var moveNumber = model.MoveNumber;
        var toMove = model.ToMove;
        var status = model.Status;
        var score = model.Score;
        var rows = RowsFingerprint(model.DetailsScoreRows);
        var deadRevision = model.DeadRevision;
        var deadPoints = model.DeadPoints.ToHashSet();

        try
        {
            model.ShowTerritory = true;

            Assert.True(model.HasTerritory);
            var territory = model.Territory;

            Assert.NotNull(territory);
            Assert.Equal(size.Area, territory!.Count);
            Assert.All(territory, owner => Assert.True(
                owner == StoneColor.Black || owner == StoneColor.White || owner == StoneColor.Empty,
                $"недопустимый владелец точки: {owner.Name}"));

            // Владение совпадает с Core-скорингом по доске подсчёта (без мёртвых камней).
            Assert.Equal(ExpectedTerritory(model), territory);

            foreach (var point in model.Board.AllPoints())
            {
                var index = (point.Y * size.Value) + point.X;
                var stone = model.Board.At(point);

                if (stone != StoneColor.Empty && !deadPoints.Contains(point))
                {
                    // Живой камень остаётся своим цветом: знак территории ставится только на пустые точки.
                    Assert.Equal(stone, territory[index]);
                }
                else if (stone == StoneColor.Empty)
                {
                    // Пустая точка принадлежит чёрным, белым или нейтральна.
                    Assert.True(
                        territory[index] == StoneColor.Black
                        || territory[index] == StoneColor.White
                        || territory[index] == StoneColor.Empty);
                }
            }

            Assert.Same(boardBefore, model.Board);
            Assert.Equal(boardFingerprint, BoardFingerprint(model.Board));
            Assert.Equal(moveNumber, model.MoveNumber);
            Assert.Equal(toMove, model.ToMove);
            Assert.Equal(status, model.Status);
            Assert.Equal(score, model.Score);
            Assert.Equal(rows, RowsFingerprint(model.DetailsScoreRows));
            Assert.Equal(deadRevision, model.DeadRevision);
        }
        finally
        {
            model.ShowTerritory = false;
        }

        Assert.False(model.HasTerritory);
        Assert.Null(model.Territory);
        Assert.Same(boardBefore, model.Board);
        Assert.Equal(boardFingerprint, BoardFingerprint(model.Board));
        Assert.Equal(moveNumber, model.MoveNumber);
        Assert.Equal(toMove, model.ToMove);
        Assert.Equal(status, model.Status);
        Assert.Equal(score, model.Score);
        Assert.Equal(rows, RowsFingerprint(model.DetailsScoreRows));
        Assert.Equal(deadRevision, model.DeadRevision);
    }

    /// <summary>Сверяет счёт партии с пересчётом по Core, строками подробностей и итогом.</summary>
    /// <param name="model">Модель представления.</param>
    /// <param name="size">Размер доски.</param>
    private static void CheckScoreConsistency(MainViewModel model, BoardSize size)
    {
        // CurrentScore в модели представления закрыт; наружу он выходит строкой Score,
        // строками DetailsScoreRows и итогом. Сверяем всё это с независимым пересчётом Core.
        var expected = ExpectedScore(model, size);

        Assert.Equal(expected.ToString(), model.Score);

        var chinese = model.ScoringRule == ScoringRule.Chinese;
        var blackPoints = chinese ? expected.BlackArea : expected.BlackTerritoryPoints;
        var whitePoints = (chinese ? expected.WhiteArea : expected.WhiteTerritoryPoints) + expected.Komi.Value;
        var rows = model.DetailsScoreRows;

        Assert.Equal(3, rows.Count);
        Assert.Equal("Итог", rows[2].Key);
        Assert.Equal(NumberText(blackPoints), rows[0].Value);
        Assert.Equal(NumberText(whitePoints), rows[1].Value);
        Assert.Equal(ExpectedTotal(expected), rows[2].Value);

        if (model.HasOutcome && !model.NeedsScoreConfirmation)
        {
            var expectedOutcome = expected.Winner == StoneColor.Black
                ? "Победили чёрные"
                : expected.Winner == StoneColor.White
                    ? "Победили белые"
                    : "Ничья";
            var expectedHeadline = expected.Winner == StoneColor.Black
                ? "Победа чёрных"
                : expected.Winner == StoneColor.White
                    ? "Победа белых"
                    : "Ничья";

            Assert.Equal(expectedOutcome, model.Outcome);
            Assert.Equal(expectedHeadline, model.ResultHeadline);
        }
        else if (!model.HasOutcome)
        {
            Assert.Equal(string.Empty, model.Outcome);
            Assert.Equal(string.Empty, model.ResultHeadline);
        }
    }

    /// <summary>Пересчитывает итог партии по Core: доска, мёртвые, пленные, коми и система.</summary>
    /// <param name="model">Модель представления.</param>
    /// <param name="size">Размер доски.</param>
    /// <returns>Ожидаемый итог.</returns>
    private static FinalScore ExpectedScore(MainViewModel model, BoardSize size)
    {
        var score = Endgame.Finalize(
            model.Board,
            model.DeadPoints,
            Komi.For(size),
            model.CapturedWhite,
            model.CapturedBlack,
            model.ScoringRule);

        if (!model.IsPositionUnfinished)
        {
            return score;
        }

        return score with
        {
            BlackTerritory = 0,
            WhiteTerritory = 0,
            Neutral = score.BlackTerritory + score.WhiteTerritory + score.Neutral
        };
    }

    /// <summary>Ожидаемая строка «Итог» окна подробностей по правилам модели представления.</summary>
    /// <param name="score">Итог партии.</param>
    /// <returns>«Ничья», «Чёрные +4,5» или «Белые +2».</returns>
    private static string ExpectedTotal(FinalScore score)
    {
        var winner = score.Winner;
        var margin = score.Rule == ScoringRule.Chinese ? score.AreaMargin : score.TerritoryMargin;

        if (winner == StoneColor.Empty || margin <= 0)
        {
            return "Ничья";
        }

        var side = winner == StoneColor.Black ? "Чёрные" : "Белые";

        return $"{side} +{NumberText(margin)}";
    }

    /// <summary>Ожидаемое владение точками: Scorer.Ownership по доске подсчёта.</summary>
    /// <param name="model">Модель представления.</param>
    /// <returns>Цвет владельца каждой точки в порядке обхода доски.</returns>
    private static StoneColor[] ExpectedTerritory(MainViewModel model)
    {
        var cleared = model.DeadPoints.Count == 0
            ? model.Board
            : Endgame.ClearedBoard(model.Board, model.DeadPoints);
        var ownership = Scorer.Ownership(cleared);

        if (!model.IsPositionUnfinished)
        {
            return [.. ownership];
        }

        // На недоигранной позиции владение пустых точек снимается: остаются только камни.
        var neutral = new StoneColor[ownership.Count];
        Array.Fill(neutral, StoneColor.Empty);

        foreach (var point in cleared.AllPoints())
        {
            if (cleared.At(point) != StoneColor.Empty)
            {
                neutral[(point.Y * cleared.Size.Value) + point.X] = ownership[(point.Y * cleared.Size.Value) + point.X];
            }
        }

        return neutral;
    }

    /// <summary>Число пустых точек заданного цвета в разметке территории.</summary>
    /// <param name="territory">Владение точками.</param>
    /// <param name="board">Позиция.</param>
    /// <param name="owner">Цвет владельца.</param>
    /// <returns>Сколько пустых точек принадлежит цвету.</returns>
    private static int CountEmptyOwned(IReadOnlyList<StoneColor> territory, Board board, StoneColor owner)
    {
        var count = 0;

        foreach (var point in board.AllPoints())
        {
            if (board.At(point) == StoneColor.Empty
                && territory[(point.Y * board.Size.Value) + point.X] == owner)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Число для интерфейса: дробная часть через запятую, лишние нули не показываются.</summary>
    /// <param name="value">Число.</param>
    /// <returns>Например, «5,5» или «4».</returns>
    private static string NumberText(double value) =>
        value.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Слепок камней доски: строка из B/W/. в порядке обхода.</summary>
    /// <param name="board">Позиция.</param>
    /// <returns>Строка длиной Area.</returns>
    private static string BoardFingerprint(Board board)
    {
        var chars = new char[board.Size.Area];
        var index = 0;

        foreach (var point in board.AllPoints())
        {
            var color = board.At(point);
            chars[index++] = color == StoneColor.Black ? 'B' : color == StoneColor.White ? 'W' : '.';
        }

        return new string(chars);
    }

    /// <summary>Слепок строк счёта: пары «поле — значение» через перевод строки.</summary>
    /// <param name="rows">Строки счёта.</param>
    /// <returns>Строка для сравнения снимков.</returns>
    private static string RowsFingerprint(IReadOnlyList<KeyValuePair<string, string>> rows) =>
        string.Join('\n', rows.Select(row => $"{row.Key}={row.Value}"));

    /// <summary>Временно задаёт каталог моделей для проверки.</summary>
    /// <param name="test">Проверка, которой нужен заданный каталог.</param>
    private static void WithModelsDirectory(Action test)
    {
        var previous = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = "models";

        try
        {
            test();
        }
        finally
        {
            global::GoEngine.App.App.ModelsDirectory = previous;
        }
    }

    /// <summary>Временно задаёт каталог моделей для асинхронной проверки.</summary>
    /// <param name="test">Проверка, которой нужен заданный каталог.</param>
    /// <returns>Задача проверки.</returns>
    private static async Task WithModelsDirectoryAsync(Func<Task> test)
    {
        var previous = global::GoEngine.App.App.ModelsDirectory;
        global::GoEngine.App.App.ModelsDirectory = "models";

        try
        {
            await test();
        }
        finally
        {
            global::GoEngine.App.App.ModelsDirectory = previous;
        }
    }
}

# T-086: план исправлений перепроверки шага 1

Дата: 2026-12-15. Спека — `docs/superpowers/specs/2026-12-15-t086-reverification-fixes-design.md`.

## Порядок правок

1. `src/GoEngine.App/ViewModels/ReviewViewModel.cs`
   - `StartCostAnalysis()`: при 0-м ходе — только `ResetCost()`; без оценщика — синхронно
     `_session.EvaluateCost(moveNumber)` и запись недоступной цены, без `Task.Run`; с
     оценщиком — `AnalyzeAsync` как раньше.
   - Помощник `UnavailableCost(session, moveNumber)` — `new ReviewCost(moveNumber, ход, null,
     null, null)`.
   - `AnalyzeAsync`: при отказе (`!result.IsSuccess`) и в `catch` ставить недоступную цену
     вместо `null`, чтобы `ShowsCost` оставался `true`, а `CostText` — `CostUnavailableText`.
   - `Back()`, `Restart()`, `SelectGame()`: `StartCostAnalysis()` вместо `ResetCost()`;
     конструктор после восстановления хода — `StartCostAnalysis()`.
   - Русские XML-доки и комментарии («почему»).
2. `src/GoEngine.Tests/Problems/ReviewCostTests.cs`
   - Тест «заранее размеченная партия»: 4 хода на 13×13, подставной оценщик с заданными
     `ScoreLead` по позициям; проверка потерь по ходам `[10.0, 7.0, 2.5, 6.0]`, `Costs` и
     `ExpensiveCosts(5.0)` → ходы `[0, 1, 3]` с потерями `[10.0, 7.0, 6.0]`.
   - Тест `ReviewCost.Comment` для `LossWinProbability`: «…% вероятности победы», без «очк».
   - Тест `ReviewSession.EvaluateCost` на 13×13 с `ScoreLead = null`, заданными
     `WinProbability`: `LossWinProbability != null`, `LossPoints == null`, комментарий без очков.
3. `src/GoEngine.App.Tests/ViewModels/ReviewViewModelTests.cs`
   - `CostText` для `LossWinProbability` (строка «% вероятности победы»).
   - Без оценщика после `Next()`: `ShowsCost == true`, `CostText == CostUnavailableText`,
     `Cost == недоступная цена` с номером хода 0.
   - Оценщик бросает исключение: после ожидания `ShowsCost == true`,
     `CostText == CostUnavailableText`, `HasCost == false`, без падения; добавить
     `ThrowingEvaluator`.
   - Тесты Back (с оценщиком — цена нового хода считается), Restart (0-й ход — цены нет),
     SelectGame (0-й ход — цена сброшена), восстановление сохранённого хода (без оценщика —
     синхронно «недоступна»; с оценщиком — считается).
4. `src/GoEngine.App.Headless.Tests/Headless/ReviewHeadlessTests.cs`
   - Тест: без оценщика после «Далее» `CostTextBlock` виден и равен `CostUnavailableText`.
5. `src/GoEngine.App.Headless.Tests/Support/HeadlessSession.cs`
   - Перед `_session.Dispose()`: отменить токен (`CancellationField`), дождаться
     `_dispatchTask` (`DispatchTaskField`) через `WaitAsync(таймаут)`; fault не глотать,
     таймаут — русская `InvalidOperationException` вместо зависания.
   - `AbortBroken`: только `Cancel()`, без `CompleteAdding()`; удалить `QueueField`.
   - Обновить XML-доки/комментарии; при обновлении Avalonia сверить приватные поля.
6. `DECISIONS.md`: D-161 — дата 2026-12-15, вторая гонка `Dispose` и её обход, обновлённые
   проверки.
7. `docs/08-known-issues.md`: строка про флаки и блок D-161 — добавить вторую гонку.

## Проверки (последовательно, без параллельных сборок/тестов)

1. `dotnet build src/GoEngine.sln` — 0 предупреждений / 0 ошибок.
2. `TEMP/TMP=artifacts/test-temp`; `dotnet run --project src/GoEngine.Tools.TestRunner --
   --no-build -- <dll>` для `GoEngine.Tests`, `GoEngine.App.Tests`,
   `GoEngine.App.Headless.Tests` — зафиксировать точные строки «Найдено тестов /
   Пройдено / провалено / пропущено».
3. Стабильность: `GoEngine.App.Tests` и `GoEngine.App.Headless.Tests` ещё по 2 прогона;
   `pwsh -NoProfile -File check.ps1` 2–3 раза.
4. `git diff --check` — чисто; `git status --short` — только ожидаемые файлы; коммит не делать.

## Риски

- Сборки и тесты пишут в общие `bin/obj`: выполнять строго по очереди.
- Конструктор `ReviewViewModel` при восстановлении с оценщиком запускает фоновую задачу до
  появления подписчиков; публикация идёт через `Dispatch` и не падает, а без оценщика — синхронна.
- Отражение по приватным полям `HeadlessUnitTestSession` привязано к Avalonia 11.3.23.
- `WaitAsync` в `HeadlessSession.Dispose` ждёт цикл диспетчера до 10 с; при зависшем действии
  тест упадёт с понятным сообщением, а не зависнет.

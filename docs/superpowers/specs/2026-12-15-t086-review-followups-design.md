# T-086, шаг 1 — нереализованные рекомендации ревьюера (дизайн)

Дата: 2026-12-15. Ветка `task/T-086-review-followups` от `main` `624d067`.

Правило `backend.md` §3: «`catch` без обработки запрещён: либо `Result` и понятное сообщение игроку,
либо лог (`AppLog`, `CrashReporter`) и пересообщение. Проглоченное исключение — дефект… Тексты
ошибок — на русском и пригодны для показа; технические подробности — в лог». Правило
`backend.md` §5: XML-доки на русском, комментарии объясняют «почему», ссылки на `D-xxx` по делу.

Рекомендации независимого ревьюера шага 1 не блокировали приёмку, но оставляли грязь в тестовой
обвязке Headless, скрытые инварианты в модели разбора и потерю причины отказа оценки в логе.
Поведение движка, правила игры и текст для игрока не меняются.

## 1. `HeadlessSession.Dispose` — уборка платформы при faulted-задаче и таймауте

Сейчас `Dispose()` вызывает `StopDispatcher()`, `_session.Dispose()`, затем
`Dispatcher.ResetForUnitTests` и `SkiaPlatform.Initialize()`. Если `StopDispatcher` бросает
исключение (задача диспетчера faulted или таймаут), уборка платформы пропускается: следующие
headless-тесты видят диспетчер, привязанный к остановленному потоку, или остаются без шрифтов.

Решение (`src/GoEngine.App.Headless.Tests/Support/HeadlessSession.cs`):
- Уборка платформы выносится в `ResetPlatform()` и вызывается в `finally` `Dispose()` при любом
  исходе `StopDispatcher`.
- Исходное исключение `StopDispatcher` сохраняется и пробрасывается после уборки платформы
  (`ExceptionDispatchInfo`), не глотается и не подменяется вторичным.
- При таймауте `_session.Dispose()` не вызывается: цикл диспетчера не завершился, ожидание
  задачи в `Dispose()` повисло бы; сессия остаётся недоразобранной — это явно сказано в XML-доке
  и комментарии.
- При faulted-задаче сессия уже завершилась: `_session.Dispose()` безопасен (не зависнет), его
  повторное `AggregateException` от `_dispatchTask.Wait()` не подменяет исходную ошибку.
- `AbortBroken` для сломанной сессии `StartNew` тоже возвращает платформу в чистое состояние
  (`ResetPlatform()` после отмены токена), без второго сброса в одном пути.
- В `<remarks>` класса — ссылка на `D-161` (`DECISIONS.md`).

## 2. `ReviewViewModel.StartCostAnalysis` — инвариант прогресса и уведомления

Синхронная ветка при `_evaluator is null` не вызывала `NotifyCost`, а `_evaluationProgress`
оставался 0 при успехе (в `AnalyzeAsync` при успехе ставится 100). Решение: в синхронной ветке
при успехе ставить `_evaluationProgress = 100` (как в `AnalyzeAsync`), при отказе — 0; отдельный
`NotifyCost` не добавляется — комментарий фиксирует инвариант: все call-sites после старта экрана
заканчиваются `NotifyAll()`, а `PropertyNames` уже содержит свойства цены; конструктор вызывает
`StartCostAnalysis` до появления подписчиков. Тесты не меняются.

## 3. Внешняя отмена `EvaluateAsync`/`RetryAsync` сбрасывает `_isEvaluating`

При отмене внешнего `CancellationToken` `EvaluateCost` возвращает `Fail`, а `Dispatch` в
`AnalyzeAsync` выходит по `!IsCurrentAnalysis` (`!token.IsCancellationRequested`), не сбрасывая
`_isEvaluating` — экран зависает в «идёт оценка». Решение: в обоих `Dispatch` (успешный результат
и `catch`) при `!IsCurrentAnalysis` вызывать `ResetExternalCancellation`: если токен отменён и
запрос всё ещё тот же самый (версия, сессия, номер хода совпадают, проверка без токена), то
сбросить `_isEvaluating`, `_evaluationProgress = 0` и вызвать `NotifyCost()`. Если версия/сессия/
ход сменились (новый анализ или переход), состояние не трогается — чужой расчёт не сбрасываем.
Цена не подменяется: остаётся прежней/`null`. Добавляется тест: внешний CTS отменяется во время
оценки → `IsEvaluating == false` после ожидания, без падения; существующий тест отмены при
переходе не меняется.

## 4. Логирование причины отказа `Result.Fail`

`_ = AnalyzeAsync(...)` из `StartCostAnalysis` терял причину отказа `EvaluateCost`. В
`AppLogMessages` добавляется сообщение `ReviewCostFailed` (EventId 1045, Warning, на русском,
структурированные параметры `{GameId}`, `{Number}`, `{Reason}`; причина — технические
подробности). В `ReviewViewModel` уже есть `ILogger _log = AppLog.For<ReviewViewModel>()`, поэтому
контракт конструктора и композиция не меняются. В `AnalyzeAsync` логируется `result.Error` при
`!result.IsSuccess` и `exception.Message` в `catch`; в синхронной ветке `StartCostAnalysis` — при
`!result.IsSuccess`. Текст для игрока в UI не меняется.

## 5. VM-тест 9×9 с оценщиком

В `src/GoEngine.App.Tests/ViewModels/ReviewViewModelTests.cs` добавляется тест на `TestGame9()` с
`LeadEvaluator`: `EvaluateCost` на 9×9 возвращает `Ok(Unavailable(moveNumber, played, best))`,
поэтому проверяются `ShowsCost == true`, `CostText == ReviewViewModel.CostUnavailableText`,
`HasBestMove == true` (ветка успеха сохраняет лучший ход политики). Существующие тесты не
ослабляются.

## 6. Мелочи

- В `ReviewCostTests.ScriptedEvaluator` вместо `InvalidOperationException` бросается
  `AiException` с тем же текстом — единообразие с `WeightedEvaluator`/`ThrowingEvaluator`;
  проверки не ждут конкретный тип.
- В `HeadlessSession` добавлена ссылка на `D-161` в `<remarks>` класса.

## Проверки

1. `dotnet build src/GoEngine.sln` — 0 предупреждений / 0 ошибок.
2. Три набора через `dotnet run --project src/GoEngine.Tools.TestRunner --no-build -- <dll>` с
   `TEMP/TMP=artifacts/test-temp`: `GoEngine.Tests`, `GoEngine.App.Tests`,
   `GoEngine.App.Headless.Tests` — точные строки «Найдено тестов / Пройдено / провалено /
   пропущено».
3. `GoEngine.App.Tests` и `GoEngine.App.Headless.Tests` — ещё по 2 прогона (всего по 3).
4. `git diff --check` — чисто. Коммит и пуш не выполняются.

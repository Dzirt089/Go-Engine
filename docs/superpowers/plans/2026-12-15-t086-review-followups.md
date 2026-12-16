# T-086: план правок по рекомендациям ревьюера шага 1

Дата: 2026-12-15. Спека — `docs/superpowers/specs/2026-12-15-t086-review-followups-design.md`.

## Порядок правок

1. `src/GoEngine.App/Services/Logging/AppLogMessages.cs`
   - Добавить `[LoggerMessage]` `ReviewCostFailed` (EventId 1045, Warning):
     «Партия {GameId}: оценка хода {Number} не удалась; технические подробности: {Reason}».
2. `src/GoEngine.App/ViewModels/ReviewViewModel.cs`
   - `StartCostAnalysis()`: синхронная ветка без оценщика — `_evaluationProgress = 100` при
     успехе / 0 при отказе, комментарий об инварианте `NotifyAll` и `PropertyNames`; логировать
     `result.Error` при отказе.
   - `AnalyzeAsync`: логировать `result.Error` при `!result.IsSuccess` и `exception.Message` в
     `catch` через `AppLogMessages.ReviewCostFailed(_log, ...)`; штатную отмену
     (`token.IsCancellationRequested` или `OperationCanceledException`) не логировать — иначе
     переход по ходам и закрытие экрана засоряют лог предупреждениями (замечание ревьюера шага 2).
   - `AnalyzeAsync`: в обоих `Dispatch` при `!IsCurrentAnalysis` — `ResetExternalCancellation`
     (сброс `_isEvaluating`/`_evaluationProgress` и `NotifyCost`, только если токен отменён и
     версия/сессия/ход те же); проверка `IsSameAnalysis` без токена; XML-доки/комментарии.
3. `src/GoEngine.App.Tests/ViewModels/ReviewViewModelTests.cs`
   - Тест 9×9 с `LeadEvaluator`: `ShowsCost == true`, `CostText == CostUnavailableText`,
     `HasBestMove == true`.
   - Тест внешней отмены: `BlockingEvaluator` (блокирует каждый вызов шлюзом), `Next()`,
     `RetryAsync(cancellationToken)`, отмена CTS и открытие шлюза → `result.IsSuccess == false`,
     после ожидания `IsEvaluating == false`.
4. `src/GoEngine.App.Headless.Tests/Support/HeadlessSession.cs`
   - `ResetPlatform()` — `Dispatcher.ResetForUnitTests` + `SkiaPlatform.Initialize`.
   - `Dispose()`: сохранить исключение `StopDispatcher`, уборку платформы делать в `finally`,
     пробросить исходное исключение через `ExceptionDispatchInfo`; при таймауте не вызывать
     `_session.Dispose()` (сессия остаётся недоразобранной — в XML-доке/комментарии); при
     faulted-задаче сессия завершилась — освободить, вторичное `AggregateException` не подменяет
     исходное.
   - `AbortBroken`: после отмены токена вызвать `ResetPlatform()` (один сброс на путь).
   - В `<remarks>` класса — ссылка на `D-161` (`DECISIONS.md`); обновить `StopDispatcher` док.
5. `src/GoEngine.Tests/Problems/ReviewCostTests.cs`
   - `ScriptedEvaluator`: `throw new AiException(...)` вместо `InvalidOperationException`.

## Проверки (последовательно, без параллельных сборок/тестов)

1. `dotnet build src/GoEngine.sln` — 0 предупреждений / 0 ошибок.
2. `TEMP/TMP=artifacts/test-temp`; `dotnet run --project src/GoEngine.Tools.TestRunner --
   --no-build -- <dll>` для `GoEngine.Tests`, `GoEngine.App.Tests`,
   `GoEngine.App.Headless.Tests` — зафиксировать точные строки «Найдено тестов / Пройдено /
   провалено / пропущено».
3. `GoEngine.App.Tests` и `GoEngine.App.Headless.Tests` ещё по 2 прогона (всего 3).
4. `git diff --check` — чисто; `git status --short` — только ожидаемые файлы; коммит не делать.

## Риски

- Тест внешней отмены использует шлюз `ManualResetEventSlim`: в `finally` шлюз обязательно
  открывается, иначе фоновые задачи повиснут до таймаута оценщика (5 с).
- `AnalyzeAsync` логирует отказ в фоне; `ILogger` потокобезопасен, файловый провайдер пишет
  через собственный замок.
- Уборка платформы в `finally` `Dispose()` при падении `StopDispatcher`: `ResetPlatform` может
  бросить своё исключение — тогда оно заменит исходное; отражение и `SkiaPlatform.Initialize` в
  тестах стабильны.
- Отражение по приватным полям `HeadlessUnitTestSession` по-прежнему привязано к Avalonia 11.3.23.

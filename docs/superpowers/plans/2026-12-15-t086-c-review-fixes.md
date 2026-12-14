# T-086: план исправлений по ревью фазы C

## Порядок

1. `src/GoEngine.Problems/Reviews/ReviewSession.cs`
   - XML `Positions` и `BoardBefore` — снимок `_positions[moveNumber]`, реплей только для
     отсутствующего индекса; доступ под `_sync`.
   - `Costs` (IReadOnlyList по номерам ходов) и `ExpensiveCosts(double thresholdPoints)` с XML.
   - Проверка `cancellationToken` после оценки корня до ветки 9×9.
2. `src/GoEngine.App/ViewModels/ReviewViewModel.cs`
   - Захват `SynchronizationContext` в конструкторе, `Dispatch` для прогресса и публикации.
   - Версия запроса `_analysisVersion`, проверки отмены/сессии/хода перед публикацией.
   - `AnalyzeAsync` сам отменяет и пересоздаёт `_analysis`; `ResetCost`/`Dispose` бампают версию.
   - `ExpensiveMoves` + уведомление в `NotifyCost`.
3. `src/GoEngine.App/Views/ReviewView.axaml` — панель цены: `CostTextBlock`, `CostProgress`,
   `RetryButton`, `ExportSgfButton`.
4. `src/GoEngine.App/Views/ReviewView.axaml.cs` — `Wire` для кнопок, экспорт через
   `SgfStore`/файловый диалог по образцу `BoardView.SaveGameAsync`.
5. Тесты:
   - `src/GoEngine.Tests/Problems/ReviewCostTests.cs` — дорогие ходы, снимок позиции, отмена на 9×9.
   - `src/GoEngine.App.Tests/ViewModels/ReviewViewModelTests.cs` — цена после Next, «Ещё раз»,
     отмена при переходе, контекст синхронизации.
   - `src/GoEngine.App.Headless.Tests/Headless/ReviewHeadlessTests.cs` — экран разбора:
     CostText, кнопки, пересчёт по «Ещё раз».

## Проверки

- Сборка: `dotnet build src/GoEngine.sln -c Debug -p:NuGetAudit=false -nodeReuse:false` — 0/0.
- Тест-раннер три набора — цифры вставить.
- `git diff --check` — чисто.

## Риски

- Сборка одна на репозиторий: параллельный прогон другого агента может дать MSB3027.
- Headless-тест с фоновым оценщиком ждёт через Pump/WaitAsync — срок конечный.

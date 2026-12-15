# T-086: исправления по ревью фазы C — спецификация

> Ветка `task/T-086-game-quality-and-interop`. Фаза C закоммичена (4b6d7ad); здесь — находки
> ревьюера: потоки, привязки экрана, дорогие ходы, тесты, гонка отмены, снимок позиции, 9×9.

## Что чиним

1. **PropertyChanged с фонового потока.** `InlineProgress.Report` и публикация после `await`
   пишут `_cost`/`_evaluationProgress` и поднимают `PropertyChanged` из фонового потока
   (`ReviewSession.EvaluateCost` идёт в `Task.Run`). Нарушение `backend.md` §6. Держим
   захваченный `SynchronizationContext` (как `NetworkLobbyViewModel`): на том же контексте —
   прямой вызов (синхронно в тестах и на UI-потоке), с чужого — `Post`. Публикация результата
   тоже через тот же маршрут: продолжение после `await` в UI-контексте гарантией не считается
   (D-129).
2. **Экран не привязан.** В `ReviewView.axaml` нет цены хода, прогресса и кнопок «Ещё раз» /
   «Экспорт SGF». Добавляем панель: `CostTextBlock` (CostText, видимость по HasCost),
   `CostProgress` (IsEvaluating/EvaluationProgress), кнопки `RetryButton` и `ExportSgfButton`
   с обработчиками в code-behind (стиль проекта — `Wire`, без ICommand).
3. **Дорогие ходы (C1).** В `ReviewSession` — `Costs` (все посчитанные цены по ходам) и
   `ExpensiveCosts(thresholdPoints)`. В `ReviewViewModel` — `ExpensiveMoves`, обновляется
   вместе с ценой.
4. **Тесты C4.** VM: цена после `Next()` с оценщиком даёт число; «Ещё раз» пересчитывает
   (кэш очищен, оценщик вызван снова); отмена при переходе не затирает новую цену; события
   моделей приходят через контекст синхронизации. Headless: экран разбора показывает
   CostText и кнопки. Problems: дорогие ходы, снимок позиции без реплея, отмена на 9×9.
5. **Гонка отменённого расчёта.** После `await` публикуем только если токен не отменён,
   версия запроса та же, сессия и номер хода прежние. `RetryAsync`/`EvaluateAsync` отменяют
   предыдущий `_analysis`, а не запускают параллельно.
6. **`BoardBefore`/`History`.** Позиция берётся из `_positions[moveNumber]` (снимок), реплей —
   только если снимка нет (ход за пределами истории). XML `Positions` не врёт.
7. **9×9 отмена после оценки корня.** Проверка токена перед `Unavailable`, иначе отмена во
   время оценки корня кладёт запись в `_costs`. Тест на 9×9.

## Ограничения

- XML-доки на русском, `sealed`, `IReadOnlyList` наружу, без новых пакетов, без
  `async void`/`.Result`/`.Wait()`, логи не в Core/AI; слои не нарушать.
- Тесты не ослабляем, только усиливаем.
- Сборка одна на репозиторий.

## Проверки

- `dotnet build src/GoEngine.sln -c Debug -p:NuGetAudit=false -nodeReuse:false` — 0/0.
- Три набора тест-раннера (Tests, App.Tests, App.Headless.Tests) — цифры вставить.
- `git diff --check` — чисто.

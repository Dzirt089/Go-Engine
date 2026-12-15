# T-086, перепроверка шага 1 — исправление отклонений аудита (дизайн)

Дата: 2026-12-15. Ветка `task/T-086-game-quality-and-interop`, HEAD `781658d`.

Правило `backend.md`, §3: «Ожидаемый отказ — значение `Result` / `Result<T>`… Тексты ошибок —
на русском и пригодны для показа; технические подробности — в лог». Правило `backend.md` §8:
«Сначала падающий тест, потом код. Упавший тест не переписывается под зелёный».

Независимый аудит подтвердил четыре отклонения. Ни одно не меняет поведение движка или
правила игры: правки касаются показа честной цены хода в модели разбора, её пересчёта после
переходов, тестов C4 и устойчивости тестовой обвязки Headless.

## 1. «Оценка недоступна» в штатном потоке без модели и при сбое ONNX

Сейчас `ReviewViewModel.StartCostAnalysis()` при `_evaluator is null` сразу выходит, `_cost`
остаётся `null`, `ShowsCost => _cost is not null || _isEvaluating` — `false`, и строка
`CostTextBlock` на экране скрыта. При отказе оценки `AnalyzeAsync` ставит `_cost = null`,
при исключении — тоже; экран снова молчит. Требование C2/DoD: без модели и при сбое ONNX
показывать честный текст «Оценка недоступна» без числа и без падения.

Решение:
- При отсутствии оценщика `StartCostAnalysis()` синхронно запрашивает цену у сессии
  (`_session.EvaluateCost(moveNumber)` возвращает `ReviewCost` без чисел и запоминает её).
  Фоновый `Task.Run` не нужен: вычислять нечего, результат детерминирован.
- При отказе `AnalyzeAsync` (результат `Fail`) и при исключении модель кладёт в `_cost`
  недоступную цену `new ReviewCost(moveNumber, сыгранный ход, null, null, null)` через общий
  помощник `UnavailableCost`. Тогда `ShowsCost == true`, `CostText == CostUnavailableText`,
  `HasCost == false`.
- Подходящего сообщения об отказе оценки в `AppLogMessages` нет; новые сообщения не
  придумываются (правила задачи), поэтому отказ остаётся ожидаемым `Result` и честным текстом.
- XML-доки и комментарии (на русском, «почему») обновляются. 9×9, «Ещё раз», отмена и
  прогресс не меняются.

## 2. Цена хода после Back, Restart, SelectGame и восстановления позиции

`StartCostAnalysis()` вызывался только из `Play` и `Next`; `Back`, `Restart`, `SelectGame`
делали `ResetCost()`, а конструктор при восстановлении сохранённого хода делал только
`GoTo(saved.Step)` и обновлял формы. Требование C1/DoD: «На каждом ходу — лучший
альтернативный ход и потеря в очках».

Решение:
- `Back()` при успешном переходе вызывает `StartCostAnalysis()` вместо `ResetCost()`.
- `Restart()` и `SelectGame()` вызывают `StartCostAnalysis()` вместо `ResetCost()`: на
  0-м ходе он только сбрасывает цену (ничего не показывается), при ненулевом — запускает
  оценку нового хода так же, как после `Next()`.
- Конструктор после `GoTo(saved.Step)` и `RefreshShapes()` вызывает `StartCostAnalysis()`.
- Уведомления вида идут прежними путями: `NotifyAll()` после перехода и `NotifyCost()` из
  `AnalyzeAsync`/фонового расчёта; `PropertyNames` уже содержит свойства цены.

## 3. Тесты C4: заранее размеченная партия и позитивная проверка win-prob

Добавляются, существующие тесты не ослабляются:
- В `GoEngine.Tests/Problems/ReviewCostTests.cs` — тест с заранее размеченной партией
  (4 хода на 13×13): детерминированный подставной оценщик возвращает заданные `ScoreLead`
  для конкретных позиций; ожидаемые потери по ходам `10.0, 7.0, 2.5, 6.0`, дорогие ходы при
  пороге 5,0 — `[0, 1, 3]` с потерями `[10.0, 7.0, 6.0]`; список и цены сверяются с ожиданием.
- Там же — тест `ReviewCost.Comment` для `LossWinProbability` (строка «% вероятности победы»,
  без очков) и тест `ReviewSession.EvaluateCost` на 13×13 с `ScoreLead = null` и заданными
  `WinProbability`: `LossWinProbability` не `null`, `LossPoints` `null`, в комментарии нет «очк».
- В `GoEngine.App.Tests/ViewModels/ReviewViewModelTests.cs` — `CostText` по вероятности победы;
  без оценщика после `Next()` `ShowsCost == true`, `CostText == CostUnavailableText`;
  при оценщике, бросающем исключение, после ожидания оценки `ShowsCost == true`,
  `CostText == CostUnavailableText`, без падения; тесты переходов Back/Restart/SelectGame и
  восстановления сохранённой позиции.
- В `GoEngine.App.Headless.Tests/Headless/ReviewHeadlessTests.cs` — простой headless-тест:
  без оценщика после «Далее» `CostTextBlock` виден и содержит «Оценка недоступна».

## 4. Вторая гонка `HeadlessSession.Dispose`

Падение `BoardKeyboardHeadlessTests.Стрелки_Двигают_Курсор_И_Не_Выходят_За_Границы`:
`HeadlessUnitTestSession.Dispose()` → `_dispatchTask.Wait()` →
`AggregateException(InvalidOperationException: The collection argument is empty and has been
marked as complete with regards to additions)` из `BlockingCollection.Take` в цикле
`HeadlessUnitTestSession.StartNew`.

Причина: в Avalonia.Headless 11.3.23 `Dispose()` делает `Cancel(); CompleteAdding();
_dispatchTask.Wait();`. Цикл проверяет `!IsCancellationRequested` до отмены, затем вызывает
`Take(token)` уже после `CompleteAdding()` на пустой очереди — `Take` бросает
`InvalidOperationException` (не ловится), задача диспетчера падает, `Wait()` пробрасывает.
Обход D-161 проверял только `_dispatchTask == null` после `StartNew`.

Решение в `src/GoEngine.App.Headless.Tests/Support/HeadlessSession.cs`:
- Перед `_session.Dispose()` отменить токен сессии через `CancellationField` и дождаться
  завершения задачи диспетчера (`DispatchTaskField`) с таймаутом (`WaitAsync` + русская
  ошибка при таймауте, чтобы не зависнуть). Цикл штатно выходит по `OperationCanceledException`,
  и `CompleteAdding()` в `Dispose()` уже не гоняется с `Take`.
- Если задача диспетчера уже faulted — её исключение не проглатывается: `WaitAsync` /
  `GetAwaiter().GetResult()` пробрасывает его наружу.
- `AbortBroken` в `Start()`: у сломанной сессии `_dispatchTask` null; достаточно `Cancel()`
  без `CompleteAdding()` — цикл выходит по отменённому токену, а гонка `Take` с закрытой
  очередью исключена. Неиспользуемое поле `_queue` и его отражение убираются.
- XML-доки и комментарии обновляются (русские, «почему»).

## Документы

- `DECISIONS.md`: D-161 — дата 2026-12-15, добавлена вторая гонка (`Dispose`) и её обход,
  обновлены проверки.
- `docs/08-known-issues.md`: строка про флаки и блок D-161 дополнены второй гонкой.
- Остальные документы не правятся (шаг 2).

## Проверки

1. `dotnet build src/GoEngine.sln` — 0 предупреждений / 0 ошибок.
2. Три набора через `GoEngine.Tools.TestRunner` с `TEMP/TMP=artifacts/test-temp`:
   `GoEngine.Tests`, `GoEngine.App.Tests`, `GoEngine.App.Headless.Tests` — точные строки
   «Найдено тестов / Пройдено / провалено / пропущено».
3. Стабильность: `GoEngine.App.Tests` и `GoEngine.App.Headless.Tests` ещё по 2 прогона;
   `check.ps1` 2–3 раза.
4. `git diff --check` — чисто; коммит и пуш не выполняются.

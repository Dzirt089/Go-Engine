# T-086, фаза E — устранение двух флакающих тестов

Причина падения Linux-job CI (прогон на коммите 23c909b, только документы; предыдущий
прогон на ef1f191 зелёный): два теста зависят от гонки, а не от поведения продукта.
Правило `backend.md`, §8: «Упавший тест не переписывается под зелёный: разбираемся,
что сломалось — тест или поведение».

## 1. `GameFlowTests`: `IsThinking` в `PauseWhileThinking`

`MainViewModel.PlayMoveAsync` вызывает `PlayAiTurnAsync`, где `SetThinking(true)` идёт
синхронно до `await Task.Run(ComputeAiMove, ...)`. Уровень `Kyu30` — две итерации MCTS
(60 % случайных ходов). На нагруженной машине `Task.Run` успевает выполнить поиск до того,
как `await` прикрепит продолжение: продолжение идёт синхронно, ИИ делает ход, `finally`
вызывает `SetThinking(false)`, и `PlayMoveAsync` возвращает уже завершённую задачу. К строке
`Assert.True(model.IsThinking)` состояние уже `false` — тест падает, хотя поведение паузы
во время раздумий не сломано.

Решение: в двух тестах, использующих `PauseWhileThinking`, играть уровнем с реальным
бюджетом времени — `DifficultyLevel.Kyu10` (MCTS с `TimeBudget = 1 с`, сеть не обязательна;
с `evaluator == null` `AiFactory` создаёт обычный MCTS по времени). Секундный поиск
гарантирует, что `Task.Run` не завершится до прикрепления `await`, и `IsThinking` к моменту
проверки детерминированно `true`. Утверждения тестов не ослабляются и не убираются.
В `Model(...)` добавляется необязательный параметр `level` (по умолчанию `Kyu30`, как было);
`Kyu10` передаётся только в двух тестах паузы.

Плата: ~1 с на первый тест и ~2 с на второй (два хода ИИ: отменённый после паузы и
ответный после продолжения).

## 2. `HeadlessSession`: `NullReferenceException` в `Dispose`

В `Avalonia.Headless` 11.3.23 `HeadlessUnitTestSession.StartNew` содержит гонку:

```csharp
Task? task = null;
task = Task.Run(() =>
{
    ...
    tcs.SetResult(new HeadlessUnitTestSession(..., task!, ...));
    ...
});
```

Если лямбда читает `task` до присваивания результата `Task.Run`, конструктор получает
`null`, и `_dispatchTask` сессии остаётся `null`. `Dispose()` делает
`_cancellationTokenSource.Cancel(); _queue.CompleteAdding(); _dispatchTask.Wait();` — и
падает `NullReferenceException` на последней строке. Исходник:
`https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/src/Headless/Avalonia.Headless/HeadlessUnitTestSession.cs`.

Версия Avalonia зафиксирована (`Directory.Packages.props`), менять её нельзя. Обход в
`src/GoEngine.App.Headless.Tests/Support/HeadlessSession.cs`:

- после `HeadlessUnitTestSession.StartNew(typeof(HeadlessApp))` проверить через reflection
  приватное поле `_dispatchTask`;
- если оно `null` — погасить сломанную сессию без слепого `Dispose()`: через reflection
  взять `_cancellationTokenSource` и вызвать `Cancel()`, взять `_queue` и вызвать
  `CompleteAdding()` (цикл диспетчера в `StartNew` завершится по отменённому токену);
- повторить `StartNew`, ограничив число попыток константой (3); после исчерпания —
  исключение с русским сообщением о причине;
- поведение `Dispose()` успешной сессии не меняется: `_session.Dispose()`, затем
  `Dispatcher.ResetForUnitTests` (reflection) и `SkiaPlatform.Initialize()`.

Почему не «просто `Dispose()` в try/catch»: `Dispose` уже отменил токен и закрыл очередь,
но после NRE не освобождает `_cancellationTokenSource`; кроме того, повторный `StartNew`
надёжнее скрывает единичную гонку, чем оставляет тест на сломанной сессии. Reflection —
единственный доступ к приватным полям без смены версии пакета; имя поля сверяется с
исходником Avalonia 11.3.23 и повторно читается в коде через `GetField`.

## Документы

- `docs/08-known-issues.md`: краткая запись об обоих обходах и их причинах.
- `DECISIONS.md`: новое решение `D-161` в стиле D-159/D-160 (причина, обход, проверки).

## Проверки

1. `dotnet build src/GoEngine.sln` — 0 предупреждений / 0 ошибок.
2. Три набора через `GoEngine.Tools.TestRunner`: `GoEngine.Tests`, `GoEngine.App.Tests`,
   `GoEngine.App.Headless.Tests`.
3. Стресс стабильности: `GoEngine.App.Tests` и `GoEngine.App.Headless.Tests` ещё по 2 полных
   прогона; дополнительно точечные прогоны двух исправленных тестов с фиксацией длительности.
4. `git diff --check` — чисто; `git status --short`.

# T-086: план устранения флаков фазы E

## Порядок

1. `src/GoEngine.App.Tests/ViewModels/GameFlowTests.cs`
   - `Model(...)`: необязательный параметр `DifficultyLevel? level = null`, по умолчанию
     `DifficultyLevel.Kyu30`; XML-док параметра.
   - `Пауза_Во_Время_Раздумий_Не_Даёт_Сопернику_Сходить` и
     `Продолжение_После_Паузы_Даёт_Сопернику_Ответить`: `Model(level: DifficultyLevel.Kyu10)`.
   - `PauseWhileThinking`: комментарий, почему `IsThinking` детерминирован при бюджете времени.
2. `src/GoEngine.App.Headless.Tests/Support/HeadlessSession.cs`
   - `HeadlessSession.Start()`: цикл `StartNew` с проверкой `_dispatchTask` через reflection;
     сломанную сессию гасить `Cancel()` + `CompleteAdding()` через reflection, повторять до
     `MaxStartAttempts = 3`; при исчерпании — `InvalidOperationException` с русским текстом.
   - Русские XML-доки и комментарий со ссылкой на исходник Avalonia 11.3.23.
   - `Dispose()` без изменений поведения (`_session.Dispose()`, `Dispatcher.ResetForUnitTests`,
     `SkiaPlatform.Initialize`).
3. `docs/08-known-issues.md`: краткая запись в разделе T-086 и/или блокеров о флаках и обходах.
4. `DECISIONS.md`: `D-161` — обход гонок в тестах (Kyu10 для паузы, защита `HeadlessSession`).

## Проверки

1. `dotnet build src/GoEngine.sln` — 0 предупреждений / 0 ошибок.
2. `TEMP/TMP=artifacts/test-temp`; `dotnet run --project src/GoEngine.Tools.TestRunner --no-build -- <dll>`
   для `GoEngine.Tests`, `GoEngine.App.Tests`, `GoEngine.App.Headless.Tests`.
3. Стабильность: `GoEngine.App.Tests` — ещё 2 полных прогона; `GoEngine.App.Headless.Tests` —
   ещё 2 полных прогона; плюс точечные многократные прогоны двух исправленных тестов по фильтру
   `TestRunner` с длительностями.
4. `git diff --check` — чисто; `git status --short`.

## Риски

- Сборка и `bin/obj` общие с другими агентами: запускать сборки и тесты строго по очереди.
- Отражение по приватным полям `HeadlessUnitTestSession` привязано к версии Avalonia 11.3.23;
  при обновлении пакета имена полей проверить заново.
- Тесты паузы стали медленнее примерно на 1 с и 2 с соответственно.

# Исправление доказанных находок аудита `a7d80af` — план (цикл 2)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Устранить все доказанные дефекты аудита ревизии `a7d80af` (A1–A18, B1–B12), подтверждая каждое тестом по TDD, не трогая непроверяемое без устройства.

**Architecture:** Пять независимых потоков в изолированных `git worktree`: W1 — Core/Problems/`LocalContentLoader`; W2 — AI/ONNX/MCTS; W3 — App UI/ViewModels/Views; W4 — Updates/Multiplayer/Logging/архитектурные тесты/Android-манифест; W5 — документация/данные/скрипты/T-089. Потоки не пересекаются по файлам; контроллер сводит изменения в основную копию, гоняет общий гейт и запускает независимый аудит.

**Tech Stack:** .NET 8 (C# 12), Avalonia 11.3.23, SkiaSharp, xUnit 2.9.3, ONNX Runtime, PowerShell 7.

**Spec:** `docs/superpowers/specs/2026-12-23-audit-fixes-round2-design.md`

## Global Constraints

- `backend.md`/`AGENTS.md` обязательны: русские XML-доки у публичных членов, `sealed`, file-scoped namespace, Allman/4 пробела, `IReadOnlyList<T>` наружу, без `async void`, `.Result`/`.Wait()`, без логов в `Core`/`AI`, без новых пакетов, 0 предупреждений сборки.
- TDD: RED (падающий тест с выводом) → минимальный код → GREEN → прогон затронутых наборов. Упавший тест не переписывать под зелёный; тесты, кодирующие ошибочный контракт (A3/A18), обновлять под исправленный контракт с пояснением.
- Коммиты не создавать, не пушить. Работать только в своём worktree; не выходить за список файлов задачи; если нужен файл вне scope — вернуть `BLOCKED`.
- Сборки/тесты — только в своём worktree; не трогать основную рабочую копию и чужие процессы (в отчётах не печатать машинные пути).
- В конце задачи — `dotnet build src/GoEngine.sln --nologo` (0 предупреждений) и релевантные тестовые проекты; общий `check.ps1` делает контроллер после сведения.
- Машинных путей в документах/коде/тестах нет.

## Review Focus

1. `UpdateDownloader`: `name = "..\\..\\x"`, абсолютный путь, `url = "file:///..."` / битый URL → `Result.Fail`, файл вне каталога не создаётся.
2. `ProblemSession`: после `AcceptByGoal` чтение `Hint`/`AcceptedMoves` не меняет `Board`, `Back()` возвращает ход; `Play` после решения не падает.
3. `ProblemGoalCheck`: `Dead` даёт приговор при ходе защищающегося; листья/оракул согласованы.
4. `ProblemSgf`: `Parse` на дереве с ошибкой во вложенной ветви возвращает `Fail`; `Write`→`Parse` белого паса и текста с `]` сохраняет значения.
5. `BoardControl`: смена `PreviewColor` в `null` во время drag отменяет ход и не поднимает `MoveRequested`.
6. `OnnxEvaluator`: конкурентные загрузки 9/13 не оставляют чужую модель; `SessionLoads` не растёт при отказе.
7. `LayerBoundaryTests`: образцы `StreamReader(path)`, внутренний тип с `Stream`, `List<Stream>` ловятся как нарушения.
8. `LanGameHost`: отказ `RoomBusy`/`GameNotFound` отправляется до закрытия соединения.
9. `FileLogWriter`: смена месяца с тем же числом создаёт новый файл.
10. `BoardSize.DefaultMoveLimit == 4 * Area` (9×9 — 324), тесты и SelfPlay согласованы.

---

### Task 1 (W1): Core, Problems, LocalContentLoader

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.Problems/ProblemSession.cs`, `ProblemGoalCheck.cs`, `ProblemSgf.cs`, `ProblemLibrary.cs`, `Lessons/LessonLibrary.cs`, `Reviews/ReviewLibrary.cs`
- Modify: `src/GoEngine.App/Services/LocalContentLoader.cs`
- Modify: `src/GoEngine.Core/Board/BoardSize.cs`
- Test: `src/GoEngine.Tests/Problems/ProblemSessionGoalAcceptTests.cs`, `ProblemSgfTests.cs`, `DeadGoalTests.cs`, `ProblemConsistencyTests.cs`, `src/GoEngine.Tests/Core/GameStateTests.cs`, `src/GoEngine.Tests/AI/SelfPlayHarnessTests.cs`, `src/GoEngine.App.Tests/Services/LocalContentLoaderTests.cs`, новые тесты в этих же папках.

- [x] **Step 1 (A2 RED/GREEN):** тест: `ProblemSession` после хода, снимающего группу вне дерева (`AcceptByGoal`), прочитать `Hint`/`AcceptedMoves` — `Board` не изменился, `State == Solved`, `Back()` возвращает `true` и снимает ход. Исправить `Replay()` (early return при `_outsideMove != null`, убрать `_outsideMove = null` из `Replay`).
- [x] **Step 2 (A3 RED/GREEN):** тест/сверка контракта `Dead`: `IsAchieved` вызывает `ForcedCapture(..., problem.TargetColor)`. Обновить тесты, кодирующие атакующий первый ход, под контракт «защита ходит первой»; прогнать `DeadGoalTests`/`ProblemConsistencyTests`, при падении данных задач — зафиксировать и не ослаблять проверки.
- [x] **Step 3 (A4 RED/GREEN):** тест: SGF-задача с узлом без `B`/`W` во вложенной ветви → `Parse` возвращает `Fail` (не `Ok`, не `NullReferenceException`). Исправить `Solution`.
- [x] **Step 4 (A5 RED/GREEN):** тесты: `Write`→`Parse` белого паса сохраняет `Move.Pass(White)`; текст с `]`/`\` в `GN/GC/SO` разбирается обратно. Исправить `label` и добавить `Escape`.
- [x] **Step 5 (A6 RED/GREEN):** тесты `LocalContentLoader`: пустой/пробельный файл → `Result.Fail` с именем файла; отказ чтения (занятый/недоступный файл) → `Result.Fail`/issue, не исключение. Исправить загрузчик; поправить XML-доки `ProblemLibrary`/`LessonLibrary`/`ReviewLibrary` (убрать обещание автоматической загрузки из каталога).
- [x] **Step 6 (A18 RED/GREEN):** `GameStateTests`: ожидание `4 * BoardSize.Size9.Area`; исправить `BoardSize.DefaultMoveLimit => 4 * Area` и комментарий; проверить `SelfPlayHarnessTests`, при необходимости обновить осмысленно.
- [x] **Step 7:** `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj`. 0 предупреждений. Отчёт RED/GREEN.

---

### Task 2 (W2): AI, ONNX, MCTS

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.AI.Onnx/OnnxEvaluator.cs`
- Modify: `src/GoEngine.AI/Mcts/MctsNode.cs`, `MctsTree.cs`, `MctsMoveSelector.cs`
- Test: `src/GoEngine.Tests/Onnx/OnnxEvaluatorTests.cs`, `OnnxEvaluatorConcurrencyTests.cs`, `src/GoEngine.Tests/AI/MctsTreeTests.cs`

- [x] **Step 1 (A12 RED/GREEN):** тест на `SessionLoads`: после неудачной подмены (`Неудачная_Подмена...`) счётчик не увеличивается; после успешной загрузки увеличивается ровно на 1. Ввести `_loadGate` вокруг проверки/создания/подмены в `LoadModelForBoardSize`/`Replace`; перенести `Interlocked.Increment` после успешной подмены; поправить XML-док `_sync`.
- [x] **Step 2 (A12):** исправить формулировку дока про «другой размер» → «другой файл профиля» и переименовать тест `Повторный_LoadModelForBoardSize_Того_Же_Размера_...` в «Того_Же_Профиля» (проверка 19→13→19 остаётся).
- [x] **Step 3 (B6 RED/GREEN):** `OnnxEvaluatorConcurrencyTests`: `Assert.Equal(0, failures)` (или осмысленный порог) — прогнать, убедиться, что зелёный; при реальных отказах разобраться и не ослаблять без причины.
- [x] **Step 4 (B12):** в горячих циклах `foreach (var child in ...Children)` в `MctsTree`/`MctsMoveSelector` перейти на индексный `for` (поведение не меняется; существующие тесты Mcts — characterization guard до/после).
- [x] **Step 5:** `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj`. 0 предупреждений. Отчёт RED/GREEN.

---

### Task 3 (W3): App UI, ViewModels, Views, тесты ожиданий

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Controls/BoardControl.cs`
- Modify: `src/GoEngine.App/ViewModels/MainViewModel.cs`, `ShellViewModel.cs`
- Modify: `src/GoEngine.App/Views/AboutView.axaml.cs`, `ShellView.axaml.cs` (и axaml только если необходимо)
- Test: `src/GoEngine.App.Tests/ViewModels/MainViewModelTests.cs`, `NeuralLevelFallbackTests.cs`, `PreviewColorTests.cs`, `ShellViewModelTests.cs`, `src/GoEngine.App.Tests/Views/ViewConstructionTests.cs`, `src/GoEngine.App.Tests/Network/ColorDrawNetworkTests.cs`, `src/GoEngine.App.Headless.Tests/Headless/BoardInputHeadlessTests.cs`, `MainWindowHeadlessTests.cs`, новые тесты в этих папках.

- [x] **Step 1 (A7 RED/GREEN):** headless-тест: drag начат, `PreviewColor` стал `null`, отпускание → `MoveRequested` не поднят, `PreviewPoint` сброшен. В обработчике изменения `PreviewColor` вызывать `CancelDrag()` при `null`; при необходимости проверка в `OnPointerReleased`.
- [x] **Step 2 (A8 RED/GREEN):** тест: сохранён `Dan5` на 9×9 без модели; getter `SelectedLevelIndex` возвращает индекс `Kyu10`; запись этого индекса обратно не начинает новую партию (`Game` не пересоздана/событие начала не сработало). Setter сравнить с `CurrentLevel || EffectiveLevel()`.
- [x] **Step 3 (A9 RED/GREEN):** тест `ShellViewModel.Create(..., evaluator: FakeEvaluator, modelSizes: {9})` с `Dan5` даёт `EffectiveLevel == Dan5` (нейроуровень). Добавить параметр `IReadOnlySet<int>? modelSizes = null` в `Create` и передать в `MainViewModel`.
- [x] **Step 4 (A10 RED/GREEN):** тест: `evaluator != null`, `modelSizes = {9}`, `App.ModelsDirectory = null` → `HasModelFor(9) == false`, `LevelDescription` не содержит «нейросеть». Включить `ModelsDirectory is not null` в `HasModelFor`; упростить `EffectiveLevel`.
- [x] **Step 5 (A11 RED/GREEN):** тест: `ShellViewModel` с переданным `UpdateViewModel` показывает тот же экземпляр в «О программе» (или `AboutView` получает явную модель). Убрать `App.Updates` из `AboutView`; передать модель явно из `ShellView`.
- [x] **Step 6 (B7):** `WaitUntilAsync` — `CancellationTokenSource` с таймаутом, `Task.Delay(10, token)`, отмена цикла; тест не оставляет фоновый цикл. Сохранить осмысленный предел.
- [x] **Step 7 (B8):** `MainWindowHeadlessTests`: изолировать контейнер (временные settings/theme/progress или явный `ShellViewModel` c `UpdateViewModel`), `Assert.Same` модели оболочки; корректно закрывать/диспозить.
- [x] **Step 8 (B9):** `ViewConstructionTests`: считать «конструктором без зависимостей» и конструктор с необязательными параметрами (`All(p => p.IsOptional)`); проверить текущие виды остаются зелёными.
- [x] **Step 9:** `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj`; `dotnet test src/GoEngine.App.Headless.Tests/GoEngine.App.Headless.Tests.csproj`. 0 предупреждений. Отчёт RED/GREEN.

---

### Task 4 (W4): Updates, Multiplayer, Logging, архитектурные тесты, Android-манифест

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Services/Updates/UpdateDownloader.cs`, `UpdateManifest.cs`
- Modify: `src/GoEngine.App/Services/Logging/FileLogWriter.cs`
- Modify: `src/GoEngine.Multiplayer/LanGameHost.cs`, `LanGameClient.cs`
- Modify: `src/GoEngine.App.Android/AndroidManifest.xml`
- Test: `src/GoEngine.App.Tests/Services/Updates/UpdateDownloaderTests.cs`, `UpdateManifestTests.cs`, `UpdateServiceTests.cs`, `src/GoEngine.App.Tests/Services/Logging/FileLogWriterTests.cs`, `src/GoEngine.Tests/Multiplayer/*` (новый/существующие), `src/GoEngine.Tests/Architecture/LayerBoundaryTests.cs`

- [x] **Step 1 (A1 RED/GREEN):** тесты `UpdateManifest`: `name` с `..`/путём/абсолютный → `Fail`/отказ; `url` не HTTPS/невалидный → `Fail`; `UpdateDownloader`: попытка загрузки с враждебным `name`/`url` → `Result.Fail`, файл вне каталога не создаётся. Реализовать проверку имени/пути и URL, обработать `UriFormatException`.
- [x] **Step 2 (A15 RED/GREEN):** тест (loopback/юнит с fake-соединением, если возможно): при занятой комнате гость получает `JoinResult` с `RoomBusy`, а не обрыв. В `HandleJoinAsync`/`HandleResumeAsync` отправлять ответ `await` вне lock, затем возвращать `false`.
- [x] **Step 3 (A16 RED/GREEN):** тест/сценарий: отмена/закрытие соединения во время `JoinAsync` даёт `Result.Fail`, не `ObjectDisposedException`. Добавить `or ObjectDisposedException` в фильтр.
- [x] **Step 4 (A17 RED/GREEN):** тест `FileLogWriter`: `FakeTimeProvider` 15 января → 15 февраля (тот же день месяца) создаёт новый файл суток. Хранить `DateOnly`.
- [x] **Step 5 (A13 RED/GREEN):** тесты `LayerBoundaryTests`: образцы `StreamReader(path)`, внутренний тип с `Stream`-членом, `List<Stream>` в теле ловятся как нарушения; `IsAllowedResourceRead` разрешает только `StreamReader(Stream)/ReadToEnd/Dispose`; `GetTypes()` + `NonPublic` для сигнатур; `FlattenTypes` для generic в IL; кэш с generic-контекстом. Проверить, что существующие проверки/тесты зелёные.
- [x] **Step 6 (A14):** убрать `<uses-sdk />` из `AndroidManifest.xml`; попытаться собрать `GoEngine.App.Android` и проверить merged-манифест `targetSdkVersion=34`; если Android SDK/workload недоступен — записать в отчёт и в T-089 (контроллер передаст W5).
- [x] **Step 7 (B10):** XML-док `UpdateManifest.ReadDate` привести к поведению (`UnixEpoch`).
- [x] **Step 8:** `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj`. 0 предупреждений. Отчёт RED/GREEN.

---

### Task 5 (W5): Документация, данные T-088, скрипты, T-089

**Recommended Skill:** `superpowers:verification-before-completion`

**Files:**
- Modify: `docs/tasks/T-088-rank-calibration.md`, `docs/tasks/T-088-data/README.md`, `docs/tasks/T-088-data/*.log`, `docs/tasks/T-089-unverified-device-only.md`, `docs/08-known-issues.md`
- Modify: `docs/superpowers/plans/2026-12-23-audit-fixes.md`, `docs/superpowers/specs/2026-12-23-audit-fixes-design.md`
- Modify: `check.ps1`, `backend.md`, `PROJECT.md`, `docs/05-development.md`, `docs/00-setup.md`

- [x] **Step 1 (B1):** заменить машинные пути в старых плане/спеке на «рабочая копия репозитория»/описание без литерала; проверка `rg` по `docs` и `check.ps1` — пусто.
- [x] **Step 2 (B2):** `T-088-rank-calibration.md:159` — «в среднем 7» (пересчитать: 70/10=7.0; привести вывод).
- [x] **Step 3 (B3):** перекодировать 36 `docs/tasks/T-088-data/*.log` из CP1251 в UTF-8 без BOM; проверить строгим декодером UTF-8 и `git diff --stat`; содержимое не менять.
- [x] **Step 4 (B4):** `T-088-data/README.md` и отчёт — убрать обещание отсутствующих `9x9-adjacent*.log` (или пояснить, что логи первого/внутреннего прогона не сохранились); ссылки на реальные файлы.
- [x] **Step 5 (B5):** `check.ps1` fallback: попробовать `TestRunner` на `GoEngine.App.Headless.Tests.dll`; если проходит — добавить DLL в список, иначе зафиксировать ограничение комментарием и в T-089.
- [x] **Step 6 (B11):** дополнить `T-089-unverified-device-only.md` пунктами из `docs/08-known-issues.md` (0.2.106 третий прогон, Android 19×19/планшеты, R-001 пересоздание активности, Wi-Fi-хост на телефоне, Sabaki, TalkBack/Narrator, замеры) и, если Android-сборка не проверена, — пунктом о проверке merged-манифеста; обновить дату `08-known-issues.md`.
- [x] **Step 7 (формулировки):** заменить «оба набора тестов»/«оба тестовых проекта» на «три» в `backend.md`, `PROJECT.md`, `docs/05-development.md`, `docs/00-setup.md` (по фактическим вхождениям).
- [x] **Step 8 (сверка):** rg-проверка по `docs` и `check.ps1` на машинные пути пуста; пустых `.err.log` нет; `pwsh -NoProfile -Command` проверка UTF-8 логов; PowerShell parser для `check.ps1` без ошибок. Отчёт с выводами.

---

### Сведение (контроллер)

- [x] Дождаться 5 отчётов; проверить `git status --porcelain` каждого worktree: только файлы его scope.
- [x] Скопировать изменённые/новые файлы из worktree в основную копию; удалить удалённые; не переносить `bin/obj/artifacts`.
- [x] `dotnet build src/GoEngine.sln --nologo`; три `dotnet test`; `pwsh -NoProfile -File check.ps1 -SkipStress` (если доступно) — приложить вывод.
- [x] Запустить независимый аудит другим агентом (новая сессия, не участвовавшая в правках) по диффу `a7d80af..рабочая копия`: сверить исправления, искать регрессии/ослабленные тесты/пропуски, проверить T-089. При находках — отчёт пользователю; следующий цикл только после явного одобрения.

> Примечание: независимый аудит после сведения проведён и дал находки; они закрываются циклом 3 (`docs/superpowers/plans/2026-12-23-audit-findings-round3.md`).

## Критерии готовности

- [x] Каждый A1–A18 и B1–B12 исправлен с RED/GREEN-подтверждением или проверкой команды.
- [x] Сборка 0 предупреждений, три набора тестов зелёные, `check.ps1` зелёный.
- [x] T-089 дополнен; код непроверяемого без устройства не менялся.
- [x] Независимый аудит не находит неисправленных доказанных пунктов (закрывается независимым аудитом цикла 4). Проведён ряд аудитов: находки цикла 2 закрыты циклами 3–4; дальнейшие аудиты (G1–G6) — отдельные циклы.

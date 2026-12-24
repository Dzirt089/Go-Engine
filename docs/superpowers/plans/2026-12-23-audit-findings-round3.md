# Исправление находок независимого аудита — план (цикл 3)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Закрыть 7 находок независимого аудита цикла 2 с подтверждением TDD/проверками, не ослабляя тесты.

**Architecture:** Четыре независимых потока в изолированных `git worktree`: W6 — `Problems`; W7 — `App` (`ShellViewModel`, `SettingsView`, вызывающие); W8 — `Multiplayer` (детерминированный тест A16); W9 — документы/T-089/чистота. Контроллер сводит файлы, гоняет сборку/тесты/`check.ps1` и запускает независимый аудит.

**Tech Stack:** .NET 8 (C# 12), Avalonia 11.3.23, xUnit 2.9.3, PowerShell 7.

**Spec:** `docs/superpowers/specs/2026-12-23-audit-findings-round3-design.md`

## Global Constraints

- `backend.md`/`AGENTS.md` обязательны: русские XML-доки, `sealed`, file-scoped namespace, 4 пробела/Allman, `IReadOnlyList<T>`, без `async void`/`.Result`/`.Wait()`, без `TimeProvider`-нарушений, без сервис-локатора в видах/моделях, без новых пакетов, 0 предупреждений.
- TDD: RED (падающий тест с выводом) → минимальный код → GREEN → прогон затронутых наборов. Не ослаблять тесты; если ветка недостижима детерминированно — зафиксировать это явно и проверить доступное поведение.
- Коммиты не создавать, не пушить; работать только в своём worktree, не выходить за scope; при необходимости файла вне scope — вернуть `BLOCKED`.
- Сборки/тесты только в своём worktree; в отчётах не печатать машинные пути.
- В конце задачи — `dotnet build src/GoEngine.sln --nologo` (0/0) и релевантные тесты; общий `check.ps1` запускает контроллер.

## Review Focus

1. `ProblemSession.CanBack`: после `AcceptByGoal` истинно, после `Back()` ложно; кнопка отмены доступна.
2. A16: тест падает без `catch (ObjectDisposedException)` или проверяет точное сообщение «Соединение закрыто.»; нет ложного прохождения через `OperationCanceledException`.
3. `ProblemGoalCheck`: все XML-доки/комментарии про `Dead` соответствуют `TargetColor`-перегрузке/ходу защищающегося.
4. `ShellViewModel.Create`/внутренний конструктор: нет `App.Updates`; все вызовы компилируются и передают модель явно; поведение оболочки не изменилось.
5. `SettingsView.DefaultModelAvailable` согласован с `MainViewModel.HasModelFor` (`ModelsDirectory is not null`).
6. В `docs/`/`check.ps1` нет машинных путей; лишних untracked-документов потоков нет; план цикла 2 отмечен.
7. `T-089` содержит запись об отсутствии стабильного RED для A15/A12 и покрытии исправлений.

---

### Task 6 (W6): Problems — CanBack и доки GoalCheck

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.Problems/ProblemSession.cs`, `src/GoEngine.Problems/ProblemGoalCheck.cs`
- Test: `src/GoEngine.Tests/Problems/ProblemSessionGoalAcceptTests.cs` (при необходимости `DeadGoalTests.cs`)

- [x] **Step 1 (finding 1 RED/GREEN):** в `Ход_Вне_Дерева_ЧтениеПодсказкиНеОткатываетДоску_И_ОтменаРаботает` (или новый тест) добавить `Assert.True(session.CanBack)` после `Play` (ход вне дерева) и `Assert.False(session.CanBack)` после `Back()`. RED: тест падает, т.к. `CanBack` сейчас `_solverMoves.Count > 0`. Исправить: `public bool CanBack => _outsideMove is not null || _solverMoves.Count > 0;`.
- [x] **Step 2 (finding 3):** обновить XML-доки/комментарии `ProblemGoalCheck.cs:11-12,174,332`: приговор `Dead` — `ForcedCapture(board, problem, depth, problem.TargetColor)` (защищающийся ходит первым); 3-аргументная перегрузка явно описывается как «атакующий ходит первым» и не используется в `IsAchieved`.
- [x] **Step 3:** `dotnet build src/GoEngine.sln --nologo` (0/0); `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo`; при необходимости точечные фильтры. Отчёт RED/GREEN.

---

### Task 7 (W7): App — ShellViewModel без App.Updates, SettingsView

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/ViewModels/ShellViewModel.cs`, `src/GoEngine.App/Views/SettingsView.axaml.cs` (и минимально необходимые вызовы)
- Test/Modify: `src/GoEngine.App.Tests/ViewModels/ShellViewModelTests.cs`, `ShellSectionsTests.cs`, `ShellThemeTests.cs`, `ShellStartTests.cs`, `StudyProgressTests.cs`, `UpdateViewModelTests.cs`, `NeuralLevelFallbackTests.cs`, `src/GoEngine.App.Tests/Views/AboutViewTests.cs`, `AppMenuViewTests.cs`, `src/GoEngine.App.Tests/Composition/CompositionTests.cs`, `src/GoEngine.App.Headless.Tests/Headless/MainWindowHeadlessTests.cs`, `TargetsAndFocusHeadlessTests.cs`, `ShellNavigationHeadlessTests.cs`, `AboutWindowHeadlessTests.cs`, новые тесты в этих папках.

- [x] **Step 1 (finding 4 RED/GREEN):** убрать `global::GoEngine.App.App.Updates` из `ShellViewModel.Create` (`updates ?? ...`) и внутреннего конструктора (`:178`). Сделать `UpdateViewModel updates` обязательным параметром (или overload/required named arg); обновить все вызовы в тестах/видах/AppComposition, передавая явную модель (в тестах — например, `new UpdateViewModel(...)` или фабрика из существующих тестов; в продукте — из контейнера). Проверить, что `rg -n "App\\.Updates" src/GoEngine.App/ViewModels/ShellViewModel.cs` пуст. Тест: `ShellViewModel.Create(..., updates: custom)` использует именно custom; `ShellViewModel` без updates не создаётся (компилятор) / поведение оболочки не изменилось.
- [x] **Step 2 (finding 5 RED/GREEN):** `SettingsView.DefaultModelAvailable` → `App.Evaluator is not null && App.ModelSizes.Contains(size.Value) && App.ModelsDirectory is not null` (или единый helper). Добавить тест в `SettingsViewTests`/`MainViewModelTests` на расхождение при `ModelsDirectory == null` (с сохранением/восстановлением статического поля).
- [x] **Step 3:** `dotnet build src/GoEngine.sln --nologo` (0/0); `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo`; `dotnet test src/GoEngine.App.Headless.Tests/GoEngine.App.Headless.Tests.csproj --no-build --nologo`. Отчёт RED/GREEN.

---

### Task 8 (W8): Multiplayer — детерминированный тест A16

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.Tests/Multiplayer/LanSessionLoopbackTests.cs` (и/или новый тест в `src/GoEngine.Tests/Multiplayer/`), при необходимости `src/GoEngine.Multiplayer/LanGameClient.cs` (только если для тестируемости нужен минимальный internal-seam без изменения поведения)

- [x] **Step 1 (finding 2 RED/GREEN):** Сделать тест `Уход_Во_Время_Ожидания_Join_Не_Бросает_Наружу`/новый тест детерминированно проверяющим ветку `ObjectDisposedException` и сообщение «Соединение закрыто.» (не просто `!IsSuccess`). Исследуй `LanGameClient.JoinAsync` и `LeaveAsync`: нужно воспроизвести закрытие соединения/выброс `ObjectDisposedException` во время `ReceiveAsync` детерминированно (например, через минимальный internal-seam/фабрику соединения, если без него ветка недостижима). Перед фиксом/изменением убедись, что тест падает по нужной причине (RED); если ветка действительно недостижима через публичный сценарий — не выдумывай ложный тест: зафиксируй это в отчёте и проверь точное сообщение доступного пути (`OperationCanceledException` → «Хозяин не ответил вовремя.»), а также явно отметь ограничение для T-089.
- [x] **Step 2:** `dotnet build src/GoEngine.sln --nologo` (0/0); `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo` (или точечные Tls-тесты + полный прогон, если доступно). Отчёт RED/GREEN и вывод.

---

### Task 9 (W9): Документы, чистота, T-089, план цикла 2

**Recommended Skill:** `superpowers:verification-before-completion`

**Files:**
- Delete (если решено удалить промежуточные): `docs/superpowers/plans/2026-12-23-audit2-w1.md`, `docs/superpowers/plans/2026-12-23-w2-onnx-mcts-audit.md`, `docs/superpowers/plans/2026-12-23-w3-app-ui-fixes.md`, `docs/superpowers/plans/2026-12-23-w4-audit-fixes.md`, `docs/superpowers/specs/2026-12-23-audit2-w1-design.md`, `docs/superpowers/specs/2026-12-23-w2-onnx-mcts-audit-design.md`, `docs/superpowers/specs/2026-12-23-w3-app-ui-fixes-design.md`, `docs/superpowers/specs/2026-12-23-w4-audit-fixes-design.md` (оставить мастер-спеку/план цикла 2 и цикла 3).
- Modify: `docs/superpowers/plans/2026-12-23-audit-fixes-round2.md` (убрать литерал шаблона машинного пути из Step 8; отметить выполненные шаги `[x]`), `docs/tasks/T-089-unverified-device-only.md` (раздел «Ограничения тестового доказательства»: A15 — гонка JoinResult, A12 — конкурентная загрузка ONNX, стабильный RED не получен; исправления покрыты регрессионными тестами/кодом; при необходимости упомянуть A16 после W8), при необходимости `docs/08-known-issues.md`.

- [x] **Step 1 (finding 6):** удалить промежуточные планы/спеки W1–W4 (или, если оставляете — убрать машинные пути и закрыть пункты); убрать машинные пути из `docs/superpowers/...` и round2-плана; проверить отсутствие машинных путей и имён пользователя в `docs` и `check.ps1` (допустимые иллюстративные примеры правил — описать в отчёте).
- [x] **Step 2:** отметить выполненные шаги в `docs/superpowers/plans/2026-12-23-audit-fixes-round2.md` (`[ ]` → `[x]`, кроме тех, что реально не выполнены; проверить `check.ps1` и T-089).
- [x] **Step 3 (finding 7):** добавить в `T-089-unverified-device-only.md` раздел про ограничения доказательства (A15/A12 без стабильного RED; что покрыто); при необходимости обновить `docs/08-known-issues.md`.
- [x] **Step 4:** проверки: `rg`, `git status --porcelain`, PowerShell parser `check.ps1` (`pwsh -NoProfile -Command "[System.Management.Automation.Language.Parser]::ParseFile('check.ps1',[ref]$null,[ref]$null)"`), `git diff --check`. Отчёт с выводом.

---

### Сведение (контроллер)

- [x] Дождаться 4 отчётов; проверить `git status --porcelain` каждого worktree: только файлы его scope.
- [x] Скопировать изменённые/новые файлы из worktree в основную копию; применить удаления; не переносить `bin/obj/artifacts`.
- [x] `dotnet build src/GoEngine.sln --nologo`; три `dotnet test`; `pwsh -NoProfile -File check.ps1 -SkipStress` — приложить вывод.
- [x] Запустить независимый аудит другим агентом (новая сессия) по диффу `a7d80af..рабочая копия`: проверить находки 1–7, регрессии/ослабленные тесты; при находках — отчёт пользователю и следующий цикл только после явного одобрения.

## Критерии готовности

- [x] Все 7 находок закрыты с RED/GREEN или проверкой команд.
- [x] Сборка 0/0, три набора тестов, `check.ps1 -SkipStress` зелёные.
- [x] Рабочая копия чиста от лишних документов и машинных путей; T-089/план актуализированы.
- [x] Независимый аудит не находит неисправленных находок (закрывается независимым аудитом цикла 4). Аудит цикла 3 дал 5 minor-находок; они закрыты циклом 4 (`2026-12-23-audit-minor-round4.md`).

# Исправление 5 minor-находок аудита цикла 3 — план (цикл 4)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Закрыть 5 minor-находок независимого аудита цикла 3 и подтвердить проверками.

**Architecture:** Три независимых `git worktree`: W10 — удаление мёртвого `App.Updates`; W11 — параметризация пути gnugo в harness T-087; W12 — планы, `check.ps1`, T-089 и проверка чистоты документов. Контроллер сводит правки, гоняет общий гейт и запускает независимый аудит.

**Tech Stack:** .NET 8 (C# 12), Avalonia 11.3.23, xUnit 2.9.3, PowerShell 7.

**Spec:** `docs/superpowers/specs/2026-12-23-audit-minor-round4-design.md`

## Global Constraints

- `backend.md`/`AGENTS.md` обязательны: русские XML-доки, `sealed`, file-scoped namespace, 4 пробела/Allman, `IReadOnlyList`, без `async void`/`.Result`/`.Wait()`, без новых пакетов, 0 предупреждений.
- Без машинных путей и имён пользователя в документах/коде/тестах (проверка `rg` по docs/check.ps1/src).
- Коммиты не создавать, не пушить; работать только в своём worktree, не выходить за scope; при необходимости файла вне scope — вернуть `BLOCKED`.
- Сборки/тесты только в своём worktree; общий `check.ps1` запускает контроллер.

## Review Focus

1. `App.Updates` удалён, но в `src` не осталось вызовов/сборка зелёная.
2. Harness использует `--gnugo-path` (переносимое значение по умолчанию), жёсткого пути нет; `MatchRunner.csproj` собирается.
3. В `docs`/`check.ps1` нет машинных путей/имён пользователя; `check.ps1` синтаксически валиден, комментарий про число тестов не устарел.
4. Планы round2/round3 отмечены по факту; T-089 дополнен оговоркой про A16.

---

### Task 10 (W10): удалить неиспользуемое `App.Updates`

**Files:**
- Modify: `src/GoEngine.App/App.axaml.cs`

- [x] **Step 1:** убедиться `rg -n "App\\.Updates|Updates =>" src/GoEngine.App` — вызовов нет (только комментарии в тестах и свойство в App.axaml.cs). Удалить свойство `public static UpdateViewModel Updates => AppComposition.Resolve<UpdateViewModel>();` и его XML-док/remarks.
- [x] **Step 2:** `dotnet build src/GoEngine.sln --nologo` (0/0); `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo`; `dotnet test src/GoEngine.App.Headless.Tests/GoEngine.App.Headless.Tests.csproj --no-build --nologo` (поведение не меняется; тесты — characterization). Отчёт.

---

### Task 11 (W11): параметризовать путь gnugo в harness T-087

**Files:**
- Modify: `docs/tasks/T-087-data/harness/Program.cs`

- [x] **Step 1:** в `Options` добавить `GnuGoPath` (по умолчанию переносимое значение, например `"gnugo"` — команда в PATH WSL), разбор аргумента `--gnugo-path`; в `GtpOpponent.Create` заменить жёстко прописанный путь на `options.GnuGoPath`. При необходимости обновить комментарий/справку. Проверить, что в файле больше нет домашнего/машинного пути.
- [x] **Step 2:** `dotnet build docs/tasks/T-087-data/harness/MatchRunner.csproj --nologo` (0 предупреждений/ошибок; если проект не входит в решение — собрать отдельно). Проверка rg-поиском на машинные пути и имена пользователя по `docs/tasks/T-087-data/harness` — пусто. Отчёт с выводом.
- [x] **Хвост цикла 5 (W17):** `Directory.CreateDirectory(options.WorkDirectory)` перед `ProcessStartInfo` для GNU Go; harness собирается 0/0.

---

### Task 12 (W12): планы, `check.ps1`, T-089, чистота документов

**Files:**
- Modify: `docs/superpowers/plans/2026-12-23-audit-findings-round3.md`, `docs/superpowers/plans/2026-12-23-audit-fixes-round2.md`, `check.ps1`, `docs/tasks/T-089-unverified-device-only.md`

- [x] **Step 1 (finding 1):** в round3-плане убрать литерал машинных путей/имени пользователя из Step 1 finding 6 (переформулировать без конкретных путей). Проверить rg-поиском отсутствие машинных путей и имён пользователя в docs и check.ps1 (кроме допустимых иллюстративных примеров, если есть; описать).
- [x] **Step 2 (finding 4):** отметить `[x]` выполненные шаги/задачи в `2026-12-23-audit-fixes-round2.md` (включая «Критерии готовности»: первые три — `[x]`, критерий про независимый аудит — с пометкой о цикле 4/отметить после финального аудита, не ставить ложный `[x]` если аудит ещё не прошёл) и в `2026-12-23-audit-findings-round3.md` (все выполненные шаги/критерии; критерий про независимый аудит — после финального аудита). Проверить число оставшихся `[ ]` и перечислить их в отчёте.
- [x] **Step 3 (finding 5):** в `check.ps1` обновить комментарий про headless-набор: убрать устаревшее число «54 теста» (написать без числового литерала или актуализировать); проверить синтаксис через `pwsh` Parser (0 ошибок).
- [x] **Step 4 (доп. T-089):** добавить в раздел «Ограничения тестового доказательства (не device-only)» строку про A16: тест использует синтетический reflection-триггер (`_joinConnection`/`_receiveLock`), детерминированно проверяет ветку `ObjectDisposedException` и сообщение «Соединение закрыто.»; публичный `LeaveAsync` идёт через `OperationCanceledException`. Проверить `rg`/`git diff --check`.
- [x] **Step 5:** отчёт с выводами проверок.

---

### Сведение (контроллер)

- [x] Дождаться 3 отчётов; проверить составы worktree.
- [x] Скопировать реальные правки в основную копию; не переносить `bin/obj/artifacts`.
- [x] `dotnet build src/GoEngine.sln --nologo`; три `dotnet test`; `pwsh -NoProfile -File check.ps1 -SkipStress`; сборка harness.
- [x] Запустить независимый аудит другим агентом (новая сессия) по рабочей копии; при находках — отчёт пользователю и следующий цикл только после явного одобрения.
  > Аудит проведён (золотой аудит G1–G6, 2026-12-23); его находки закрываются циклом W13–W18 (`docs/superpowers/plans/2026-12-23-gold-standard-audit.md`).

## Критерии готовности

- [x] Все 5 minor-находок закрыты; проверки приложены.
- [x] Сборка 0/0, три набора тестов, `check.ps1 -SkipStress`, harness — зелёные.
- [x] Машинных путей/имён пользователя в docs/check.ps1 нет; планы и T-089 актуализированы.
- [ ] Независимый аудит не находит неисправленных находок (аудит проведён: G1–G6 выявил находки; закрываются циклом W13–W18, финальный независимый аудит — после сведения).

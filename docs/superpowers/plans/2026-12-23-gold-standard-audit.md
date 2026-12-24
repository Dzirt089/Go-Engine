# Аудит по золотому стандарту — план исправлений

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Закрыть локально доказанные находки золотого аудита G1–G6 пулом агентов с TDD и подтверждением командами, зафиксировать внешние ограничения честно, затем провести независимый аудит.

**Architecture:** Шесть непересекающихся потоков в изолированных `git worktree`: W13 — Core/Problems/AI; W14 — App UI/ViewModels/Views/accessibility; W15 — App services (persistence/updates/logging); W16 — Multiplayer/network security; W17 — CI/release/docs/config/compliance; W18 — тесты/архитектурные тесты/стресс. Контроллер сводит реальные дельты, гоняет общий гейт и запускает независимый аудит.

**Tech Stack:** .NET 8 (C# 12), Avalonia 11.3.23, SkiaSharp, xUnit 2.9.3, ONNX Runtime, PowerShell 7.

**Spec:** `docs/superpowers/specs/2026-12-23-gold-standard-audit-design.md`

## Global Constraints

- `backend.md`/`AGENTS.md` обязательны: русские XML-доки, `sealed`, file-scoped namespace, 4 пробела/Allman, `IReadOnlyList<T>`, без `async void`/`.Result`/`.Wait()`, без `DateTime.Now/UtcNow`, без логов в Core/AI, без сервис-локатора в моделях/видах, без новых пакетов, 0 предупреждений.
- TDD: RED → минимальный код → GREEN → затронутые наборы. Тест не переписывать под зелёный; доказать находку до правки; неподтверждённые/внешние пункты не «исправлять» фиктивно, а вернуть в отчёте/`BLOCKED`.
- Коммиты не создавать, не пушить; работать только в своём worktree, не выходить за scope; не создавать лишние промежуточные планы/спеки (мастер-план уже создан).
- Сборки/тесты только в своём worktree; общий `check.ps1` запускает контроллер. В отчётах не печатать машинные пути.
- В документах/коде/тестах нет машинных путей и имён пользователя (кроме явных иллюстративных placeholder-примеров правил).

## Review Focus

1. `Problem.TargetColor` для Eyes/Survive = цвет решающего; существующие задачи/тесты не ослаблены.
2. `ForcedCaptureDetailed` не бросает `ArgumentOutOfRangeException` на `depth == 1`/защите; приговор корректен.
3. SGF-парсер имеет лимиты размера/глубины/узлов; рекурсия `ProblemSgf` не переполняет стек; `SgfWriter` не превращает сдачу в пас.
4. Нейро-MCTS передаёт историю/плоскости ко; `AtariHeuristics` учитывает снятые камни.
5. App: отказ сети AI не зависает; ошибки сохранения видны; комната не остаётся после закрытия; фокус/доступность/подписи исправлены; импорт SGF не блокирует UI; загрузка не зависает при исключении.
6. Хранилища: атомарная запись (temp+replace), устойчивость к null/пробелам, нет молчаливой потери прогресса; обновления имеют лимиты и защиту от гонки запуска.
7. Multiplayer: аутентификация хоста, лимит комнат, параллельный accept с лимитами, CSPRNG nonce, constant-time token, без PowerShell-генерации сертификата, нет утечек задач/устаревших событий/реконнекта на терминальной ошибке.
8. CI: `latest` не публикуется без тестов/гейта; `release.yml` собирает тег; Android по возможности в CI; действия/скрипты согласованы; `Assert.True(true)` убран; архитектурные тесты ловят заявленные правила; внешние подписи/магазин/лицензии честно зафиксированы.
9. Хвосты цикла 4: `WorkDirectory` создаётся для GNU Go; T-085 про `App.Updates` актуален; планы отмечены.

---

### Task 13 (W13): Core, Problems, AI

**Files:** `src/GoEngine.Core/**` (SgfWriter, SgfReader, Score), `src/GoEngine.Problems/**` (Problem, ProblemGoalCheck, ProblemSgf, Games/game-01.json, Lessons/GlossaryLibrary), `src/GoEngine.AI/**` (AtariHeuristics, PatternPolicy, MctsTree/NeuralEvaluation), `src/GoEngine.AI.Onnx/KataGoFeatures.cs`, тесты `src/GoEngine.Tests/**`.

- [x] Проверить и закрыть находки G6: TargetColor Eyes/Survive; ForcedCaptureDetailed depth==1; лимит рекурсии ProblemSgf; AtariHeuristics/PatternPolicy; SgfWriter resign; нейро-MCTS ko; G2#7 SgfReader лимиты; G3#9 культура Score/Glossary; G1#11 game-01.
- [x] `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo`.

---

### Task 14 (W14): App UI/ViewModels/Views/accessibility

**Files:** `src/GoEngine.App/App.axaml.cs`, `ViewModels/MainViewModel.cs`, `ViewModels/ReviewViewModel.cs` (если нужно), `Views/**`, `src/GoEngine.App.Tests/Views/**`, `ViewModels/MainViewModelTests.cs`, `ViewModels/ReviewViewModelTests.cs`, `src/GoEngine.App.Headless.Tests/**`; не трогать `Services/**`, `ViewModels/UpdateViewModel.cs`, `NetworkLobbyViewModel.cs`, `MainViewModel.Network.cs`, `AppComposition.cs` (другие потоки).

- [x] Проверить и закрыть G1#1,2,4,5,6,7,8,10; G3#1; G2#7 UI-часть (импорт SGF вне UI-потока); time-зависимость ReviewViewModelTests по G4#5 (если относится).
- [x] `dotnet build`; `GoEngine.App.Tests`; `GoEngine.App.Headless.Tests`.

---

### Task 15 (W15): App services — persistence/updates/logging

**Files:** `src/GoEngine.App/Services/{SettingsStore,ProgressStore,ThemeStore,SgfStore,StudyProgress}.cs`, `Services/Updates/**`, `Services/Logging/**`, `ViewModels/UpdateViewModel.cs`, тесты `GoEngine.App.Tests/Services/**`, `ViewModels/UpdateViewModelTests.cs`.

- [x] Проверить и закрыть G1#12; G6#4,5; G2#10,11,12 (+ SgfStore-лимит по G2#7); G3#10; G4#10 (наблюдаемость), если локально применимо.
- [x] `dotnet build`; `GoEngine.App.Tests`; `GoEngine.App.Headless.Tests` (если затронуты).

---

### Task 16 (W16): Multiplayer/network security & lifecycle

**Files:** `src/GoEngine.Multiplayer/**`, `src/GoEngine.App/ViewModels/NetworkLobbyViewModel.cs`, `MainViewModel.Network.cs`, `AppComposition.cs`, тесты `GoEngine.Tests/Multiplayer/**`, `GoEngine.App.Tests/Network/**`, `ViewModels/NetworkLobbyViewModelTests.cs` (если есть).

- [x] Проверить и закрыть G6#6,7,8,9; G3#2,4,5; G1#3; G2#2,3,4,5,6; log injection в сетевых сообщениях (G2#11, если относится к этим файлам); G4#5 в multi-player тестах, если применимо.
- [x] `dotnet build`; `GoEngine.Tests` (или полный прогон); `GoEngine.App.Tests` (Network-часть).

---

### Task 17 (W17): CI, release, docs, config, compliance

**Files:** `.github/**`, `docs/**` (кроме T-088-data логов при необходимости), `REQUIREMENTS.md`, `PROJECT.md`, `README.md`, `AGENTS_GO.md`, `build.ps1/sh`, `check.ps1/sh`, `global.json`, `*.csproj` (конфигурация, не код), `installer/**`, `models/**` (документы/лицензии), `LICENSE`, новые `PRIVACY.md`/`THIRD-PARTY-NOTICES.md`, `docs/tasks/T-087-data/harness/Program.cs`.

- [x] Проверить и закрыть локально применимые G4#1,2,4,6,7,10,11,12; G5#1–12 (локальная часть: CI-гейты, release-тег, docs, privacy/third-party notices, скрипты; подписи/магазины/юридические требования — честно в отчёт и 08/T-089); G3#7,8,12; G1#9,10 (док-часть); G2#1 (workflow-часть), #8, #9; хвосты цикла 4 (harness WorkDirectory, T-085 App.Updates, отметки планов).
- [x] Проверки: `git diff --check`, `rg` машинных путей, PowerShell parser `check.ps1`, `dotnet build` (если менялись csproj/скрипты), по возможности проверка запуска `--update`.

---

### Task 18 (W18): Тесты, архитектурные тесты, стресс/производительность

**Files:** `src/GoEngine.Tests/Architecture/**`, `src/GoEngine.App.Tests/Views/LoadingViewTests.cs`, `src/GoEngine.App.Desktop/Diagnostics/CheckModes.cs` (и связанные mode-файлы), тесты `GoEngine.Tests` (новые/изменённые по теме), без пересечения с W13–W16 тестовыми файлами.

- [x] Проверить и закрыть G3#6 (архитектурные тесты); G4#3 (усиление `--stress`/доступные гейты производительности), #8 (доступное покрытие горячих путей/рендера), #9 (`Assert.True(true)`), #11 (паритет build-скриптов — если не пересекается W17, иначе отчёт), #5 (тесты времени — только не принадлежащие W14/W16 файлы).
- [x] `dotnet build`; `GoEngine.Tests`; `GoEngine.App.Tests`; `GoEngine.App.Headless.Tests`.

---

### Сведение (контроллер)

- [x] Дождаться 6 отчётов; проверить реальные дельты каждого worktree относительно основной копии (не копировать чужие/синхронизированные файлы).
- [x] `dotnet build src/GoEngine.sln --nologo`; три `dotnet test`; `dotnet build docs/tasks/T-087-data/harness/MatchRunner.csproj`; `pwsh -NoProfile -File check.ps1 -SkipStress`.
- [x] Запустить независимый аудит другим агентом (новая сессия) по всем изменениям: проверить закрытие локальных находок G1–G6, отсутствие регрессий/ослабленных тестов, корректность документов/CI, честность фиксации внешних ограничений; отчёт аудита передан пользователю.

## Критерии готовности

- [x] Все локально исправляемые находки G1–G6 закрыты с RED→GREEN/проверками; внешние/device-only честно зафиксированы.
- [x] Сборка 0/0, три набора тестов, harness и `check.ps1 -SkipStress` зелёные.
- [x] Нет машинных путей/имён пользователя; планы/документы/T-089 актуализированы.
- [x] Независимый аудит не находит неисправленных локально доказанных находок.

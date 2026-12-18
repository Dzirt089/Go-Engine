# Rank Calibration Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** сделать так, чтобы выбранный в интерфейсе ранг (кю/дан) на каждой доске 9×9, 13×13, 19×19 соответствовал откалиброванной силе реально используемой нейросетевой модели: 10 ступеней × 3 доски = 30 калиброванных конфигураций.

**Architecture:** единая таблица `RankCalibration` в слое `GoEngine.AI` хранит для каждой пары `(DifficultyLevel, BoardSize)` значения `NeuralIterations` и `RandomnessPercent`; `AiFactory` использует их на сетевом пути (модель загружена), оставляя прежний перебор как fallback без модели. Таблица заполняется по замерам против KataGo Human SL и внутренней калибровке; отчёт и сырые CSV лежат в `docs/tasks/T-088-*`.

**Tech Stack:** C# 12 / .NET 8, xUnit 2.9.3, Avalonia 11, ONNX Runtime (существующая модель), KataGo v1.19.0 Human SL как внешний стенд, PowerShell 7 для гейта.

**Spec:** `docs/superpowers/specs/2026-12-18-rank-calibration-design.md`

## Global Constraints

- Правила кода — `backend.md` и `AGENTS.md`: слои `Core ← AI ← Problems ← App`, `AI` не знает ONNX и IO; `sealed` где уместно, file-scoped namespace, XML-доки на русском у каждого публичного члена (иначе CS1591 = ошибка сборки), тесты xUnit с русскими именами, падающий тест до кода.
- Не менять: имена/`Id`/порядок 10 уровней, формат настроек (`AiRankKyu`, `BoardSize`), правила игры, алгоритм MCTS, модели и их файлы, `check.ps1` как итоговый гейт; не добавлять пакеты и не менять зависимости.
- 2 модели и 3 доски фиксированы: `9×9 → Finetuned9x9`, `13×13 → Main19x19`, `19×19 → Main19x19`. Обе модели на все доски не делать.
- Внешний Human SL используется только в стенде калибровки; в рантайме приложения KataGo нет.
- Human SL — вероятностный ориентир; на 9×9/13×13 его шкала менее надёжна. Все seed, `--eigen-threads`, выборки и ограничения — в отчёт T-088 и D-163.
- Тесты не ослаблять: старые проверки `NeuralBudget` переводятся на `RankCalibration` и фактические селекторы, а не удаляются ради зелёного.
- Гейт: `pwsh -NoProfile -File ./check.ps1` (PowerShell 7; Windows PowerShell 5.1 ломается на UTF-8 в `check.ps1`). Сборки и `dotnet test` в одной рабочей копии не запускать одновременно без `--no-build` — общие `bin/`/`obj/` дают MSB3027.
- Распараллеливание: после одного `dotnet build` можно параллельно запускать тестовые проекты с `--no-build` и отдельными `TEMP`/`TMP`; матчи `--strength` можно параллелить отдельными процессами с уникальными `--out`/логами после одного прогревочного запуска. `check.ps1` остаётся итоговым последовательным гейтом.

## Review Focus

1. **Ключ калибровки и доска:** `RankCalibration.For(level, size)` для 9×9, 13×13, 19×19 не должен молча отдавать значение другого размера: тест перебирает все 30 пар.
2. **Сетевой и fallback-путь:** с моделью `AiFactory` использует калиброванные `NeuralIterations`/`RandomnessPercent`, без модели — прежние `PlayoutBudget`/`TimeBudget`/`RandomnessPercent` и не падает при `boardSize = null`.
3. **Монотонность после каждого изменения:** сдвиг одной ступени не должен ломать соседнюю пару на этой же доске; тест лестницы запускается после каждого изменения таблицы.
4. **Честность отображения:** подсказки и комментарии не должны одновременно говорить «ранги калиброванные» и «номинальные»; старые точные строки в тестах обновляются осознанно.
5. **Соответствие модели:** 9×9 калибруется под `Finetuned9x9`, 13×13 и 19×19 — под `Main19x19` (отдельные строки таблицы для 13 и 19, не одна общая).

## File Structure

- Create: `src/GoEngine.AI/Selectors/LevelStrength.cs` — валидируемая пара «итерации сети + доля случайности».
- Create: `src/GoEngine.AI/Selectors/RankCalibration.cs` — таблица 30 калиброванных конфигураций, `Ladder`, `For`.
- Delete: `src/GoEngine.AI/Selectors/NeuralBudget.cs` — заменяется `LevelStrength`/`RankCalibration`.
- Modify: `src/GoEngine.AI/Selectors/DifficultyLevel.cs` — убрать `NeuralBudget`, оставить fallback-параметры и обновить XML-доки.
- Modify: `src/GoEngine.AI/Selectors/AiFactory.cs` — сетевой путь читает `RankCalibration.For(level, size)`.
- Modify: `src/GoEngine.App/Services/LevelChooser.cs` — убрать зависимость от `NeuralBudget`, обновить комментарии.
- Modify: `src/GoEngine.App/ViewModels/MainViewModel.cs` — обновить комментарий про номинальные ранги.
- Modify: `src/GoEngine.App/Views/SettingsView.axaml` — новая формулировка ToolTip/подсказки о калибровке.
- Create: `src/GoEngine.Tests/AI/RankCalibrationTests.cs` — покрытие, монотонность, валидация, соответствие моделям.
- Modify: `src/GoEngine.Tests/AI/DifficultyLevelTests.cs`, `NeuralLevelTests.cs`, `LevelLadderTests.cs` — перевод проверок с `NeuralBudget` на `RankCalibration`/селекторы.
- Modify: `src/GoEngine.App.Tests/Services/LevelChooserTests.cs`, `src/GoEngine.App.Tests/Views/SettingsViewTests.cs` — убрать `NeuralBudget`, обновить ожидаемый текст подсказки.
- Create: `docs/tasks/T-088-data/README.md` и `docs/tasks/T-088-data/run-strength-batch.ps1` — протокол данных и параллельный запуск матчей.
- Create/modify: `docs/tasks/T-088-rank-calibration.md` — отчёт с итоговой таблицей, CSV-ссылками, ограничениями и проверками.
- Modify: `DECISIONS.md` (D-163), `docs/05-development.md`, `models/reference/README.md`, `docs/tasks/T-087-ai-strength-verification.md` — документация и ссылки.

---

### Task 1: `LevelStrength` и `RankCalibration` с базовой таблицей

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/GoEngine.AI/Selectors/LevelStrength.cs`
- Create: `src/GoEngine.AI/Selectors/RankCalibration.cs`
- Create: `src/GoEngine.Tests/AI/RankCalibrationTests.cs`

**Interfaces:**
- Produces: `public readonly record struct LevelStrength(int NeuralIterations, int RandomnessPercent)`
- Produces: `public static class RankCalibration { public static IReadOnlyList<DifficultyLevel> Ladder { get; } public static LevelStrength For(DifficultyLevel level, BoardSize size); }`

- [ ] **Step 1: Write failing tests** in `src/GoEngine.Tests/AI/RankCalibrationTests.cs`:
  - `Таблица_Покрывает_Все_Ступени_И_Доски` — для каждого `level` из `[Kyu30, Kyu25, Kyu20, Kyu15, Kyu10, Kyu8, Kyu5, Kyu1, Dan1, Dan5]` и каждого `size` из `[BoardSize.Size9, BoardSize.Size13, BoardSize.Size19]` вызов `RankCalibration.For(level, size)` не бросает; `RankCalibration.Ladder.Count == 10` и содержит все 10 уровней.
  - `Лестница_Монотонна_На_Каждой_Доске` — для каждой доски при переходе от `Kyu30` к `Dan5`: `NeuralIterations` не убывает, `RandomnessPercent` не возрастает, соседние пары `(NeuralIterations, RandomnessPercent)` не равны.
  - `LevelStrength_Отклоняет_Недопустимые_Значения` — `new LevelStrength(0, 0)`, `new LevelStrength(-1, 0)`, `new LevelStrength(1, -1)`, `new LevelStrength(1, 101)` бросают `ArgumentOutOfRangeException`.
  - `For_Отклоняет_Неизвестный_Уровень` — `RankCalibration.For(null!, BoardSize.Size9)` бросает `ArgumentNullException`; отсутствующую запись проверить через отдельный тестовый уровень нельзя (конструктор `DifficultyLevel` закрытый) — этот инвариант покрывается веткой `DomainException` в коде и не тестом с fake-уровнем.
  - `Доски_Соответствуют_Профилям_Моделей` — `ModelProfiles.FindForBoardSize(9)` возвращает `ModelProfiles.Finetuned9x9`, `FindForBoardSize(13)` и `FindForBoardSize(19)` — `ModelProfiles.Main19x19` (тест живёт в `GoEngine.Tests`, который уже ссылается на `GoEngine.AI.Onnx`).
- [ ] **Step 2: Run tests to verify they fail**:
  `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --nologo --filter FullyQualifiedName~RankCalibrationTests`
  Expected: build error / tests fail (типов `LevelStrength`, `RankCalibration` ещё нет).
- [ ] **Step 3: Implement `LevelStrength` and `RankCalibration`**:
  - `LevelStrength`: конструктор с проверками `NeuralIterations > 0`, `0 <= RandomnessPercent <= 100`, XML-доки на русском.
  - `RankCalibration`: `Ladder` — `IReadOnlyList<DifficultyLevel>` в порядке `[Kyu30, Kyu25, Kyu20, Kyu15, Kyu10, Kyu8, Kyu5, Kyu1, Dan1, Dan5]`;
    приватная таблица `Dictionary<(string Level, int Board), LevelStrength>` или явная функция `For` по `level.Name` и `size.Value`;
    **стартовая таблица для каждой из трёх досок одинакова:**
    `NeuralIterations = [1, 2, 3, 4, 6, 8, 12, 18, 24, 32]`,
    `RandomnessPercent = [60, 35, 15, 10, 8, 4, 2, 1, 0, 0]` (в порядке `Ladder`).
    `For` проверяет `ArgumentNullException.ThrowIfNull(level)` и при отсутствии записи бросает `DomainException`.
    XML-доки: таблица калибруется под текущие модели, при смене модели нужна перекалибровка; соответствие `9→Finetuned9x9`, `13/19→Main19x19`.
- [ ] **Step 4: Run tests and build**:
  `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --nologo --filter FullyQualifiedName~RankCalibrationTests`
  Expected: PASS; затем `dotnet build src/GoEngine.sln --nologo` — 0 warnings/errors.
- [ ] **Step 5: Commit**
  `git add src/GoEngine.AI/Selectors/LevelStrength.cs src/GoEngine.AI/Selectors/RankCalibration.cs src/GoEngine.Tests/AI/RankCalibrationTests.cs && git commit -m "feat(T-088): таблица калибровки силы уровней по доскам"`

---

### Task 2: Интеграция калибровки в `AiFactory` и удаление `NeuralBudget`

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Delete: `src/GoEngine.AI/Selectors/NeuralBudget.cs`
- Modify: `src/GoEngine.AI/Selectors/DifficultyLevel.cs`
- Modify: `src/GoEngine.AI/Selectors/AiFactory.cs`
- Modify: `src/GoEngine.App/Services/LevelChooser.cs`
- Modify: `src/GoEngine.Tests/AI/DifficultyLevelTests.cs`
- Modify: `src/GoEngine.Tests/AI/NeuralLevelTests.cs`
- Modify: `src/GoEngine.Tests/AI/LevelLadderTests.cs`
- Modify: `src/GoEngine.App.Tests/Services/LevelChooserTests.cs`

**Interfaces:**
- Consumes: `RankCalibration.For(DifficultyLevel, BoardSize)` → `LevelStrength` из Task 1.
- Produces: `AiFactory.Create(...)` с прежней сигнатурой; на сетевом пути использует `RankCalibration.For(level, size).NeuralIterations` и `.RandomnessPercent`.

- [ ] **Step 1: Обновить падающие/устаревшие тесты под новый контракт (сначала тесты):**
  - `NeuralLevelTests.cs`: проверки `Kyu1.NeuralBudget... > Kyu5.NeuralBudget...` заменить на `RankCalibration.For(DifficultyLevel.Kyu1, size).NeuralIterations > RankCalibration.For(DifficultyLevel.Kyu5, size).NeuralIterations`; аналогично `Dan5 > Kyu1` и проверка случайности (`Kyu1` random < `Kyu5` random) для всех трёх размеров; сохранить проверки отказов без модели/размера/каталога.
  - `LevelLadderTests.cs`: переписать проверки монотонности на `RankCalibration.Ladder` и `RankCalibration.For(level, size)` по трём размерам; сохранить/добавить проверку `MctsMoveSelector.Name` через `AiFactory.Create` с подставным `FakeEvaluator` и каталогом моделей: имя содержит `"{strength.NeuralIterations} итераций с сетью"` и `"случайность {strength.RandomnessPercent}%"` для каждого `level`×`size`.
  - `LevelChooserTests.cs`: убрать обращения к `NeuralBudget` (строки с `Dan5/Kyu1/Kyu5.NeuralBudget`), сохранив проверки порядка/подписей/доступности; при необходимости проверить, что `Engine`/`GameEngine` по-прежнему дают «нейросеть или перебор»/«перебор».
  - `DifficultyLevelTests.cs`: убрать проверки `NeuralBudget` и заменить их проверками `RankCalibration`/`NeuralIterations`; сохранить `RankKyu`, `Id`, `NeedsNetwork`, `PlayoutBudget`/`TimeBudget` fallback.
- [ ] **Step 2: Запустить целевые тесты — убедиться, что они падают** (ссылки на удаляемый API ещё компилируются, но семантика новая):
  `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --nologo --filter FullyQualifiedName~DifficultyLevelTests|FullyQualifiedName~NeuralLevelTests|FullyQualifiedName~LevelLadderTests`
  Ожидаемо: FAIL или ошибка компиляции после удаления `NeuralBudget` — зафиксировать, что тесты действительно требуют нового поведения.
- [ ] **Step 3: Реализовать интеграцию:**
  - `DifficultyLevel.cs`: удалить параметр `NeuralBudget? neuralBudget = null`, свойство `NeuralBudget` и аргументы `new NeuralBudget(...)` у всех 10 уровней; удалить файл `NeuralBudget.cs`. Оставить `PlayoutBudget`, `TimeBudget`, `RandomnessPercent` как fallback без модели; обновить XML-доки (`<see cref="RankCalibration"/>`, «с моделью — калиброванная сила, без модели — перебор»).
  - `AiFactory.cs`:
    - в ветке `Kind == Mcts`: если `evaluator`/`modelsDirectory`/`boardSize` заданы и `LoadModelForBoardSize` успешен — `var strength = RankCalibration.For(level, boardSize.Value);` и `new MctsConfig(strength.NeuralIterations, level.Ucb1C)`, `strength.RandomnessPercent`; без модели — прежние `TimeBudget`/`PlayoutBudget` и `level.RandomnessPercent`;
    - в `CreateNeural`: после загрузки модели `var strength = RankCalibration.For(level, size);`, использовать `strength.NeuralIterations` и `strength.RandomnessPercent`; удалить проверку `level.NeuralBudget ?? throw`.
  - `LevelChooser.cs`: убрать обращения к `level.NeuralBudget`:
    - `GameEngine`: после ветки `NeedsNetwork` — `return modelAvailableForSize ? Neural(size) : "перебор";`
    - `Engine`: после ветки `NeedsNetwork` — `return "нейросеть или перебор";`
    - `Budget`: последний `return` — `"по сети"` (ветки `TimeBudget`/`PlayoutBudget` остаются);
    - обновить XML-доки: ранги калиброванные, fallback без модели номинален/«перебор».
- [ ] **Step 4: Прогнать целевые тесты и сборку:**
  `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --nologo` и `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --nologo`
  Expected: PASS, новых предупреждений нет (CS1591 не появился); `dotnet build src/GoEngine.sln --nologo` — 0 warnings/errors. В отчёте или коммите зафиксировать число тестов.
- [ ] **Step 5: Commit**
  `git add -A && git commit -m "feat(T-088): калиброванная сила уровня в AiFactory и удаление NeuralBudget"`

---

### Task 3: UI-подсказки и комментарии про калиброванные ранги

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Views/SettingsView.axaml`
- Modify: `src/GoEngine.App/ViewModels/MainViewModel.cs` (комментарий около `Level`/`LevelDescription`)
- Modify: `src/GoEngine.App.Tests/Views/SettingsViewTests.cs`
- Modify: при необходимости `src/GoEngine.App.Tests/Services/LevelListViewTests.cs`, `MainViewModelTests.cs`, `LevelChooserTests.cs` — только ожидаемые строки, не логику.

**Interfaces:**
- Публичные подписи `LevelChooser.Label`/`Describe`/`Rank` не меняют формат; меняются тексты ToolTip/`LevelHintText` и комментарии.

- [ ] **Step 1: Обновить ожидаемые тексты в `SettingsViewTests.cs`** на новую формулировку:
  - ToolTip.Tip: `Кю и дан — сила соперника, откалиброванная под выбранную доску и нейросеть: меньше кю — сильнее, 30 кю — самый слабый; дан сильнее любого кю.`
  - `LevelHintText`: `Кю и дан — сила соперника, откалиброванная под выбранную доску и нейросеть: 30 кю — самый слабый, 1 кю сильнее 10 кю, дан сильнее любого кю. «Нейросеть» — соперник оценивает позицию обученной сетью, «перебор» — считает варианты ходы за ходом.`
  Найти старые ассерты через `rg "сила соперника|номинальн" src` и обновить только те, что проверяют эти строки.
- [ ] **Step 2: Запустить тест — убедиться, что он падает:**
  `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --nologo --filter FullyQualifiedName~SettingsViewTests`
  Expected: FAIL на старом тексте.
- [ ] **Step 3: Обновить `SettingsView.axaml`** (ToolTip.Tip и `LevelHintText` — точные строки из шага 1), комментарии `MainViewModel.cs`/`LevelChooser.cs`: «ранги откалиброваны под доску и модель; без модели — перебор и номинальная подпись».
- [ ] **Step 4: Прогнать `GoEngine.App.Tests`**:
  `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --nologo`
  Expected: PASS; убедиться, что `check`-режимы с точными строками (`CheckModes.cs`) не сломаны (строки рангов не менялись).
- [ ] **Step 5: Commit**
  `git add -A && git commit -m "feat(T-088): интерфейс сообщает о калиброванных рангах"`

---

### Task 4: Инструмент параллельного запуска матчей калибровки

**Recommended Skill:** none (tooling; TDD для разбора аргументов не требуется)

**Files:**
- Create: `docs/tasks/T-088-data/README.md`
- Create: `docs/tasks/T-088-data/run-strength-batch.ps1`

**Interfaces:**
- `run-strength-batch.ps1` принимает `-JobsPath <csv> -OutputDirectory <dir> -LogDirectory <dir> [-EigenThreads <int>] [-Parallel <int>]`; CSV-файл заданий с колонками `size,level,profile,games,seed,outName`; каждый job запускает `GoEngine.App.Desktop.exe --strength --size ... --level ... --profile ... --games ... --seed ... --eigen-threads ... --out <OutputDirectory/outName>`; логи в `<LogDirectory>/<outName>.log`; возвращает ненулевой код, если хотя бы один job упал.

- [ ] **Step 1: Проверить и дополнить `docs/tasks/T-088-data/README.md`** (заготовка уже в репозитории) описанием:
  - назначение каталога: финальные подтверждающие CSV и логи T-088, отслеживаются git;
  - формат CSV заданий и командную строку;
  - обязательный последовательный прогрев перед параллельным запуском (распаковка KataGo в `artifacts/strength/katago-v1.19.0/`);
  - предупреждение: у каждого процесса свой `--out`/лог; `--eigen-threads` записывается в отчёт; параллельно не запускать сборку/тесты в той же рабочей копии без `--no-build`.
- [ ] **Step 2: Реализовать `run-strength-batch.ps1`**:
  - параметры по умолчанию `EigenThreads = 1`, `Parallel = 1`; проверять существование CSV и каталогов, создавать каталоги;
  - путь к exe: `src/GoEngine.App.Desktop/bin/Debug/net8.0/GoEngine.App.Desktop.exe` относительно корня репозитория (корень — два уровня выше `docs/tasks/T-088-data`); если файла нет — понятная ошибка с командой `dotnet build src/GoEngine.sln`;
  - прогрев: один последовательный запуск `--strength --size 9 --level Kyu30 --profile rank_20k --games 1 --seed 20261218 --out <OutputDirectory>/warmup.csv`; ошибка прогрева останавливает скрипт;
  - запуск jobs пулом не более `Parallel` одновременно (`Start-Process` с `-PassThru` / очередью), ожидание и проверка `ExitCode`; вывод сводки `OK/FAIL` по каждому job; вернуть `exit 1` при любом провале.
- [ ] **Step 3: Проверить синтаксис и smoke-запуск**:
  `pwsh -NoProfile -File docs/tasks/T-088-data/run-strength-batch.ps1 -JobsPath <temp-job-csv> -OutputDirectory artifacts/rank-calibration/smoke -LogDirectory artifacts/rank-calibration/smoke-logs -EigenThreads 8 -Parallel 1`
  где job — `9,Kyu15,rank_15k,1,20261218,smoke-9x9-kyu15.csv`.
  Expected: файл CSV создан, лог не пустой, exit 0; зафиксировать время (ориентир: с 8 потоками партия 9×9 ~10–15 с, с 1 потоком ~3 мин).
  Временные CSV/логи smoke не коммитить (каталог `artifacts/` игнорируется).
- [ ] **Step 4: Commit**
  `git add docs/tasks/T-088-data/README.md docs/tasks/T-088-data/run-strength-batch.ps1 && git commit -m "chore(T-088): параллельный запуск матчей калибровки"`

---

### Task 5: Калибровка 9×9 (`Finetuned9x9`)

**Recommended Skill:** none (измерения и обновление таблицы; после каждого изменения — тесты Task 1–2)

**Files:**
- Modify: `src/GoEngine.AI/Selectors/RankCalibration.cs` (только строки 9×9)
- Create: `docs/tasks/T-088-data/9x9-*.csv`, `docs/tasks/T-088-data/9x9-*.log`
- Modify: `docs/tasks/T-088-rank-calibration.md` (раздел 9×9; заготовка уже в репозитории)
- Modify: `src/GoEngine.Tests/AI/RankCalibrationTests.cs` только если добавляется проверка по фактическим значениям (обычно не требуется)

**Interfaces:**
- Вход: `RankCalibration.For(level, BoardSize.Size9)`; стенд `--strength`; целевые профили из spec §4.
- Выход: монотонные 9×9 значения в `RankCalibration`, подтверждающие CSV/логи и записи в отчёте.

- [ ] **Step 1: Прогреть стенд и снять пилотные 4 партии на точку** (пилоты можно писать в `artifacts/rank-calibration/9x9-pilot/`, в git не коммитить):
  - Для каждого уровня и целевого профиля (Kyu20→rank_20k, Kyu15→rank_15k, Kyu10→rank_10k, Kyu8→rank_10k и rank_5k, Kyu5→rank_5k, Kyu1→rank_1k, Dan1→rank_1d, Dan5→rank_5d, Kyu30/Kyu25→rank_20k для проверки «не сильнее 20k») сформировать CSV заданий с `games=4`, `seed` из набора `20261218,20261219` (или `games=4` с дефолтным seed), `outName` уникальным.
  - Запустить `run-strength-batch.ps1` с `-EigenThreads` под машину (ориентир 4–8) и `-Parallel` так, чтобы суммарно не превышать ядра; зафиксировать фактические значения потоков/параллелизма.
  - Для `Kyu30`/`Kyu25` дополнительно проверить внутренние пары: `Kyu20` против `Kyu25`, `Kyu25` против `Kyu30` (через `--calibrate --size 9 --pairs adjacent --games 10 --seed 20261213` или отдельные матчи `--strength` не годятся — только self-play уровнями).
- [ ] **Step 2: Скорректировать 9×9 значения в `RankCalibration`** по правилам spec §6.2:
  - слишком сильная ступень (винрейт > 0.70 против целевого профиля) — уменьшить `NeuralIterations` и/или увеличить `RandomnessPercent`;
  - слишком слабая (< 0.30) — увеличить `NeuralIterations` и/или уменьшить `RandomnessPercent`;
  - после каждого изменения пересобирать и проверять `RankCalibrationTests` (монотонность всех 3 досок; пока другие доски не трогать).
- [ ] **Step 3: Повторять пилот до попадания в диапазон** (обычно 1–3 итерации); после стабилизации выполнить **подтверждающие** прогоны:
  - 10 партий на прямой профиль для `Kyu20`, `Kyu15`, `Kyu10`, `Kyu5`, `Kyu1`, `Dan1`, `Dan5`;
  - для `Kyu8` — по 10 партий против `rank_10k` и `rank_5k`, проверить двухсторонний критерий;
  - для `Kyu30`/`Kyu25` — по 4–6 партий против `rank_20k` (винрейт ≤ 0.40) и внутренние соседние пары 10 партий на пару (сильнейший выигрывает не менее 7 из 10);
  - сохранить итоговые CSV в `docs/tasks/T-088-data/` с именами `9x9-<level>-<profile>-g10.csv` (для 4–6 партий `-g4`/`-g6`), логи рядом.
- [ ] **Step 4: Зафиксировать результаты в черновике отчёта** (таблица: уровень, цель, `NeuralIterations`, `RandomnessPercent`, партии/винрейт/запас, команда и seed); прогнать:
  `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --nologo --filter FullyQualifiedName~RankCalibrationTests`
  и `pwsh -NoProfile -File ./check.ps1` (или пока целевые тесты + сборка, если полный гейт будет после всех досок — зафиксировать в отчёте).
- [ ] **Step 5: Commit**
  `git add -A && git commit -m "feat(T-088): калибровка рангов 9x9 по Human SL"`

---

### Task 6: Калибровка 13×13 (`Main19x19`)

**Recommended Skill:** none

**Files:**
- Modify: `src/GoEngine.AI/Selectors/RankCalibration.cs` (только строки 13×13)
- Create: `docs/tasks/T-088-data/13x13-*.csv`, `13x13-*.log`
- Modify: `docs/tasks/T-088-rank-calibration.md` (раздел 13×13)

**Interfaces:**
- Вход: `RankCalibration.For(level, BoardSize.Size13)`; та же методика, что Task 5, отдельные значения (не копировать 9×9/19×19).
- Выход: монотонные 13×13 значения + подтверждающие CSV/логи.

- [ ] **Step 1: Пилот** по 4 партии на точку для всех 10 ступеней (целевые профили из spec §4); для `Kyu8` — против `rank_10k` и `rank_5k`; для `Kyu30/25` — против `rank_20k` + внутренние пары.
- [ ] **Step 2: Скорректировать только 13×13 строки `RankCalibration`** по критериям >0.70 / <0.30, сохраняя монотонность всей лестницы; после каждого шага — `RankCalibrationTests`.
- [ ] **Step 3: Подтверждение:** 10 партий на точку (5 seed × 2 цвета) для прямых уровней; 19×19 не трогать. Сохранить CSV в `docs/tasks/T-088-data/` (`13x13-<level>-<profile>-g10.csv`), логи рядом; зафиксировать время партии и время хода.
- [ ] **Step 4: Внутренняя проверка:** `--calibrate --size 13 --pairs adjacent --games 6 --seed 20261213 --out docs/tasks/T-088-data/13x13-adjacent.csv`; инверсий нет.
- [ ] **Step 5: Commit**
  `git add -A && git commit -m "feat(T-088): калибровка рангов 13x13 (Main19x19)"`

---

### Task 7: Калибровка 19×19 (`Main19x19`)

**Recommended Skill:** none

**Files:**
- Modify: `src/GoEngine.AI/Selectors/RankCalibration.cs` (только строки 19×19)
- Create: `docs/tasks/T-088-data/19x19-*.csv`, `19x19-*.log`
- Modify: `docs/tasks/T-088-rank-calibration.md` (раздел 19×19)

**Interfaces:**
- Вход: `RankCalibration.For(level, BoardSize.Size19)`; отдельные значения от 13×13; учитывать скорость и время хода.
- Выход: монотонные 19×19 значения + подтверждающие CSV/логи; при вынужденной выборке 6 партий — явная пометка.

- [ ] **Step 1: Пилот** по 2–4 партии на точку (19×19 дорогие; начните с 2 партий, чтобы отсортировать явно сильные/слабые ступени, затем добейте до 4); целевые профили как в spec §4; `Kyu30/25` — против `rank_20k` + внутренние пары.
- [ ] **Step 2: Скорректировать только 19×19 строки `RankCalibration`** по критериям, сохраняя монотонность; замерять среднее время на ход/партию; если целевой ранг требует резкого (>2× относительно старой таблицы) роста времени, зафиксировать это в отчёте и не скрывать.
- [ ] **Step 3: Подтверждение:** 10 партий на точку, если позволяет время; допустимый минимум 6 партий на точку с пометкой в отчёте. Сохранить CSV/логи в `docs/tasks/T-088-data/` (`19x19-<level>-<profile>-g10.csv` или `-g6`).
- [ ] **Step 4: Внутренняя проверка:** `--calibrate --size 19 --pairs adjacent --games 4 --seed 20261213 --out docs/tasks/T-088-data/19x19-adjacent.csv` (или больше, если позволяет время); инверсий нет.
- [ ] **Step 5: Commit**
  `git add -A && git commit -m "feat(T-088): калибровка рангов 19x19 (Main19x19)"`

---

### Task 8: Итоговый отчёт, решение и документация

**Recommended Skill:** none

**Files:**
- Modify: `docs/tasks/T-088-rank-calibration.md`
- Modify: `DECISIONS.md` (добавить `D-163`; последний номер перед началом — D-162)
- Modify: `docs/05-development.md`
- Modify: `models/reference/README.md`
- Modify: `docs/tasks/T-087-ai-strength-verification.md` (примечание-ссылка на продолжение T-088)
- Modify: при необходимости `docs/08-known-issues.md` (если остаются оговорки)

**Interfaces:**
- Отчёт T-088: таблица всех 30 итоговых значений, протокол (seed, `--eigen-threads`, выборки, машина/CPU), CSV-файлы, ограничения Human SL, что осталось под вопросом.

- [ ] **Step 1: Заполнить `docs/tasks/T-088-rank-calibration.md`**:
  - цель, дата, ссылки на spec/plan;
  - итоговая таблица: доска/модель, ступень, `NeuralIterations`, `RandomnessPercent`, целевой профиль, партии, винрейт, средний запас, время;
  - отдельно указать ограничения: 9×9/13×13 Human SL, `Kyu30/Kyu25` ниже 20k, 19×19 выборка (6/10), `--eigen-threads`, дата/машина;
  - команды воспроизведения и список файлов данных;
  - результат `pwsh ./check.ps1` с выводом.
- [ ] **Step 2: Записать `DECISIONS.md` D-163** (следующий номер после D-162):
  - дата, статус «сделано (T-088)»;
  - решение: калиброванная таблица `RankCalibration` по `(уровень, доска)`, две модели (9×9 Finetuned9x9; 13×13/19×19 Main19x19), `AiFactory` использует таблицу; fallback без модели остаётся номинальным;
  - методика Human SL + внутренние пары, ограничения и ссылки на T-088; отметить, что при смене модели или появлении второй модели на той же доске нужна перекалибровка/расширение ключа.
- [ ] **Step 3: Обновить `docs/05-development.md`**:
  - описание `RankCalibration` как источника калиброванной силы;
  - команды `--strength`/`--calibrate` для повторной калибровки и ссылку на T-088;
  - примечание про PowerShell 7 и про параллельный запуск матчей/тестов (без изменения `check.ps1` как гейта).
- [ ] **Step 4: Обновить `models/reference/README.md` и T-087**:
  - в README добавить строку о T-088 (таблица калибровки и отчёт);
  - в T-087 в конце добавить примечание, что T-088 откалибровал ранги по этой методике (не удалять исторические выводы T-087).
- [ ] **Step 5: Проверить отсутствие противоречий**:
  `git grep -n "номинальн" -- src docs/tasks/T-088-rank-calibration.md docs/05-development.md` — оставшиеся упоминания должны относиться к fallback без модели/истории, а не к текущим рангам.
- [ ] **Step 6: Commit**
  `git add -A && git commit -m "docs(T-088): отчёт о калибровке рангов, D-163 и документация"`

---

### Task 9: Итоговая проверка и сдача

**Recommended Skill:** `superpowers:verification-before-completion`

**Files:**
- Modify: `docs/tasks/T-088-rank-calibration.md` (вписать финальные результаты проверки; если изменилось — коммит)

- [ ] **Step 1: Запустить оба тестовых проекта** (можно параллельно после одной сборки, с раздельными `TEMP`/`TMP`, как в spec §7):
  `dotnet build src/GoEngine.sln --nologo`
  `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo`
  `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo`
  Expected: 0 failed; зафиксировать число пройденных/пропущенных.
- [ ] **Step 2: Запустить полный гейт:**
  `pwsh -NoProfile -File ./check.ps1`
  Expected: последняя строка `Go Engine: всё зелёное.`, код 0.
- [ ] **Step 3: Проверить чистоту diff:**
  `git diff --check; git status --short; git log --oneline -3`
  Expected: нет пробельных ошибок, нет случайных временных файлов; `docs/tasks/T-088-data/` содержит только намеренно добавленные CSV/логи/README/скрипт.
- [ ] **Step 4: Обновить отчёт и закоммитить/запушить:**
  внести вывод команд в `docs/tasks/T-088-rank-calibration.md`; `git add -A && git commit -m "test(T-088): финальные проверки калибровки рангов"`; `git push origin main` (если ветка не main — запушить текущую ветку и сообщить её имя).

# Исправление доказанных находок аудита — план

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Устранить все доказанные дефекты и отклонения аудита ревизии `02e7274`, подтверждая каждое тестом по TDD, не трогая непроверяемые без устройства гипотезы.

**Architecture:** Четыре независимых потока в изолированных `git worktree`: (W1) UI/доска/`MainViewModel`, (W2) AI/ONNX/калибровка, (W3) архитектура/инфраструктура/виды, (W4) документация/данные/скрипт + документ непроверяемого. Потоки не пересекаются по файлам; контроллер сводит изменения в основную копию и гоняет общий гейт.

**Tech Stack:** .NET 8 (C# 12), Avalonia 11.3.23, SkiaSharp, xUnit 2.9.3, ONNX Runtime, PowerShell 7 для `check.ps1`.

**Spec:** `docs/superpowers/specs/2026-12-23-audit-fixes-design.md`

## Global Constraints

- Правила `backend.md` и `AGENTS.md` обязательны: русские XML-доки у публичных членов, `sealed`, file-scoped namespace, 4 пробела/Allman, `IReadOnlyList<T>` наружу, без `async void`, `.Result`/`.Wait()`, без логов в `Core`/`AI`, без новых пакетов.
- TDD: сначала падающий тест (команда и вывод), затем минимальный код, зелёный тест, затем прогон затронутых наборов тестов. Упавший тест не переписывать под зелёный; `Skip` только для средовых причин (`ModelFactAttribute`, `TlsFactAttribute`).
- Коммиты не создавать, не пушить. Работать только в своём `worktree`; не выходить за список файлов своей задачи; если нужен файл вне scope — вернуть `NEEDS_CONTEXT`/`BLOCKED`.
- Сборки/тесты — только в своём worktree (изолированные `bin`/`obj`); не трогать основную рабочую копию репозитория и чужие процессы.
- В конце каждой задачи — `dotnet build src/GoEngine.sln --nologo` (0 предупреждений) и релевантные тестовые проекты; итоговый `./check.ps1` делает контроллер после сведения.
- В отчёте: изменённые файлы, команды с выводом (RED/GREEN), что не сделано и почему.

## Review Focus

1. `OnPointerReleased` при отпускании не той кнопки/второго указателя не должен ставить камень и не должен терять активный drag.
2. `CancelDrag` при смене `Board` во время drag не оставляет захват и не ломает следующий drag.
3. `MainViewModel.EffectiveLevel` при `modelSizes` без текущей доски не бросает `DomainException` и показывает фактический уровень.
4. `ToMoveColor == null` на паузе/итоге/решённой задаче/не-задании/вопросе разбора; drag не начинается; рендер не падает.
5. Повторный `LoadModelForBoardSize` для того же размера не пересоздаёт ONNX-сессию; переключение размера — пересоздаёт.
6. Удаление I/O из `Problems` не меняет поведение загрузки локальных задач/уроков/разборов (ошибки, сортировка, текст).
7. Архитектурные тесты действительно падают на подмене (UI-префикс, generic, `EventInfo`, I/O в теле) и не ломают существующие проверки.
8. Документы/CSV/логи согласованы; машинных путей нет; непроверяемое без устройства перечислено в T-089 и не изменено в коде.

---

### Task 1 (W1): Доска, перетаскивание, `MainViewModel`

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Controls/BoardControl.cs`
- Modify: `src/GoEngine.App/Rendering/BoardGeometry.cs` (если нужны константы границ; не обязателен)
- Modify: `src/GoEngine.App/Rendering/BoardRenderer.cs` (только если `DrawPreviewStone`/вызов требует nullable)
- Modify: `src/GoEngine.App/ViewModels/MainViewModel.cs`
- Modify: `src/GoEngine.App/ViewModels/LessonViewModel.cs`, `ProblemViewModel.cs`, `ReviewViewModel.cs`
- Modify: `docs/superpowers/specs/2026-12-20-drag-stone-placement-design.md`
- Test: `src/GoEngine.App.Headless.Tests/Headless/BoardInputHeadlessTests.cs`
- Test: `src/GoEngine.App.Tests/ViewModels/NeuralLevelFallbackTests.cs`
- Test: `src/GoEngine.App.Tests/Rendering/BoardPreviewRenderTests.cs`
- Test: `src/GoEngine.App.Tests/Views/BoardControlRenderRegistrationTests.cs` (только при необходимости)
- Test: новые тесты `ToMoveColor` в `src/GoEngine.App.Tests/ViewModels/` (например `PreviewColorTests.cs`)

**Interfaces:**
- Produces: `MainViewModel.EffectiveLevel()` учитывает `HasModelFor(size)` и `App.ModelsDirectory`; `ToMoveColor` — `StoneColor?`; `BoardControl._dragPointer` — `IPointer?`; `BoardControl.OnPointerPressed` не стартует drag при `PreviewColor is null`; `BoardControl.EmptyPointNear` ограничен прямоугольником сетки + полклетки.

- [ ] **Step 1 (A1 RED):** В `NeuralLevelFallbackTests` добавить тест: `App.ModelsDirectory` временно задан, `FakeEvaluator` возвращает модель только для 13/19 (`LoadModelForBoardSize => boardSize is 13 or 19`), сохранённые настройки — `9×9 + Dan5`, `modelSizes = {13, 19}`; `StartGame()` не бросает исключение, `LevelOptions` не содержит `Dan5`, `Level`/`LevelDescription` отражают `Kyu10`, `SelectedLevelIndex` указывает на `Kyu10`. Запустить и зафиксировать падение.
- [ ] **Step 2 (A1 GREEN):** Исправить `EffectiveLevel()`: `level.NeedsNetwork && (!HasModelFor(size) || App.ModelsDirectory is null) ? DifficultyLevel.Kyu10 : level`. `Level`, `LevelDescription` использовать `EffectiveLevel()`. В `SelectedLevelIndex` getter при отсутствии сохранённого уровня возвращать индекс `EffectiveLevel()`, иначе 0. Сохранить сравнение в setter с сохранённым `_settings.ToDifficultyLevel()` (текущий `CurrentLevel` остаётся сохранённым). Тест зелёный.
- [ ] **Step 3 (A2 RED/GREEN):** Headless-тест: `PressAt(Left)` в `start`, `MoveTo(target)`, затем `PressAt/ReleaseAt(Right)` в `target` (или в любую точку) → `MoveRequested` не поднят, камень не появился, `PreviewPoint` остался `target`; затем `ReleaseAt(Left)` → камень встаёт в `target`. В `OnPointerReleased` после проверки указателя добавить для `PointerType.Mouse` проверку `e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonReleased` → `return`.
- [ ] **Step 4 (A3/A4):** Заменить `int? _dragPointerId` на `IPointer? _dragPointer`; сравнения через `ReferenceEquals`; в `CancelDrag()` сначала обнулить поле, затем `pointer?.Capture(null)`; `OnPointerExited` сбрасывает preview только при `ReferenceEquals(_dragPointer, e.Pointer)`. Добавить тест смены `Board` во время drag (повторный drag после смены работает, хода при отпускании нет; если headless не даёт проверить сам захват — зафиксировать в отчёте и добавить характеристику). Тест чужого указателя — если платформа позволяет; иначе записать в T-089-like отчёт W1 (контроллер передаст в W4).
- [ ] **Step 5 (A5 RED/GREEN):** Headless-тест: отпускание в поле `MarginRatio` внутри `Bounds`, но вне сетки → камень не ставится, `MoveNumber == "0"`. В `EmptyPointNear` до `NearestPoint` проверить границы сетки с половиной клетки (`Origin - Cell/2 … Origin + Cell*(size-1) + Cell/2`). Обновить `docs/superpowers/specs/2026-12-20-drag-stone-placement-design.md:18,37` (убрать противоречие: в зазоре — ближайшая точка, в поле — отмена).
- [ ] **Step 6 (A6 RED/GREEN + C6):** `MainViewModel.ToMoveColor` → `StoneColor?`: `null`, если не мой ход в сети, пауза, `HasOutcome`, `!CanPlayMove` (проверить `CanPlayMove`/`IsGamePaused`/`HasOutcome`). `LessonViewModel` — `IsStepTask && !IsCompleted ? _session.ToMove : null`; `ProblemViewModel` — `!IsSolved ? _session.ToMove : null`; `ReviewViewModel` — только на вопросе (использовать существующий признак вопроса; проверить `ReviewSession`). В `BoardControl.OnPointerPressed` добавить `PreviewColor is null → return` (не начинать drag). `BoardRenderer` — убедиться, что `null`/`StoneColor.Empty` не рисуются и нет падений. Тесты: значения `ToMoveColor` в паузе/итоге/решённой задаче/не-задании/вопросе; headless drag на паузе не ставит камень; `BoardPreviewRenderTests` проверяет `null` (и `StoneColor.Empty` не рисуется). Обновить XML-док `PreviewColor` (nullable).
- [ ] **Step 7:** `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj`; `dotnet test src/GoEngine.App.Headless.Tests/GoEngine.App.Headless.Tests.csproj`. Все зелёные, 0 предупреждений. Отчёт с RED/GREEN командами и выводами.

---

### Task 2 (W2): AI, ONNX, калибровка, тесты AI

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.AI/Mcts/MctsNode.cs`, `src/GoEngine.AI/Mcts/MctsTree.cs` (вызов `AddChild`)
- Modify: `src/GoEngine.AI/Selectors/RankCalibration.cs`, `LevelStrength.cs` (константа 100)
- Modify: `src/GoEngine.AI.Onnx/OnnxEvaluator.cs`
- Modify: `src/GoEngine.AI/Selectors/AiFactory.cs` (пробельный `modelsDirectory`)
- Modify: `src/GoEngine.Core/Board/BoardSize.cs` (только XML-док)
- Test: `src/GoEngine.Tests/AI/RankCalibrationTests.cs`, `LevelLadderTests.cs`, `DifficultyLevelTests.cs`, `StrengthMatrixTests.cs`, `AiStrengthTests.cs`, `MctsTimeBudgetTests.cs`, `NeuralLevelTests.cs`/`AiFactoryTests.cs` (по потребности)
- Test: `src/GoEngine.Tests/Onnx/OnnxEvaluatorTests.cs` (или новый тест рядом)
- Test: `src/GoEngine.Tests/Board/BoardSizeTests.cs` (если есть; иначе рядом)
- Delete: `src/GoEngine.Tests/AI/RandomTestSelector.cs`

**Interfaces:**
- Produces: `MctsNode.Children : IReadOnlyList<MctsNode>`; `internal void AddChild(MctsNode)`; `RankCalibration.Ladder` — read-only; `OnnxEvaluator` кэширует `_loadedPath` и не пересоздаёт сессию при том же профиле.

- [ ] **Step 1 (B5 RED/GREEN):** Тест: `MctsNode.Children` нельзя привести к `List<MctsNode>`/`ICollection<MctsNode>` и изменить извне; дерево MCTS работает. Заменить на кэшированный `ReadOnlyCollection<MctsNode>`, `internal AddChild`, обновить `MctsTree.cs:108`.
- [ ] **Step 2 (A7 RED/GREEN):** Тест на `OnnxEvaluator` (модели есть в `models/`, тест помечен `ModelFact`-атрибутом): после `LoadModelForBoardSize(9, dir)` повторный вызов не увеличивает число загрузок (внутренний счётчик/наблюдаемое свойство — минимально, без нового публичного API; либо сравнение поведения/времени — выбрать надёжный вариант) и возвращает `true`; вызов для другого размера заменяет сессию. Реализовать `_loadedPath` под `_sync`, нормализация пути, установка в `Load`/`Replace`. Не менять поведение при `Dispose`.
- [ ] **Step 3 (E/B tests):** `RankCalibration`: проверка длин массивов в `AddBoard`, `BoardSize.Size9.Value` и т.д. в `BuildTable`, убрать `ThrowIfNull(size)` (struct), `Ladder` через `.AsReadOnly()`, тест на `default(BoardSize)` → `DomainException`; тест неизменяемости `Ladder`. `LevelStrength` — константа `PercentScale = 100`. `AiFactory`/`OnnxEvaluator`: `ArgumentException.ThrowIfNullOrWhiteSpace(modelsDirectory)` в `AiFactory` до вызова (или возврат отказа) + тест. `BoardSize.cs` XML-док: `default(BoardSize)` даёт 0 и не является допустимым — исправить утверждение.
- [ ] **Step 4 (C1):** Восстановить тест межбордной монотонности итераций (`For(19) <= For(13) <= For(9)` для всех ступеней). Добавить тест, фиксирующий 30 значений таблицы (`[InlineData]` или сравнение массивов), значения сверить с `docs/tasks/T-088-rank-calibration.md`.
- [ ] **Step 5 (C2):** `StrengthMatrixTests.Матрица_Силы_Замер_Работает`: убрать тавтологию `InRange(0, Games)`; заменить на проверку детерминированного результата (`Assert.Equal(first, second)`) или иной осмысленный инвариант, который может упасть.
- [ ] **Step 6 (C3):** `AiStrengthTests`: убрать постоянные `Skip` с не-средовой причиной. Сначала проверить, проходят ли пары `Kyu10–Kyu15` и `Kyu5–Kyu10` на подставной модели/калибровке (измерить фактический результат, не ослабляя порог под зелёный); если проверка осмысленна и стабильна — включить; иначе удалить устаревшие пары и заменить проверками калиброванной силы/детерминизма. Зафиксировать решение и результат в отчёте. `WinsNotToLose` оставить осмысленным (не менять под фактический результат без анализа).
- [ ] **Step 7 (C5 + E):** `MctsTimeBudgetTests`: ожидание `search.WaitAsync(TimeSpan.FromSeconds(10))` с понятным сообщением, без бесконечного цикла. `DifficultyLevelTests`: включить все 10 уровней в тест «Все уровни» (передавать `FakeEvaluator`/`ModelsDirectory`, как для Kyu5) или переименовать/разделить тест по факту; удалить `RandomTestSelector.cs` (проверить, что `rg` не находит использований).
- [ ] **Step 8:** `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj`. Зелёное, 0 предупреждений. Отчёт RED/GREEN.

---

### Task 3 (W3): Архитектура, слои, инфраструктура, виды

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.Problems/ProblemLibrary.cs`, `Lessons/LessonLibrary.cs`, `Reviews/ReviewLibrary.cs`, `Reviews/ReviewJson.cs`
- Create: `src/GoEngine.App/Services/LocalProblems...` / `ContentFiles` (один сервис загрузки локальных наборов; имя выбрать по стилю App, русские XML-доки)
- Modify: `src/GoEngine.Tests/Problems/ProblemSgfTests.cs` (перенести/адаптировать тесты LoadFrom), `src/GoEngine.App.Tests/...` новые тесты сервиса
- Modify: `src/GoEngine.Tests/Architecture/LayerBoundaryTests.cs`, `NamespaceConventionTests.cs`
- Modify: `src/GoEngine.App/ViewModels/UpdateViewModel.cs`, `src/GoEngine.App/Services/Updates/UpdateStatus.cs`
- Modify: `src/GoEngine.App/ViewModels/NetworkLobbyViewModel.cs`, `ShellViewModel.cs`, `src/GoEngine.App/Composition/AppComposition.cs`
- Modify: `src/GoEngine.App/Views/ShellView.axaml.cs`, `MainWindow.axaml`, `MainWindow.axaml.cs`, `BoardView.axaml.cs`, `NetworkLobbyView.axaml.cs`
- Modify: `src/GoEngine.App/Rendering/StoneSoundPlayer.cs`
- Test: `src/GoEngine.App.Tests/Network/ColorDrawNetworkTests.cs`; новые/обновлённые тесты UpdateStatus/UpdateStage, NetworkLobby, ShellViewModel; `src/GoEngine.App.Tests/Views/BoardAutomationTests.cs`, `BoardViewTests.cs`, `NetworkLobbyViewTests.cs`, `ShellStartTests.cs` (только при изменении конструкторов).

**Interfaces:**
- Produces: в `Problems` нет `System.IO`; загрузка каталогов — в `App`; `UpdateStage`/`UpdateStatus` — свойства; `NetworkLobbyViewModel` использует `_options.TimeProvider` и `_random`; виды не вызывают `AppComposition.Resolve`; `LayersTests` покрывают `Problems` и UI-префиксы.

- [ ] **Step 1 (B1):** Найти все вызовы `LoadFrom` (`ProblemLibrary`, `LessonLibrary`, `ReviewLibrary` — только тесты). Вынести файловое чтение в `GoEngine.App` (сервис возвращает `Result<IReadOnlyList<...>>`, сохраняя сортировку, формат ошибок, «каталог не найден»). В `Problems` оставить разбор из строк/потоков. Перенести тесты загрузки в `GoEngine.App.Tests`; `rg` по `Problems` не находит `Directory|File|Path`. RED: до переноса новый архитектурный тест/проверка падает; после — зелёный.
- [ ] **Step 2 (B3):** `LayerBoundaryTests`: тесты `Problems_Ссылается_Только_На_Core_И_AI` и `Problems_Не_Работает_С_Файлами` (по сигнатурам и, для тел, проверка метаданных/IL при возможности без новых пакетов); `IsUiAssembly` — префиксы; `SignatureTypes` — разворачивать generic-аргументы (`IReadOnlyList<T>`, `Result<T>`, массивы) и обрабатывать `EventInfo`. `NamespaceConventionTests` — добавить `Problems`. Проверить тест на искусственной поломке (временно/в отдельном шаге) или обоснованное доказательство, что новые проверки чувствительны; подделки в финальный код не оставлять.
- [ ] **Step 3 (B4):** `UpdateStage`/`UpdateStatus` — публичные статические свойства `{ get; }`; тест `FromName`/`FromId` для обоих типов.
- [ ] **Step 4 (B6):** `NetworkLobbyViewModel`: `DateTimeOffset.UtcNow` → `_options.TimeProvider.GetUtcNow()`; `Random.Shared.Next(1, 1000)` → `_random.Next(1, 1000)`; `SelectedAvatarId` — граница `NetworkAvatars.All.Count`; убрать скрытый `Random.Shared` из `ShellViewModel` (внедрить `Random` через конструктор/DI, сохранить совместимость вызовов) и при необходимости из фабрик `AppComposition`. `ColorDrawNetworkTests.WaitUntilAsync` — без `DateTime.UtcNow` и реального дедлайна (использовать `TimeProvider`/`TaskCompletionSource`/`WaitAsync` с осмысленным лимитом). `StoneSoundPlayer.MinInterval` — `{ get; }`. Тесты: лобби с `FakeTimeProvider` даёт ожидаемое время комнаты; номер комнаты берётся из `_random`; тест ожидания не зависит от системных часов.
- [ ] **Step 5 (B7):** Убрать `AppComposition.Resolve` из конструкторов видов. `MainWindow` получает `ShellViewModel` через DI и создаёт `ShellView` явно (разметку `MainWindow.axaml` заменить `ShellView` на `ContentControl`/хост, сохранить поведение и имена для тестов); `AppComposition` регистрирует виды фабриками; `BoardView`/`NetworkLobbyView` не имеют параметлесного конструктора с `Resolve`; `ShellView` при создании `NetworkLobbyViewModel` получает зависимости явно. Обновить все тесты/вызовы. Проверить headless-тестами `ShellView`/`BoardView`, `dotnet build`, `check.ps1`.
- [ ] **Step 6 (E small):** `ReviewJson` магические строки → `const` (или `Enumeration`, если уже есть подходящий тип); сохранить разбор `W`, `pass`, `пас`, `-`. `Onnx` не трогать (W2). 
- [ ] **Step 7:** `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj`; `dotnet test src/GoEngine.App.Headless.Tests/GoEngine.App.Headless.Tests.csproj`. Зелёное, 0 предупреждений. Отчёт с RED/GREEN.

---

### Task 4 (W4): Документация, данные T-088, скрипт, непроверяемое без устройства

**Recommended Skill:** `superpowers:verification-before-completion` (для проверки согласованности)

**Files:**
- Modify: `docs/tasks/T-088-rank-calibration.md`, `docs/tasks/T-088-data/README.md`, `docs/tasks/T-088-data/run-strength-batch.ps1`
- Rename: `docs/tasks/T-088-data/13x13-adjacent.log` → `13x13-adjacent-first-run.log` (или приложить финальный лог и пояснить)
- Modify: 36 `docs/tasks/T-088-data/*.log` (убрать машинный путь), delete 3 пустых `*.err.log`
- Modify: `PROJECT.md`, `backend.md`, `AGENTS.md`, `docs/08-known-issues.md`
- Modify: `src/GoEngine.App/Views/SettingsView.axaml`, `src/GoEngine.App.Tests/Views/SettingsViewTests.cs`
- Modify: `src/GoEngine.App/Services/LevelChooser.cs` (XML-док), `src/GoEngine.AI/Mcts/NeuralEvaluation.cs` (комментарий)
- Modify: `src/GoEngine.App.Desktop/Diagnostics/StrengthMode.cs`, `CalibrationMode.cs` (если печатают абсолютный путь — на имя/относительный путь)
- Create: `docs/tasks/T-089-unverified-device-only.md`

**Interfaces:**
- Produces: согласованный отчёт T-088 (числа/даты/ссылки), чистые логи, актуальные правила и подсказки, документ непроверяемого.

- [ ] **Step 1 (D1–D3, проверка расчётом):** Пересчитать CSV скриптом PowerShell (числа попыток/абортов/винрейтов) и исправить `T-088-rank-calibration.md`: строка 51 (`6 (решено 5)`, `0.000 (0/5)`, `−51.9`), `:67` (`4 из 106`), `:154` (`0–1`), `:156-157` (добавить Kyu5: 10 попыток, решено 9). Приложить в отчёт вывод пересчёта.
- [ ] **Step 2 (D4–D5):** Проверить `13x13-adjacent-first-run.csv` против `.log`; переименовать/пояснить; поправить даты шапки (2026-12-20) и хронологию Task 8/9 по `git log`; проверить все ссылки на файлы.
- [ ] **Step 3 (D6):** Скриптом (UTF-8 без порчи кодировки) заменить прежний машинный префикс (абсолютный путь к каталогу репозитория) на пустую строку в 36 логах (оставить относительный путь `artifacts/...`); удалить 3 пустых `.err.log`; убедиться, что машинных путей в `docs/tasks/T-088-data` нет. Если диагностика печатает абсолютный путь — заменить на относительный/имя файла.
- [ ] **Step 4 (D7):** `SettingsView.axaml` подсказки: «с загруженной нейросетью ранги откалиброваны под выбранную доску; без нейросети — перебор и номинальные ранги» (сохранить упоминание 30 кю/1 кю/дан/нейросеть/перебор); обновить точные `Assert.Equal` в `SettingsViewTests` и проверить `dotnet test` App.Tests. `LevelChooser.Engine` XML-док — убрать «перебор» из возвращаемых значений. `NeuralEvaluation.cs:15` — актуальные числа или убрать устаревшие 26/34/44. `PROJECT.md`: калибровка всех трёх досок; строка `AI.Onnx` — `Avalonia, БД` (файлы моделей читает `OnnxEvaluator`); `backend.md:112` — `Avalonia.Headless` добавлен (D-147), обновить `PROJECT.md` стек/состав и `AGENTS.md` таблицу `GoEngine.App.Headless.Tests`.
- [ ] **Step 5 (D8):** `run-strength-batch.ps1`: квотирование путей при `Start-Process`, `-ExePath`/поиск Release, проверка CSV-результата после ExitCode, запрет `outName = warmup.csv`, таймаут warmup и `try/finally` остановки дочерних при отмене; синтаксис проверить `[System.Management.Automation.Language.Parser]::ParseFile`. README: точные команды с `--out` для доборов/mid.
- [ ] **Step 6 (D9):** Создать `docs/tasks/T-089-unverified-device-only.md`: перечислить всё непроверяемое без устройства (real multi-touch/touch drag, системные жесты/потеря capture на телефоне, Android `ACCESS_LOCAL_NETWORK` runtime, Android↔Android discovery, TalkBack/Narrator, Sabaki, замеры холодного старта/времени хода на устройстве, визуальная отрисовка вне headless) с пометкой «не трогали — нужна проверка на устройстве». Ссылка из `docs/08-known-issues.md`.
- [ ] **Step 7 (сверка):** Скрипт-проверка: все CSV-суммы совпадают с отчётом; машинных путей в `docs/tasks/T-088-data` нет; пустых `.err.log` нет; `dotnet build src/GoEngine.sln --nologo` (после правки XML-доков/тестов), `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj` — зелёные. Отчёт с выводами.

---

## Сведение (контроллер)

1. Дождаться 4 отчётов; проверить `git status` каждого worktree: только файлы его scope.
2. Скопировать изменённые/новые файлы из worktree в основную копию; удалить удалённые; не переносить служебные/сборочные файлы.
3. `dotnet build src/GoEngine.sln --nologo`, затем `./check.ps1` (PowerShell 7) — приложить вывод.
4. Запустить независимый аудит другим агентом (новая сессия, не участвовавшая в правках): сверить исправления, искать регрессии/пропуски, проверить T-089. При находках — отчёт пользователю; следующий цикл только после явного одобрения.

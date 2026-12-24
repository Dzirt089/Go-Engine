# Золотой аудит раунд 3 — план исправлений

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans.
> Спека: `docs/superpowers/specs/2026-12-24-gold-audit-round3-design.md`.

**Goal:** Закрыть доказанные находки аудита 2026-12-24 пулом из 4 непересекающихся потоков в изолированных копиях по TDD, свести правки, прогнать гейт и провести независимый аудит свежим агентом.

**Architecture:** W1 — Core/Problems/AI/AI.Onnx; W2 — Multiplayer/сетевая модель/`NetworkLobbyViewModel`; W3 — App UI/ViewModel/сервисы; W4 — платформа/CI/документы/архитектурные тесты. Контроллер сводит только файлы пакетов.

## Global Constraints

- `backend.md`/`AGENTS.md`: русские XML-доки, `sealed`, file-scoped namespace, 4 пробела/Allman, `IReadOnlyList<T>`, без `async void`/`.Result`/`.Wait()`, без `DateTime.Now/UtcNow`, без `new Random()` в AI, без логов в Core/AI, без новых пакетов, 0 предупреждений.
- TDD: RED (до правки, по ожидаемой причине) → минимальный код → GREEN → затронутые наборы тестов. Упавший тест не переписывать под зелёный.
- Только свои файлы; не трогать чужие пакеты/файлы; без коммитов/пушей; в отчёте — команды с хвостами вывода и список файлов.
- Сборки/тесты — только в своей изолированной копии; основную копию не трогать.

### Task 1 (W1): Core/Problems/AI/AI.Onnx
Файлы: `src/GoEngine.Core/**`, `src/GoEngine.Problems/**`, `src/GoEngine.AI/**`, `src/GoEngine.AI.Onnx/**`, `src/GoEngine.Tests/{Core,Problems,AI,Onnx,Architecture}**` (только тесты этих слоёв, без `LayerBoundaryTests`).
- [x] GX: валидация диапазона в `ProblemSgf` и `Problem`; предел глубины решателей; тесты (слишком большой/отрицательный GX → отказ, без StackOverflow).
- [x] ReviewJson: `ValueKind`-проверки, ошибки коми/полей — `Result.Fail`; тест (`moves:[1]`, `answer:[true]`, `toMove:1`, отрицательное коми).
- [x] ProblemSgf: BOM и обрезанное дерево → отказ; тесты.
- [x] Komi/BoardSize: конечность коми, отказ `default(BoardSize)` в `Board`/`GameState.NewGame`/`Komi.For`; тесты.
- [x] MCTS: `default(MctsConfig)` → `DomainException`; `SelectMove(Board,...history)` учитывает суперко; тесты.
- [x] OnnxEvaluator: перехват `TypeInitializationException`/`BadImageFormatException`/`FileLoadException` → `Result.Fail`; `Policy` read-only; `KataGoFeatures` док 19; тесты.
- [x] Проверить по `DECISIONS.md`/тестам пас в MCTS и `GameState.Finish`: при намеренности — исправить только противоречащую документацию, не менять поведение.
- [x] `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo`.

### Task 2 (W2): Multiplayer и сетевая модель
Файлы: `src/GoEngine.Multiplayer/**`, `src/GoEngine.App/ViewModels/MainViewModel.Network.cs`, `NetworkLobbyViewModel.cs`, `src/GoEngine.Tests/Multiplayer/**`, `src/GoEngine.App.Tests/Network/**` (свои тесты).
- [x] Critical: гость не может ходить/сдаваться цветом хозяина (проверка очереди/цвета в `HandleGuestMoveAsync` и по возможности в `LanGameHost`); RED→GREEN с тестом.
- [x] Побочное подключение/таймаут рукопожатия при активной партии не поднимает терминальный `Failed`; тест.
- [x] Нигири: сетевой выбор гостя не подменяет локальный выбор хоста; тест.
- [x] `LanGameClient`: гонка `JoinAsync`/`LeaveAsync`; тест.
- [x] Освобождение соединения при `Bye`/ошибке/обрыве (хост и клиент); тест.
- [x] `RoomWatcher`: живые комнаты не вытесняются fake-`gameId`, ограничение `_rateWindows`; тест.
- [x] `NetworkLobbyViewModel`: освобождение клиента при отмене/исключении; тест.
- [x] `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo`.

### Task 3 (W3): App UI/ViewModel/сервисы
Файлы: `src/GoEngine.App/Views/{MainWindow,BoardView,AboutView,UpdateBanner,NetworkLobbyView}*`, `src/GoEngine.App/ViewModels/{MainViewModel,UpdateViewModel,LessonViewModel}*` (кроме `MainViewModel.Network.cs`, `NetworkLobbyViewModel.cs`), `src/GoEngine.App/Services/**`, `Controls/BoardControl.cs`, `Views/ViewTasks.cs`, свои тесты `src/GoEngine.App.Tests/**`, `src/GoEngine.App.Headless.Tests/**`.
- [x] Синхронный поиск AI в UI: «Новая партия»/настройки идут асинхронно; проверка.
- [x] Гонка фонового поиска AI с `GameState`: снимок позиции на UI-потоке; тест.
- [x] Звук/анимация только по новому ходу; тест.
- [x] Хранилища: логирование/уведомление при отказе чтения, лимит размера файлов, `GOENGINE_DATA` для настроек/логов; тесты.
- [x] Обновления: таймаут на всё чтение (заголовки+тело), различение отмены/таймаута, `silent` в `UpdateViewModel`, `CopyForCrash` через полночь; тесты.
- [x] Битый файл модели не считается доступной моделью (откат уровня, без падения хода AI); тест.
- [x] Мелкое: `ViewTasks.RunAsync` в видах, XML-дубли, типизированные свойства вместо сравнения строк состояния; тесты.
- [x] `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo`; `dotnet test src/GoEngine.App.Headless.Tests/GoEngine.App.Headless.Tests.csproj --no-build --nologo`.

### Task 4 (W4): Платформа/CI/документы/архитектурные тесты
Файлы: `.github/**`, `src/GoEngine.App.Android/AndroidManifest.xml`, `src/GoEngine.App/Composition/AppComposition.cs`, `docs/**` (кроме `docs/superpowers/plans|specs` этого раунда), `PRIVACY.md`, `PROJECT.md`, `src/GoEngine.Tests/Architecture/LayerBoundaryTests.cs`, `src/GoEngine.Tests/Problems/ProblemSessionTests.cs`, `src/GoEngine.Tests/Multiplayer/LanSessionLoopbackTests.cs`, `src/GoEngine.App.Tests/ViewModels/MainViewModelAsyncTests.cs`, `src/GoEngine.App.Tests/Network/AppCompositionTests.cs`, свои новые тесты.
- [x] release.yml: монотонный `versionCode`; latest.yml/build.yml: `concurrency`, `ref: github.sha`, пин Inno Setup; проверки синтаксиса YAML/скриптов.
- [x] AndroidManifest: `allowBackup="false"`; проверить, что нет противоречия документации.
- [x] `LayerBoundaryTests`: белый список ссылок Core/AI, логи для Problems/Multiplayer, время/Random для всех сборок, P/Invoke; убрать `Random.Shared` из `AppComposition`; RED→GREEN.
- [x] Ослабленные/флейковые тесты: `ProblemSessionTests:86`, `MainViewModelAsyncTests:105`, `AppCompositionTests:34`; по возможности `LanSessionLoopbackTests` без реальных задержек.
- [x] Документы: `PRIVACY.md`, `docs/06`, `PROJECT.md`, `docs/03`, `T-089`, `docs/00`, `docs/01`.
- [x] Проверки: `python .github/scripts/test_make_update_manifest.py` (если затронут), `dotnet build src/GoEngine.sln --nologo`, `dotnet test` затронутых проектов, `git diff --check` (если есть git в копии — нет; проверка пробелов вручную).

### Сведение (контроллер)
- [x] Сверить дельты 4 копий, перенести только файлы пакетов без пересечений.
- [x] В основной копии: `dotnet build src/GoEngine.sln --nologo`; три набора тестов; `pwsh -File check.ps1 -SkipStress`; `git diff --check`; поиск машинных путей.
- [x] Независимый аудит свежим агентом (не участником правок): проход 1 — `НЕ ПРИНЯТО` (6 находок: граница `versionCode`, таймаут загрузки APK, синхронная загрузка модели в UI, отписка лобби, машинный путь в спеке, `.Result` в тестах); исправлено потоками W5/W6, гейт `check.ps1 -SkipStress` зелёный (`artifacts/audit-round3-check4.log`). Проход 2 — `НЕ ПРИНЯТО` (2 Medium: `GetAwaiter().GetResult()` в тестах; отказ модели для необязательной сети не запоминался); исправлено с TDD и тестом `Отказ_Модели_Для_Уровня_С_Необязательной_Сетью_Запоминается`, финальный гейт зелёный (`artifacts/audit-round3-check5.log`: сборка 0/0, 1523 + 1611 + 69 тестов, все режимы). Проход 3 — `ПРИНЯТО`, блокирующих находок нет.

## Критерии готовности
- [x] Critical/High закрыты с RED→GREEN; Medium/Low закрыты или отнесены к внешним ограничениям.
- [x] Сборка 0/0, три набора тестов, `check.ps1 -SkipStress` зелёные.
- [x] Независимый аудит свежим агентом: `ПРИНЯТО`.

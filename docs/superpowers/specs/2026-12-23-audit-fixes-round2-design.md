# Исправление доказанных находок аудита `a7d80af` — дизайн (цикл 2)

**Дата:** 2026-12-23
**Основание:** отчёт независимого аудита ревизии `a7d80af` (поверх `02e7274` / `v0.2.146`), одобрение пользователя: «Приступай к исправлению всех доказанных проблем», по A18 — менять код на `4 * Area`.

## Цель

Устранить все дефекты и отклонения, доказанные в аудите (A1–A18, B1–B12), подтверждая каждое исправление тестом по TDD. Не трогать то, что нельзя доказать без устройства; зафиксировать это в `docs/tasks/T-089-unverified-device-only.md`.

## Что входит в работу

### A. Функциональные, безопасность и домен

- **A1.** `UpdateDownloader`/`UpdateManifest`: проверка `name` (только имя файла, не rooted, без `..`, целевой путь внутри каталога загрузки) и `url` (`Uri.TryCreate`, только HTTPS и ожидаемый хост); необработанные `UriFormatException` → `Result.Fail`.
- **A2.** `ProblemSession.Replay()` не обнуляет `_outsideMove` и не откатывает `Board` после `AcceptByGoal` при чтении `Hint`/`AcceptedMoves`; `Back()` работает.
- **A3.** `ProblemGoalCheck.IsAchieved` для `Dead` проверяет `ForcedCapture(..., problem.TargetColor)` (защищающийся ходит первым), как требует XML-док, `ProblemChecker` и оракул.
- **A4.** `ProblemSgf.Solution` проверяет `IsSuccess` вложенного разбора, не использует `.Value!` без проверки.
- **A5.** `ProblemSgf.Write`: цвет паса по `Move.Color`; экранирование `\` и `]` в `GN/GC/SO`.
- **A6.** `LocalContentLoader`: `IOException`/`UnauthorizedAccessException` → `Result.Fail`/`issues`; пустой/пробельный файл → issue, не `ArgumentException`; тесты на отказ чтения и пустой файл. XML-доки `ProblemLibrary`/`LessonLibrary`/`ReviewLibrary` не обещают автоматическую загрузку из каталога, пока сервис не подключён в приложение.
- **A7.** `BoardControl`: если `PreviewColor` стал `null` во время drag — `CancelDrag()`; отпускание не поднимает `MoveRequested`.
- **A8.** `MainViewModel.SelectedLevelIndex` setter не перезапускает партию, если выбран `EffectiveLevel()` (откат сохранённого уровня).
- **A9.** `ShellViewModel.Create` принимает `modelSizes` и передаёт его в `MainViewModel`.
- **A10.** `MainViewModel.HasModelFor` учитывает `App.ModelsDirectory` (единый предикат с `EffectiveLevel`).
- **A11.** `AboutView` получает `UpdateViewModel` явно, без `App.Updates`/сервис-локатора.
- **A12.** `OnnxEvaluator`: сериализация загрузки (`_loadGate`), `SessionLoads` увеличивается только после успешной подмены, XML-док у `_sync`, формулировка про профиль 13/19 и имя теста; `OnnxEvaluatorConcurrencyTests` — осмысленная проверка вместо `failures >= 0`.
- **A13.** `LayerBoundaryTests`: `IsAllowedResourceRead` разрешает только `StreamReader(Stream)`, `ReadToEnd`, `Dispose` (не `StreamReader(string)`); сигнатуры всех типов/членов (не только exported/public); IL разворачивает generic-аргументы и учитывает generic-контекст в кэше; красные тесты-образцы.
- **A14.** Android-манифест: убрать пустой `<uses-sdk />`, чтобы targetSdk был 34 из `TargetFramework`; пересобрать/проверить merged-манифест, если Android-сборка доступна.
- **A15.** `LanGameHost`: `JoinResult` отправляется `await` вне lock, затем соединение закрывается; ветки `RoomBusy`/`GameNotFound` доходят до гостя.
- **A16.** `LanGameClient.JoinAsync`: `ObjectDisposedException` в фильтре catch → `Result.Fail`.
- **A17.** `FileLogWriter`: сравнение полной даты (`DateOnly`), а не `Day`.
- **A18.** `BoardSize.DefaultMoveLimit => 4 * Area` (2 × size × size на игрока), обновить комментарий и тесты.

### B. Документация, данные, тесты

- **B1.** Убрать машинные пути из `docs/superpowers/plans/2026-12-23-audit-fixes.md` и `docs/superpowers/specs/2026-12-23-audit-fixes-design.md`.
- **B2.** `docs/tasks/T-088-rank-calibration.md:159` — «в среднем 7» (70/10).
- **B3.** Логи `docs/tasks/T-088-data/*.log` перекодировать из CP1251 в UTF-8 без BOM.
- **B4.** `docs/tasks/T-088-data/README.md` и отчёт: не обещать отсутствующие логи `9x9-adjacent*.log` (либо пояснить, что они не сохранены).
- **B5.** `check.ps1` fallback: добавить `GoEngine.App.Headless.Tests.dll`, если `TestRunner` его исполняет; иначе зафиксировать ограничение.
- **B6.** Тавтология `Assert.True(failures >= 0)` в `OnnxEvaluatorConcurrencyTests` → осмысленная проверка (входит в A12).
- **B7.** `ColorDrawNetworkTests.WaitUntilAsync`: отмена `PollAsync` по таймауту, без вечного фонового цикла.
- **B8.** `MainWindowHeadlessTests`: изоляция от профиля пользователя/статического контейнера, `Assert.Same` модели оболочки.
- **B9.** `ViewConstructionTests`: конструктор с необязательными параметрами не должен проходить проверку «нет конструктора без зависимостей».
- **B10.** `UpdateManifest.ReadDate`: XML-док соответствует поведению (`UnixEpoch`).
- **B11.** `docs/tasks/T-089-unverified-device-only.md`: дополнить пунктами, которые нельзя проверить без устройства/сборки (0.2.106, Android 19×19/планшеты, R-001, Wi-Fi-хост на телефоне и др. из `08-known-issues.md`), обновить дату `08-known-issues.md` при необходимости.
- **B12.** `MctsNode.Children`: итерация по индексу в горячих циклах `MctsTree`/`MctsMoveSelector` (без изменения публичного API).
- Доп.: формулировки «оба набора тестов/проекта» → «три» в `backend.md`, `PROJECT.md`, `docs/05-development.md`, `docs/00-setup.md` (проверить фактические вхождения).

## Вне рамок (не трогать без устройства)

Всё из `docs/tasks/T-089-unverified-device-only.md`: реальный touch/multi-touch, системные жесты/потеря capture на телефоне, runtime-разрешение Android `ACCESS_LOCAL_NETWORK`, Android↔Android discovery, TalkBack/Narrator, Sabaki/SGF-обмен, замеры холодного старта/времени хода/памяти на устройстве, визуальная отрисовка вне headless. Эти пункты только фиксируются в T-089 и не меняются в коде.

## Ограничения

- `backend.md`/`AGENTS.md`: русские XML-доки публичных членов, `sealed`, file-scoped namespace, Allman/4 пробела, `IReadOnlyList<T>` наружу, без `async void`/`.Result`/`.Wait()`, без логов в `Core`/`AI`, без новых пакетов, `TreatWarningsAsErrors`.
- TDD: сначала падающий тест (RED с выводом), затем минимальный код, зелёный (GREEN), затем прогон затронутых наборов. Тест не переписывать под зелёный; при изменении контракта (A3/A18) тесты обновляются под исправленный контракт с обоснованием.
- Работа — в изолированных `git worktree` (пул агентов), без коммитов и push; контроллер сводит файлы в основную копию и запускает общий гейт.
- Итоговая проверка: `dotnet build src/GoEngine.sln --nologo` (0 предупреждений), три тестовых проекта, затем `check.ps1` (без stress, если stress слишком долгий — зафиксировать).
- После сведения — независимый аудит другим агентом, не участвовавшим в исправлениях; при находках — отчёт пользователю и следующий цикл только после его одобрения.

## Критерии приёмки

1. Все A1–A18 и B1–B12 исправлены; каждый пункт подтверждён тестом (RED→GREEN) или проверкой данных/документов с выводом команды.
2. Сборка без предупреждений; все три набора тестов зелёные; `check.ps1` зелёный (или явно указано, почему режим не запускался).
3. Машинных путей в изменённых документах нет; логи T-088 в UTF-8; числа отчёта согласованы с CSV.
4. T-089 дополнен непроверяемыми без устройства пунктами; код этих пунктов не менялся.
5. Независимый аудит не находит неисправленных доказанных пунктов/регрессий.

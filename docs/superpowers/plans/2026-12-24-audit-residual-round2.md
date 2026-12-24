# Повторный цикл исправлений — план

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Закрыть F6 (High), F8 (Medium) и Low-замечания независимого аудита пулом W25–W29 по TDD в изолированных копиях, свести правки, прогнать гейт и провести независимый аудит свежим агентом.

**Architecture:** Пять непересекающихся пакетов: W25 — `UpdateChecker`/его тесты; W26 — тест `LanGameClient` + Android/AboutView остатки; W27 — остатки SGF и `ServiceLocatorBoundaryTests` + OOM в `MainViewModel`; W28 — остатки хранилищ и точность документации о сертификате; W29 — остатки манифеста, `--stress` и формулировка мастер-плана. Контроллер сводит дельты, гоняет общий гейт и запускает свежего аудитора.

**Tech Stack:** .NET 8 (C# 12), Avalonia 11.3.23, xUnit 2.9.3, Python 3 unittest, GitHub Actions YAML, Android (код без локальной сборки).

**Spec:** `docs/superpowers/specs/2026-12-24-audit-residual-round2-design.md`

## Global Constraints

- `backend.md`/`AGENTS.md` обязательны: русские XML-доки, `sealed`, file-scoped namespace, 4 пробела/Allman, `IReadOnlyList<T>`, без `async void`/`.Result`/`.Wait()`, без `DateTime.Now/UtcNow`, без логов в Core/AI, без сервис-локатора в моделях/видах, без новых пакетов, 0 предупреждений.
- TDD: падающий тест (RED по ожидаемой причине) → минимальный код → GREEN. Для тестов, исправляющих уже исправленный код (F8), RED доказывается временной мутацией с восстановлением. В отчёте — точные команды и хвосты вывода.
- Только свои файлы; не выходить за пакет, не трогать `models`, `artifacts`, `.git`, чужие файлы; без коммитов; в песочнице нет `.git`.
- В коде/тестах/документах нет машинных путей/имён пользователя; `check.ps1` запускает только контроллер в основной копии.

---

### Task 25 (W25): F6 — `UpdateChecker` `ResponseHeadersRead`

**Files:** `src/GoEngine.App/Services/Updates/UpdateChecker.cs`, `src/GoEngine.App.Tests/Services/Updates/UpdateCheckerTests.cs` (и связанные тесты обновлений только при необходимости).

- [x] RED: тест с управляемым `HttpMessageHandler`/`HttpContent`, который падает/считает чтение тела, при `Content-Length > 64 КБ` (и при недопустимом конечном URI/редиректе, если возможно) — до правки тело читается/буферизуется и тест падает.
- [x] GREEN: `GetAsync(ManifestUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)`; проверки статуса/URI/`ContentLength` до чтения тела; `ReadBodyLimitedAsync` сохраняет лимит; существующие тесты не ослаблять.
- [x] Проверки: `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo`.
- [x] Отчёт: RED/GREEN команды/хвосты, изменённые файлы.

---

### Task 26 (W26): F8-тест и F9-остатки (Android/About)

**Files:** `src/GoEngine.Tests/Multiplayer/LanGameClientTerminalErrorTests.cs` (при необходимости `LanGameClient.cs` только при доказанном дефекте), `src/GoEngine.App/Views/AboutView.axaml.cs`, `src/GoEngine.App.Tests/Views/AboutViewTests.cs`, `src/GoEngine.App/Services/LogSharing.cs` (при необходимости), `src/GoEngine.App.Android/MainActivity.cs`, `AndroidManifest.xml`, `Resources/xml/file_paths.xml`, `Updates/AndroidUpdateInstaller.cs` (authority FileProvider). Не трогать `App.axaml.cs`, `AppComposition.cs`, `Shell*`, `BoardView*`, `MainViewModel.cs`, `SettingsStore/ThemeStore/ProgressStore`, `CheckModes.cs`.

- [x] RED F8: переписать тест детерминированно (без `Thread.Sleep`/`Task.Delay`/гонки 10 мс vs 50 мс), покрыть `Error` и `Bye`; доказать RED временной мутацией (вернуть старое снятие/порядок) и восстановить; GREEN на исправленном коде.
- [x] F9: добавить `ClipData` (`ClipData.NewUri`) к `Intent.ActionSend`; перейти на динамическую authority `${applicationId}.fileprovider` в манифесте и коде (включая установщик обновлений); при отсутствии `TopLevel`/`Launcher` в `AboutView` логировать; сделать открытие Issues тестируемым и покрыть тестом; в тесте скрытой кнопки сбрасывать `LogSharing`; GREEN.
- [x] Проверки: `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo`; попытка Android-сборки с фиксацией ограничения окружения.
- [x] Отчёт: RED/GREEN команды/хвосты, изменённые файлы, ограничения Android.

---

### Task 27 (W27): остатки SGF, ServiceLocatorBoundaryTests, OOM в MainViewModel

**Files:** `src/GoEngine.Core/Sgf/**` (при необходимости), `src/GoEngine.Tests/Core/Sgf/SgfTests.cs`, `SgfTreeTests.cs`, `src/GoEngine.App/ViewModels/MainViewModel.cs`, `src/GoEngine.App.Tests/ViewModels/MainViewModelTests.cs`, `MainViewModelAsyncTests.cs`, `src/GoEngine.App.Tests/Views/ServiceLocatorBoundaryTests.cs`.

- [x] SGF: обновить комментарий `SgfTreeTests.cs:71`; усилить `SgfTests.cs:227-234` проверкой `restored.Result == "W+2.5"`; в `MainViewModel.ToSgfTree` дописывать `RE` при сдаче после загрузки дерева без `RE`; тест RED→GREEN.
- [x] F4: IL-парсеру `ServiceLocatorBoundaryTests` запретить молчаливый `yield break` при неизвестном опкоде/операнде (явный провал/исключение); проверить/обосновать/сузить исключение `XamlClosure_*`; тесты видов/проб зелёные, RED→GREEN для нового поведения.
- [x] F5 OOM: fire-and-forget `PlayAiTurnAsync` не должен оставлять необработанную задачу при `OutOfMemoryException` — наблюдать/обработать с логом/`CrashReporter` без немого проглатывания; проверить существующие сценарии, добавить проверку, если возможно.
- [x] Проверки: `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo`.
- [x] Отчёт: RED/GREEN команды/хвосты, изменённые файлы.

---

### Task 28 (W28): F7-остатки хранилищ и F12 — сертификат в docs/08

**Files:** `src/GoEngine.App/Services/SettingsStore.cs`, `ThemeStore.cs`, `ProgressStore.cs`, новый общий помощник (например `CorruptFileBackup.cs`), `src/GoEngine.App/Services/Logging/AppLogMessages.cs` (если нужно), `src/GoEngine.App/ViewModels/ShellViewModel.cs`, `src/GoEngine.App.Tests/Services/SettingsTests.cs`, `ThemeStoreTests.cs`, `ProgressStoreTests.cs`, `src/GoEngine.App.Tests/ViewModels/ShellViewModelTests.cs`; `docs/08-known-issues.md` (абзац о сертификате), `src/GoEngine.Multiplayer/EphemeralTlsCertificate.cs` (XML-комментарий). Не трогать `AboutView*`, `BoardView*`, `MainViewModel.cs`, `CheckModes.cs`, `.github/**`.

- [x] F7: вынести общую логику `.corrupt`/логирования из трёх хранилищ в один внутренний помощник; исправить дублирующийся `<summary>`; атомарно писать `.corrupt` (контракт имени `*.corrupt` сохранить); в логах не допускать машинных путей (санитизировать/не логировать путь); `DataRecoveryNotice.Items` без аллокации на каждый вызов; `ShellViewModel.RecoveryText` — один снимок; тесты на `BackupSaved=false` и отказ записи копии; существующие тесты не ослаблять. RED→GREEN.
- [x] F12: `docs/08-known-issues.md` и комментарий `EphemeralTlsCertificate.cs` — точно про один сертификат на комнату (общий для её соединений), удаление при освобождении, без «на одно соединение»/«не переиспользуется»; сверить с `LanGameHost.cs`/`LanTlsConnection.cs`.
- [x] Проверки: `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo` (если затронут Multiplayer-комментарий — сборка обязательна).
- [x] Отчёт: RED/GREEN команды/хвосты, изменённые файлы.

---

### Task 29 (W29): остатки манифеста, `--stress` и мастер-план

**Files:** `.github/scripts/make-update-manifest.py`, `.github/scripts/test_make_update_manifest.py`, `.github/workflows/release.yml`, `src/GoEngine.App.Desktop/Diagnostics/CheckModes.cs`, `docs/superpowers/plans/2026-12-23-gold-standard-audit.md`.

- [x] F1/F2: точное сопоставление имён (базовое или с суффиксом `-<tag>`, без широкого `endswith`); Android — только `-Signed.apk` (убрать fallback `.apk`), неподписанный выпуск отвергается; тесты проверяют `sha256`, отказ только с неподписанным APK, отсутствие ложных совпадений, выбор имён; `release.yml` — шаг публикации использует `needs.version.outputs.tag` явно (env шага). RED→GREEN.
- [x] F11: `StressDigest` учитывает отказ `game.Play` (не игнорирует), результат `--stress` зависит от этого; сохранить осмысленную проверку детерминизма; `--stress` exit 0, вывод приложить; RED→GREEN через мутацию/тест.
- [x] F12: исправить формулировку/отметку мастер-плана `gold-standard-audit.md:93`, критерий независимого аудита (`:100`) оставить `[ ]` до нового аудита.
- [x] Проверки: `python .github/scripts/test_make_update_manifest.py`; `dotnet build src/GoEngine.sln --nologo`; `dotnet run --project src/GoEngine.App.Desktop/GoEngine.App.Desktop.csproj --no-build -- --stress`.
- [x] Отчёт: RED/GREEN команды/хвосты, вывод `--stress`, изменённые файлы.

---

### Task 30 (W30): стабильность `RoomWatcherTests` (флейк полного прогона)

**Files:** `src/GoEngine.Tests/Multiplayer/RoomWatcherTests.cs`, новый файл определения коллекции в `src/GoEngine.Tests/Multiplayer/`; `src/GoEngine.Multiplayer/RoomWatcher.cs` — только при доказанном дефекте продакшена.

- [x] Воспроизвести/зафиксировать флейк: в полном/параллельном прогоне `RoomWatcherTests` дают таймауты (`Наблюдатель_Показывает_Объявленную_Комнату` 3 с, `Подмена_Той_Же_Комнаты_С_Другого_Порта_Не_Перезаписывает_Запись` 10 с) под нагрузкой.
- [x] Сделать тесты устойчивыми без ослабления проверок: изолировать класс непараллельной коллекцией (`CollectionDefinition(..., DisableParallelization = true)` по образцу `TlsLoopbackCollection`), убрать зависимость от тесных реальных таймаутов и `Task.Delay` для негативных проверок (событийные ожидания/сентинелы/FakeTimeProvider), сохранить все утверждения G2#2, G2#4, G3#5.
- [x] Проверки в песочнице: `dotnet build src/GoEngine.sln --nologo`; многократный прогон `RoomWatcherTests`; полный `GoEngine.Tests`; параллельный `dotnet test src/GoEngine.sln --no-build --nologo` (все три проекта одновременно). 0 предупреждений.
- [x] Отчёт: команды/хвосты, результаты повторов, изменённые файлы.

---

### Task 31 (W31): гонка закрытия сетевого лобби (`ShellStartTests`)

**Files:** `src/GoEngine.App/Views/ShellView.axaml.cs`, `src/GoEngine.App.Tests/ViewModels/ShellStartTests.cs` (только тесты).

- [x] RED: `Назад_Закрывает_Сетевое_Лобби` падает 4/5 запусков: `HandleBack()` при открытом лобби запускает `_ = ViewTasks.RunAsync(_networkArea.CancelAsync, ...)` и сразу возвращает `true`, а `HideNetwork()` вызывается только позже из `OnNetworkClosed` после асинхронного `DisposeSessionsAsync`/`StopWatcherAsync`.
- [x] GREEN: закрытие лобби по «Назад» (и кнопке «Назад» в лобби `OnNetworkBackClick`) должно синхронно скрывать оверлей, а асинхронная очистка сети продолжается в фоне; возврат к прежнему разделу по `OnNetworkClosed` сохраняется, повторное открытие/переключение раздела не ломается. Сделать ожидание/поведение детерминированным; существующие тесты не ослаблять.
- [x] Проверки в песочнице: `dotnet build src/GoEngine.sln --nologo`; целевой тест 20 запусков подряд; полный `GoEngine.App.Tests`; `GoEngine.App.Headless.Tests`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo --filter "FullyQualifiedName~RoomWatcherTests"` (если решения пересекаются). 0 предупреждений.
- [x] Отчёт: команды/хвосты RED/GREEN, результаты повторов, изменённые файлы.

---

### Сведение (контроллер)

- [x] Создать 5 изолированных копий (`residual2-w25`…`w29`) из текущей рабочей копии (без `.git`, `artifacts`, `bin`, `obj`, корневой `models` — junction; при копировании не исключать `src/**/Models`).
- [x] Собрать отчёты W25–W29, сверить дельты с основной копией, перенести только файлы пакетов, проверить отсутствие пересечений.
- [x] В основной копии: `dotnet build src/GoEngine.sln --nologo --no-incremental`; три набора тестов; harness; `check.ps1 -SkipStress`; `--stress`; manifest unittest; `git diff --check`; поиск машинных путей.
- [x] Запустить независимый аудит свежим агентом (не участвовавшим в правках): проверить F6, F8, все Low-пункты, отсутствие регрессий/ослабленных тестов. При `НЕ ПРИНЯТО` — отчёт пользователю и следующий цикл только после явного одобрения.
- [x] Обновить чекбоксы этого плана по факту.

## Критерии готовности

- [x] F6 и F8 закрыты с RED→GREEN; Low-замечания закрыты.
- [x] Сборка 0/0, три набора тестов, harness, `check.ps1 -SkipStress`, `--stress`, manifest unittest зелёные; `git diff --check` чист; машинных путей нет.
- [x] Независимый аудит свежим агентом: `ПРИНЯТО`.

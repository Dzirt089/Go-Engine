# Остаточные находки аудита — план исправлений

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Закрыть 12 остаточных находок независимого аудита пулом агентов W19–W24 по TDD в изолированных копиях рабочей копии, свести правки, прогнать общий гейт и провести независимый аудит другим агентом.

**Architecture:** Шесть непересекающихся пакетов файлов: W19 — CI/манифест обновлений; W20 — SGF-результат и отмена поиска AI; W21 — архитектурный тест и доступность доски; W22 — хранилища и уведомление о порче; W23 — терминальная ошибка сети и канал обратной связи (App+Android); W24 — стресс/загрузка и документация. Каждый агент работает в своей полной копии дерева (`residual-wNN`) с junction `models`; контроллер сверяет дельты и переносит только файлы пакета.

**Tech Stack:** .NET 8 (C# 12), Avalonia 11.3.23, SkiaSharp, xUnit 2.9.3, ONNX Runtime, Python 3 (unittest для скрипта манифеста), GitHub Actions YAML.

**Spec:** `docs/superpowers/specs/2026-12-23-audit-residual-fixes-design.md`

## Global Constraints

- `backend.md`/`AGENTS.md` обязательны: русские XML-доки, `sealed`, file-scoped namespace, 4 пробела/Allman, `IReadOnlyList<T>`, без `async void`/`.Result`/`.Wait()`, без `DateTime.Now/UtcNow`, без логов в Core/AI, без сервис-локатора в моделях/видах, без новых пакетов, 0 предупреждений.
- TDD: тест → RED (падение по ожидаемой причине) → минимальный код → GREEN. Упавший тест не переписывать под зелёный. В отчёте — команды RED/GREEN и хвосты вывода.
- Не выходить за список своих файлов; если нужен файл другого пакета — описать требование в отчёте, не править.
- Коммиты не создавать; в песочнице нет `.git`. Не трогать `models`, `artifacts`, чужие файлы.
- В коде/тестах/документах нет машинных путей и имён пользователя.
- Сборка/тесты в песочнице последовательно (внутри одного агента), не запускать `check.ps1` (только контроллер в основной копии).

---

### Task 19 (W19): CI release + make-update-manifest.py (F1, F2)

**Files:** `.github/workflows/release.yml`, `.github/scripts/make-update-manifest.py`, новый `.github/scripts/test_make_update_manifest.py`; `.github/workflows/latest.yml` — только если это требуется для контракта манифеста (обосновать в отчёте). Документы не править (передать заметки W24).

- [ ] RED: написать `test_make_update_manifest.py` (unittest, временный `dist` + запуск скрипта через `sys.executable`/импорт): пустые `VERSION`/`TAG`/`REPO` должны падать; версионные имена `-v0.2.138` должны находиться для всех 5 платформ; отсутствие платформы — ошибка; `latest`-имена без суффикса продолжают работать. Прогнать до правки — зафиксировать падения.
- [ ] В `release.yml` добавить `version` в `needs` job `publish` (`[build, version]`), проверить остальные ссылки на `needs.version.outputs.*`.
- [ ] В `make-update-manifest.py`: проверка непустых `VERSION`/`TAG`/`REPO` (strip, понятная ошибка), поиск файлов с необязательным суффиксом `-<tag>` перед расширением (и без суффикса), ошибка при отсутствии любой платформы из `PLATFORMS`; сохранить приоритет `-Signed.apk`.
- [ ] GREEN: `python .github/scripts/test_make_update_manifest.py`; ручной прогон скрипта на временном `dist` с версионными именами и вывод `update.json`; `python -m py_compile`.
- [ ] Отчёт: RED/GREEN вывод, изменённые файлы; заметка для docs/06 (если нужно) — в отчёт.

---

### Task 20 (W20): SGF-сдача/результат + отмена AI (F3, F5)

**Files:** `src/GoEngine.Core/Sgf/**`, `src/GoEngine.Tests/Core/Sgf/**`, `src/GoEngine.App/ViewModels/MainViewModel.cs`, `src/GoEngine.App.Tests/ViewModels/MainViewModelAsyncTests.cs`, `src/GoEngine.App.Tests/ViewModels/MainViewModelTests.cs`, `src/GoEngine.App/Services/SgfStore.cs` и `src/GoEngine.App.Tests/Services/SgfStoreTests.cs` (только если нужно для контракта).

- [ ] RED F3: тесты round-trip линейного SGF для сдачи (RE `B+R`/`W+R`, `SgfGame` хранит результат, `ToGameState` даёт `FinishedByResign` и тот же `GameResult`, `MainViewModel.ToSgfGame()` передаёт результат). Прогнать — зафиксировать падение.
- [ ] GREEN F3: реализовать запись/чтение `RE` в линейном SGF и хранение результата в `SgfGame`; не ломать дерево `SgfTree` (оно уже хранит `RE`); обновить XML-доки (убрать «не хранит»); существующие тесты не ослаблять.
- [ ] RED F5: тест(ы) на поздний отказ отменённого поиска AI после начала новой партии: `HandleAiFailure` не вызывается, пас не играется, `IsThinking` новой задачи не сбрасывается; активная ошибка по-прежнему обрабатывается.
- [ ] GREEN F5: проверять отмену/устаревание (`cancellation.IsCancellationRequested`, номер хода, актуальность `_aiCancellation`) в `catch` и `finally` `PlayAiTurnAsync`, не меняя поведение успешного актуального поиска.
- [ ] Проверки в песочнице: `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo` (можно фильтром во время цикла, полный прогон — в конце).
- [ ] Отчёт: RED/GREEN команды и хвосты, изменённые файлы.

---

### Task 21 (W21): ServiceLocatorBoundaryTests + BoardView LiveSetting (F4, F10)

**Files:** `src/GoEngine.App.Tests/Views/ServiceLocatorBoundaryTests.cs`, `src/GoEngine.App/Views/BoardView.axaml`, `src/GoEngine.App/Views/BoardView.axaml.cs` (только если нужно), `src/GoEngine.App.Tests/Views/BoardViewTests.cs` или новый тест вида в `src/GoEngine.App.Tests/Views/**` (не `LoadingViewTests.cs`).

- [ ] RED F4: расширить `LocatorProbe` async-методом и лямбдой с `AppComposition.Resolve`/`IServiceProvider.GetService` и тестом, что нарушения находятся. До правки тест должен упасть (текущий фильтр пропускает compiler-generated).
- [ ] GREEN F4: сканировать compiler-generated типы/члены (state machine `MoveNext`, display-классы, лямбда-методы) в проверяемых namespace; убрать/скорректировать фильтр; проверить, что реальные виды/модели не дают ложных срабатываний и существующая проба проходит.
- [ ] RED F10: тест проверяет `AutomationProperties.GetLiveSetting(Hint)` и `MobileHint` == `Polite` (до правки падает) и что подсказки доступны.
- [ ] GREEN F10: выставить `AutomationProperties.LiveSetting="Polite"` в `BoardView.axaml` для `Hint` и `MobileHint` по образцу других экранов.
- [ ] Проверки: `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo`.
- [ ] Отчёт: RED/GREEN команды, изменённые файлы.

---

### Task 22 (W22): повреждённые хранилища и уведомление (F7)

**Files:** `src/GoEngine.App/Services/SettingsStore.cs`, `ThemeStore.cs`, `ProgressStore.cs`, `AppSettings.cs` (если нужно), `src/GoEngine.App/Services/Logging/AppLogMessages.cs`, `src/GoEngine.App/ViewModels/ShellViewModel.cs`, `src/GoEngine.App/Views/ShellView.axaml`, `ShellView.axaml.cs`, `src/GoEngine.App/Composition/AppComposition.cs` и `src/GoEngine.App/App.axaml.cs` (только при необходимости), тесты `src/GoEngine.App.Tests/Services/SettingsTests.cs`, `ThemeStoreTests.cs`, `ProgressStoreTests.cs`, `ViewModels/ShellViewModelTests.cs`, `src/GoEngine.App.Headless.Tests/Headless/AppStartupHeadlessTests.cs`.

- [ ] RED F7: тесты: битый `settings.json`/`theme.json`/`progress.json` → файл сохранён как `.corrupt`, запись в лог (структурированное сообщение), у пользователя видимое уведомление (через модель/вид оболочки или иной существующий экран); существующие тесты значений по умолчанию продолжают проходить. До правки новые тесты падают.
- [ ] GREEN F7: реализовать сохранение `.corrupt` и лог для settings/theme (по образцу `ProgressStore`), общий механизм уведомления о восстановлении данных в оболочке/старте (неблокирующий, на русском, с указанием, что файл повреждён и сохранена резервная копия); не менять поведение «файла нет» и нормального чтения.
- [ ] Проверки: `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.App.Tests/... --no-build --nologo`; `dotnet test src/GoEngine.App.Headless.Tests/... --no-build --nologo`.
- [ ] Отчёт: RED/GREEN команды, выбранное UI-решение, изменённые файлы.

---

### Task 23 (W23): терминальная ошибка LanGameClient + канал обратной связи (F8, F9)

**Files:** `src/GoEngine.Multiplayer/LanGameClient.cs`, `src/GoEngine.Tests/Multiplayer/**` (новый/изменённый тест), `src/GoEngine.App/Views/AboutView.axaml`, `AboutView.axaml.cs`, `src/GoEngine.App.Tests/Views/AboutViewTests.cs`, `src/GoEngine.App.Headless.Tests/Headless/AboutWindowHeadlessTests.cs`, новый файл App-уровня для шаринга лога (например `src/GoEngine.App/Services/LogSharing.cs`), `src/GoEngine.App.Android/**` (MainActivity.cs, AndroidManifest.xml, Resources/xml/file_paths.xml, при необходимости новый helper). Не трогать `App.axaml.cs`, `AppComposition.cs`, `ShellViewModel.cs`, `ShellView.*`, `BoardView.*`, `MainViewModel.cs`.

- [ ] RED F8: тест, воспроизводящий гонку/heartbeat после терминальной ошибки `Error`: `Failed` поднимается, но `Disconnected` и reconnect не запускаются; соединение снято до/без окна гонки; существующие тесты сети проходят. До правки тест падает.
- [ ] GREEN F8: в `LanGameClient` снять/пометить соединение терминальным до `RaiseFailed` (в ветках `Error`/`Bye`), чтобы heartbeat/`SendAsync` не вызвали `OnConnectionLost`/`StartReconnect`; сохранить порядок событий для обычного обрыва.
- [ ] RED F9: тесты AboutView: есть кнопка/ссылка Issues с точным URL `https://github.com/Dzirt089/Go-Engine/issues` (константа), на Android-голове предусмотрен шаринг лога (проверка структуры/кода; если Android-сборка невозможна локально — честно указать в отчёте). До правки падает.
- [ ] GREEN F9: добавить ссылку Issues в «О программе» (Avalonia `Launcher.LaunchUriAsync`, безопасная обработка отказа), кнопку/действие «Поделиться логом» с Android-реализацией через `Intent.ActionSend` + существующий `FileProvider` (добавить путь `logs/` в `file_paths.xml`), в App — минимальная точка подключения (статический делегат/сервис) без сервис-локатора в видах; на десктопе кнопка скрыта/недоступна, если шаринг не зарегистрирован.
- [ ] Проверки: `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.Tests/... --no-build --nologo`; `dotnet test src/GoEngine.App.Tests/... --no-build --nologo`; по возможности собрать Android-голову (SDK 11/workload android установлен; если net8.0-android34.0 не собирается локально — зафиксировать причину).
- [ ] Отчёт: RED/GREEN вывод, изменённые файлы, заметки для README/docs/08.

---

### Task 24 (W24): стресс/загрузка и документация (F11, F12)

**Files:** `src/GoEngine.App.Desktop/Diagnostics/CheckModes.cs`, `src/GoEngine.App.Tests/Views/LoadingViewTests.cs`, `PROJECT.md`, `docs/08-known-issues.md`, `PRIVACY.md`, `README.md`, `docs/superpowers/plans/2026-12-23-gold-standard-audit.md`; `docs/05-development.md`/`docs/06-release-and-quality.md` — только если нужно для актуализации.

- [ ] RED/GREEN F11 (стресс): заменить тавтологичное сравнение `StressDigest(StressDeterminismGames) == StressDigest(StressDeterminismGames)` на осмысленную проверку: два независимых прогона с одним seed совпадают, другой seed даёт другой дайджест, детерминизм выбора хода AI (MCTS с фиксированным seed) проверяется; при сбое `--stress` возвращает 1. Сначала показать, что тест/проверка ловит подмену (например, детерминизм ломается при несеяном Random), до правки — RED, после — GREEN. Запустить `--stress` в песочнице и приложить вывод.
- [ ] F11 (числа): `PROJECT.md` — заменить исторические «16 200 ходов, 0.6 МБ» на фактические константы/порог кода (`100` партий, ≥`10 000` ходов, порог `4` МБ); проверить `docs/08` (если чисел нет — не выдумывать, зафиксировать в отчёте).
- [ ] RED/GREEN F11 (LoadingViewTests): убрать тавтологичный `Assert.Equal(TaskStatus.RanToCompletion, ...)` после `await`; тест должен проверять наблюдаемое поведение (отказ подготовки перехвачен/обработан CrashReporter и не пробрасывается), RED до правки при поломке перехвата; не ослаблять существующие проверки.
- [ ] F12: `docs/08-known-issues.md` — заменить устаревший абзац про PowerShell/`New-SelfSignedCertificate` и переиспользование сертификата на текущий .NET CNG-сертификат, удаляемый при освобождении; `PRIVACY.md` — уточнить автоматическую проверку `update.json` при первом показе оболочки (загрузка/установка — по действию пользователя); мастер-план `2026-12-23-gold-standard-audit.md` — отметить выполненные пункты `[x]`, критерий о независимом аудите оставить `[ ]` до его прохождения.
- [ ] F9 docs: обновить `README.md` и `docs/08-known-issues.md` — в «О программе» есть инструкция, кнопка копирования, ссылка Issues и (на Android) «Поделиться логом»; убрать утверждения об отсутствии пункта.
- [ ] Проверки: `dotnet build src/GoEngine.sln --nologo`; `dotnet test src/GoEngine.App.Tests/... --no-build --nologo`; `dotnet run` режима stress (или `GoEngine.App.Desktop` с `--stress`); `git diff --check` в песочнице недоступен — проверить отсутствие хвостовых пробелов в изменённых файлах.
- [ ] Отчёт: RED/GREEN вывод, вывод `--stress`, изменённые файлы.

---

### Сведение (контроллер)

- [ ] Создать 6 изолированных копий (`residual-w19`…`w24`) из текущей рабочей копии (без `.git`, `artifacts`, `bin`, `obj`, `models` — `models` junction), зафиксировать манифест хешей исходных файлов.
- [ ] Запустить пул агентов W19–W24, собрать отчёты RED/GREEN и списки файлов; сверить дельты каждой копии с основной копией, перенести только файлы своей зоны, проверить отсутствие пересечений/аномалий.
- [ ] В основной копии: `dotnet build src/GoEngine.sln --nologo --no-incremental`; `dotnet test` три набора; `dotnet build docs/tasks/T-087-data/harness/MatchRunner.csproj`; `pwsh -NoProfile -File check.ps1 -SkipStress`; `git diff --check`; поиск машинных путей/имён; проверки манифеста/`--stress`/Android-сборки по возможности.
- [ ] Запустить независимый аудит другим агентом (новая сессия, не участвовавшая в правках): проверить закрытие F1–F12, отсутствие регрессий/ослабленных тестов, корректность документов/CI/Android. При находках — отчёт пользователю; следующий цикл только после явного одобрения.

## Критерии готовности

- [ ] Все 12 находок закрыты с RED→GREEN/проверками; спорные формулировки (F4, F7, F8, F9, F11) уточнены по факту.
- [ ] Сборка 0/0, три набора тестов, harness и `check.ps1 -SkipStress` зелёные.
- [ ] Нет машинных путей/имён пользователя; планы/документы актуализированы.
- [ ] Независимый аудит другим агентом не находит открытых доказанных находок и регрессий.

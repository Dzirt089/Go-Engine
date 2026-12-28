# План — оценщик хода и подсказка в партии с ИИ + мелочи (2026-12-27)

> Спека: `docs/superpowers/specs/2026-12-27-game-evaluator-hint-design.md`
> QA-дополнение: `docs/superpowers/plans/2026-12-27-game-evaluator-hint-qa.md` (к `2026-12-26-ui-ux-qa-playbook.md`)
> Леджер: `.superpowers/sdd/2026-12-27-game-evaluator-hint/progress.md` (в `.gitignore`)
> Исполнение: Subagent-driven — на задачу implementer-субагент → task-reviewer → независимый UI/UX-тестировщик → fix-loop → отметка.

## Роли и порядок

| Шаг | Роль | Что делает |
|---|---|---|
| 0 | Lead | Разведка, спека, план, QA-дополнение, леджер, решение по тегу v0.2.158 (удалён) |
| 1 | Lead | Брифы `task-A-brief.md`, `task-B-brief.md`; BASE-коммит |
| 2 | Implementer (general) | Код + тесты по брифу, коммит(ы) в `main`; отчёт `task-N-report.md` |
| 3 | Task-reviewer (general) | Ревью дифа: спека + качество; PASS/FAIL |
| 4 | Fix-loop | FAIL → возврат implementer'у (до 3 раундов) → scoped re-review |
| 5 | UI/UX-тестировщик (general, независимый) | Живой прогон Desktop (+Android для A и мелочей), скриншоты, `task-N-uiqa.md` |
| 6 | Fix-loop UI/UX | Находки → implementer → повторный прогон затронутого |
| 7 | Lead | Отметка в плане/леджере |
| 8 | Финальный прогон | 2 независимых тестировщика: Desktop и Android (полный плейбук + дополнение) |
| 9 | Финальный ревьюер | Ревью ветки целиком; fix-волна; scoped re-review |
| 10 | Lead | `./check.ps1` (pwsh 7), коммит, push `main` в `github` и `origin`, тег `v0.2.162`, Release workflow, проверка CI/CD; при падении — исправление и повтор |

## Global Constraints (для каждой задачи)

- `backend.md`: слои (`App` не тянет в `Core/AI/Problems`), `Result`/`DomainException`, `TimeProvider` (никаких `DateTime.Now`/`Stopwatch`), `Random` снаружи, `[LoggerMessage]`, XML-доки на русском у публичных типов/членов, `sealed`, file-scoped namespaces, `x:DataType` + скомпилированные привязки, ручной `INotifyPropertyChanged`, никакого `CommunityToolkit.Mvvm`, новых пакетов нет.
- Тяжёлая работа — не на UI-потоке; результат и любые обновления VM — только через `Dispatcher.UIThread.Post`/захваченный UI-контекст с проверкой актуальности (D-129); отмена устаревших расчётов.
- Тесты: xUnit, имена на русском, «сначала падающий тест», старые тесты осознанно обновляются, не ослабляются. UI-тексты — на русском. Слои не нарушать.
- Субагенты: без своих субагентов; без push; не убивать чужие процессы; сборки/тесты — по очереди; живой UI — под `%TEMP%\goengine-ui.lock`; своя сборка в `artifacts/<имя>`; `GOENGINE_DATA` абсолютным путём; свой PID. Отчёт — в файл, в чат — статус и сводка.
- Среда: `dotnet test` падает (Win32Exception 5) — `TestRunner` (`dotnet run --project src\GoEngine.Tools.TestRunner --no-build -- <dll> [фильтр]`, `TEMP`/`TMP`=`artifacts\test-temp`); полный `App.Tests` имеет 5 известных средовых TLS/лобби-провалов; Android локально — SDK 8.0.428 из временного каталога с `global.json` (репо `global.json` не менять), `dotnet publish ... -f net8.0-android34.0 -p:EmbedAssembliesIntoApk=true`.
- Коммиты: атомарные, стиль репозитория (`feat(...)`, `fix(...)`), без секретов и машинных путей; push — только Lead на финальном шаге.
- После задачи: леджер и план отмечены.
- **Запрещено менять:** applicationId, AssemblyName, пути данных, имена логов, applicationId/подписи установщика, `app-backdrop`.

## Задачи

### Задача A — Оценщик хода и подсказка хода в партии с ИИ
- [x] Спека §1. Хелпер `PositionAdvisor` в `GoEngine.AI` (`Evaluation/`): оценка корня (вероятность для чёрных/белых + лучший ход с фильтром легальности и правилом паса), цена сыгранного хода (очки/вероятность, как в `ReviewSession.EvaluateCostCore`), отмена, ошибки в `Result`-стиле; unit-тесты с фейковым `IPositionEvaluator` (`PositionAdvisorTests` 19/19).
- [x] Общий форматтер оценок `EvaluationTexts` в `GoEngine.App` (перенесён из `ReviewSession`/`ReviewViewModel`, обучение переиспользует, строки прежние); тесты форматтера (`EvaluationTextsTests` 19/19).
- [x] `MainViewModel` (partial `MainViewModel.GameEvaluation.cs`): состояние оценки/подсказки, перезапуск в фоне при смене позиции в партии с ИИ, отмена/версия результата, сброс, кэш цены после ответа ИИ, `LoadModelForBoardSize` в фоне, ошибки/недоступность с русским текстом и `AppLog`, защита подписчиков `try/catch`.
- [x] Команда «Подсказка»: кольцо `BoardControl.HintPoint`, текст «Подсказка: D4», повторное нажатие — скрыть, сброс после хода/отмены/выхода/новой/загрузки.
- [x] `BoardView.axaml`: строки оценки/цены в `TurnCard` и `MobileStatusCard`, строки в «Подробностях», кнопка «Подсказка» + пункт «Меню партии», привязка `HintPoint`.
- [x] Тесты: `PositionAdvisorTests` 17→19, `EvaluationTextsTests` 19, `GameEvaluationTests` 14→20, `GameEvaluationHeadlessTests` 3; headless 169/169.
- [x] Ревью — PASS (Minor 7/в запас 4; часть закрыта в B и фикс-волне). UI/UX (Desktop + Android) — PASS (Critical/Important нет).

### Задача B — Мелочи
- [x] Спека §2.1. `ProblemView.axaml`: «Отменить ход» видна целиком на 920×720 и 380×780, кнопки ≥48 DIP (`study-action` перенос); `MinorLayoutHeadlessTests`.
- [x] Спека §2.2. `SettingsView.axaml`: «Как в оформлении» видна целиком на 360 dp/380×780/920×720, 3 сегмента 48 dp в ряд (`app-seg-btn` перенос, поля `4,0`).
- [x] Спека §2.3. Оверлей «Бросаем жребий…»: во время спина цветовые подписи и индикаторы сторон нигде не показываются (`ShowsColorIndicators`/`IsAiColorDrawSpin`, подписи сторон без глифов ●/○); после итога — реальные цвета; строки оценки/цены скрыты вне идущей партии.
- [x] Спека §2.4. `StatsChartRenderer.DrawWinrate`: подпись последней точки в зарезервированной полосе над `plot` (пересечение исключено по построению, при узком графике скрывается, перебор удалён); тесты `StatsChartRenderTests` 11/11 (независимы от метрик шрифта).
- [x] Ревью — FAIL (Important по подписи винрейта) → фикс `20015f4` → PASS; UI/UX — PASS (в запас: спин/глифы) → фикс `9373d9f` → scoped PASS; тесты зелёные.

### Задача C — Тег v0.2.158 — ВЫПОЛНЕНО
- [x] Релиза для v0.2.158 нет, тег указывал на коммит с проваленным CI; удалён локально, в `github` и `origin`. Следующая версия — `v0.2.162`.

### Финальная приёмка
- [x] Полный `App.Tests` (5 известных среды), `Headless.Tests` 169/169, `Tests` 1615/1644, сборка 0 предупреждений; `./check.ps1` через pwsh 7 — единственный провал: 5 известных средовых TLS/лобби-провалов `App.Tests`, все 13 режимов приложения прошли.
- [x] Финальные прогоны Desktop и Android двумя независимыми тестировщиками (полный плейбук + дополнение), отчёты `final-uiqa-desktop.md`, `final-uiqa-android.md` — PASS.
- [x] Финальный ревьюер ветки — FAIL (Important: устаревший кэш `_loadedModels` при смене размера доски 9→13→9) → фикс-волна `b3348c4`, `048253e` → scoped re-review PASS.

### Выпуск — ВЫПОЛНЕНО
- [x] Коммит, push `main` в `github` и `origin`; тег `v0.2.162`; Release workflow — success.
- [x] Проверка CI/CD и повторные попытки: первый пуш (`358bc2c`) и повтор (`9a2838a`) падали на флейках/сборке — исправлено и повторено: `7c7d763` (замок уведомлений оценки — гонка с обновлением вида в тестах без UI-контекста), `9a2838a` (раскладка под Linux-шрифты: кегль `study-action` 11 и веса колонок в «Задачах», `1.4*,*,*` у материала доски, поля компактных сегментов `2,0`, проверка колонок по весам в `ButtonShapeHeadlessTests`), `79088fa` (ожидание конца выезда шторки меню перед кликом в `GameEvaluationHeadlessTests`, таймаут ожидания в `ReviewViewModelTests.WaitAsync`).
- [x] Итог: тег `v0.2.162` → `79088fa`; CI 52206341160 success; Latest build 52206341219 success; Release 52206353360 success; релиз «Го: настольная игра v0.2.162» — https://github.com/Dzirt089/Go-Engine/releases/tag/v0.2.162; ассеты: `com.goengine.app-Signed.apk` (140 587 477), `go-engine-linux-x64-v0.2.162.tar.gz` (115 543 537), `go-engine-osx-x64-v0.2.162.tar.gz` (116 347 703), `go-engine-win-x64-v0.2.162.zip` (112 391 972), `GoEngine-Setup-v0.2.162.exe` (156 127 515), `update.json` (1 337).

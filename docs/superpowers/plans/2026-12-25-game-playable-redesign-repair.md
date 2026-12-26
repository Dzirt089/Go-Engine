# Ремонт играбельности и чистка дублей после редизайна — план

> **For agentic workers:** Использовать superpowers:subagent-driven-development или
> superpowers:executing-plans. Работать по TDD: RED → минимальный код → GREEN → затронутые
> наборы. После каждой задачи — ревью и общий гейт. Общие файлы (`ShellView*`, `BoardView*`,
> `MainViewModel`) правятся только последовательно; независимые файлы можно параллелить.

**Goal:** Вернуть игре играбельность и престижный вид по концепции макетов: один хаб,
чистая настройка ИИ, компактные окна партии, один переключатель скинов, без дублей;
устранить зависания/вылеты; собрать debug APK и проверить.

**Architecture:** .NET 8 / Avalonia 11.3.23 / SkiaSharp / xUnit. Интерфейс — `GoEngine.App`
(Views/ViewModels), правила и счёт — `Core`/ViewModel. Головы `Desktop` и `Android` не
меняют бизнес-логику, только платформенные сервисы.

**Spec:** `docs/superpowers/specs/2026-12-25-game-playable-redesign-repair-design.md`
**Основание:** задача владельца 2026-12-25, коммит `7a4f698` (`github/main`, тег `v0.2.156`).
**Форма плана:** task-by-task.

## Global Constraints

- `backend.md`/`AGENTS.md`: русские XML-доки у публичных членов, `sealed`, file-scoped
  namespace, 4 пробела/Allman, `IReadOnlyList<T>`, без `async void`/`.Result`/`.Wait()`,
  без `DateTime.Now/UtcNow`, без сервис-локатора, без новых пакетов, 0 предупреждений.
- Правила, состояние партии и счёт — только `Core`/`ViewModel`; вид не считает правила.
- Не менять `BoardGeometry`, `PointAt`/`NearestPoint`, `CoordinateSizeRatio`/`CoordinatePlateRect`,
  `BoardGeometryTapTests`, формат `settings.json`/`theme.json`, правила игры.
- Не ослаблять `UiThemeContrastTests`, тесты доступности (цели ≥48 DIP), `BoardGeometryTapTests`,
  `--stress`. Старые токены скинов не удалять.
- Тесты, закреплявшие удалённые дубли, обновлять осознанно: проверять новое поведение и
  отсутствие дубля, а не просто удалять проверки.
- Сборка/тесты — по одному прогону за раз (общие `bin/obj`), в одном `TEMP`
  (`artifacts/test-temp`), с мьютексом/очередью Lead. Живые окна — только по блокировке
  `%TEMP%\goengine-ui.lock`.
- Коммиты и пуш — в рамках явной просьбы владельца чинить и доводить; перед «готово» —
  вывод команд.

## Разбиение на волны

| Волна | Задачи | Файлы | Параллельность |
|---|---|---|---|
| A | Task 1 (оболочка/хаб/тема) → Task 2 (настройка ИИ) | `ShellView.*`, `HomeView.*`, `AppMenuView.*`, `AiSetupView.*`, `AiSetupViewModel.*`, `MainWindow.*`, `NetworkLobbyView.*` | последовательно из-за `ShellView` |
| B | Task 3 (партия/окна) | `BoardView.*`, `GameResultBanner.*`, `SettingsView.*` | после Task 1/2 |
| C | Task 4 (производительность ИИ/обновлений) | `MainViewModel.cs`, `BoardView.axaml.cs`, `ScoringState.cs`, новые тесты | после Task 3, чтобы не конфликтовать по `BoardView` |
| D | Task 5 (устойчивость/Android-звук) | `App.axaml.cs`, `BoardView.axaml.cs`, `AndroidSoundPlayer.cs`, `MainActivity.cs` | параллельно с Task 4 только по разным файлам; `BoardView` — последовательно |
| E | Task 6 (сборка, APK, проверки, доки) | тесты, `docs/08-known-issues.md`, `DECISIONS.md`, `artifacts/` | финал |

---

### Task 1: Единый хаб, удаление дублирующей навигации и лишних переключателей темы

**Files:**
- Modify: `src/GoEngine.App/Views/ShellView.axaml`, `ShellView.axaml.cs`
- Modify: `src/GoEngine.App/Views/MainWindow.axaml`, `MainWindow.axaml.cs`
- Modify: `src/GoEngine.App/Views/HomeView.axaml`, `HomeView.axaml.cs`
- Modify: `src/GoEngine.App/Views/AppMenuView.axaml`, `AppMenuView.axaml.cs`
- Modify: `src/GoEngine.App/Views/NetworkLobbyView.axaml`, `NetworkLobbyView.axaml.cs`
- Modify: `src/GoEngine.App/ViewModels/ShellViewModel.cs` (только если нужно для чистых методов)
- Tests: `HomeViewTests`, `HomeViewStyleTests`, `AppMenuViewTests`, `ShellStartTests`,
  `ShellThemeTests`, `ShellNavigationHeadlessTests`, `TargetsAndFocusHeadlessTests`,
  `MainWindowHeadlessTests`, `NetworkLobbyViewTests`, `UiThemeSkinTests`/markup-тесты.

**Interfaces:**
- `ShellView` теряет `DesktopBar`, `MobileNav`, `ModeHintText`, `NetworkModeHintText` и
  обработчики `OnGameClick`, `OnNavGameClick`, `OnNetworkModeClick`, `OnLessonModeClick`,
  `OnNav*`, `UpdateChrome` в части этих полос. Переходы — только карточками Home и
  стрелкой назад в шапках экранов.
- `MainWindow` содержит только `ContentControl ModeShellHost`; нативное меню и его
  обработчики удаляются (окна `SettingsWindow`/`AboutWindow` как типы можно оставить, но
  MainWindow их не открывает).
- `HomeView` оставляет 4 карточки и заголовок «Во что будем играть?»; кнопки скина в шапке
  и подпись о двух скинах удаляются.
- `AppMenuView`: удалить переключатель скина в шапке (`SkinCedarButton`/`SkinObsidianButton`
  верхней полосы); тело с `ThemeSegments` — единственное место выбора оформления.
- `StudyHeader`, `GlossaryOverlay`, `NetworkLobbyView`: удалить дублирующие кнопки скина и
  их обработчики/стили, если они больше не используются.

- [ ] **Step 1:** Написать/обновить падающие тесты: Home — 4 карточки и нет навигационных
  полос; `ShellView.axaml` не содержит `DesktopBar`/`MobileNav`/`NavGameButton`/`NavMenuButton`;
  `MainWindow.axaml` не содержит `MainMenu`; на Home нет кнопок скина; в `AppMenuView`
  ровно один набор `Theme*Button`; в `ShellView`/`Glossary`/`StudyHeader`/`NetworkLobbyView`
  нет кнопок `*ThemeCedar*`/`*ThemeObsidian*`/`Skin*` (кроме `ThemeCedarButton`/`ThemeObsidianButton`
  в меню). Headless: навигация с Home карточек работает, возврат стрелками работает.
- [ ] **Step 2:** Удалить полосы навигации и мёртвые обработчики из `ShellView`, нативное
  меню из `MainWindow`, дублирующие переключатели темы; упростить `UpdateChrome`/`UpdateMode`.
- [ ] **Step 3:** Проверить `HandleBack`: порядок «оверлеи/меню → раздел → главная»;
  для `AiSetup` — возврат на Home; для `Network`/`Study`/`Menu` — на Home.
- [ ] **Step 4:** Прогнать затронутые тесты через `TestRunner`/`dotnet test` (последовательно).

**Критерий:** на главной ровно четыре пункта; нет дублирующих панелей навигации; выбор темы
есть только в «Меню» и перекрашивает всю игру; все затронутые тесты зелёные.

---

### Task 2: Чистая настройка партии с ИИ и правильный поток старта

**Files:**
- Modify: `src/GoEngine.App/Views/AiSetupView.axaml`, `AiSetupView.axaml.cs`
- Modify: `src/GoEngine.App/ViewModels/AiSetupViewModel.cs`
- Modify: `src/GoEngine.App/Views/ShellView.axaml.cs` (обработчики `OnHomeGameRequested`,
  `OnAiSetupStartRequested`, `OnAiSetupBackRequested`)
- Tests: `AiSetupViewTests`, `AiSetupViewModelTests`, `ShellStartTests`, headless-тесты
  навигации/фокуса.

**Interfaces:**
- `AiSetupView`: одна шапка «← Партия с ИИ»; удалить дубль заголовка в карточке, дублирующие
  `SizeValueText`/`LevelValueText`/`ColorValueText`/`KomiValueLabel`/`ScoringValueText`
  (оставить один `KomiValueText`), нижнюю кнопку `BackButton` (оставить `AiSetupBackButton`),
  дублирующий переключатель скина (удалён в Task 1).
- `OnHomeGameRequested` вызывает `Shell.ShowAiSetup()`, `AiSetupArea.Reset(Shell.Settings)`.
- `OnAiSetupStartRequested` — асинхронный путь: применить настройки (`ApplySettingsAsync`),
  сохранить их, затем показать партию; без гонки «доска показана до применения».
- «Новая партия» из партии/итога открывает настройку ИИ, а не перезапускает партию молча.

- [ ] **Step 1:** Обновить падающие тесты: в `AiSetupView` один заголовок, одна кнопка
  назад, нет дублирующих value-подписей, выбранные значения читаются из сегментов/степпера;
  `Начать партию` применяет настройки до показа доски; повторный вход сбрасывает экран к
  текущим настройкам.
- [ ] **Step 2:** Упростить `AiSetupView.axaml`/`.axaml.cs`, обновить `AiSetupViewModel` при
  необходимости (без изменения контракта `BuildSettings`/`Reset`).
- [ ] **Step 3:** Исправить `ShellView`: старт ждёт `ApplySettingsAsync` и сохранение,
  переход на доску через UI-диспетчер; `Back` возвращает на Home; убрать fire-and-forget
  гонки. Проверить, что `ShowAiSetup` не оставляет `_mode` в состоянии, ломающем навигацию.
- [ ] **Step 4:** Прогнать затронутые тесты.

**Критерий:** путь Home → «Партия с ИИ» → настройка → «Начать партию» → партия работает;
настройки применяются до первого хода; дублей в окне нет; «Назад» возвращает на Home.

---

### Task 3: Компактная партия, окна «Подробности»/«Настройки», чистка шторки и итога

**Files:**
- Modify: `src/GoEngine.App/Views/BoardView.axaml`, `BoardView.axaml.cs`
- Modify: `src/GoEngine.App/Views/GameResultBanner.axaml`, `GameResultBanner.axaml.cs`
- Modify: `src/GoEngine.App/Views/SettingsView.axaml`, `SettingsView.axaml.cs`
- Modify: `src/GoEngine.App/Views/ShellView.axaml.cs` (проводка `NewGameRequested` итога,
  `TryHandleBack`)
- Tests: `BoardViewTests`, `GameResultBannerTests`, `SettingsViewTests`, `ModalFocusHeadlessTests`,
  `TargetsAndFocusHeadlessTests`, `ShellStartTests`, `ShellNavigationHeadlessTests`.

**Interfaces:**
- `BoardView` шапка: одна пара `DetailsButton`/`SettingsButton` на обе раскладки; удалить
  `MobileDetailsButton`/`MobileSettingsButton` и их проводку. Убрать `GameMetaText` как дубль
  чипа параметров (или оставить один источник — чип сверху/вторая строка телефона).
- `DetailsOverlay`: оставить один способ закрытия (`DetailsCloseIconButton`), удалить
  нижнюю `DetailsCloseButton`; `DetailsNote` оставить одной строкой. Фокус-ловушка и
  закрытие по «Назад»/Esc.
- `SettingsView` (в `SettingsOverlay`): только «Звук ходов» + «Материал доски» + отмена/
  сохранение; удалить из него тему, игровые поля, длинные подсказки и дублирующую
  `SettingsCloseButton` (закрытие — «Отмена», «Назад»/Esc).
- Шторка меню партии: удалить `MenuSettingsButton`, `MenuCloseButton`, скрытые/дублирующие
  `MenuNewGameButton`, `NewGameButton`, `MobilePostGameRow`/`MobilePostGameNewGameButton`/
  `MobilePostGameLeaveButton`; оставить «Закончить партию», «Отменить партию», файлы,
  сетевые действия (в сети), закрытие подложкой/«Назад».
- Итог: `GameResultBanner.NewGameRequested` → `Shell.ShowAiSetup()` + `Reset(Shell.Settings)`;
  для сети — «Выйти из сетевой игры»; `Закрыть` оставляет итоговую доску.
- `BoardView.TryHandleBack()` закрывает по порядку: открытые `DetailsOverlay`,
  `SettingsOverlay`, `AbortOverlay`, `FinishOverlay`, `MenuOverlay`; если ничего не открыто —
  возврат на Home (с подтверждением для активной партии). `ShellView.HandleBack` вызывает
  его до перехода на Home.

- [ ] **Step 1:** Падающие тесты: одна пара кнопок в шапке; нет дублей закрытия; в
  `SettingsView` нет полей размера/уровня/цвета/коми/темы; `TryHandleBack` закрывает окна
  по одному; «Новая партия» ведёт на настройку ИИ; шторка не содержит удалённых строк.
- [ ] **Step 2:** Почистить разметку/код `BoardView`, `SettingsView`, `GameResultBanner`;
  аккуратно обновить `ApplyMode`/видимость под одну пару кнопок и обе раскладки.
- [ ] **Step 3:** Реализовать `TryHandleBack` в `BoardView` и вызов в `ShellView.HandleBack`;
  проверить порядок и подтверждения.
- [ ] **Step 4:** Прогнать затронутые и headless-тесты.

**Критерий:** в партии нет дублирующих кнопок/окон; «Подробности» и «Настройки» компактны;
системная «Назад» закрывает окна; «Новая партия» ведёт в настройку ИИ; тесты зелёные.

---

### Task 4: Устранение зависаний и лавины обновлений

**Files:**
- Modify: `src/GoEngine.App/ViewModels/MainViewModel.cs`
- Modify: `src/GoEngine.App/Views/BoardView.axaml.cs`
- Modify: `src/GoEngine.App/Views/GameResultBanner.axaml.cs`
- Modify: `src/GoEngine.App/Services/ScoringState.cs` (если нужен кэш/поток)
- Tests: новые тесты в `GoEngine.App.Tests/ViewModels/` и `Views/` (имена по-русски),
  существующие `GameFlowTests`, `MainViewModelAsyncTests`, `UndoTests`, `MoveRevisionTests`,
  `PanelPropertyListTests`, `GameResultBannerTests`.

**Interfaces:**
- `MainViewModel`: событие пакетного изменения состояния (например, `StateChanged` или
  `BoardStateInvalidated`) поднимается один раз в конце `NotifyAll`/`NotifyScoringChanged`;
  `BoardView`/`GameResultBanner` подписываются на него и обновляются один раз на пакет
  (лёгкие обновления часов остаются по своим свойствам). `PanelProperties` сохранить как
  контракт/проверку существования имён.
- Кэш `CurrentScore`/итога в `MainViewModel`: вычисление один раз до следующего изменения
  состояния (ход, отмена/повтор, смена правила подсчёта, отметка мёртвых, новая партия,
  загрузка SGF, завершение). Инвалидация — в начале `NotifyAll`/`NotifyScoringChanged` и
  в `OnDeadChanged`.
- `UndoAsync` (и при необходимости `RedoAsync`): синхронный `Undo()` остаётся для тестов,
  но вид вызывает асинхронный путь, который отменяет поиск и запускает ход ИИ вне UI-потока.
- `PlayAiTurnAsync`: один активный работник/поколение; повторные вызовы не создают очередь
  за `_aiLock`; отменённый CTS освобождается; результат устаревшего поиска не применяется.
- Тяжёлый `Endgame.ProposeDead` не выполняется на UI-потоке в `FinishGame`/втором пасе:
  замерить, при необходимости вынести расчёт по снимку в `Task.Run` и применить в UI.

- [ ] **Step 1:** RED-тесты: один пакет состояния → один `RefreshSummary`; повторные чтения
  `CurrentScore` не пересчитывают счёт; `UndoAsync` не блокирует вызывающий поток и
  доигрывает ответ ИИ; два одновременных `PlayAiTurnAsync` дают один поиск и корректный
  итог; `CancelThinking` освобождает CTS; `GameResultBanner` не обновляется на каждое
  свойство модели.
- [ ] **Step 2:** Реализовать пакетное событие и кэш; переключить `BoardView` и
  `GameResultBanner` на него; убрать квадратичный цикл по `PanelProperties`.
- [ ] **Step 3:** Реализовать `UndoAsync`/вызов из вида и один работник ИИ с поколением/
  отменой; проверить `OnPassClick`, `OnNewGameClick`, `Resume` на отсутствие гонок.
- [ ] **Step 4:** Замерить завершение партии/второй пас; при подтверждённой тяжёлой
  `ProposeDead` вынести расчёт по снимку с применением в UI-потоке; иначе зафиксировать
  замер в отчёте.
- [ ] **Step 5:** Прогнать затронутые наборы и `--stress`.

**Критерий:** на ход приходится один пересчёт панели и один расчёт счёта; отмена хода из
вида не блокирует UI; параллельные вызовы ИИ не копятся; тесты зелёные, `--stress` без
регрессии памяти.

---

### Task 5: Устойчивость UI, освобождение ресурсов и Android-звук

**Files:**
- Modify: `src/GoEngine.App/App.axaml.cs`
- Modify: `src/GoEngine.App/Views/BoardView.axaml.cs` (отписки/таймеры)
- Modify: `src/GoEngine.App/Views/ShellView.axaml.cs`, `AiSetupView.axaml.cs` (подписки)
- Modify: `src/GoEngine.App.Android/AndroidSoundPlayer.cs`, `MainActivity.cs`
- Tests: `BoardViewTests`/headless (жизненный цикл/таймеры), `AndroidSoundPlayer` — если есть
  тестируемая логика; проверочные режимы.

**Interfaces:**
- `App.axaml.cs`: обработчик `Dispatcher.UIThread.UnhandledException` пишет
  `CrashReporter.Report` и ставит `e.Handled = true`; мобильный и настольный пути едины.
- `BoardView`: `_hintTimer` не подписывает `Tick` повторно; в `OnDetachedFromVisualTree`
  остановить таймеры и снять обработчики (`ViewModel.PropertyChanged`, `SizeChanged`,
  `SettingsView` и др.); при повторном attach — восстановить без дублей.
- `AndroidSoundPlayer : IDisposable`: освобождение `SoundPool`; `MainActivity` освобождает
  прежний звук при пересоздании и в `OnDestroy`, не теряя текущий при обычной работе.
- `MainViewModel.CancelThinking`/`finally` освобождают CTS; утечек задач и подписок нет.

- [ ] **Step 1:** Диагностические тесты/проверки: повторный detach/attach не добавляет
  обработчиков таймера; отписки снимают подписки; сборка Android-головы компилируется.
- [ ] **Step 2:** Внести правки устойчивости и освобождения ресурсов.
- [ ] **Step 3:** Собрать и прогнать затронутые тесты/режимы.

**Критерий:** ошибка обработчика UI не завершает процесс; повторный detach/attach не
плодит подписки; звук освобождается; тесты зелёные.

---

### Task 6: Сборка debug APK, проверка на устройстве и Desktop, гейт и документация

**Files:**
- Build: `src/GoEngine.App.Android/GoEngine.App.Android.csproj`, артефакт
  `artifacts/go-engine-debug.apk`
- Tests/checks: `check.ps1`/`TestRunner`, проверочные режимы, `--stress`
- Docs: `docs/08-known-issues.md`, `DECISIONS.md` (новая запись о ремонте), при
  необходимости `docs/03-application.md`

- [ ] **Step 1:** Собрать решение `dotnet build src/GoEngine.sln --nologo` (0 предупреждений,
  0 ошибок) под мьютексом сборки.
- [ ] **Step 2:** Прогнать три набора тестов (с учётом 5 известных сетевых тестов среды
  Windows — зафиксировать отдельно), затем `check.ps1 -SkipStress` и `--stress`.
- [ ] **Step 3:** Собрать debug APK из `src/GoEngine.App.Android`:
  `dotnet build GoEngine.App.Android.csproj -c Debug -f net8.0-android34.0 --nologo`;
  скопировать в `artifacts/go-engine-debug.apk`, проверить `aapt2 dump badging`/размер.
- [ ] **Step 4:** Установить APK на подключённый `CTR-LX1` (`adb devices -l`), запустить,
  проверить холодный старт, главную, настройку ИИ, партию (ход/пас/отмена/подробности/
  настройки/назад), смену темы в меню; снять скриншоты/логи при необходимости; проверить
  Desktop-режим (`--smoke`, `--render*` или живой запуск по блокировке UI).
- [ ] **Step 5:** Обновить `docs/08-known-issues.md` (что исправлено/что осталось),
  `DECISIONS.md`, при необходимости `docs/03-application.md`; зафиксировать вывод команд
  и путь к APK.

**Критерий:** сборка 0/0; тесты и проверочные режимы зелёные (кроме отмеченных сетевых
среды Windows); APK существует и запускается; живые проверки зафиксированы; документация
обновлена.

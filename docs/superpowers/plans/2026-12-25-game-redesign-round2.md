# Редизайн раунда 2 — план

**Goal:** По замечаниям владельца с телефона добавить колесо уровня 30 кю–5 дан, кнопку
«Вернуть» после отмены, полноэкранный Android и выровнять/починить кнопки и экраны всех
режимов в обоих скинах.
**Spec:** `docs/superpowers/specs/2026-12-25-game-redesign-round2-design.md`.
**Форма:** task-by-task, TDD, общие файлы — последовательно.

## Global Constraints

- `backend.md`/`AGENTS.md`: русские XML-доки, `sealed`, file-scoped namespace, без `async void`,
  `.Result`, `.Wait()`, `DateTime.Now`, без новых пакетов, 0 предупреждений.
- Не менять правила `Core`, `BoardGeometry`, контраст, цели ≥48 DIP, `settings.json`.
- После каждой задачи — сборка и затронутые тесты; в конце `check.ps1`, APK и живая проверка.

### Task A: Колесо уровня соперника 30 кю–5 дан

**Files:** новый `src/GoEngine.App/Controls/WheelPicker.cs` (и при необходимости стили в
`UiStyles.Controls.axaml`), `AiSetupViewModel.cs`, `AiSetupView.axaml(.cs)`, `ShellView.axaml.cs`
(передача доступности модели при необходимости), тесты `AiSetupViewTests`,
`AiSetupViewModelTests`, новые тесты контрола/разметки/headless.

- [ ] RED-тесты: в `AiSetupViewModel` список всех доступных уровней в порядке
  `RankCalibration.Ladder` (30 кю…5 дан), `SelectedLevelIndex`, `LevelLabel`, `LevelHint`,
  выбор любого уровня меняет `AiRankKyu` (включая −1 и −5), без модели доступны уровни
  `LevelChooser.Available`; в разметке одно колесо `LevelWheel` вместо четырёх кнопок.
- [ ] Реализовать `WheelPicker` без вложенного `ScrollViewer`: 5 строк × 48 DIP, центральный
  выбранный элемент, drag/tap/wheel/клавиатура, доводка, `AutomationProperties`, без
  перехвата внешней прокрутки; связать с `AiSetupViewModel`.
- [ ] Обновить подсказки для всех уровней (осмысленные, с текущим `LevelHint` для 4 старых).
- [ ] Сборка и точечные тесты/headless.

### Task B: Кнопка «Вернуть» после отмены

**Files:** `BoardView.axaml`, `BoardView.axaml.cs`, тесты `BoardViewTests`,
`TargetSizeMarkupTests`, `TargetsAndFocusHeadlessTests`, `BoardKeyboardHeadlessTests`,
`UndoTests`/модель при необходимости.

- [ ] RED-тесты: `RedoButton`/`MobileRedoButton` есть, видимы при `CanRedo`, скрыты в сети,
  после итога/новой партии/загрузки SGF; `OnRedoClick` вызывает `RedoAsync` и показывает
  подсказку; подписи `UndoHint`/`RedoHint` соответствуют реальным кнопкам.
- [ ] Добавить вторую строку действий в `ActionsCard`/`MobileActionBar`, проводку
  `WireButton`, видимость/`IsEnabled`, обновить `ApplyNetworkLayout`/`RefreshSummary`.
- [ ] Проверить, что доска не дёргается, а ряд из трёх кнопок остаётся 3-колоночным;
  обновить тесты целей/зазора/клавиатуры.
- [ ] Сборка и точечные тесты/headless.

### Task C: Fullscreen Android

**Files:** `src/GoEngine.App.Android/MainActivity.cs`, при необходимости
`Resources/values/styles.xml`, `AndroidManifest.xml`, тесты/док.

- [ ] Добавить `ApplyImmersiveFullscreen()` (API 30+ и legacy fallback), вызывать после
  `base.OnCreate`, в `OnResume`, `OnWindowFocusChanged(true)`; не смешивать с
  `DisplayEdgeToEdgePreference`/`IInsetsManager` без необходимости; безопасные `global::Android`.
- [ ] Проверить сборку Android-головы, установить APK, по `dumpsys window`/скриншоту
  убедиться, что нет статус-бара/навигационной панели, окно 1080×2388, кнопки доступны;
  проверить свайп-показ панелей и возврат fullscreen.
- [ ] При необходимости поправить нижние отступы/цели под жестовую зону; зафиксировать
  результат в `docs/08-known-issues.md`/`DECISIONS.md`.

### Task D: Стили кнопок, центрирование и ревизия экранов всех режимов

**Files:** `UiStyles.axaml`, `UiStyles.Controls.axaml`, `UiStyles.Mobile.axaml`,
`UiTheme.axaml` (если нужен токен), `ReviewView.axaml`, `SettingsView.axaml(.cs)`,
`UpdateBanner.axaml(.cs)`, `AppMenuView.axaml`, `BoardView.axaml` (пилюля/шторка),
`LoadingView.axaml`, `NetworkLobbyView.axaml`, `ProblemView.axaml`, `HomeView*`, `AboutView*`,
тесты стилей/headless.

- [ ] RED-тесты: эффективный `CornerRadius`/`BorderThickness` face у ролей не меняется в
  `:pointerover/:pressed/.selected/:checked`; `app-seg-btn` растянут и центрирован;
  `SettingsView` кнопки на телефоне одинаковой ширины и занимают колонки; `UpdateBanner`
  touch-класс работает; `ReviewView` иконочные кнопки круглые; `UiStyles.Mobile` не ломает
  desktop-радиусы.
- [ ] Внести системные правки стилей (единые радиусы/центрирование/концентрические
  сегменты/фокус без сдвига формы), убрать безусловные мобильные переопределения или
  scoped-ить их; исправить точечные экраны из аудита P1–P2.
- [ ] Проверить все экраны/режимы в обоих скинах: Desktop/телефон, Home, AiSetup, Game,
  Details/Settings, Result, Study, NetworkLobby, Glossary, Menu, About, Loading, Update,
  Confirm; исправить найденные дефекты центрирования/обрезки.
- [ ] Сборка и тесты.

### Task E: Финальный гейт, APK и живая приёмка

- [ ] `dotnet build src/GoEngine.sln --nologo` 0/0; три набора тестов; проверочные режимы;
  `--stress` при необходимости.
- [ ] Собрать debug APK с `-p:EmbedAssembliesIntoApk=true -p:AndroidFastDeploymentType=None`,
  скопировать в `artifacts/go-engine-debug.apk`; установить на `CTR-LX1`; проверить
  fullscreen, главную, колесо уровня 30 кю…5 дан, партию, ход/ответ, «Отмена» → «Вернуть»,
  «Подробности»/«Настройки», «Назад», «Меню»/скин, обучение/лобби/словарь/о программе.
- [ ] Обновить `docs/08-known-issues.md`/`DECISIONS.md`; приложить вывод команд и путь APK.

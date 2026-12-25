# Редизайн всей игры Го — два скина «Тёплый кедр» ↔ «Обсидиан и нефрит»: план внедрения

> **Статус (2026-12-25): выполнен в переработанном виде.** Исторический план оставлен как есть;
> фактическая реализация шла по плану `docs/superpowers/plans/2026-12-25-redesign-completion.md`
> (задачи 1–12, финальная задача 13 — документация и гейт; решения — `DECISIONS.md`, D-165),
> уточнения — `docs/superpowers/specs/2026-12-25-redesign-completion-design.md`. Что изменилось
> относительно текста ниже: «Подробности» и «Настройки» — оверлеи-карточки в `BoardView`
> (`DetailsOverlay`/`SettingsOverlay`), отдельных `BoardDetailsView`/`BoardSettingsView` нет;
> акцент Cedar — `#9A521A` (не `#B56625`, требование контраста ≥ 4.5:1), Obsidian — `#C8A45C`;
> радиусы 12/14/22/26/999, Display 38 (телефон 32), Eyebrow 11; минимальная цель нажатия
> осталась 48 DIP (D-158); `UpdateBanner` — модальная карточка 460, «О программе» — оверлей
> поверх нижней навигации; выбор оформления хранится в `theme.json` (`ThemeChoice`), материал
> доски — в `settings.json`; статус комнаты в лобби всегда «свободно · 1/2» (`RoomInfo` не
> передаёт занятость). Тело плана ниже не переписывалось; отметки выполнения — в
> `.superpowers/sdd/2026-12-25-redesign-completion/progress.md` (локальный журнал задачи).

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> (recommended) or superpowers:executing-plans to implement this plan task-by-task.
> Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Перенести концепцию `design/game-redesign-prototype.html` в приложение: единая
визуальная система на два скина (Cedar/Obsidian), главный экран «Во что будем играть?» с
четырьмя пунктами, отдельное окно настройки партии с ИИ, отдельные окна «Подробности» и
«Настройки» из активной игры, минималистичные элементы управления; Desktop и Android.

**Architecture:** Токены скинов — в `UiTheme.axaml` (`ThemeDictionaries`: Cedar — светлый,
Obsidian — тёмный; ключи семантические, без синих остатков). Скин выбирается через
`ThemeChoice`/`BoardMaterial` (`Auto` = по системной теме, явно — Cedar/Obsidian); доска
резолвит материал из выбранного скина. `HomeView` — сетка из 4 карточек. Новый экран
`AiSetupView` (настройка партии с ИИ) и `AiSetupViewModel`; `BoardView` — компактная панель,
кнопки «Подробности»/«Настройки» открывают `BoardDetailsView` и `BoardSettingsView`
(Desktop — окно, Android — шторка). Остальные виды (`NetworkLobbyView`, `LessonView`,
`ReviewView`, `ProblemView`, `GlossaryView`, `AppMenuView`, `AboutView`, `GameResultBanner`,
`LoadingView`, `UpdateBanner`) переводятся на общие стили `UiStyles*.axaml`.

**Tech Stack:** .NET 8 (C# 12), Avalonia 11.3.23, SkiaSharp 3.116.1, xUnit 2.9.3.

**Spec:** `docs/superpowers/specs/2026-12-24-whole-game-visual-redesign-design.md`
**Макеты:** `design/game-redesign-prototype.html`, `design/previews/game-*.png`

**Форма плана:** task-by-task, каждая задача — свой TDD-цикл.

## Global Constraints

- `backend.md`/`AGENTS.md`: русские XML-доки у публичных членов, `sealed`, file-scoped
  namespace, 4 пробела/Allman, `IReadOnlyList<T>`, без `async void`/`.Result`/`.Wait()`,
  без `DateTime.Now/UtcNow`, без логов в `Core`/`AI`, без сервис-локатора в видах/моделях,
  без новых пакетов, 0 предупреждений.
- Правила, состояние партии и счёт — только `Core`/`ViewModel`; виды и рендер ничего не считают.
- `BoardGeometry`, `PointAt`/`NearestPoint` (D-157), `CoordinateSizeRatio`/`CoordinatePlateRect`,
  `BoardGeometryTapTests` не меняются.
- `settings.json` обратно совместим: старые ключи читаются, неизвестные значения → «Авто».
- Доступность: цель ≥ 44 px (телефон 48), контраст ≥ 4.5:1, метки различаются формой и положением;
  `UiThemeContrastTests` не ослаблять.
- TDD: RED → минимальный код → GREEN → затронутые наборы; тесты не переписывать под зелёный.
- Коммиты не создавать и не пушить без отдельного указания владельца.
- Следовать макету; при расхождении приоритет у спецификации.

## Review Focus

1. **Скин перекрашивает всё:** переключение Cedar ↔ Obsidian меняет фон, поверхности, линии,
   текст, акцент, кнопки, карточки, окна и доску; в светлой теме нет синих остатков
   (`#1F62C4`, `#6CB6FF`, `#F3F5F9`, `#0B0F19` не встречаются в разметке и стилях).
2. **Главный экран:** «Во что будем играть?» и ровно четыре пункта — Партия с ИИ, Партия
   с другом, Обучение, Меню; каждый ведёт в свой раздел; на телефоне — столбец.
3. **Партия с ИИ:** отдельный экран настройки (размер доски, уровень, цвет, коми, подсчёт),
   значения сохраняются и применяются к новой партии; «Назад» возвращает на главный.
4. **Активная партия:** компактная панель; «Подробности» и «Настройки» открываются отдельными
   окнами (Desktop — модальное окно, Android — шторка), закрываются и возвращают в партию;
   партия при этом не сбрасывается.
5. **Обучение/лобби/словарь/меню/о-программе/результат/загрузка/обновление:** используют те же
   компоненты и скин; функциональность и существующие сценарии не теряются.
6. **Производительность/Android:** без новых пакетов, `--stress` в бюджете, 120 Гц — перерисовка
   только по `DrawingProperties` и во время анимации; тач-цели ≥ 48.

---

### Task 1: Токены скинов и общие стили

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Views/UiTheme.axaml`, `UiStyles.axaml`, `UiStyles.Controls.axaml`, `UiStyles.Mobile.axaml`
- Modify: `src/GoEngine.App/App.axaml` (акцент FluentTheme)
- Test: `src/GoEngine.App.Tests/Views/UiThemeContrastTests.cs` (новые пары), `UiThemeSkinTests.cs` (новый)

**Interfaces:**
- Produces: семантические ключи токенов Cedar/Obsidian (`AppBackgroundBrush`, `AppSurfaceBrush`,
  `AppSurfaceStrongBrush`, `AppLineBrush`, `AppTextBrush`, `AppMutedBrush`, `AppAccentBrush`,
  `AppAccentTextBrush`, `AppSecondaryBrush`, `AppChipBrush`, `AppChipTextBrush`, `AppDangerBrush`,
  `AppOkBrush`, `AppShadow*`); радиусы `AppRadiusSmall 12`, `Medium 14`, `Large 22`, `Panel 26`, `Pill 999`;
  типографика Display 38 / Title 22 / Body 14 / Caption 12 / Eyebrow 11; стили `app-card`, `app-segmented`,
  `app-seg-btn`, `app-chip`, `app-icon-btn`, `app-modal-card`, `app-sheet`.
- `AppAccentBrush` = `#B56625` в Cedar и `#C8A45C` в Obsidian; `AppAccentTextBrush` — `#FFF8EE` / `#17130B`.

- [ ] **Step 1: Написать падающие тесты токенов.** Проверить наличие ключей в обоих
  `ThemeDictionaries`, контраст текста/акцента ≥ 4.5:1, отсутствие старых синих hex в `UiTheme.axaml`,
  совпадение ключей Cedar и Obsidian.
- [ ] **Step 2: Запустить RED:** `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --nologo --filter "FullyQualifiedName~UiTheme"`.
- [ ] **Step 3: Реализовать токены и стили** по таблице из спецификации (значения — из
  `design/game-redesign-prototype.html`); обновить `ColorPaletteResources` в `App.axaml`.
- [ ] **Step 4: Запустить GREEN:** фильтр `UiTheme` + `dotnet build src/GoEngine.sln --nologo` — 0 предупреждений.

---

### Task 2: Главный экран «Во что будем играть?»

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Views/HomeView.axaml`, `HomeView.axaml.cs`
- Test: `src/GoEngine.App.Tests/Views/HomeViewTests.cs` (новый), `ShellNavigationTests`/`ShellStartTests` — по факту

**Interfaces:**
- Produces: `HomeView` — заголовок «Во что будем играть?», подзаголовок «Выберите, чем хотите
  заняться.», сетка 2×2 (Desktop) / столбец (Android): карточки `AiCard` («Партия с ИИ»),
  `NetworkCard` («Партия с другом»), `LessonCard` («Обучение»), `MenuCard` («Меню»);
  события/команды: ИИ → `ShowAiSetup()`, друг → `ShowNetworkLobby()`, обучение → `ShowLearn()`,
  меню → `ShowMenu()`.

- [ ] **Step 1: Написать падающие тесты.** В `HomeViewTests`: есть все четыре карточки с точными
  подписями; клик по каждой вызывает соответствующую команду; на узком экране карточки идут
  столбцом; стили карточек используют токены скина (нет синих hex).
- [ ] **Step 2: Запустить RED:** `dotnet test ... --filter "FullyQualifiedName~HomeViewTests"`.
- [ ] **Step 3: Реализовать разметку и команды** (можно временно вести «Партия с ИИ» в
  существующие настройки до Task 3).
- [ ] **Step 4: Запустить GREEN:** `HomeViewTests`, `ShellStartTests`, `ShellNavigationTests`; сборка 0 предупреждений.

---

### Task 3: Экран настройки партии с ИИ

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/GoEngine.App/Views/AiSetupView.axaml`, `AiSetupView.axaml.cs`
- Create: `src/GoEngine.App/ViewModels/AiSetupViewModel.cs`
- Modify: `src/GoEngine.App/ViewModels/ShellViewModel.cs` (раздел `AiSetup`), `ShellView.axaml`
- Modify: `src/GoEngine.App/Composition/AppComposition.cs`
- Test: `src/GoEngine.App.Tests/ViewModels/AiSetupViewModelTests.cs`, `Views/AiSetupViewTests.cs`

**Interfaces:**
- Produces: `AiSetupViewModel` со свойствами `BoardSize` (`BoardSize`/9/13/19), `Level`
  (`DifficultyLevel`), `PlayerColor` (чёрные/белые/случайно), `Komi` (`Komi`, 0–20 шаг 0.5),
  `Scoring` (японская/китайская), `StartCommand`, `BackCommand`; выбор предпросмотра доски
  (`PreviewMaterial` из скина); при «Начать партию» — существующий путь создания партии с
  выбранными параметрами.
- `ShellViewModel.Section` получает значение `AiSetup`; `ShellViewModel.ShowAiSetup()`.

- [ ] **Step 1: Написать падающие тесты.** Сегменты размера/уровня/цвета/коми/подсчёта меняют
  свойства; «Начать партию» создаёт партию с выбранными параметрами (9×9/13×13/19×19, уровень,
  цвет, коми, подсчёт); «Назад» возвращает на главный; предпросмотр меняет размер при выборе.
- [ ] **Step 2: Запустить RED:** `dotnet test ... --filter "FullyQualifiedName~AiSetup"`.
- [ ] **Step 3: Реализовать вид, модель представления и навигацию** по макету `ai-setup`
  (Desktop — превью + карточка, телефон — одна колонка).
- [ ] **Step 4: Запустить GREEN:** `AiSetupViewModelTests`, `AiSetupViewTests`, `ShellViewModelTests`,
  headless-навигация; сборка 0 предупреждений.

---

### Task 4: Активная партия, окна «Подробности» и «Настройки»

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Views/BoardView.axaml`, `BoardView.axaml.cs`, `MainWindow.axaml`
- Create: `src/GoEngine.App/Views/BoardDetailsView.axaml(.cs)`, `BoardSettingsView.axaml(.cs)`
- Modify: `src/GoEngine.App/ViewModels/MainViewModel.cs` (свойства окна подробностей/настроек)
- Modify: `src/GoEngine.App/ViewModels/ShellViewModel.cs` (настройки как экран/шторка)
- Test: `src/GoEngine.App.Tests/Views/BoardCompactPanelTests.cs`, `BoardDetailsViewTests.cs`,
  `BoardSettingsViewTests.cs`, `src/GoEngine.App.Headless.Tests/Headless/BoardModalWindowTests.cs`

**Interfaces:**
- Produces: в шапке `BoardView` — круглые кнопки `DetailsButton`, `SettingsButton`; модальные
  окна `BoardDetailsView` (статус, пары «поле—значение», предварительный счёт, switch
  «Показать территорию», «Закрыть») и `BoardSettingsView` (оформление Авто/Кедр/Обсидиан,
  звук, подсчёт, материал доски, «Отмена»/«Сохранить»); на Android — те же представления в
  шторках; действия партии — компактный ряд `Пас / Отмена / Территория` + карточка статуса.

- [ ] **Step 1: Написать падающие тесты.** Открытие/закрытие каждого окна не сбрасывает
  партию; смена оформления в окне настроек перекрашивает доску и интерфейс после «Сохранить»;
  «Отмена» откатывает; «Показать территорию» переключает отображение; на телефоне шторка
  занимает нижнюю часть экрана; шапка содержит обе кнопки.
- [ ] **Step 2: Запустить RED:** `dotnet test ... --filter "FullyQualifiedName~BoardCompactPanel|FullyQualifiedName~BoardDetails|FullyQualifiedName~BoardSettings"`.
- [ ] **Step 3: Реализовать компактную панель и окна** по макетам `game`, `details`, `settings`.
- [ ] **Step 4: Запустить GREEN:** новые тесты + `BoardViewTests`, `BoardView` headless
  (`BoardInputHeadlessTests`, `BoardFrameHeadlessTests`), `MainViewModelTests`; сборка 0 предупреждений.

---

### Task 5: Оформление в меню и настройках, единый скин

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Views/AppMenuView.axaml(.cs)`, `SettingsView.axaml(.cs)`
- Modify: `src/GoEngine.App/ViewModels/ShellViewModel.cs`, `MainViewModel.cs`, `AppSettings.cs`
- Test: `src/GoEngine.App.Tests/Views/AppMenuViewTests.cs`, `SettingsViewTests.cs`, `Services/SettingsTests.cs`

**Interfaces:**
- Produces: «Оформление» — сегмент `Авто / Тёплый кедр / Обсидиан и нефрит`; при `Auto`
  скин следует `ThemeChoice`/системной теме; явный выбор сохраняется в настройках
  (совместимо с `boardMaterial`), применяется ко всему приложению без перезапуска.

- [ ] **Step 1: Написать падающие тесты.** Выбор скина меняет `ThemeVariant`/токены;
  «Авто» при светлой теме = кедр, при тёмной = обсидиан; выбор сохраняется и переживает
  перезапуск; старый `settings.json` без ключа → «Авто»; неизвестное значение → «Авто».
- [ ] **Step 2: Запустить RED:** фильтр `AppMenuViewTests|SettingsViewTests|SettingsTests`.
- [ ] **Step 3: Реализовать сегмент «Оформление» и связку со скином.**
- [ ] **Step 4: Запустить GREEN:** фильтр + headless `ShellThemeTests`; сборка 0 предупреждений.

---

### Task 6: Остальные экраны в едином стиле

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `NetworkLobbyView.axaml(.cs)`, `LessonView.axaml(.cs)`, `ReviewView.axaml(.cs)`,
  `ProblemView.axaml(.cs)`, `GlossaryView.axaml(.cs)`, `AboutView.axaml(.cs)`, `AboutWindow.axaml(.cs)`,
  `GameResultBanner.axaml(.cs)`, `LoadingView.axaml(.cs)`, `UpdateBanner.axaml(.cs)`,
  `MainWindow.axaml(.cs)`, `ShellView.axaml(.cs)` (оверлеи подтверждений/меню)
- Test: существующие view-тесты + новые на отсутствие старых hex и наличие компонентов скина

**Interfaces:**
- Consumes: токены и стили Task 1, компоненты Task 2–5.
- Produces: единые шапки «← Название», карточки, сегменты, чипы, шторки и модальные окна на
  всех перечисленных экранах; без изменения поведения и текстов, кроме подписей по макету.

- [ ] **Step 1: Написать падающие тесты** на ключевые элементы каждого экрана (сетка лобби,
  вкладки обучения, строки словаря, секции меню/о программе, баннеры, кнопки результата).
- [ ] **Step 2: Запустить RED:** фильтр по затронутым view-тестам.
- [ ] **Step 3: Перевести экраны на общие стили** по макетам `network`, `learn-*`, `glossary`,
  `menu`, `about`, `result`, `loading`, `confirm`, `update`.
- [ ] **Step 4: Запустить GREEN:** все view-тесты, headless-наборы (`ShellNavigationHeadlessTests`,
  `ModalFocusHeadlessTests`, `StudyAccessibilityHeadlessTests`); сборка 0 предупреждений.

---

### Task 7: Интеграция, документация, общий гейт

**Recommended Skill:** `superpowers:verification-before-completion`

**Files:**
- Modify: `docs/03-application.md` (раздел оболочки/экранов/раскладки), при необходимости
  `docs/08-known-issues.md`, `DECISIONS.md` (D-xxx о скинах и экране настройки ИИ)

- [ ] **Step 1: Обновить документацию** по факту реализации.
- [ ] **Step 2: Полный гейт:** `dotnet build src/GoEngine.sln --nologo`, `dotnet test` трёх
  наборов, `pwsh -File check.ps1 -SkipStress`, `--stress`.
- [ ] **Step 3: Проверить контракты:** `git diff --check`; нет машинных путей; нет новых
  `PackageReference`; `BoardGeometry` и `BoardGeometryTapTests` не изменены; нет старых синих
  hex в `UiTheme.axaml`/`App.axaml`.
- [ ] **Step 4: Ручная проверка Desktop и Android:** главный экран, настройка ИИ, партия,
  окна подробностей/настроек, обучение, лобби, меню, результат — в обоих скинах, светлая/
  тёмная системная тема; отчёт с выводом команд.

## Критерии готовности

- [ ] Главный экран «Во что будем играть?» с четырьмя пунктами и переходами.
- [ ] Отдельный экран настройки партии с ИИ: размер, уровень, цвет, коми, подсчёт; значения работают.
- [ ] Из активной партии открываются отдельные окна «Подробности» и «Настройки»; панель компактная.
- [ ] Один выбор «Оформление» перекрашивает всю игру (Cedar ↔ Obsidian, «Авто» по теме).
- [ ] Все остальные экраны переведены на общий стиль, Desktop и Android.
- [ ] Сборка 0/0, все наборы тестов, `check.ps1 -SkipStress`, `--stress` зелёные; тесты не ослаблены.

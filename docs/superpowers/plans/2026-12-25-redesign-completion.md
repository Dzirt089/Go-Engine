# Доведение редизайна игры до макетов — план внедрения

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`)
> syntax for tracking. After EVERY task a separate mockup-compliance reviewer
> (`docs/superpowers/agents/mockup-reviewer.md`) checks the result against the mockups.

**Goal:** Довести все экраны и окна Go Engine до макетов `design/game-redesign-prototype.html`
и `design/previews/game-*.png`: структура, тексты, компоненты, Desktop/телефон, оба скина
Cedar/Obsidian — вместо перекраски старой разметки.

**Architecture:** Сначала общие токены и компоненты (`UiTheme.axaml`, `UiStyles*.axaml`),
затем экраны по одному: `SettingsView` → `HomeView` → `BoardView` (панель/шапка) → модалки
партии → `AiSetupView` → `AppMenuView` → `NetworkLobbyView` → обучение → `GlossaryView` →
`AboutView` → `LoadingView`/`UpdateBanner`/подтверждения. Каждый экран — отдельная задача
с TDD-циклом и проверкой макетов. Тексты и вычисления — в ViewModel/хелперах, не в XAML.

**Tech Stack:** .NET 8 (C# 12), Avalonia 11.3.23, SkiaSharp 3.116.1, xUnit 2.9.3.

**Spec:** `docs/superpowers/specs/2026-12-25-redesign-completion-design.md` (уточнения и
rulings), `docs/superpowers/specs/2026-12-24-whole-game-visual-redesign-design.md` (концепция),
`docs/superpowers/specs/2026-12-24-board-visual-redesign-design.md` (доска).

**Макеты:** `design/game-redesign-prototype.html`, `design/previews/game-*.png`.

**Форма плана:** task-by-task.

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
  `UiThemeContrastTests` не ослаблять. Ruling: минимальная цель нажатия остаётся 48 DIP (D-158).
- Внешний вид строго по макетам; при расхождении спецификация приоритетнее. Никаких старых
  синих hex (`#1F62C4`, `#6CB6FF`, `#F3F5F9`, `#0B0F19`) в разметке/стилях.
- Никакой «перекраски»: каждый экран получает структуру по макету, а не только новые цвета.
- Rulings из `2026-12-25-redesign-completion-design.md` обязательны: акцент Cedar `#9A521A`,
  Obsidian `#C8A45C`; радиусы 12/14/22/26/999; Display 38 (телефон 32), Eyebrow 11; новые
  токены и классы `app-segmented`, `app-seg-btn`, `app-icon-btn`, `app-modal-card`, `app-chip`,
  `app-eyebrow`; окна партии — оверлеи в `BoardView`; `UpdateBanner` — модальная карточка.
- TDD: RED → минимальный код → GREEN → затронутые наборы. Тест не переписывать под зелёный;
  обновление тестов, закрепляющих старый дизайн, — только в задаче, меняющей этот экран.
- Коммиты — только в локальную ветку плана `2026-12-25-redesign-completion`; push не делать.
- После каждой задачи — отдельный ревьюер макетов (`docs/superpowers/agents/mockup-reviewer.md`)
  обязан вынести `Вердикт по макету: PASS`; FAIL → исправление и повторная проверка.

## Review Focus

1. **Не перекраска:** у каждого экрана появились блоки макета (верхняя полоса, eyebrow, карточки,
   сегменты, чипы, нижние кнопки), а не только новые цвета старой разметки.
2. **Тексты и подписи:** заголовки, подсказки, кнопки, примечания совпадают с макетом/спекой
   (список — в задачах); проверяются тестом вида.
3. **Desktop и телефон:** раскладки переключаются (2 колонки/столбец, шторка снизу, скрытие
   предпросмотра), старые мобильные и десктопные копии не остаются рядом.
4. **Оба скина:** переключение Cedar/Obsidian перекрашивает весь экран, доску и модалки;
   в разметке нет hex-цветов.
5. **Сохранность поведения:** «Отмена»/«Сохранить», партия не сбрасывается, навигация и
   существующие сценарии работают; старые тесты обновлены осознанно, не ослаблены.

---

### Task 1: Токены, типографика и общие компоненты

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** capable

**Files:**
- Modify: `src/GoEngine.App/Views/UiTheme.axaml`, `UiStyles.axaml`, `UiStyles.Controls.axaml`, `UiStyles.Mobile.axaml`
- Test: `src/GoEngine.App.Tests/Views/UiThemeSkinTests.cs` (новый), `src/GoEngine.App.Tests/Services/UiThemeMetricsTests.cs`

**Interfaces:**
- Produces: в `UiTheme.axaml` в обоих `ThemeDictionaries` — `AppSurfaceStrongBrush`, `AppLineBrush`,
  `AppMutedBrush`, `AppAccentTextBrush`, `AppSecondaryBrush`, `AppChipBrush`, `AppChipTextBrush`,
  `AppOkBrush`, `AppSegmentedBgBrush`, `AppShadowModal`; значения: Light/Dark — `AppSurfaceStrongBrush`
  `#FFFCF6`/`#141B22`, `AppLineBrush` `#D9CBB6`/`#2A3540`, `AppMutedBrush` `#6B5B45`/`#A6B2B2`,
  `AppAccentTextBrush` `#FFF8EE`/`#17130B`, `AppSecondaryBrush` `#F3E9D8`/`#1E1C18`,
  `AppChipBrush` `#EFE4D0`/`#24221D`, `AppChipTextBrush` `#4A3925`/`#E3D4B4`, `AppOkBrush`
  `#2E6A43`/`#7FC08C`, `AppSegmentedBgBrush` `#EADFCB`/`#1A242D`, `AppShadowModal` `0 30 80 0 #66000000`.
- Produces: `AppRadiusSmall=12`, `AppRadiusMedium=14`, `AppRadiusLarge=22`, `AppRadiusPanel=26`,
  `AppRadiusPill=999`; `AppFontDisplay=38`, `AppFontEyebrow=11`, `AppFontDisplayMobile=32`.
- Produces стили в `UiStyles.axaml`/`UiStyles.Controls.axaml`: `Border.app-segmented`,
  `Button.app-seg-btn` (+ `ToggleButton.app-seg-btn`, `.selected`/`:checked` — фон `AppAccentBrush`,
  текст `AppAccentTextBrush`), `Button.app-icon-btn` (круглая, 48×48, `AppRadiusPill`),
  `Border.app-modal-card` (фон `AppSurfaceStrongBrush`, рамка `AppBorderBrush`, радиус `AppRadiusPanel`,
  `Padding="22,24"`, `BoxShadow=AppShadowModal`), `Border.app-chip` (фон `AppChipBrush`, радиус
  `AppRadiusPill`), `TextBlock.app-eyebrow` (11, SemiBold, `AppTextMutedBrush`).
- Modify: `Border.app-card` — `CornerRadius=AppRadiusLarge`; `Border.app-sheet` — верхние углы `26`
  (`CornerRadius="26,26,0,0"`); `Button.app-chip` — фон `AppChipBrush`, текст `AppChipTextBrush`,
  `CornerRadius=AppRadiusPill`.

- [x] **Step 1: Написать падающие тесты.** В `UiThemeSkinTests.cs` (читает `Views/UiTheme.axaml`
  и `Views/UiStyles*.axaml` из каталога сборки, как `UiThemeContrastTests`):
  `Скины_Содержат_Новые_Токены` (все 10 ключей есть в Light и Dark); `Радиусы_И_Типографика_По_Макету`
  (`AppRadiusSmall=12`, `Medium=14`, `Large=22`, `Panel=26`, `Pill=999`, `AppFontDisplay=38`,
  `AppFontEyebrow=11`); `Акценты_Скинов_Заданы_И_Контрастны` (Light `#9A521A`, Dark `#C8A45C`,
  `AppAccentTextBrush` есть); `Классы_Макета_Определены` (селекторы `Border.app-segmented`,
  `Button.app-seg-btn`, `Button.app-icon-btn`, `Border.app-modal-card`, `Border.app-chip`,
  `TextBlock.app-eyebrow`; `Border.app-card` использует `AppRadiusLarge`; `Border.app-sheet`
  содержит `26,26,0,0`); `В_Разметке_Нет_Старых_Синих_Цветов` (скан `Views/*.axaml` и
  `App.axaml` на `#1F62C4|#6CB6FF|#F3F5F9|#0B0F19`). В `UiThemeMetricsTests.cs` строку
  `Assert.Equal(Number(Desktop.RadiusSmall), Value("AppRadiusSmall"))` заменить на проверку
  `Value("AppRadiusSmall") == "12"` (дизайн-токен больше не равен метрике платформы).
- [x] **Step 2: Запустить RED:** `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --nologo --filter "FullyQualifiedName~UiTheme"` → падение новых проверок.
- [x] **Step 3: Реализовать токены и стили** по блокам Interfaces (значения и имена — буквально).
  `Border.app-card` — радиус `AppRadiusLarge`; не менять размеры целей 48 и не удалять старые токены.
- [x] **Step 4: Запустить GREEN:** фильтр `UiTheme` + `dotnet build src/GoEngine.sln --nologo` — 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src/GoEngine.App/Views src/GoEngine.App.Tests && git commit -m "feat(redesign): токены и общие компоненты по макетам"`.

---

### Task 2: SettingsView — секции и сегменты по макету `settings`

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** capable

**Files:**
- Modify: `src/GoEngine.App/Views/SettingsView.axaml(.cs)`, `SettingsWindow.axaml(.cs)`,
  `BoardView.axaml(.cs)` (заголовок «Настройки», `MaxWidth=440`), `MainWindow.axaml.cs`, `ShellView.axaml.cs`
- Test: `src/GoEngine.App.Tests/Views/SettingsViewTests.cs`, `BoardViewTests.cs` (связанные проверки)

**Interfaces:**
- Убрать `TabControl`/`TabItem`/`SelectGameTab`/`SelectScoringTab`; один `ScrollViewer` с секциями:
  `TextBlock.app-section` «Оформление» → `Border.app-segmented` с `Button.app-seg-btn`:
  `ThemeSystemButton` «Авто», `ThemeLightButton` «Тёплый кедр», `ThemeDarkButton` «Обсидиан»;
  подпись `ThemeCaption`: «Авто: светлая тема — кедр, тёмная — обсидиан».
  «Партия»: `SizeBox`, `LevelBox`, `ColorBox`, `KomiBox`, `SoundBox` (переключатель-пилюля
  `ToggleButton.app-switch`, цель ≥48), сегменты подсчёта `ScoringJapaneseButton` «Японская» /
  `ScoringChineseButton` «Китайская» и `ScoringHintText`. «Материал доски»: сегменты
  `MaterialAutoButton` «Как в оформлении», `MaterialCedarButton` «Кедр»,
  `MaterialObsidianButton` «Обсидиан». Внизу `CancelButton` (`app-ghost`) и `SaveButton` (`app-primary`).
- Produces: `SettingsView.ThemeChoice` (`ThemeChoice`, default `System`), событие
  `event EventHandler<ThemeChoice>? ThemeChanged` при клике по сегменту, `Initialize(AppSettings current,
  Func<BoardSize, bool>? modelAvailable = null, ThemeChoice? theme = null)`; статический помощник
  `SettingsView.ApplyThemeOnChange(SettingsView settings, ShellViewModel shell)` (подписка
  `ThemeChanged` → `shell.SelectTheme(theme)`); `BoardView.Settings` (internal, отдаёт `_settingsView`)
  и вызов помощника в `ShellView` после создания `GameArea`; в `MainWindow.OpenSettingsAsync`
  подписка на `dialog.Settings` через `Shell.Shell` (или `ApplyThemeOnChange`), откат темы по
  «Отмене»/крестику к снимку на входе.
- Сохранить `SettingsView.ApplyScoringRuleOnChange`, `Selected`, `Accepted`, `Cancelled`,
  `Collect`, `Accept`, `Cancel`, `SelectedScoringRule`.

- [x] **Step 1: Написать падающие тесты.** В `SettingsViewTests`: нет `TabControl`; есть секции
  «Оформление», «Партия», «Материал доски» (`app-section`); три кнопки темы с подписями и
  `ThemeChanged` даёт `Light`/`Dark`/`System`; подпись `ThemeCaption`; сегменты подсчёта дают
  `Japanese`/`Chinese` и событие `ScoringRuleChanged`; сегменты материала с подписями
  «Как в оформлении»/«Кедр»/«Обсидиан» и `Collect()` сохраняет выбор; `SoundBox` — `ToggleButton`,
  `Collect` учитывает; кнопки «Отмена»/«Сохранить» работают. Обновить старые тесты вкладок.
- [x] **Step 2: Запустить RED:** `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --nologo --filter "FullyQualifiedName~SettingsView"`.
- [x] **Step 3: Реализовать разметку/код и проводку темы** (см. Interfaces), обновить заголовок
  и ширину оверлея настроек в `BoardView` (`«Настройки»`, 440), `SettingsWindow` — 440.
- [x] **Step 4: Запустить GREEN:** `SettingsViewTests`, `BoardViewTests`, `SettingsTests`,
  `dotnet build src/GoEngine.sln --nologo` — 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src && git commit -m "feat(redesign): настройки — секции и сегменты по макету"`.

---

### Task 3: HomeView — верхняя полоса, eyebrow, карточки

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** capable

**Files:**
- Modify: `src/GoEngine.App/Views/HomeView.axaml(.cs)`, `ShellView.axaml(.cs)`
- Test: `src/GoEngine.App.Tests/Views/HomeViewTests.cs`, `HomeViewStyleTests.cs`

**Interfaces:**
- Верхняя полоса `HomeTopBar`: знак-камень (`Border`/`Path`), тексты `BrandTitle` «Go Engine»,
  `BrandSubtitle` «игра го», справа переключатель скина `SkinCedarButton` (AutomationProperties.Name
  «Тёплый кедр») / `SkinObsidianButton` («Обсидиан и нефрит») — круги-капли, и `HomeVersionText`
  из `AppVersion.Display`.
- Центр: `HomeEyebrow` (`app-eyebrow`) «Go Engine · игра го», заголовок `TitleText` с классом
  `app-title` (Display 38/32) «Во что будем играть?», `SubtitleText` «Выберите, чем хотите заняться.».
- Карточки: `AiCard`/`NetworkCard`/`LessonCard`/`MenuCard` с иконкой, названием, описанием
  13 px и круглой стрелкой-шевроном (`Border` с `CornerRadius=AppRadiusPill` + `Path`), hover —
  подъём тени (`AppShadowCard`→усиленная) и подчёркивание акцентом; сетка 2×2 / на телефоне столбец.
- Produces: событие `HomeView.ThemeRequested` (`EventHandler<ThemeChoice>`); `ShellView`
  подписывает и вызывает `Shell.SelectTheme(choice)` (Light для кедра, Dark для обсидиана).

- [x] **Step 1: Написать падающие тесты.** `HomeViewTests`: есть `HomeEyebrow` с текстом
  «Go Engine · игра го», `BrandTitle`/`BrandSubtitle`, `HomeVersionText` начинается с «Go Engine »;
  `TitleText` имеет класс `app-title` (а не локальный размер 28); у карточек есть круглая
  стрелка; клики по `SkinCedarButton`/`SkinObsidianButton` вызывают `ThemeRequested` с
  `ThemeChoice.Light`/`ThemeChoice.Dark`; 2×2/столбец сохранены. `HomeViewStyleTests`: карточки
  используют `AppRadiusLarge`, `AppShadowCard`, `AppAccentBrush`, нет hex.
- [x] **Step 2: Запустить RED:** фильтр `HomeView`.
- [x] **Step 3: Реализовать разметку, стили и проводку** (см. Interfaces); старые `home-title`
  заменить на общие токены/классы, тексты — по макету.
- [x] **Step 4: Запустить GREEN:** `HomeViewTests`, `HomeViewStyleTests`, `ShellStartTests`,
  `ShellViewModelTests`, build 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src && git commit -m "feat(redesign): главный экран по макету home"`.

---

### Task 4: Экран партии — верхняя полоса, компактная панель, телефонная карточка статуса

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** capable

**Files:**
- Modify: `src/GoEngine.App/Views/BoardView.axaml(.cs)`, `src/GoEngine.App/ViewModels/MainViewModel.cs`,
  `src/GoEngine.App/ViewModels/GameStatusLines.cs` (при необходимости), `src/GoEngine.App/Views/BoardLayoutRules.cs`
  (если правила ширины там), `ShellView.axaml(.cs)`
- Test: `src/GoEngine.App.Tests/Views/BoardViewTests.cs`, `DesktopLayoutTests.cs`, `BoardPanelLayout`-тесты

**Interfaces:**
- Desktop: верхняя полоса `GameTopBar` — кнопка «←» `BackToHomeButton` (выход к главному),
  по центру пилюля `TurnPillText` «Ход 42 · Чёрные», справа круглые `Button.app-icon-btn`
  `DetailsButton`/`SettingsButton` («Подробности»/«Настройки»). Доска 620–660, панель 300–320;
  правила `BoardLayoutRules`/`BoardPanelLayout` обновить и тесты `DesktopLayoutTests`.
- Панель из карточек `Border.app-card`: карточка хода (`TurnEyebrowText` «Партия с ИИ»,
  `TurnNumberText` «Ход 42», `TurnLineText` «● Чёрные ходят», чип `ClockChipText` «12:48»
  в `Border.app-chip`); карточка счёта (`BlackScoreText`/`WhiteScoreText` вида
  «Чёрные — 4 пленных · 32 территории», активная строка выделена); карточка действий
  `Пас` (app-primary), `Отмена`, `Территория` (app-action); подпись `GameMetaText`
  «9×9 · коми 5,5 · японская система»; статус сети при наличии.
- Телефон: шапка 58 px (`BackToHomeButton`, `MobileDetailsButton`, `MobileSettingsButton`),
  под доской `MobileStatusCard` (`MobileStatusLine` «Ход 42 · Чёрные · 12:48»,
  `MobileStatusSecondLine` «Коми 5,5 · 9×9 · Чёрные +4»), ряд действий из 3 кнопок
  Пас/Отмена/Территория; старую шторку-копию подробностей не дублировать.
- Produces: свойства `MainViewModel`: `TurnPillText`, `TurnNumberText`, `TurnHeadline`, `TurnLineText`,
  `BlackScoreText`, `WhiteScoreText`, `GameMetaText`, `MobileStatusLine`, `MobileStatusSecondLine`,
  `ActiveScoreColor` (или bool `IsBlackTurnActive`/`IsWhiteTurnActive`); вычисляются в модели
  из существующих данных партии; события/команды для `BackToHomeButton` → `Shell.ShowHome()`
  (через событие `BoardView`).

- [x] **Step 1: Написать падающие тесты.** `BoardViewTests`: есть `TurnPillText` «Ход N · Цвет»,
  карточки хода/счёта/действий с классами `app-card`, ровно 3 кнопки `Пас`/`Отмена`/`Территория`
  (без «Вернуть»), `GameMetaText` содержит «коми» и систему, чип часов, `BackToHomeButton`;
  телефонная `MobileStatusCard` с двумя строками; `DesktopLayoutTests` — панель 300–320, доска
  не шире 660; проверить, что старый ряд из 4 кнопок и старая строка счёта удалены.
- [x] **Step 2: Запустить RED:** фильтр `BoardView|DesktopLayout`.
- [x] **Step 3: Реализовать свойства модели, разметку и раскладку** по макету `game` (Desktop и
  телефон); обновить `BoardLayoutRules`, удалить/заменить старые блоки.
- [x] **Step 4: Запустить GREEN:** `BoardViewTests`, `DesktopLayoutTests`, headless `BoardInputHeadlessTests`,
  `BoardFrameHeadlessTests`, `MainViewModelTests`, build 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src && git commit -m "feat(redesign): экран партии — компактная панель и шапка по макету"`.

---

### Task 5: Модалки партии — «Подробности», «Настройки», «Результат», «Отменить партию?»

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** capable

**Files:**
- Modify: `src/GoEngine.App/Views/BoardView.axaml(.cs)`, `GameResultBanner.axaml(.cs)`,
  `src/GoEngine.App/ViewModels/MainViewModel.cs`
- Test: `src/GoEngine.App.Tests/Views/BoardViewTests.cs`, `GameResultBannerTests.cs`

**Interfaces:**
- «Подробности»: `Border.app-modal-card`, `MaxWidth=460`, заголовок «Подробности партии», ×;
  `DetailsStatusLine` «Партия идёт · Ход 42 · Чёрные ходят»; пары «поле — значение» `DetailsRows`
  (ход, коми, размер, уровень соперника, ваш цвет, система подсчёта); блок «Предварительный счёт»
  (`DetailsScoreTitle`, строки чёрных/белых с пленными, территорией, итогом, коми);
  примечание «Счёт предварительный — уточняется после отметки территории»; переключатель
  «Показать территорию» (`ToggleButton.app-switch`, доступен во время партии); внизу «Закрыть».
  Старый `DesktopDetailsPanel` и мобильная `SheetDetails`-копия удаляются.
- «Настройки»: `Border.app-modal-card`, `MaxWidth=440`, заголовок «Настройки», ×, встроенный
  `SettingsView` из Task 2; на Mobile — `bottom-sheet`; «Отмена»/«Сохранить» из SettingsView.
- «Результат»: `GameResultBanner` — `Border.app-modal-card`, `MaxWidth=440`, eyebrow
  `ResultEyebrow` «Партия завершена», `ResultHeadline` «Победа чёрных»/«Победа белых»/«Ничья»,
  `ResultScoreLine` «Чёрные 36 : 35,5 Белые», `ResultCaption` «Японская система · коми 5,5»,
  кнопки «Новая партия» (`app-primary`), «Разбор партии» (событие `ReviewRequested`),
  «Закрыть» (`app-ghost`); старые `ResumeButton`/`LeaveNetworkButton` не показывать в одиночной
  партии (сетевые действия — по необходимости).
- «Отменить партию?» (`AbortOverlay`): `Border.app-modal-card` `MaxWidth=400`, заголовок
  «Отменить партию?», текст «Текущая партия будет потеряна.», кнопки «Продолжить» (`app-primary`)
  и «Отменить партию» (`app-action danger`); Mobile — `bottom-sheet`.
- Produces в `MainViewModel`: `DetailsStatusLine`, `DetailsFieldRows` (IReadOnlyList пар), `ResultHeadline`,
  `ResultScoreLine`, `ResultCaption`; `GameResultBanner.ReviewRequested` и проводка в `ShellView`
  (открыть разбор — существующим путём; если разбор текущей партии недоступен, кнопка остаётся
  и поднимает событие).

- [x] **Step 1: Написать падающие тесты.** `BoardViewTests`: `DetailsDialog` имеет класс
  `app-modal-card` и `MaxWidth=460`, `DetailsStatusLine` содержит «Партия идёт · Ход», есть
  пары полей, блок «Предварительный счёт», примечание, переключатель «Показать территорию»;
  `SettingsDialog` `MaxWidth=440`, заголовок «Настройки»; `AbortDialog` содержит «Текущая партия
  будет потеряна.», кнопки «Продолжить»/«Отменить партию». `GameResultBannerTests`: eyebrow
  «Партия завершена», `ResultHeadline` по исходу, строка счёта, подпись, кнопки «Новая партия»,
  «Разбор партии», «Закрыть»; нет старых «Продолжить партию»/«Выйти из сетевой игры» в обычном
  результате. Проверить сохранение партии при открытии/закрытии.
- [x] **Step 2: Запустить RED:** фильтр `BoardView|GameResultBanner`.
- [x] **Step 3: Реализовать свойства модели и разметку модалок** по макетам `details`, `settings`,
  `result`, `confirm`; обновить `BoardViewTests`/`GameResultBannerTests` под новые тексты.
- [x] **Step 4: Запустить GREEN:** `BoardViewTests`, `GameResultBannerTests`, headless
  `ModalFocusHeadlessTests`, `BoardFrameHeadlessTests`, build 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src && git commit -m "feat(redesign): модальные окна партии по макетам"`.

---

### Task 6: AiSetupView — предпросмотр, шапка, «Случайно», телефонная раскладка

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** capable

**Files:**
- Modify: `src/GoEngine.App/Views/AiSetupView.axaml(.cs)`, `src/GoEngine.App/ViewModels/AiSetupViewModel.cs`,
  `ShellView.axaml(.cs)`
- Test: `src/GoEngine.App.Tests/Views/AiSetupViewTests.cs`, `ViewModels/AiSetupViewModelTests.cs`

**Interfaces:**
- Шапка `AiSetupHeader`: кнопка `AiSetupBackButton` «←» + `AiSetupTitle` «Партия с ИИ», справа
  `SkinCedarButton`/`SkinObsidianButton` (событие `ThemeRequested`, как в Home).
- Desktop: `Grid` 2 колонки — слева `PreviewHost` с `BoardControl x:Name="PreviewBoard"`
  (`Material` из текущего скина/настройки, размер из `BoardSize`) и подписью `PreviewCaption`
  «Предпросмотр · 9×9»; справа карточка `ai-card` («Настройка партии», поля как сейчас).
- Поля: размер 9/13/19, уровень 10 кю/5 кю/1 кю/1 дан + `LevelHintText` по выбранному уровню
  (тексты — из прототипа/спеки, например 10 кю — «Спокойная игра для начала»), цвет
  `BlackColorButton`/`WhiteColorButton`/`RandomColorButton` «Чёрные»/«Белые»/«Случайно»
  (с круглыми образцами камней; «Случайно» выбирает цвет при старте через инжектированный
  `Random`), коми степпер 0–20 шаг 0,5, подсчёт Японская/Китайская сегментами, внизу
  «Назад» (`app-ghost`) и «Начать партию» (`app-primary`).
- Телефон: `ApplyLayout` скрывает `PreviewHost`, одна колонка, кнопки внизу (как HomeView).
- Produces: `AiSetupViewModel` — `PlayerColorChoice` (Black/White/Random) или эквивалент,
  `LevelHint`, `PreviewSizeLabel`; конструктор/свойство `Random` для детерминированных тестов;
  `ThemeRequested`; при «Начать партию» случайный выбор фиксируется в `BuildSettings`.

- [x] **Step 1: Написать падающие тесты.** `AiSetupViewTests`: есть шапка с «←» и «Партия с ИИ»,
  кнопки скина поднимают `ThemeRequested`; Desktop — есть `PreviewBoard` и подпись
  «Предпросмотр · 9×9», смена размера меняет подпись/доску; телефон — `PreviewHost` скрыт,
  одна колонка; есть кнопки «Чёрные»/«Белые»/«Случайно». `AiSetupViewModelTests`: «Случайно»
  при старте даёт детерминированный цвет при заданном seed; `LevelHint` меняется с уровнем;
  `BuildSettings` корректен.
- [x] **Step 2: Запустить RED:** фильтр `AiSetup`.
- [x] **Step 3: Реализовать разметку, модель и раскладку** по макету `ai-setup`.
- [x] **Step 4: Запустить GREEN:** `AiSetupViewTests`, `AiSetupViewModelTests`, `ShellViewModelTests`,
  build 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src && git commit -m "feat(redesign): настройка партии с ИИ по макету ai-setup"`.

---

### Task 7: AppMenuView — карточка меню и сегмент «Оформление»

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** fast

**Files:**
- Modify: `src/GoEngine.App/Views/AppMenuView.axaml(.cs)`
- Test: `src/GoEngine.App.Tests/Views/AppMenuViewTests.cs`

**Interfaces:**
- Карточка по центру `MaxWidth=560`, заголовок «Меню» (`app-title`); секция «Оформление» —
  `Border.app-segmented` с `Button.app-seg-btn`: `ThemeAutoButton` «Авто», `ThemeCedarButton`
  «Тёплый кедр», `ThemeObsidianButton` «Обсидиан и нефрит»; подпись про авто.
- Строки-пункты `Button.app-menu-row` с шевроном: «О программе», «Словарь терминов», «Выход»
  (опасный текст); внизу `VersionText` «Go Engine …» и подпись «офлайн».
- Удалить старые секции «Экран» и «Партия с другом» и старые кнопки навигации.
- Produces: событие/команда «Словарь терминов» → `Shell.ShowGlossary()` (существующий путь);
  выбор темы по-прежнему `Shell.SelectTheme(...)`.

- [x] **Step 1: Написать падающие тесты.** `AppMenuViewTests`: есть три сегмента с подписями и
  клик даёт `System`/`Light`/`Dark`; есть строка «Словарь терминов», клик открывает словарь;
  внизу «офлайн»; нет строк «Экран» / «Партия с другом» / `HomeRow` / `GameModeRow`;
  `VersionText` начинается с «Go Engine ».
- [x] **Step 2: Запустить RED:** фильтр `AppMenuView`.
- [x] **Step 3: Реализовать разметку** по макету `menu`; обновить тесты.
- [x] **Step 4: Запустить GREEN:** `AppMenuViewTests`, `ShellStartTests`, build 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src && git commit -m "feat(redesign): меню по макету menu"`.

---

### Task 8: NetworkLobbyView — две карточки, чипы-звери, сегменты

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** capable

**Files:**
- Modify: `src/GoEngine.App/Views/NetworkLobbyView.axaml(.cs)`, `src/GoEngine.App/ViewModels/NetworkLobbyViewModel.cs`,
  `src/GoEngine.App/Models/NetworkAvatars.cs` (или где список зверей), `ShellView.axaml` (шапка «← Партия с другом»)
- Test: `src/GoEngine.App.Tests/Views/NetworkLobbyViewTests.cs`, связанные тесты модели лобби

**Interfaces:**
- Шапка «← Партия с другом» (в ShellView/виде); Desktop — 2 карточки `Border.app-card` рядом
  (max 460 каждая), телефон — столбец.
- «Создать комнату»: 8 чипов-зверей `Button.app-chip` (Лисица, Енот, Волк, Заяц, Сова, Барс,
  Медведь, Выдра — обновить `NetworkAvatars`), сегменты `9×9 / 13×13 / 19×19`, «Создать комнату»;
  после создания — код `KEDR-42` (формат `KEDR-{номер}`), «Отменить комнату»; панель запроса
  гостя «Енот просится в комнату» → «Пустить» (`app-primary`) / «Не сейчас» (`app-ghost`).
- «Комнаты рядом»: строки-карточки (зверь, размер, свободно/занято) с «Присоединиться»;
  пустое состояние «Никого рядом? Создай комнату слева — её увидят в этой сети.»;
  «Подключиться по адресу» раскрывает поля ручного адреса (вместо «Для взрослых: адрес и код»).

- [x] **Step 1: Написать падающие тесты.** `NetworkLobbyViewTests`: есть две карточки-создания/
  списка; 8 чипов с новыми именами и выбор меняет выбранного зверя; сегменты размера;
  после создания текст начинается с `KEDR-`; панель «… просится в комнату» и кнопки
  «Пустить»/«Не сейчас»; пустое состояние с текстом макета; ссылка «Подключиться по адресу».
- [x] **Step 2: Запустить RED:** фильтр `NetworkLobby`.
- [x] **Step 3: Реализовать разметку/модель** по макету `network`; сохранить протокол/логику комнат.
- [x] **Step 4: Запустить GREEN:** `NetworkLobbyViewTests` + тесты `NetworkLobbyViewModel`/сети,
  build 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src && git commit -m "feat(redesign): сетевое лобби по макету network"`.

---

### Task 9: Обучение — LessonView, ReviewView, ProblemView

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** capable

**Files:**
- Modify: `src/GoEngine.App/Views/LessonView.axaml(.cs)`, `ReviewView.axaml(.cs)`,
  `ProblemView.axaml(.cs)`, `ShellView.axaml(.cs)` (общая шапка «← Обучение» + сегменты)
- Test: `StudyLayoutTests.cs`, `ProblemViewTests.cs`, `ProblemVerdictBarTests.cs`,
  `ReviewPanelContentTests.cs`, `ReviewHeadlessTests.cs`

**Interfaces:**
- Общая шапка: кнопка «←» `StudyBackButton` и `Border.app-segmented` с `Button.app-seg-btn`
  `LessonsTab` «Уроки», `ReviewsTab` «Партии», `ProblemsTab` «Задачи» (вместо старых
  `StudySwitch`/верхних режимов на экране обучения).
- Панели — `Border.app-card`; Desktop доска слева, панель 320; телефон доска сверху, панель снизу.
- `LessonView`: eyebrow `LessonEyebrowText` «Урок N · …», заголовок, текст шага, точки-прогресс
  (`StepDots`), «Шаг N из M», кнопки `Подсказка` (`app-ghost`), `Назад`, `Заново` (`app-action`),
  `Далее` (`app-primary`).
- `ReviewView`: eyebrow «Разбор партии», заголовок «Партия №N», `CostText` «Цена хода 12,4»,
  `BestMoveText` «Лучший ход D4», «Дорогие ходы: E5 (−8,1)»-формат, полоса оценки, кнопки
  `Ещё раз`, `Экспорт SGF`, `Назад`/`Далее` (`app-primary`).
- `ProblemView`: eyebrow «Задача N · Категория», заголовок, цель, вердикт-чип (`Border.app-chip`:
  «Верно!» / «Пока не то»), кнопки `Подсказка` (`app-ghost`), `Отменить ход`, `Заново`,
  `Ещё задача` (`app-primary`).

- [x] **Step 1: Написать падающие тесты.** По каждому виду: шапка/сегменты, eyebrow, карточка
  панели, наличие/подписи кнопок; вердикт-чип в `ProblemView`; отсутствие старых
  `StudySwitch`/иконочных рядов без подписей. Обновить формулировки старых тестов, закреплявших
  старую разметку.
- [x] **Step 2: Запустить RED:** фильтр по затронутым view-тестам обучения.
- [x] **Step 3: Реализовать разметку/модель** по макетам `learn-lessons`, `learn-games`,
  `learn-problems`; не менять правила/логику задач.
- [x] **Step 4: Запустить GREEN:** все тесты обучения и headless `StudyAccessibilityHeadlessTests`,
  build 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src && git commit -m "feat(redesign): экраны обучения по макетам"`.

---

### Task 10: GlossaryView — поиск-пилюля, строки-карточки, чип урока

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** fast

**Files:**
- Modify: `src/GoEngine.App/Views/GlossaryView.axaml(.cs)`, `ShellView.axaml(.cs)` (шапка словаря)
- Test: `src/GoEngine.App.Tests/Views/GlossaryViewTests.cs`

**Interfaces:**
- Шапка: `app-icon` «←» + `app-title` «Словарь терминов» (в ShellView/виде).
- Строка поиска-пилюля `TextBox x:Name="SearchBox"` с Watermark «Поиск термина» и фильтрацией
  списка по термину/оригиналу/пояснению (фильтрация — в модели/коде вида без правил игры).
- Список: `VirtualizingStackPanel` сохранить; строки — карточки с разделителями (`app-card`
  или строка с линией), термин 16 SemiBold + оригинал, пояснение, чип «Урок N» (`Border.app-chip`).

- [x] **Step 1: Написать падающие тесты.** `GlossaryViewTests`: есть `SearchBox` с Watermark
  «Поиск термина»; ввод текста фильтрует список; у строки есть чип «Урок N»; виртуализация
  сохранена; заголовок «Словарь терминов» присутствует.
- [x] **Step 2: Запустить RED:** фильтр `GlossaryView`.
- [x] **Step 3: Реализовать разметку/фильтрацию** по макету `glossary`.
- [x] **Step 4: Запустить GREEN:** `GlossaryViewTests`, build 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src && git commit -m "feat(redesign): словарь терминов по макету glossary"`.

---

### Task 11: AboutView / AboutWindow — карточка «О программе»

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** fast

**Files:**
- Modify: `src/GoEngine.App/Views/AboutView.axaml(.cs)`, `AboutWindow.axaml(.cs)`, `ShellView.axaml(.cs)`
- Test: `src/GoEngine.App.Tests/Views/AboutViewTests.cs`, `AboutWindowHeadlessTests.cs`

**Interfaces:**
- Карточка `Border.app-modal-card` `MaxWidth=460` (в ShellView-оверлее) / окно-обёртка 460;
  знак-камень, `AboutTitle` «Go Engine {версия}», `AboutSubtitle` «Игра го · офлайн».
- Строки сведений: модели ИИ (`ModelsText`), логи (`LogsText`), кнопки «Проверить обновления»
  (`app-primary`), «Скопировать сведения о проблеме», «Открыть папку с логами»/«Поделиться
  логом»; статус обновления + тонкая полоса; сбой — чип-предупреждение (не красный блок);
  «Закрыть» (`app-ghost`). Удалить «Открыть Issues»/старую строку «Версия: …» и «Скачать и
  установить» (заменить на «Обновить сейчас» при установке).

- [x] **Step 1: Написать падающие тесты.** `AboutViewTests`: `AboutTitle` начинается с
  «Go Engine », `AboutSubtitle` = «Игра го · офлайн»; есть `ModelsText`, `LogsText`,
  кнопки «Проверить обновления», «Скопировать сведения о проблеме», «Открыть папку с логами»/
  «Поделиться логом», «Закрыть»; нет кнопки «Открыть Issues»; сбой отображается чипом;
  карточка использует `app-modal-card`.
- [x] **Step 2: Запустить RED:** фильтр `About`.
- [x] **Step 3: Реализовать разметку/тексты** по макету `about`.
- [x] **Step 4: Запустить GREEN:** `AboutViewTests`, `AboutWindowHeadlessTests`, build 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src && git commit -m "feat(redesign): окно о программе по макету about"`.

---

### Task 12: LoadingView, UpdateBanner и подтверждения выхода

**Recommended Skill:** `superpowers:test-driven-development`
**Tier:** capable

**Files:**
- Modify: `src/GoEngine.App/Views/LoadingView.axaml(.cs)`, `UpdateBanner.axaml(.cs)`,
  `ShellView.axaml(.cs)`, `App.axaml.cs` (статус загрузки), `UpdateViewModel.cs` (при необходимости)
- Test: `LoadingViewTests.cs`, `UpdateBannerTests.cs`, `ShellNavigationHeadlessTests.cs`

**Interfaces:**
- `LoadingView`: знак-камень по центру, «Go Engine», подпись «игра го», тонкая полоса прогресса,
  статус по умолчанию «Загрузка моделей…» (и в рантайме `App.axaml.cs`), подсказка в одну строку.
- `UpdateBanner`: `Border.app-modal-card` `MaxWidth=460`, eyebrow «Обновление», кнопка ×,
  заголовок «Доступна версия X», статус, полоса, кнопки «Позже» (`app-ghost`) и
  «Обновить сейчас» (`app-primary`); убрать «Отмену».
- Подтверждения выхода в `ShellView` («Выйти из игры?», «Выйти из сетевой игры?»): карточки
  `Border.app-modal-card` `MaxWidth=400`, кнопки в стиле макета `confirm` (primary — остаться/
  продолжить, danger — выйти); на Mobile bottom-sheet.

- [x] **Step 1: Написать падающие тесты.** `LoadingViewTests`: есть знак-камень, «Go Engine»,
  «игра го», статус «Загрузка моделей…», полоса. `UpdateBannerTests`: `app-modal-card`,
  eyebrow «Обновление», кнопка × закрывает, кнопки «Позже»/«Обновить сейчас», нет «Отмены».
  `ShellNavigationHeadlessTests`: подтверждения выхода используют `app-modal-card`.
- [x] **Step 2: Запустить RED:** фильтр `LoadingView|UpdateBanner`.
- [x] **Step 3: Реализовать разметку/тексты** по макетам `loading`, `update`, `confirm`.
- [x] **Step 4: Запустить GREEN:** `LoadingViewTests`, `UpdateBannerTests`, headless-наборы,
  build 0 предупреждений.
- [x] **Step 5: Коммит:** `git add -A src && git commit -m "feat(redesign): загрузка, обновление и подтверждения по макетам"`.

---

### Task 13: Документация, полный гейт, итоговая проверка макетов

**Recommended Skill:** `superpowers:verification-before-completion`
**Tier:** capable

**Files:**
- Modify: `docs/03-application.md`, `docs/08-known-issues.md` (если нужно), `DECISIONS.md` (D-xxx),
  `docs/superpowers/plans/2026-12-24-whole-game-visual-redesign.md` (отметки фактического состояния)

- [x] **Step 1: Обновить документацию** по факту: экраны, токены, классы, окна-оверлеи.
- [x] **Step 2: Полный гейт:** `dotnet build src/GoEngine.sln --nologo`; три набора тестов;
  `pwsh -File check.ps1 -SkipStress`; `--stress`. При падении старых тестов — осознанно
  обновить их в задаче-владельце или зафиксировать причину.
- [x] **Step 3: Контракты:** `git diff --check`; нет машинных путей; нет новых `PackageReference`;
  `BoardGeometry`/`BoardGeometryTapTests` не изменены; старых синих hex нет.
- [x] **Step 4: Итоговая проверка макетов** отдельным ревьюером (`docs/superpowers/agents/mockup-reviewer.md`)
  по всем экранам и превью; закрыть замечания.
- [x] **Step 5: Ручная проверка Desktop и Android:** главный экран, настройка ИИ, партия,
  подробности/настройки, обучение, лобби, словарь, меню, о программе, результат, загрузка,
  обновление — в обоих скинах; отчёт с выводом команд. Живой Android-обход зафиксирован как
  ручная проверка в `docs/08-known-issues.md` (п. 5).
- [x] **Step 6: Коммит:** `git add -A docs && git commit -m "docs(redesign): итоги доведения редизайна до макетов"`.

## Критерии готовности

- [x] Все экраны и окна соответствуют макетам (структура, тексты, компоненты), Desktop и телефон.
- [x] Один выбор «Оформление» перекрашивает всю игру (Cedar ↔ Obsidian, «Авто» по теме).
- [x] Нет старых синих hex, старых вкладок/ComboBox/рядов из 4 кнопок/баннеров 420 на целевых экранах.
- [x] Сборка 0/0, три набора тестов, `check.ps1 -SkipStress`, `--stress` зелёные; тесты не ослаблены.
- [x] Каждая задача получила `Вердикт по макету: PASS` от отдельного ревьюера макетов.

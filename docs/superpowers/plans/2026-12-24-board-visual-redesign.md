# Редизайн доски Го — псевдо-3D и два материала: план внедрения

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Внедрить в `BoardRenderer`/`BoardControl` псевдо-3D-оформление доски и два материала («Тёплый кедр» и «Обсидиан и нефрит») без изменения геометрии, хит-тестов и без новых пакетов.

**Architecture:** Палитра и материал вынесены в `GoEngine.App/Rendering` (`BoardMaterial`, `BoardPalette`, `BoardPalettes`). `BoardRenderer.Draw` получает материал и признак тёмной темы, рисует объём слоями SkiaSharp и по умолчанию ведёт себя как раньше (Cedar, плоская геометрия). `BoardControl` получает свойство `Material` (в `DrawingProperties`) и разрешает `Auto` по фактической теме. `AppSettings`/`SettingsView`/`MainViewModel` хранят и прокидывают выбор материала; `BoardView` привязывает его к доске.

**Tech Stack:** .NET 8 (C# 12), Avalonia 11.3.23, SkiaSharp 3.116.1, xUnit 2.9.3.

**Spec:** `docs/superpowers/specs/2026-12-24-board-visual-redesign-design.md`

**Форма плана:** task-by-task (последовательные задачи, каждая с собственным TDD-циклом).

## Global Constraints

- `backend.md`/`AGENTS.md` обязательны: русские XML-доки у публичных членов, `sealed`, file-scoped namespace, 4 пробела/Allman, `IReadOnlyList<T>`, без `async void`/`.Result`/`.Wait()`, без `DateTime.Now/UtcNow`, без логов в `Core`/`AI`, без сервис-локатора в видах/моделях, без новых пакетов, 0 предупреждений.
- Геометрия и хит-тесты не меняются: `BoardGeometry`, `PointAt`/`NearestPoint` с допуском 1/3 клетки (D-157), `BoardGeometryTapTests`, headless-ввод, `CoordinateSizeRatio`/`CoordinatePlateRect`/`BoardLayoutRules.CoordinatesFit`.
- Правила/состояние/счёт — только `Core`/`ViewModel`; рендерер ничего не считает и не логирует.
- TDD: RED (тест падает по ожидаемой причине) → минимальный код → GREEN → затронутые наборы. Тест не переписывать под зелёный без разбора.
- Пиксельные проверки существующих тестов обновлять осознанно (по палитре/свойству), не ослаблять смысл проверок.
- Коммиты не создавать и не пушить без отдельного указания владельца; работать в рабочей копии, не выходить за список файлов задачи.
- Следовать прототипу и палитрам из `design/board-redesign-prototype.html` и `design/previews/*.png`; при расхождении приоритет у спецификации.

## Review Focus

1. **Хит-тесты и координаты не сдвинулись:** тап/перетаскивание/клавиатурный курсор по-прежнему попадают в те же пересечения при любом материале и любом масштабе; тенями/бликами нельзя смещать камни, линии и подписи координат.
2. **Совместимость существующих вызовов:** `BoardRenderer.Draw` с прежними аргументами компилируется и рисует Cedar; `CoordinateSizeRatio`/`CoordinatePlateRect` неизменны; `BoardDrawOperation` передаёт параметры без сдвига позиционных аргументов.
3. **Перерисовка при смене материала/темы:** `MaterialProperty` есть в `DrawingProperties`; смена материала и смена `ActualThemeVariant` при `Auto` увеличивают `RenderRequests`/`InvalidateVisual`, кадр обновляется; при `BoardDrawOperation.Equals => false` не появляется устаревший кэш.
4. **Читаемость на обоих материалах:** чёрные/белые/нефритовые камни, сетка, координаты, последний ход, территория, мёртвые и подсказка различимы на Cedar и Obsidian; зелёная подсветка формы не даёт ложных зелёных пикселей на нефрите (тесты с явным материалом).
5. **Производительность/Android:** нет `SKBitmap`/`SKSurface`/`BlurMaskFilter` на кадр и на каждый камень; нет новых пакетов; `--stress` держит прирост управляемой памяти < 4 МБ; таймер анимации 16 мс работает только пока анимация активна.
6. **Настройки и тема:** старый `settings.json` без `boardMaterial` даёт `Auto`; неизвестное/мусорное значение — `Auto`; выбор `Cedar`/`Obsidian` сохраняется и переживает круговорот; `Auto` в светлой теме → Cedar, в тёмной → Obsidian.

---

### Task 1: Материал и палитры

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/GoEngine.App/Rendering/BoardMaterial.cs`
- Create: `src/GoEngine.App/Rendering/BoardPalette.cs`
- Test: `src/GoEngine.App.Tests/Rendering/BoardPaletteTests.cs`

**Interfaces:**
- Produces: `BoardMaterial : Enumeration` — статические `Auto`, `Cedar`, `Obsidian`, `All` (по образцу `ThemeChoice`), значения 1/2/3, имена `Auto`/`Cedar`/`Obsidian`.
- Produces: `BoardPalette` — `sealed record` с `SKColor`-свойствами палитры: `Board`, `BoardLight`, `BoardDark`, `Grid`, `GridHighlight`, `Star`, `Coordinate`, `CoordinatePlate`, `FrameLight`, `FrameDark`, `SurfaceLight`, `SurfaceDark`, `Grain`, `BlackCore`, `BlackMid`, `BlackEdge`, `BlackRim`, `BlackHighlight`, `WhiteCore`, `WhiteMid`, `WhiteEdge`, `WhiteOutline`, `WhiteHighlight`, `StoneShadow`, `LastMove`, `LastMoveGlow`, `Hover`, `Hint`, `TerritoryWhite`, `TerritoryBlack`, `DeadOnBlack`, `DeadOnWhite`, `ShapeGlow`, `ShapeGlowBad`, `Badge`, `Neutral`, `WinHighlight`, `LossHighlight`, `DrawHighlight`, `KeyboardCursor`, `KeyboardCursorOutline`.
- Produces: `BoardPalettes.Cedar`, `BoardPalettes.Obsidian`; `BoardPalettes.Resolve(BoardMaterial material, bool darkTheme)` — `Cedar` при `Cedar` или `(Auto && !darkTheme)`, `Obsidian` при `Obsidian` или `(Auto && darkTheme)`.
- Значения цветов — из спецификации и `design/board-redesign-prototype.html` (Cedar: поле `#EEC98C → #E1B36D → #D19D54`, рамка `#C98A46/#A56A2F/#7D4A1D`, сетка `#3B2A17`/кант `#FAE2B8`, камни как в палитре прототипа; Obsidian: поле `#232D35 → #182026 → #10161B`, рамка `#26313A/#172027/#080C0F`, сетка `#CCAB68`, нефрит `#F8FAF0 → #DCE6D2 → #B9CBB8`).

- [x] **Step 1: Написать падающие тесты палитр.** В `BoardPaletteTests.cs`: `Resolve(Auto, dark:false) == BoardPalettes.Cedar`; `Resolve(Auto, dark:true) == BoardPalettes.Obsidian`; явные `Cedar`/`Obsidian` не зависят от `darkTheme`; `Enumeration.TryFromName<BoardMaterial>("Obsidian")` находит материал, неизвестное имя → `null`; `BoardMaterial.All` содержит три значения; для каждой палитры проверить контраст: `Board` светлее `BlackCore`/темнее `WhiteCore` по относительной яркости; `Grid` и `Coordinate` отличимы от `Board` (Δ по каналам/контраст ≥ 3:1); `LastMove` отличается от `Board` и камней; `Hint`, `DeadOnBlack`, `DeadOnWhite` отличимы от соответствующих камней. Тест на отсутствие `SKBitmap`/новых пакетов не нужен.
- [x] **Step 2: Запустить RED:** `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --nologo --filter "FullyQualifiedName~BoardPaletteTests"` → ошибки компиляции/`Assert` из-за отсутствия типов.
- [x] **Step 3: Реализовать `BoardMaterial` и `BoardPalette`/`BoardPalettes`.** `BoardMaterial` — по образцу `ThemeChoice` (`All` как `IReadOnlyList<BoardMaterial>`); палитры — константы `SKColor` из прототипа; XML-доки на русском на всех публичных членах.
- [x] **Step 4: Запустить GREEN:** тот же фильтр — все тесты `BoardPaletteTests` зелёные; `dotnet build src/GoEngine.sln --nologo` — 0 предупреждений.

---

### Task 2: Псевдо-3D в `BoardRenderer`

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Rendering/BoardRenderer.cs`
- Test: `src/GoEngine.App.Tests/Rendering/BoardMaterialRenderTests.cs` (новый)
- Modify: `src/GoEngine.App.Tests/Rendering/BoardPreviewRenderTests.cs`, `BoardCoordinateRenderTests.cs`, `BoardMarkRenderTests.cs`, `BoardShapeGlowRenderTests.cs` (только где изменился цвет/порог по палитре).

**Interfaces:**
- Consumes: `BoardMaterial`, `BoardPalette`, `BoardPalettes.Resolve` из Task 1.
- Produces: в конец сигнатуры `BoardRenderer.Draw(...)` добавляются именованные параметры `BoardMaterial material = BoardMaterial.Auto, bool darkTheme = false`; все существующие аргументы и их порядок не меняются.
- Новые приватные методы/шаги рисования: `DrawBoardBackground`, `DrawBoardFrame`, `DrawGrain`, `DrawGrid` (с кантом), `DrawStones` (тень → основа-градиент → контур → блик), `DrawLastMove` (кольцо со свечением); `DrawTerritory`/`DrawDeadMarks`/`DrawHint`/`DrawCoordinates`/`DrawKeyboardCursor`/`DrawOutcomeFrame`/`DrawPreviewStone`/`DrawShapeGlow`/`DrawShapeBadges` берут цвета из `palette`.
- Никаких изменений `BoardGeometry`/`PointAt`/`NearestPoint`/`CoordinateSizeRatio`/`CoordinatePlateRect`.
- Кэш: статические/readonly `SKPaint`/`SKShader` не создаются на каждый камень; градиенты создаются один раз на вызов `Draw` (на кадр), без `SKBitmap`/`SKSurface` и без `BlurMaskFilter`.

- [x] **Step 1: Написать падающие тесты.** В `BoardMaterialRenderTests.cs` (рендер на `SKBitmap`/`SKSurface` как в существующих render-тестах):
  - `Draw` без новых аргументов и с `material: BoardMaterial.Cedar` даёт различающиеся кадры по сравнению с `material: BoardMaterial.Obsidian` (PNG/пиксели не равны);
  - `Auto` + `darkTheme: false` совпадает с `Cedar`, `Auto` + `darkTheme: true` совпадает с `Obsidian`;
  - на Cedar в центре пустого поля/камня пиксели соответствуют градиентной палитре (например, центр чёрного камня темнее его края/блик в верхней левой четверти светлее; у камня есть тень `StoneShadow` ниже-справа); на Obsidian — свои значения (нефрит светлее фона, тёмный камень темнее фона);
  - геометрия не изменилась: вызов `BoardGeometry.Fit(...)` и `PointAt`/`NearestPoint` в тесте до/после остаются прежними (тест использует существующий `BoardGeometryTapTests` как регрессию);
  - смена материала меняет PNG, а маркеры (`lastMove`, территория, мёртвые, подсказка) остаются видимыми на обоих материалах.
  Для существующих тестов: `BoardPreviewRenderTests`, `BoardCoordinateRenderTests`, `BoardMarkRenderTests`, `BoardShapeGlowRenderTests` — зафиксировать явный `material: BoardMaterial.Cedar` там, где порог завязан на старую палитру, и обновить ожидаемые цвета/пороги по новым токенам без ослабления смысла (смысл: камень/метка видимы и отличимы от фона).
- [x] **Step 2: Запустить RED:** `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --nologo --filter "FullyQualifiedName~BoardMaterialRenderTests"` → ошибка компиляции (нет параметров `material`/`darkTheme`) / падение новых проверок.
- [x] **Step 3: Реализовать слои в `BoardRenderer`.** Добавить параметры в конец `Draw`, резолвить палитру, заменить константы цветов на `palette.*`; добавить фон/рамку/волокна/градиентную сетку/тени/блики/кольцо последнего хода; камни — градиент+контур+блик+тень; сохранить порядок и геометрию, использовать `SKShader.CreateRadialGradient`/`CreateLinearGradient` один раз на кадр; никаких новых пакетов.
- [x] **Step 4: Запустить GREEN:** новый фильтр + все `Rendering`-тесты (`dotnet test ... --filter "FullyQualifiedName~Rendering|FullyQualifiedName~BoardFrameRenderTests"`), затем `dotnet build src/GoEngine.sln --nologo` — 0 предупреждений.

---

### Task 3: `BoardControl.Material` и разрешение `Auto` по теме

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Controls/BoardControl.cs`
- Test: `src/GoEngine.App.Tests/Controls/BoardControlMaterialTests.cs` (новый; если тесты контрола в другом namespace — следовать существующему)
- Test: `src/GoEngine.App.Tests/Views/BoardControlRenderRegistrationTests.cs` (существующий рефлексивный тест должен пройти)
- Test: `src/GoEngine.App.Headless.Tests/Headless/BoardFrameHeadlessTests.cs` (добавить проверку перерисовки при смене материала)

**Interfaces:**
- Consumes: `BoardMaterial`, `BoardPalettes`, `BoardRenderer.Draw(..., material, darkTheme)` из Task 1/2.
- Produces: `BoardControl.MaterialProperty` (`StyledProperty<BoardMaterial>`, default `BoardMaterial.Auto`) + CLR `Material`; `MaterialProperty` включён в `BoardControl.DrawingProperties`; `BoardDrawOperation` получает поле `Material` и передаёт `BoardRenderer.Draw(..., material: Material, darkTheme: isDarkTheme)` именованными аргументами.
- `BoardControl` определяет тему через `TopLevel.GetTopLevel(this)?.ActualThemeVariant == ThemeVariant.Dark` (Avalonia 11.3; событие смены варианта на `TopLevel`/`Application` подписывает `OnAttachedToVisualTree` и отписывает в `OnDetachedFromVisualTree`, в обработчике `InvalidateVisual()` и `RenderRequests++`).

- [x] **Step 1: Написать падающие тесты.** Проверка через `BoardControl`/headless: установка `Material = BoardMaterial.Obsidian` увеличивает `RenderRequests` и меняет PNG/пиксели по сравнению с `Cedar`; `Material` по умолчанию = `Auto`; рефлексивный тест `Все_Свойства_Доски_Зарегистрированы_Для_Перерисовки` требует наличия `MaterialProperty` в `DrawingProperties`; при `Auto` и тёмной теме рендер совпадает с Obsidian, при светлой — с Cedar (для проверки темы использовать `Application.Current.RequestedThemeVariant`/headless-сессию; если headless не даёт сменить вариант — проверить `BoardPalettes.Resolve` и факт вызова перерисовки через явное `Material`). Существующие тесты регистрации и счётчика `RenderRequests` не ослабевать.
- [x] **Step 2: Запустить RED:** `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --nologo --filter "FullyQualifiedName~BoardControl"` → падение/ошибка компиляции из-за отсутствия `MaterialProperty`.
- [x] **Step 3: Реализовать свойство и проброс.** Добавить `MaterialProperty`/`Material`, внести в `DrawingProperties`, добавить поле в `BoardDrawOperation`, пробросить `material`/`darkTheme` в `BoardRenderer.Draw`; подписка на смену темы с перерисовкой; не менять `PointAt`/`EmptyPointNear`/`BoardGeometry.Fit` и не трогать `Equals => false`.
- [x] **Step 4: Запустить GREEN:** `BoardControlMaterialTests`, `BoardControlRenderRegistrationTests`, `BoardGeometryTapTests`, headless `BoardFrameHeadlessTests`/`BoardInputHeadlessTests` — зелёные; сборка 0 предупреждений.

---

### Task 4: Настройка материала в `AppSettings`, `SettingsView` и `BoardView`

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Services/AppSettings.cs`
- Modify: `src/GoEngine.App/ViewModels/MainViewModel.cs`
- Modify: `src/GoEngine.App/Views/BoardView.axaml`, `src/GoEngine.App/Views/BoardView.axaml.cs`
- Modify: `src/GoEngine.App/Views/SettingsView.axaml`, `src/GoEngine.App/Views/SettingsView.axaml.cs` (и `SettingsWindow`/разметку, если она дублирует поля)
- Test: `src/GoEngine.App.Tests/Services/SettingsTests.cs`
- Test: `src/GoEngine.App.Tests/Views/SettingsViewTests.cs`
- Test: `src/GoEngine.App.Tests/ViewModels/MainViewModelAsyncTests.cs` или новый `MainViewModelBoardMaterialTests.cs`
- Test: `src/GoEngine.App.Headless.Tests/Headless/BoardFrameHeadlessTests.cs` (привязка материала)

**Interfaces:**
- Consumes: `BoardMaterial`, `BoardPalettes`, `BoardControl.MaterialProperty`.
- Produces:
  - `AppSettings`: `[JsonPropertyName("boardMaterial")] public string BoardMaterial { get; set; } = nameof(GoEngine.App.Rendering.BoardMaterial.Auto);` + `ToBoardMaterial()` через `Enumeration.TryFromName<GoEngine.App.Rendering.BoardMaterial>(...) ?? BoardMaterial.Auto`; в `From(..., bool soundEnabled = true, BoardMaterial? material = null)` — необязательный последний параметр, записывающий `material?.Name ?? nameof(BoardMaterial.Auto)`. Старый JSON без ключа и неизвестное имя дают `Auto`; `ToJson`/`Parse` сохраняют круговорот.
  - `MainViewModel.BoardMaterial` (`BoardMaterial`), уведомление при `RememberSettings`/`ApplyChosenSettings*`/`NotifyAll`; материал не входит в условие пересоздания партии (`BoardSize`/`PlayerColor`/`Komi`).
  - `BoardView.axaml`: `Material="{Binding BoardMaterial}"` на `BoardControl` (компилируемая привязка); `BoardView`/`SettingsView`: `BoardMaterialBox` с вариантами «Авто (по теме)», «Тёплый кедр», «Обсидиан и нефрит», `Selected`/`Accepted` сохраняют выбор; применение к `Board` сразу после «Сохранить»; отмена настроек откатывает материал вместе с остальными полями.
- Для `ProblemView`/`LessonView`/`ReviewView` материал остаётся `Auto` (тема) — без изменения их контрактов.

- [x] **Step 1: Написать падающие тесты.** `SettingsTests`: JSON без `boardMaterial` → `ToBoardMaterial() == Auto`; `"boardMaterial":"Obsidian"` → `Obsidian`, неизвестное → `Auto`; круговорот `Cedar`/`Obsidian` (`Assert.Equal(settings, SettingsStore.Load(...))`); `From(..., material: BoardMaterial.Obsidian)` сохраняет `Obsidian`. `SettingsViewTests`: выбор `Obsidian` в `BoardMaterialBox` и `Accepted` отдаёт `Obsidian`; тексты/варианты соответствуют трём значениям. `MainViewModelBoardMaterialTests`: `BoardMaterial` меняется после `RememberSettings`/`ApplyChosenSettings`, партия не пересоздаётся при смене только материала. Headless: изменение `BoardMaterial` у ViewModel обновляет `BoardControl.Material` и увеличивает `RenderRequests`.
- [x] **Step 2: Запустить RED:** `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --nologo --filter "FullyQualifiedName~BoardMaterial|FullyQualifiedName~SettingsTests|FullyQualifiedName~SettingsViewTests"` → падение/ошибка компиляции из-за отсутствующего ключа/свойства/привязки.
- [x] **Step 3: Реализовать хранение, UI и привязку.** Добавить поле и методы `AppSettings`, свойство `MainViewModel.BoardMaterial` и уведомления, `ComboBox`/пункты в `SettingsView`, привязку в `BoardView.axaml`; проверить сохранение/отмену и отсутствие пересоздания партии; обновить точные `Assert.Equal` в `SettingsViewTests` только по факту новых подписей.
- [x] **Step 4: Запустить GREEN:** новые тесты, `SettingsTests`, `SettingsViewTests`, `BoardViewTests`, `MainViewModelAsyncTests`, headless `BoardFrameHeadlessTests` — зелёные; сборка 0 предупреждений.

---

### Task 5: Интеграция, документация и общий гейт

**Recommended Skill:** `superpowers:verification-before-completion`

**Files:**
- Modify: `docs/03-application.md` (или соответствующий раздел о настройках/виде — кратко про материалы доски), при необходимости `PROJECT.md`/`docs/08-known-issues.md` — только если факты требуют.
- Проверка: `src/GoEngine.App.Desktop/Diagnostics/RenderSamples.cs`/режим `--render` — при необходимости прогнать и визуально посмотреть; тесты не ослаблять.

**Interfaces:**
- Consumes: задачи 1–4.
- Produces: рабочее приложение с материалами доски и подтверждённый гейт.

- [ ] **Step 1: Проверить `--render`/`--render-anim`** (если режим есть и доступен без окна): убедиться, что рендер по умолчанию и с явным материалом не падает; PNG визуально соответствуют Cedar/Obsidian.
- [x] **Step 2: Полный гейт:** `dotnet build src/GoEngine.sln --nologo` (0 предупреждений), `dotnet test src/GoEngine.Tests/GoEngine.Tests.csproj --no-build --nologo`, `dotnet test src/GoEngine.App.Tests/GoEngine.App.Tests.csproj --no-build --nologo`, `dotnet test src/GoEngine.App.Headless.Tests/GoEngine.App.Headless.Tests.csproj --no-build --nologo`, `pwsh -File check.ps1 -SkipStress`, `--stress`.
- [x] **Step 3: Проверить неизменность ключевых контрактов:** `git diff --check`; поиск машинных путей; в диффе нет изменений `BoardGeometry`/`BoardGeometryTapTests`, нет новых `PackageReference`, нет `SKBitmap`/`SKSurface`/`BlurMaskFilter` в новых путях рендера.
- [x] **Step 4: Отчёт:** изменённые файлы, команды с выводом (RED/GREEN по задачам), что не проверено (реальное Android-устройство/120 Гц, ручная визуальная оценка владельцем) и что осталось внешним ограничением.

## Критерии готовности

- [x] `BoardMaterial`/`BoardPalette`/`BoardPalettes` и оба материала работают; `Auto` следует теме.
- [x] `BoardRenderer` рисует псевдо-3D слои, `BoardGeometry` и хит-тесты не изменены.
- [x] `BoardControl.Material` есть в `DrawingProperties`, перерисовка при смене материала/темы подтверждена тестами.
- [x] Старый JSON настроек совместим; выбор материала сохраняется и применяется в `BoardView`.
- [x] Сборка 0/0, три набора тестов, `check.ps1 -SkipStress` и `--stress` зелёные; пиксельные тесты обновлены осознанно, не ослаблены.

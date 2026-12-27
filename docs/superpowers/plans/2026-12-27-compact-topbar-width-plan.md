# План: компактная шапка партии — запас ширины пилюле хода

> Спека: `docs/superpowers/specs/2026-12-27-compact-topbar-width-design.md`. База: `8a05ce4`.
> Сборки/тесты — последовательно (AGENTS.md §14).

1. `src/GoEngine.App/Views/BoardView.axaml`:
   - `Border.game-topbar.compact` Padding `12,0` → `8,0`;
   - стили отступов: `Border.game-topbar Button.app-icon-btn.game-topbar-action` и
     `Border.game-topbar Grid.game-topbar-pill-host` → `Margin 8,0,0,0`; для `.compact` → `4,0,0,0`;
   - классы `game-topbar-action` у `DetailsButton`/`SettingsButton`/`GameMenuButton`,
     `game-topbar-pill-host` у `TurnPillHost`; локальные `Margin="8,0,0,0"` удалить.
2. `src/GoEngine.App.Tests/Views/TargetSizeMarkupTests.cs`: проверки отступов кнопок шапки —
   по стилям (8/4, без локального Margin); новый тест расчёта 108 ≥ 98 + 10 DIP.
3. `src/GoEngine.App.Headless.Tests/Headless/TargetsAndFocusHeadlessTests.cs`: комментарий
   про Linux-шрифты (98 DIP) в тесте 360 dp; утверждение не ослабляется.
4. `src/GoEngine.App.Headless.Tests/Headless/ButtonShapeHeadlessTests.cs`: зазор круглых
   кнопок компактной шапки 8 → 4 с пояснением.
5. Проверки: `dotnet build src\GoEngine.sln` (0/0); TestRunner (`TEMP`/`TMP` =
   `artifacts\test-temp`): `TargetsAndFocusHeadlessTests`, `ButtonShapeHeadlessTests`,
   `BoardViewTests`, `TargetSizeMarkupTests`, полный `GoEngine.App.Headless.Tests` (161).
6. Отчёт: раздел «Фикс после CI (Linux, пилюля 360dp)» в
   `.superpowers\sdd\2026-12-26-rustore-ux-overhaul\final-fixes-report.md`.
7. Коммит локально: `fix(game): компактная шапка оставляет запас ширины пилюле хода на широких шрифтах`.

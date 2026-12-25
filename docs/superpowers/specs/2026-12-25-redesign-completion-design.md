# Доведение редизайна игры до макетов — уточнения и решения

**Дата:** 2026-12-25
**Статус:** принято владельцем как основание для плана `2026-12-25-redesign-completion.md`
**Основание:** аудит кода после коммита `2ea92e1` («редизайн всей игры — скины…»): коммит
перекрасил старую разметку токенами, но не перестроил экраны по макетам.

## Что проверено в коде (кратко)

- Сделано: палитры Light/Dark (Cedar/Obsidian), старые синие hex убраны, 4 карточки Home,
  базовая форма AiSetup, оверлеи подробностей/настроек в партии, выбор скина в меню,
  псевдо-3D материалы доски.
- Не сделано по макетам: `SettingsView` (остались вкладки), `HomeView` (нет верхней полосы,
  eyebrow, Display), `AiSetupView` (нет предпросмотра, «Случайно», шапки), экран партии
  (нет компактной панели-карточек и верхней полосы), модалки (старые панели/баннеры 420),
  `AppMenuView` (старые секции), `NetworkLobbyView`, `LessonView`, `ReviewView`, `ProblemView`,
  `GlossaryView`, `AboutView/AboutWindow`, `LoadingView`, `UpdateBanner`, подтверждения выхода.
- Общие стили: нет `app-segmented`, `app-seg-btn`, `app-icon-btn`, `app-modal-card`, `app-eyebrow`;
  `AppFontDisplay=28`, `AppRadiusSmall=8`, `app-card` радиус 14, `app-sheet` 22.

## Решения (rulings)

Спека `2026-12-24-whole-game-visual-redesign-design.md` — главный документ; при расхождении
с ней макета прототипа приоритет у спецификации. Ниже зафиксированы решения для мест, где
спецификация противоречит себе, коду или существующим тестам доступности.

1. **Акцент Cedar — `#9A521A`, Obsidian — `#C8A45C`.** Значение `#B56625` из табл. токенов
   даёт контраст 4.19:1 к `#FFFCF6` (ниже порога 4.5:1); `#9A521A` даёт ≈5.4:1. Критерий
   доступности важнее значения в таблице. `AppOnAccentBrush`/`AppAccentTextBrush` —
   `#FFF8EE` / `#17130B`.
2. **Радиусы:** `AppRadiusSmall=12`, `AppRadiusMedium=14`, `AppRadiusLarge=22`,
   `AppRadiusPanel=26`, `AppRadiusPill=999`. Карточки `app-card` — `AppRadiusLarge` (22),
   модальные карточки `app-modal-card` — `AppRadiusPanel` (26), шторка снизу — 26 сверху.
3. **Цели нажатия:** сохраняем минимальную цель 48 DIP (D-158, существующие тесты, Android);
   макетные высоты 40–46 реализуются визуально (отступы/типографика), но `MinHeight`/`MinWidth`
   интерактивных элементов не ниже 48. Требование доступности ≥44/48 строже пиксельной высоты.
4. **Типографика:** `AppFontDisplay=38` (телефон — `AppFontDisplayMobile=32`), `AppFontEyebrow=11`
   (uppercase задаётся текстом в разметке, стиль `TextBlock.app-eyebrow`), Title 22, Heading 20,
   Subtitle 16, Body 14, Caption 12, Action 13.
5. **Новые токены (оба скина):** `AppSurfaceStrongBrush`, `AppLineBrush`, `AppMutedBrush`,
   `AppAccentTextBrush`, `AppSecondaryBrush`, `AppChipBrush`, `AppChipTextBrush`, `AppOkBrush`,
   `AppSegmentedBgBrush`, `AppShadowModal`. Старые имена (`AppSurfaceAltBrush`, `AppOnAccentBrush`,
   `AppTextMutedBrush`…) не удаляются.
6. **Общие классы:** `Border.app-segmented`, `Button.app-seg-btn` (и `ToggleButton.app-seg-btn`),
   `Button.app-icon-btn`, `Border.app-modal-card`, `Border.app-chip`, `TextBlock.app-eyebrow`.
   `Border.app-sheet` — верхние углы 26.
7. **Окна «Подробности»/«Настройки»** остаются оверлеями внутри `BoardView` (отдельная спека
   Task 4 от 2026-12-24), отдельных `BoardDetailsView`/`BoardSettingsView` не создаём.
8. **`UpdateBanner`** — по прототипу: модальная карточка с eyebrow «Обновление», заголовком,
   статусом, полосой и кнопками «Позже» / «Обновить сейчас» (спека называет «баннер поверх
   шапки»; прототип и превью показывают карточку — следуем прототипу).
9. **Коммиты** — только в локальную ветку плана `2026-12-25-redesign-completion`; push не делать.
10. **Запрет «перекраски»:** задача считается выполненной только после проверки отдельным
    агентом-ревьюером макетов (`docs/superpowers/agents/mockup-reviewer.md`): структура, тексты,
    элементы, Desktop/телефон, оба скина.

## Вне рамок

- Новые экраны, не описанные в спеке; Figma; новые пакеты; изменение правил игры и геометрии доски.

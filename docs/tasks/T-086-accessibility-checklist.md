# T-086, фаза D5 — чек-лист базового уровня Game Accessibility Guidelines

Дата: 2026-12-15. Ветка `task/T-086-game-quality-and-interop`, HEAD `4cbb9c3` (фаза D — `150734e`, D5 — `abfb926`; далее документы, стабилизация флаков CI и шаг 1 перепроверки).
Задача: `docs/tasks/T-086-game-quality-and-interop.md`, D5 (строки 244–249).
Спека: `docs/superpowers/specs/2026-12-15-t086-d-accessibility-design.md`.
План: `docs/superpowers/plans/2026-12-15-t086-d-accessibility.md`.

**Источник списка.** Список базовых (Basic) пунктов получен 2026-12-15 через `webfetch`
со страницы <https://gameaccessibilityguidelines.com/full-list/>. По определению сайта,
Basic — «Easy to implement, wide reaching and apply to almost all game mechanics».
Всего на странице 31 запись уровня Basic в шести категориях; часть записей повторяется
в разных категориях (текстовое оформление, размер шрифта, крупные цели) — они приведены
на своих местах со ссылкой «см. выше», а не выброшены. Intermediate и Advanced в этом
документе **не** отмечены как сделанные: внизу отдельно перечислено, что из продвинутого
не делалось.

**Обозначения статусов:**
- **сделано** — есть код и/или автоматическая проверка; ручная проверка диктором, если она
  не проводилась, указана отдельно;
- **сделано (не применимо)** — пункт неприменим к приложению по существу (например, нет VR,
  нет речи); это отметка о неприменимости, а не скрытая «галочка»;
- **отложено** — не сделано, причина указана; в фазу E или отдельную задачу.

## Сводка

| Категория | Basic-пунктов | сделано | сделано (не применимо) | отложено |
|---|---:|---:|---:|---:|
| Моторика (Motor) | 7 | 3 | 1 | 3 |
| Восприятие (Cognitive) | 7 | 6 | 0 | 1 |
| Зрение (Vision) | 7 | 5 | 2 | 0 |
| Слух (Hearing) | 4 | 2 | 2 | 0 |
| Речь (Speech) | 1 | 1 | 0 | 0 |
| Общее (General) | 5 | 2 | 0 | 3 |
| **Итого записей** | **31** | **19** | **5** | **7** |

Примечание: строки-повторы между категориями (Vision: «Use simple clear text formatting»,
«Use an easily readable default font size», «Ensure interactive elements… large and well
spaced») отмечены тем же статусом, что и исходный пункт, поэтому в сумме учитываются
дважды — как и на странице GAG. Уникальных пунктов — 28.

---

## Motor (Control / mobility) — Basic

| № | Пункт GAG | Статус | Что сделано / причина «отложено» |
|---|---|---|---|
| M1 | Include an option to adjust the game speed | **отложено** | Настройки темпа и скорости анимации камней нет. Го пошаговое: обязательного темпа ходов нет, игрок сам решает, когда ходить; при этом есть часы партии (`GameClock`, режим `--clock` в `docs/05-development.md`) и 90-секундный таймер сети в сетевой партии (`MainViewModel.Network.cs`), а также одноразовая анимация камня. Настройка скорости анимации/темпа — отдельная задача, в объём D не входила. |
| M2 | Include toggle/slider for any haptics | **сделано (не применимо)** | В приложении нет виброотклика (`haptic`/`vibrat` в `src/GoEngine.App` и `GoEngine.App.Android` не встречаются), отключать нечего. Если гаптика появится — нужен переключатель. |
| M3 | Ensure interactive elements / virtual controls are large and well spaced, particularly on small or touch screens | **сделано** | D3, `150734e`, `D-158`: минимум 48 DIP для интерактивных элементов, зазор 8 DIP между соседними целями (`UiStyles.Controls.axaml`, `UiStyles.axaml`, `UiStyles.Mobile.axaml`, `UiTheme.axaml`, виды `SettingsView`/`ProblemView`/`LessonView`/`ReviewView`/`NetworkLobbyView`/`ShellView`/`AppMenuView`/`BoardView`). Тесты: `TargetSizeMarkupTests`, `TargetsAndFocusHeadlessTests`. Осознанные исключения (`D-158`): пересечения доски (смягчены допуском тапа `D-157`), подложка `Button.app-backdrop`, ручка шторки меню. |
| M4 | Include an option to adjust the sensitivity of controls | **отложено** | Настройки чувствительности нет; допуск попадания фиксирован 1/3 клетки (`BoardGeometry.TapToleranceRatio`, `D-157`, `10ab7fb`). Настройка порога чувствительности в объём T-086 не входила. |
| M5 | Ensure that all areas of the user interface can be accessed using the same input method as the gameplay | **сделано** | D1, `10ab7fb`: `BoardControl` — `Focusable`/`IsTabStop`, `CursorPoint`, стрелки двигают курсор в границах доски, Enter/Space ставят камень; пас и отмена — обычные кнопки, доступные по Tab + Enter/Space (`BoardControl.cs`, `BoardView.axaml`, `BoardView.axaml.cs`). Headless-тесты: `BoardKeyboardHeadlessTests`. Ручная проверка диктором не проводилась: TalkBack на телефоне не установлен, Narrator на Windows доступен, ручная озвучка не выполнялась (см. раздел ниже, `D-159`). |
| M6 | Ensure controls are as simple as possible, or provide a simpler alternative | **сделано** | Один тап ставит камень; прощающий тап `D-157` прощает неточность; клавиатурная альтернатива `D1`; обязательных «клик + перетаскивание» нет (`D-159`). |
| M7 | Allow controls to be remapped / reconfigured | **отложено** | Перенастройка управления явно вынесена из T-086 (`docs/tasks/T-086-game-quality-and-interop.md`, §4.3). Клавиши и тап фиксированы. |

## Cognitive (Thought / memory / processing information) — Basic

| № | Пункт GAG | Статус | Что сделано / причина «отложено» |
|---|---|---|---|
| C1 | Avoid flickering images and repetitive patterns | **отложено** | В коде нет мерцающих элементов и циклических анимаций (анимация камня одноразовая), но живая визуальная проверка на экране не проводилась — владелец не разрешал запуск на рабочей машине (`D-159`). Проверка — в фазу E. |
| C2 | Allow players to progress through text prompts at their own pace | **сделано** | Переходы в уроках и задачах — по кнопке, без автоперехода и таймеров (`LessonViewModel`/`LessonSession`, `ProblemView`); ход в партии игрок подтверждает сам. |
| C3 | Include interactive tutorials | **сделано** | Встроенные уроки: 12 уроков `src/GoEngine.Problems/Lessons/go-01.json`…`go-12.json`, `LessonView`/`LessonViewModel`/`LessonSession` с интерактивными шагами. Не входили в объём T-086; живьём не проверялись. |
| C4 | Use simple clear language | **сделано** | Интерфейс на русском, короткие подсказки у полей настроек (`SettingsView.axaml`: `LevelHintText`, `KomiHintText`, `ColorHintText`, `NewGameHintText`), подсказка клавиш доски (`BoardView.axaml.cs`: `BoardHelpText`). Оговорка: экспертной проверки и тестирования с пользователями не было. |
| C5 | Allow the game to be started without the need to navigate through multiple levels of menus | **сделано** | Главный экран: плитки «Партия с ИИ», «Партия с другом», «Обучение» (`HomeView.axaml`) — старт в один клик. |
| C6 | Use simple clear text formatting | **сделано** | Единые стили текста (`UiStyles.axaml`, `UiStyles.Controls.axaml`, ресурсы `AppFontBody`/`AppFontNav`), без декоративных шрифтов. Оговорка: с пользователями не проверялось. |
| C7 | Use an easily readable default font size | **сделано** | Размеры кегля заданы ресурсами темы (`UiTheme.axaml`, `UiStyles.axaml`) и сверяются с метриками платформы (`UiThemeMetricsTests.Кегли_Совпадают_С_Метриками_Платформы`). Изменение размера шрифта — Advanced, не делалось. |

## Vision — Basic

| № | Пункт GAG | Статус | Что сделано / причина «отложено» |
|---|---|---|---|
| V1 | Provide high contrast between text/UI and background | **сделано** | Светлая и тёмная темы (`UiTheme.axaml`), контраст пар «текст/фон» и «текст на акценте» проверяется `UiThemeContrastTests` (норма контраста, опасный цвет, текст на акценте). Отдельного режима повышенной контрастности нет (это Intermediate). |
| V2 | Use simple clear text formatting | **сделано** | Повтор C6 — см. выше. |
| V3 | Use an easily readable default font size | **сделано** | Повтор C7 — см. выше. |
| V4 | Avoid VR simulation sickness triggers | **сделано (не применимо)** | Приложение не VR; доска и экраны — двумерный интерфейс. |
| V5 | If the game uses field of view (3D engine only), set an appropriate default for the expected viewing environment | **сделано (не применимо)** | 3D-движка и поля зрения нет; интерфейс 2D. |
| V6 | Ensure no essential information is conveyed by a fixed colour alone | **сделано** | Маркер курсора клавиатуры — четыре угловые скобки с контрастной обводкой, отличим от наведения формой (`BoardRenderer`, `BoardCursorRenderTests`); фокус — рамка 2 DIP плюс цвет, а не только цвет (`TargetSizeMarkupTests`, `TargetsAndFocusHeadlessTests`); выбранный элемент чипов, меню и навигации озвучен словами «выбрано»/«не выбрано» (`AutomationProperties.ItemStatus`, `D-148`, `D-159`); звук ходов дублирует визуальную анимацию. Режим для дальтоников не делался (§4.3 задачи). |
| V7 | Ensure interactive elements / virtual controls are large and well spaced, particularly on small or touch screens | **сделано** | Повтор M3 — см. выше (`D-158`, `150734e`). |

## Hearing — Basic

| № | Пункт GAG | Статус | Что сделано / причина «отложено» |
|---|---|---|---|
| H1 | If any subtitles / captions are used, present them in a clear, easy to read way | **сделано (не применимо)** | Видео, озвученной речи и субтитров в приложении нет. |
| H2 | Ensure no essential information is conveyed by sounds alone | **сделано** | Единственный звук — короткий стук камня вместе с анимацией хода; отключается флажком «Звук ходов» (`SettingsView.axaml`, `SoundBox`). Обязательная информация дублируется визуально (доска, подписи, состояние). |
| H3 | Provide separate volume controls or mutes for effects, speech and background / music | **сделано** | Отдельный выключатель эффектов есть — «Звук ходов»; фоновой музыки и речи нет, разделять нечего. |
| H4 | Provide subtitles for all important speech | **сделано (не применимо)** | Речи и озвучки в приложении нет. |

## Speech — Basic

| № | Пункт GAG | Статус | Что сделано / причина «отложено» |
|---|---|---|---|
| S1 | Ensure that speech input is not required, and included only as a supplementary / alternative input method | **сделано** | Голосовой ввод не требуется и не используется; управление — тап, мышь, клавиатура (`D1`, `D2`). |

## General — Basic

| № | Пункт GAG | Статус | Что сделано / причина «отложено» |
|---|---|---|---|
| G1 | Solicit accessibility feedback | **отложено** | Формы или канала обратной связи по доступности в приложении нет; в объём T-086 не входило. |
| G2 | Ensure that all settings are saved / remembered | **сделано** | Настройки партии, темы и звука сохраняются в JSON (`SettingsStore`/`Settings`, `ThemeStore`; существующие тесты хранилищ и настроек). |
| G3 | Provide details of accessibility features in-game | **отложено** | Раздела «Доступность» в приложении нет; сведения о возможностях — только в этом документе и отчёте `T-086-report.md`. |
| G4 | Provide details of accessibility features on packaging and/or website | **отложено** | Упаковка/сайт/витрина выпуска не входят в T-086; описание есть только в репозитории (`docs/tasks/`). |
| G5 | Offer a wide choice of difficulty levels | **сделано** | 10 уровней `Kyu30`…`Dan5` (`DifficultyLevel.cs`), измеренная сила и раскладка `D-154`/`D-155`, выбор уровня в настройках партии (`SettingsView.axaml`, `LevelBox`). |

---

## Ручная проверка диктором (Narrator / TalkBack)

**Статус: ручная проверка диктором не выполнялась; на Android проверена только разметка
доступности** (`D-159`, коммит `150734e`; клавиатурная часть доски — `D-157`, коммит `10ab7fb`).

- **Android (ADB-перепроверка 2026-12-15, телефон владельца HUAWEI CTR-LX1, Android 12, API 31,
  1080×2388, 480 dpi):** Google TalkBack на телефоне не установлен (`pm list packages` по
  talkback/accessibility/marvin — 0). Настройки доступности не менялись:
  `enabled_accessibility_services=null`, `accessibility_enabled=0`, `touch_exploration_enabled=0`.
  Найдена штатная служба Huawei `com.bjbyhd.screenreader_huawei/.ScreenReaderService` (12.0.0.342),
  отключена — это не TalkBack. Разметка доступности доски 9×9 подтверждена в дампе:
  `text="Доска 9×9, ход чёрных"`, `content-desc="Стрелки двигают курсор, Enter или пробел ставят
  камень."`. Реальная озвучка TalkBack не проверялась (службы нет).
- **Windows Narrator:** `C:\Windows\System32\Narrator.exe` (10.0.26100.10248) доступен;
  ручная проверка озвучивания десктоп-интерфейса человеком не выполнялась.
- Артефакты: `artifacts/android-reverify/talkback-*.txt`, `artifacts/android-reverify/narrator-windows.txt`.
- Headless-тесты (`BoardKeyboardHeadlessTests`, `TargetsAndFocusHeadlessTests`) проверяют фокус,
  `AutomationProperties.Name`/`HelpText`/`ItemStatus`, видимость фокуса и отсутствие обязательного
  перетаскивания, но не заменяют слуховую проверку диктором. Подробности — `T-086-report.md`, §10.

## Что из Intermediate / Advanced не делалось

Продвинутые пункты GAG за сделанные не выдаются. Не реализованы, в частности:
- **Intermediate, Motor:** изменение размера/раскладки интерфейса,
  альтернативы удержанию кнопок, «цифровые» альтернативы сложному вводу (у нас уже тап/клавиши),
  стационарные цели, поддержка нескольких устройств ввода.
- **Intermediate, Vision/Cognitive:** выбор цвета текста и контрастности, настройка размера
  шрифта (Advanced), подсветка важных слов, подсказки целей и управления в партии, режим
  «без фона», отдельные громкости, экранная помощь для мобильных дикторов.
- **Advanced:** полная озвучка всех экранов/меню, переключаемые схемы для assistive-технологий,
  настраиваемый размер шрифта, профили настроек, тестирование с людьми с инвалидностью.

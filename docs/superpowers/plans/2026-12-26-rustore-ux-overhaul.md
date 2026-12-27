# План — переименование под RuStore и улучшение UX (2026-12-26)

> Спека: `docs/superpowers/specs/2026-12-26-rustore-ux-overhaul-design.md`
> QA-плейбук тестировщика: `docs/superpowers/plans/2026-12-26-ui-ux-qa-playbook.md`
> Исполнение: Subagent-driven development (superpowers: subagent-driven-development): на каждую задачу — implementer-субагент → task-reviewer (спека + качество) → независимый UI/UX-тестировщик → fix-loop при находках → отметка в леджере.

## Роли и порядок (кто за кем)

| Шаг | Роль | Что делает | Кто ведёт |
|---|---|---|---|
| 0 | Lead (я) | Разведка (7 explore-агентов + web-researcher), спека, план, QA-плейбук, леджер | Lead |
| 1 | Lead | Дробит задачу на бриф (`task-N-brief.md`), фиксирует BASE-коммит | Lead |
| 2 | Implementer-субагент (general) | Код + тесты по брифу; коммит(ы) в main; отчёт `task-N-report.md` | Lead |
| 3 | Task-reviewer (general) | Ревью дифа: соответствие спеке и качество; вердикт PASS/FAIL | Lead |
| 4 | Fix-loop | При FAIL — возврат implementer'у (до 3 раундов) или новый implementer (4–5), затем scoped re-review | Lead |
| 5 | UI/UX-тестировщик (general, независимый) | Живая проверка Desktop (+Android, если затронут) по QA-плейбуку, скриншоты, отчёт `task-N-uiqa.md` | Lead |
| 6 | Fix-loop по UI/UX | Находки → implementer → повторный UI/UX-прогон (только затронутое) | Lead |
| 7 | Lead | Отметка задачи в леджере и в плане (`[x]`) | Lead |
| 8 | После задач 0–10 | Финальный прогон: 2 независимых UI/UX-тестировщика (Desktop и Android) | Lead |
| 9 | Финальный ревьюер (general) | Ревью всей ветки: спека, архитектура, тесты, контракты, регрессии | Lead |
| 10 | Fix-loop | Один fix-субагент на все находки → scoped re-review → повторные тесты/QA | Lead |
| 11 | Lead | `./check.ps1`, коммит, push в main (github), тег версии, Release workflow, проверка CI/CD; при падении — исправление и повтор | Lead |

**Жёсткие правила для субагентов:** не запускать своих субагентов; не менять чужие файлы вне задачи; не убивать процессы по имени; сборки/тесты — только по очереди (один ресурс); живой UI — под `%TEMP%\goengine-ui.lock`; не пушить без прямого указания Lead; отчёт — в файл, в чат — только статус и короткая сводка.

## Global Constraints (обязательны для каждой задачи)

- `backend.md`: слои (`App` не тянет в `Core/AI/Problems`), `Result`/`DomainException`, `TimeProvider` (никаких `DateTime.Now`/`Stopwatch`), `Random` снаружи, `[LoggerMessage]`, XML-доки на русском у публичных типов/членов, `sealed`, file-scoped namespaces, `x:DataType` + скомпилированные привязки, ручной `INotifyPropertyChanged`, никакого `CommunityToolkit.Mvvm`, новых пакетов нет (только BCL — `System.IO.Compression` можно).
- Тесты: xUnit, имена на русском, «сначала падающий тест», не ослаблять старые тесты под зелёный — обновлять осознанно вместе с изменением поведения.
- UI-тексты — на русском; вью не считает правила/счёт и не хранит состояние игры.
- Сборка и тесты: `dotnet build src\GoEngine.sln` (0 предупреждений), `dotnet test`, полный гейт `./check.ps1`.
- Каждый коммит — атомарный, сообщение в стиле репозитория (`feat(...)`, `fix(...)`, `docs(...)`), без секретов и машинных путей. Push не делается до финального шага (решение Lead — в конце).
- После задачи: `./check.ps1` (или `-SkipStress` только с разрешения Lead), леджер обновлён, план отмечен.

## Задачи

### Задача 0+1 — Переименование «Go Engine» → «Го: настольная игра» + чистка главного экрана
- [x] Спека §2–3. Заменить отображаемое имя во всех поверхностях: `Directory.Build.props` (Product/Authors), `AndroidManifest.xml` (android:label), `MainActivity.cs` (Label + тема письма), `App.axaml.cs` Title, `MainWindow.axaml` Title, `AboutView` (заголовок/версия), `HomeView` (BrandTitle «Го», BrandSubtitle «настольная игра», HomeVersionText, удалить `HomeEyebrow` и его стиль/тесты), `LoadingView`, `AppMenuView`, `DesktopUpdateInstaller`, `Program.cs`, `.github/workflows/ci.yml` (имя шага), `latest.yml`/`release.yml` (заголовок релиза), `installer/goengine.iss` (MyAppName/MyPublisher), `README.md`, `PRIVACY.md` (заголовок). Не менять AssemblyName/applicationId/пути данных/имена файлов логов/OutputBaseFilename.
- [x] Обновить тесты, завязанные на строки (`HomeViewTests`, `HomeViewStyleTests`, `LoadingViewTests`, `AboutViewTests`, `AppMenuViewTests` и др.). Добавить константу имени в App (например, `AppIdentity.Name` = «Го: настольная игра», `AppIdentity.ShortName` = «Го»), чтобы строки не расползались.
- [x] QA: главный экран (нет надписи «GO ENGINE»/«ИГРА ГО» над вопросом), заголовок окна, «О программе», экран загрузки, меню; Android-манифест.
- Тесты: обновлённые + новый тест констант/заголовков.

### Задача 2 — «Обучение»: убрать лишнее, вернуть «Словарь терминов»
- [x] Спека §4. В `ReviewView.axaml`: удалить `ReviewEyebrowText` («РАЗБОР ПАРТИИ»), `Heading` с `ReviewHeading` («Партия № X»), кнопки `RetryButton` («Ещё раз») и `ExportSgfButton` («Экспорт SGF») вместе с обработчиками/подписками (методы VM `RetryAsync`/`ExportSgf` оставить, если используются из GameResultBanner/других мест — проверить!). Оставить навигацию «Назад»/«Далее» и CostPanel.
- [x] Вернуть «Словарь терминов» в «Обучение»: кнопка `GlossaryButton` в шапке обучения (`StudyHeader` в `ShellView.axaml`) рядом с «Назад», видима на всех вкладках обучения; открывает `GlossaryOverlay`; «Назад» из словаря возвращает в обучение. Убрать `GlossaryRow` из `AppMenuView` (и его события/тесты); поправить `ShellStartTests`, `ShellEscapeHeadlessTests`, `TargetSizeMarkupTests`, `ReviewViewTests`, `StudyLayoutTests`, `ReviewPanelContentTests`, `ReviewHeadlessTests` и пр.
- [x] QA: вкладки «Уроки», «Партии», «Задачи» — на всех есть кнопка словаря; в «Партиях» нет «РАЗБОР ПАРТИИ»/«Партия №»/«Ещё раз»/«Экспорт SGF»; меню без словаря; словарь открывается/закрывается.

### Задача 3 — «О программе»: отчёт о проблеме на почту (suoza089@gmail.com) с логами; рабочие кнопки
- [x] Спека §5. `ProblemReportBuilder` (App): `ProblemReport` (заголовок, версия `AppVersion.Display`, ОС/устройство, тема/материал, сводка настроек, `AppLog.PreviousCrash`/`LastCrash`, хвост текущего лога). `LogShareService`/канал: Android — zip в logs + `ACTION_SEND` (EXTRA_EMAIL=suoza089@gmail.com, EXTRA_SUBJECT «Отчёт о проблеме — Го: настольная игра», EXTRA_TEXT, EXTRA_STREAM через FileProvider; chooser), Desktop — zip в logs + `mailto:suoza089@gmail.com?...` + буфер + открыть папку с zip. Кнопки: «Отправить отчёт на почту» (primary), «Скопировать сведения о проблеме» (app-action), «Поделиться логом» (ghost) — все видимы, выглядят кнопками, работают на обеих платформах; статус-строка под кнопками; ошибки — в лог и статус.
- [x] Тесты: `ProblemReportBuilder` (содержимое, санитизация путей, пустой лог), Desktop-канал (mailto-ссылка, файл создаётся), Android-код (чистые методы), About-тесты (кнопки/статус/буфер). Headless не должен реально открывать почту (шов для тестов).
- [x] QA: клик по каждой кнопке на Desktop (что происходит, текст статуса, файл в logs), на Android.

### Задача 4 — Круглые кнопки без «чёрного квадрата»; ревизия похожих ляпов
- [x] Спека §6. Сначала воспроизвести: headless/live-скриншот `app-icon-btn` (крестик «Подробности», крестик «О программе», крестики шапки обучения/словаря/лобби) в состояниях Normal/PointerOver/Pressed/Focus/Disabled и обеих темах; кнопки «Настройки» (`SaveButton` app-primary / `CancelButton` app-ghost) в `SettingsView`/`SettingsWindow`. Найти причину квадрата (радиус/фон/рамка у presenter, `:focus-visible`, тема/`ControlCornerRadius`, тень, `app-icon-btn` внутри `Border`?) и исправить в общих стилях, не точечно. Пройти по всем `app-icon-btn`/`app-icon`/модальным крестикам/кнопкам диалогов (ShellView, BoardView, AboutView, UpdateBanner, GlossaryOverlay, NetworkLobbyView, AiSetupView, ReviewView, AppMenuView) и убрать лишние квадраты/рамки. 
- [x] Тесты: headless-проверка, что у круглых кнопок в Normal/Focus/Pressed presenter-радиус 999 и нет квадратной рамки; скриншоты в артефактах. Обновить `ButtonShapeHeadlessTests`, `UiThemeSkinTests` при необходимости.
- [x] QA: скриншоты всех перечисленных кнопок/диалогов в Cedar и Obsidian (desktop + компакт).

### Задача 5 — «Меню партии»: отдельная кнопка по дизайну, пилюля хода — информация
- [x] Спека §7. В `BoardView.axaml` TopBar: отдельная кнопка `GameMenuButton` («Меню партии», 48×48, `app-icon-btn`, иконка гамбургера/кнопки, tooltip и AutomationProperties.Name, акцент при открытом меню) вместо прозрачной `MobileMenuButton` поверх пилюли. Пилюля `TurnPill` — некликабельная информация (ход + камень); на узком экране помещаетcя без наложения (проверить 360×780 и 920×720). Меню (`MenuOverlay`) открывается с обеих платформ и закрывается backdrop/выбором. Удалить/обновить старые тесты `turn-pill-hit`, `MobileMenuButton`.
- [x] QA: игровой экран desktop/compact в двух темах; кнопка читаема, меню открывается, пилюля не выглядит кнопкой.

### Задача 6 — Партия с другом: ошибка первого хода «ход сделан чужим цветом»
- [x] Спека §8. Прочитать `LanGameHost.HandleMoveRequest` (~1273–1285), `MainViewModel.Network.cs` (`StartNetworkHostAsync` ~278–346, `StartNetworkGuest` ~352–394, `CompleteColorDraw` ~1401–1428, `HandleGuestMoveAsync` ~565–605, `PlayNetworkMoveAsync` ~453–490). Найти корень: гость шлёт ход с цветом, хост считает его чужим (например, `_guestColor` не обновлён после розыгрыша/старта, либо гость шлёт свой цвет до синхронизации, либо `BeginGame` стартует до `CompleteColorDraw`). Исправить в источнике (атомарное завершение старта/розыгрыша, единый источник `_guestColor`), покрыть: loopback `LanSessionLoopbackTests` — все комбинации цветов (хост чёрный/белый × ход гостя/хозяина) и нигири; `MainViewModelNetworkTests` — первый ход гостя/хозяина при обоих цветах; ошибка «чужим цветом» не воспроизводится, а при реально чужом цвете остаётся.
- [x] Реальный тест: Desktop-хост + Android-клиент по локальной сети (adb, тот же Wi-Fi/эмуляция сети) — пройти первый ход в обе стороны (если сеть недоступна — задокументировать в отчёте и проверить loopback + два Desktop-процесса).
- [x] QA: сценарий «Партия с другом» на Desktop (хост+клиент) и Android — партия до нескольких ходов без баннера «Партия прервана».

### Задача 7 — Обучение: оценщик хода, «Цена хода», подсветка камней, центровка доски
- [x] Спека §9. `ReviewCost`/`ReviewSession.EvaluateCostCore`: корректные состояния для 9×9 (не «Оценка недоступна» при наличии оценки), согласованный знак/единицы («потеря 12,4 очка», «0,0», «+3,0»), `PositionWinProbability` в `IsAvailable`, убрать рассинхрон номера хода; `ReviewViewModel`: AssessmentText «Оценка хода N из M»; `CostProgress` скрыт при недоступности и не показывает 0,0% без данных; «Лучший ход» без «пас»/«—» при отсутствии (скрыть блок); пояснительные подписи к «Цене хода» и «Оценке» (что это). `BoardGeometry`: `OriginX`/`OriginY` по-отдельности, центрирование; `BoardPalette`/`BoardRenderer` подсветка LastMove/Hint — проверить контраст в Obsidian и сдвиг (косит): исправить. `BoardPanelLayout`/views: доска центрирована, без правой пустой полосы на 920×720 и 380×780.
- [x] Тесты: `ReviewCostTests`, `ReviewViewModelTests`, `StudyLayoutTests` (числа/скрытие при недоступности), `BoardGeometry` на неквадратную область, рендер/палитра Obsidian (пиксельная проверка центровки подсветки), layout-тесты.
- [x] QA: скриншоты «Партии»/«Урока» в Cedar и Obsidian, desktop+compact; доска по центру, подсветка на камне, тексты читаемы.

### Задача 8 — «Статистика» с графиками и показателями, пункт «Статистика» в меню
- [x] Спека §10. `GameHistoryStore` + `GameRecord` (JSON, атомарная запись, `.corrupt`-бэкап, лимит записей), запись при завершении партии в `MainViewModel` (AI, друг, сеть — один метод `RecordFinishedGame`); `StatsViewModel` (агрегаты, фильтры периодов: всё/30 дней/7 дней) + `StatsView.axaml` (оверлей в ShellView по образцу `GlossaryOverlay`, стиль `.app-card`): показатели (игр, побед/поражений/ничьих, винрейт, серия, средние ходы/длительность), разбивка по режиму/цвету/сложности/размеру, графики на Skia: столбцы по дням (7/30), тренд винрейта (линия), кольцо исходов, полоса обучения (уроки/задачи). Пункт «Статистика» в `AppMenuView` (перед «Выходом») → `ShellView.ShowStats()`; «Назад»/Esc закрывают; обновление при открытии.
- [x] Тесты: store roundtrip/повреждение/лимит; агрегаты (винрейт, серии, по цветам, пустая история); VM (форматирование, пустое состояние); view-тесты (наличие секций, биндинги); headless-открытие из меню/назад. Скриншоты.
- [x] QA: меню → «Статистика» (пустая и с данными после пары партий), desktop/compact, Cedar/Obsidian, графики не обрезаны.

### Задача 9 — Розыгрыш цвета в партии с ИИ; показ цветов сторон
- [x] Спека §11. `AiSetupViewModel.ResolvePlayerColor` при Random больше не фиксирует цвет до старта: при старте партии в `MainViewModel`/`BoardView` показывается розыгрыш (`ColorDrawOverlay`, уже есть для сети) с анимацией и итогом «Вы: ● Чёрные · ИИ: ○ Белые»; затем партия начинается с этим цветом (первый ход — за чёрными, если игрок белый — первым ходит ИИ). Цвет игрока/ИИ виден в шапке (`TopMetaText`/чип «Вы ● · ИИ ○») и в «Подробностях». Настройки по-прежнему хранят выбор «Случайный» (не подменять). Проверить, что при цвете «Чёрные/Белые» розыгрыш не показывается.
- [x] Тесты: VM-тесты случайного выбора (оба исхода), overlay-видимость/тайминг (FakeTimeProvider), старт партии с правильным цветом, подписи «Вы/ИИ»; headless-сценарий розыгрыша.
- [x] QA: setup «Партия с ИИ» → «Случайный» → старт: виден розыгрыш, после — понятно, кто каким цветом играет; повторный старт — новый розыгрыш.

### Задача 10 — Подтверждение выхода и продолжение партии
- [x] Спека §12. `ActiveGameStore` + `ActiveGameSnapshot` (JSON: режим, размер, сложность/коми/правила, цвет игрока, ходы/номера, часы, сохранено-время). Back в игре (AI, друг): оверлей «Выйти из партии?» («Остаться» / «Выйти и сохранить»); подтверждённый выход → snapshot + home. При старте из setup, если snapshot совпадает по режиму/доске/сложности (AI) или режиму/доске (друг) → оверлей «Продолжить партию?» («Продолжить» / «Новая партия»); «Продолжить» восстанавливает партию (все ходы, цвет, счёт, часы), «Новая партия» — обычный старт и очистка snapshot. Завершённая партия очищает snapshot. Сеть — без автосохранения, как раньше (подтверждение выхода уже есть).
- [x] Тесты: store roundtrip/очистка/просрочка; сценарии Shell/MainViewModel: back → confirm → snapshot → setup → resume/новая; совпадение/несовпадение параметров; Escape/Back в оверлеях; завершение партии.
- [x] QA: Desktop-сценарии (партия с ИИ: 2 хода → назад → подтверждение → тот же setup → «Продолжить» → ходы и цвет на месте; «Новая партия»; другой размер/сложность — оверлея нет), «Партия с другом» аналогично.

## Финальная приёмка (после задач 0–10)

- [x] Финальный прогон 1 (Desktop): независимый UI/UX-тестировщик — все экраны/сценарии по QA-плейбуку, 920×720 и 380×780, Cedar + Obsidian, отчёт `final-uiqa-desktop.md`. (PASS; 4 конфигурации + r2; `HOME-VERSION compact` — осознанное скрытие чипа версии на компакте, версия есть в меню и «О программе»)
- [x] Финальный прогон 2 (Android): независимый UI/UX-тестировщик — сборка/установка APK через adb на устройство WKUYD22914002755, label, все экраны, шаги по плейбуку, отчёт `final-uiqa-android.md` (+скриншоты). (PASS после фикса chooser `42ed8f3`; сеть: Android-хост ↔ WSL-гость 4 хода, нигири)
- [x] Отдельный финальный ревьюер (general): ревью всей ветки `git merge-base` → HEAD против спеки, качество/архитектура/тесты/регрессии; отчёт `final-review.md`. (FAIL: 1 Important — сырой `exception.Message` в UI → фикс `f6f65e8` → ре-ревью PASS; регрессия фикса `MainViewModelTests` найдена `check.ps1` и исправлена `ca73e98`)
- [x] Fix-волна: один implementer на все находки (Critical/Important), scoped re-review, перезапуск затронутых тестов и QA; повторить, пока не чисто. (волна 1: Android chooser `42ed8f3` + re-review PASS + Android QA PASS; волна 2: `f6f65e8` + `ca73e98` + re-review PASS)
- [x] `./check.ps1` — полный зелёный вывод. **27.12:** сборка 0 предупреждений / 0 ошибок; безоконные режимы зелёные; `GoEngine.Tests` 1596/1596 (+29 skip); `App.Tests` 2191/2196 — падают 5 известных средовых TLS/лобби-тестов (`NetworkLobbyViewModelTests`×3, `NetworkLobbyViewTests`, `NetworkLobbyJoinCleanupTests`), не связанных с изменениями (TLS-хранилище Windows-песочницы; см. CI Linux/Windows-раннер). **Итог:** в CI (Linux `check.sh` и Windows `check.ps1`) гейт полностью зелёный — CI run 52140731877 success.
- [x] Коммит всего (включая спеку/план/отчёты, если решено), push в main (`github` и `origin`), версия/тег, Release workflow, проверка CI/CD (gh + `gh run list`/`gh run view`), при падении — фикс и повтор. **Выполнено:** main `c3d3410` → github/origin; тег `v0.2.159`; CI run 52140731877 success, Latest build 52140732002 success, Release 52141912078 success (name «Го: настольная игра v0.2.159»; ассеты: `com.goengine.app-Signed.apk`, `go-engine-win-x64-v0.2.159.zip`, `go-engine-linux-x64-v0.2.159.tar.gz`, `go-engine-osx-x64-v0.2.159.tar.gz`, `GoEngine-Setup-v0.2.159.exe`, `update.json`). Промежуточные падения CI на `8a05ce4`/`9894680` (Linux: пилюля 360dp, затем StudyGlossaryHeadlessTests) исправлены `9894680` и `c3d3410`; `v0.2.158` не опубликован (упал на проверке) — см. леджер.

## Леджер

Файл: `.superpowers/sdd/2026-12-26-rustore-ux-overhaul/progress.md` (не коммитится; см. `.gitignore`). После каждой задачи — строка «Task N: complete (commits base..head, review clean/uiqa clean)» и запись решений (`Ruling: ...`).

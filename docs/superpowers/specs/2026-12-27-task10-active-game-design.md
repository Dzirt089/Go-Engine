# Задача 10 — подтверждение выхода и продолжение незавершённой партии (дизайн)

## Контекст

Спека `docs/superpowers/specs/2026-12-26-rustore-ux-overhaul-design.md` §12, план
`docs/superpowers/plans/2026-12-26-rustore-ux-overhaul.md` («Задача 10»), бриф
`.superpowers/sdd/2026-12-26-rustore-ux-overhaul/task-10-brief.md`.

## Модель

- `ActiveGameSnapshot` (`GoEngine.App/Services`) — неизменяемая запись: `Mode` (`AI`/`Friend`),
  `BoardSize`, `Difficulty` (ранг ИИ строкой «20 кю» / «5 дан», для друга `null`),
  `Komi`, `ScoringRule` (имя), `PlayerColor` (фактический цвет, не `Random`),
  `Moves` (строки: две буквы SGF-координат `aa`..; пас — пустая строка),
  `ElapsedSeconds`, `SavedAt` (через `TimeProvider`).
- JSON — `System.Text.Json`, документ по образцу `GameHistory`: перечисления и цвет именами.
- `ActiveGameStore`: `active-game.json` в `AppDataPaths.Root`; `Load(path, recovery)` → `ActiveGameSnapshot?`
  (нет файла — `null`; порча — `.corrupt`-копия, уведомление, лог, `null`),
  `Save(snapshot, path)` → `Result` (атомарно через `AtomicFile`, ошибки — `Result` + лог),
  `Clear(path)` → `Result` (удаляет файл; ошибки — `Result` + лог). Singleton в `AppComposition`,
  передаётся конструкторами в `ShellViewModel` и `MainViewModel`.
- Сопоставление `ActiveGameSnapshot.Matches(mode, settings)`:
  AI — режим + размер + ранг уровня (`LevelChooser.Rank`); Friend — режим + размер;
  Network — никогда.

## Поток выхода

- Условие подтверждения: локальная партия (ИИ или друг), `IsGameStarted`, `IsGameInProgress`,
  не идёт розыгрыш цвета. Все пути «назад» (`BackToHomeButton` → `HomeRequested`, Esc,
  `HandleBack`, системная «Назад») идут через один метод оболочки.
- Оверлей `GameExitConfirmOverlay` в `ShellView.axaml`: «Выйти из партии?», текст о сохранении
  (без ходов — «партия ещё не начата»), кнопки «Остаться» (`app-primary`, фокус) и «Выйти»
  (`app-action`). «Остаться»/Esc/клик вне — закрыть, партия не меняется.
- «Выйти»: `MainViewModel.SaveAndStopActiveGame()` — snapshot (если есть ходы), отмена поиска
  ИИ, остановка часов (без паузы); затем `ReturnToHome()`.
- Завершённая партия/розыгрыш цвета/сеть — без нового подтверждения (сеть — прежний
  `NetworkLeaveConfirmOverlay`); snapshot при завершении локальной партии очищается.
- `GameClock.Start(TimeSpan elapsed)` — восстановление накопленного времени при продолжении.

## Поток «Продолжить / Новая партия»

- При «Начать партию» из настройки ИИ: `ActiveGameStore.Load()`; если snapshot совпадает
  (AI, размер, сложность) — оверлей `ContinueGameOverlay` «Продолжить партию?» с описанием
  «Незавершённая партия: доска 9×9, 20 кю, ходов 5.»; кнопки «Продолжить» (`app-primary`,
  фокус) и «Новая партия» (`app-action`). Esc/Back/клик вне — закрыть без старта, настройка
  остаётся открытой.
- «Продолжить»: `MainViewModel.RestoreActiveGameAsync(snapshot, chosenSettings)` — повторяет
  ходы через `GameState.NewGame` + `Play` (позиция, очередь, пленные, суперко, номер хода),
  применяет параметры snapshot (размер, ранг, коми, правило, цвет; звук/материал — из выбранных
  настроек), ставит `_gamePlayerColor`, восстанавливает часы, отмечает партию начатой, при
  очереди ИИ запускает `PlayAiTurnAsync`; историю не пишет, «Новая партия» в лог не пишет;
  snapshot удаляет после успеха.
- «Новая партия» / несовпадение / испорченный snapshot — удалить snapshot и обычный поток
  `ApplySettingsAsync` (для `Random` — розыгрыш цвета задачи 9).
- Для друга (`StartFriendGame` API): предложение — через общий выбор снимка в VM/Shell;
  UI-входа для локального друга нет, проверяется тестами API/VM; оверлей без сложности.
- Очистка snapshot: завершение локальной партии (`RecordFinishedGameIfNeeded`), старт новой
  партии (`ApplySettingsCore`/`ApplySettingsAsync`/`RunAiColorDrawAsync`), «Новая партия»,
  успешное «Продолжить», старт без совпадения. Сеть snapshot не пишет и не читает.

## Проверка

- `dotnet build src\GoEngine.sln` — 0 предупреждений/ошибок.
- Новые тесты `ActiveGameStoreTests`, `ActiveGameFlowTests` (VM/Shell), headless-сценарии;
  затронутые классы `GoEngine.App.Tests` и полный `GoEngine.App.Headless.Tests`.
- Живой Desktop-прогон по `AGENTS.md` §14 в `artifacts\diag-task10`.

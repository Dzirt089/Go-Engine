# План задачи 10 — подтверждение выхода и продолжение партии

1. Хранилище: `Services/ActiveGameSnapshot.cs`, `Services/ActiveGameStore.cs`; сообщения лога
   `ActiveGameLoadFailed` / `ActiveGameSaveFailed` / `ActiveGameRestoreFailed` в `AppLogMessages`.
2. `GameClock.Start(TimeSpan elapsed)`; тест часов на восстановление времени.
3. `MainViewModel.ActiveGame.cs`: построение/сохранение/очистка snapshot, `SaveAndStopActiveGame`,
   `NeedsExitConfirmation`, `CanSaveActiveGame`, `RestoreActiveGameAsync`; DI-параметр
   `ActiveGameStore? activeGame = null`; `ShellViewModel.ActiveGame` + DI; `AppComposition`.
4. `ShellView.axaml`: оверлеи `GameExitConfirmOverlay` и `ContinueGameOverlay` (`.app-overlay` /
   `.app-modal-card`, `AutomationProperties.Name`, форма confirm как у существующих);
   `ShellView.axaml.cs`: `ModalFocus`, обработчики, единый путь выхода (`TryLeaveGame`),
   `HandleBack`, `StartGameFromSetupAsync` с предложением «Продолжить партию?», `CancelAiSetupStart`.
5. `BoardView`/`ShellView`: кнопка «←» → `HomeRequested` → тот же путь подтверждения.
6. Тесты: `ActiveGameStoreTests` (круговорот, пас, нет файла, порча, `Clear`, отказ пути,
   атомарность), сопоставление, потоки `MainViewModel`/`ShellView`, правки существующих тестов,
   ожидавших немедленный `ReturnToHome`, headless-сценарии 380×780/920×720.
7. Сборка, тесты через `TestRunner`, живой Desktop-прогон (Cedar/Obsidian × 920×720/380×780),
   коммит и отчёт.

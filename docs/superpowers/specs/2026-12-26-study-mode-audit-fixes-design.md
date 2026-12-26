# Дефекты режимов обучения: спецификация исправлений

Дата: 2026-12-26. Основание: аудит режимов обучения, P1 1–7 и малые P2 8.

## P1

1. **ReviewViewModel: сохранённый прогресс при смене партии.**
   - Общий метод `Resume(StudyItemProgress? saved)` (по образцу `LessonViewModel.Resume`): если партия не завершена и `Step > 0`, перейти к сохранённому ходу (`_session.GoTo(saved.Step)`) и вызвать `Remember()`, `RefreshShapes()`, `StartCostAnalysis()`.
   - Вызывать `Resume` в конструкторе и в `SelectGame` до `SaveProgress`.
   - `SaveProgress` сохраняет прежнюю отметку `Completed`: `alreadyCompleted = _progress.ForGame(id)?.Completed ?? false; SaveGame(id, MoveNumber, IsCompleted || alreadyCompleted)` — как в `LessonViewModel.SaveProgress`.
   - Тесты: `Выбор_Партии_Открывает_Сохранённый_Ход_И_Не_Сдвигает_Прогресс`; `Возврат_К_Пройденной_Партии_Сохраняет_Галочку_И_Подпись`.

2. **ProblemSession: `Replies` после `Back()` и повторного решения.**
   - `Replay()` пересобирает `_replies`: очищает список и добавляет фактически проигранные ответы соперника при обходе `_solverMoves`. `Play` больше не дописывает `_replies` вручную (единственный источник — `Replay`), чтобы не было дублей.
   - Тест: многоходовая задача с ответом соперника → `Back()` → решить снова → `Replies` совпадает с линией, в `Explanation`/`Solution` нет лишних/дублирующихся ходов.

3. **ShellView: Escape → `HandleBack()`.**
   - Переопределить `OnKeyDown`: при `e.Key == Key.Escape` и `!e.Handled` вызвать `HandleBack()` и пометить обработанным. `BackRequested` сохранить.
   - Тест headless: Escape на экране урока/разбора/задачи/словаря вызывает возврат (как минимум словарь закрывается, обучение возвращает на главную).

4. **ReviewViewModel: метка последнего хода после `Back()` и восстановления.**
   - В `Back()` после успешного отката вызывать `Remember()` (на 0-м ходе сбрасывает).
   - В `Resume` после `GoTo` вызывать `Remember()`.
   - Тесты: `После_Назад_Метка_Последнего_Хода_Остаётся` и `Восстановленный_Ход_Помнит_Последний_Ход`.

5. **ProblemView: сброс прокрутки условия при смене задачи.**
   - В `OnViewModelPropertyChanged` при `SelectedIndex` вызывать `PanelScroll.Home(_conditionsScroll)`, как в LessonView/ReviewView.
   - Тест вида: после прокрутки условия вниз `Next()`/`SelectedIndex = …` сбрасывает `Offset.Y` в 0 (диспетчер в тестах без платформы — проверять с `Dispatcher`/через `PanelScroll`-совместимый способ; уточнить в тесте).

6. **LessonView/ReviewView: обновление ComboBox при смене Labels.**
   - В `OnViewModelPropertyChanged` добавить `or nameof(ViewModel.Labels)` к условию `SyncLessonBox`/`SyncGameBox`.
   - Тесты: после `Next`/завершения `ItemsSource` содержит `▸`/`✓`.

7. **ProblemView: вердикт не дублируется.**
   - По `docs/03-application.md:194-195`: полный текст в прокрутке (`Verdict`), в закреплённой полосе `VerdictPinned` — `MaxLines="2"`, `TextTrimming="CharacterEllipsis"`, `TextWrapping="Wrap"`.
   - Осознанно обновить `ProblemVerdictBarTests`: закреплённая полоса — 2 строки с многоточием, полный вердикт остаётся в прокрутке.

## P2 (малые, выполнять если не ломает существующие тесты)

8a. Не перезапускать анимацию последнего хода на каждый `NotifyAll`: поднимать `LastMove`/`LastCaptured`/`LastCapturedColor` только при реальной смене хода (или в `Remember`/`ResetMove`).
8b. Дополнить `PropertyNames`: `IsLessonCompleted`, `IsGameCompleted`, `Cost` (там, где они определены и ещё не перечислены).
8c. `ShellViewModel.Create` с `progress: null`: один общий экземпляр `StudyProgress` для урока, разбора и оболочки.

## Границы

- Не менять: `WheelPicker.cs`, `AiSetupView.axaml`, `UiStyles.Controls.axaml`, `GlossaryView.axaml`, `MainActivity.cs`, `BoardView.axaml*`.
- Не менять правила Core, геометрию, контраст; не добавлять пакеты; без `async void`.
- Сохранять чужие правки в рабочей копии.
- TDD: сначала падающие тесты, затем код; существующие проверки не ослаблять.

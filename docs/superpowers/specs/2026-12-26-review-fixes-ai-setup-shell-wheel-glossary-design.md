# Исправление дефектов ревью: AiSetupViewModel, ShellView, MainViewModel, WheelPicker, GlossaryLine — спецификация

Дата: 2026-12-26. Основание: список дефектов ревью из задачи (5 пунктов), TDD, существующие правки не откатывать.

## 1. AiSetupViewModel: подсказка об отсутствии нейросети при смене размера

- `NotifyAvailabilityChanged` (или `BoardSize`) уведомляет `LevelAvailabilityHint` и `HasLevelAvailabilityHint` при каждой смене размера, даже если список уровней не изменился.
- Не дублировать уведомления при `listChanged`.
- Тест: без модели 13×13 → подсказка содержит «13×13»; переключение на 19×19 → подсказка содержит «19×19» и приходит `PropertyChanged` для `LevelAvailabilityHint`.

## 2. ShellView.StartGameFromSetupAsync: отмена во время применения настроек

- До и после `await` применения настроек проверять `version == _aiSetupStartVersion`; при устаревшей версии не сохранять настройки и не публиковать переход на доску.
- Добавить внутренний тестовый хук применения настроек (`Func<AppSettings, Task>?`), по умолчанию — `Shell.Game.ApplySettingsAsync`.
- Если отмена пришла после `BeginGame` внутри `ApplySettingsAsync`, откат партии не делаем (сложно и меняет контракт MainViewModel) — фиксируем ограничение в комментарии и отчёте; файл настроек не сохраняется, доска не открывается.
- Тест: «Назад»/Esc во время ожидания применения настроек → `IsHomeSection`, доска не открыта, `SaveSettings` не вызван.

## 3. MainViewModel.RunAiWorkerAsync: очистка в finally

- Вынести завершение заявки в отдельный шаг, вызываемый из `finally`: снять `_aiRequest`/`_aiCancellation`, освободить CTS, завершить `Completion` (`TrySetResult`/`TrySetException`), сбросить `IsThinking`.
- Исключение подписчика `PropertyChanged`/`StateChanged` не должно оставлять `_aiWorkerRunning=true`, висеть в ожидании или блокировать следующий `PlayAiTurnAsync`; исключение уведомления логируется.
- Логику поиска/ходов не менять.
- Тест в `AiTurnConcurrencyTests`: подписчик `PropertyChanged`/`StateChanged` бросает после поиска; `_aiWorkerRunning` сбрасывается (через повторный успешный `PlayAiTurnAsync`/диагностику), следующий ход ИИ не зависает.

## 4. WheelPicker: доступность и фокус

- `Focusable = true`, `IsTabStop = true` уже стоят — проверить тестом.
- Обновлять `AutomationProperties.Name` колеса с текущим значением: «Уровень соперника: 10 кю»; задать `AutomationProperties.HelpText` с подсказкой по изменению.
- Минимальный `AutomationPeer` через `OnCreateAutomationPeer`: тип `List`, имя/значение из `AutomationProperties`; если API Avalonia не позволит без риска — описать причину.
- Обновить ожидания точного имени в `WheelPickerHeadlessTests`, `AiSetupViewTests`, `TargetsAndFocusHeadlessTests` (не ослабляя: точное новое значение) и добавить проверку обновления имени при смене выбора, `HelpText`, фокуса.
- Свайп/тап/клавиатуру не ломать.

## 5. GlossaryLine.ToString()

- Тест в `GlossaryViewModelTests`: `GlossaryLine.ToString()` возвращает `Name` (доступность `ListItem`).
- `GlossaryLine.ToString` не трогать.

## Границы

- Не менять Android-файлы, разметку `BoardView`/`AiSetupView`, `GlossaryLine.ToString`, `artifacts/`.
- Не менять правила Core/геометрию/контраст; не добавлять пакеты; не коммитить.
- Тесты через `GoEngine.Tools.TestRunner`, `$env:TEMP='artifacts/test-temp'`, сборка/тесты последовательно.

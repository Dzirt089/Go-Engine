# План: исправление дефектов ревью (5 пунктов)

Дата: 2026-12-26. Спецификация: `docs/superpowers/specs/2026-12-26-review-fixes-ai-setup-shell-wheel-glossary-design.md`.
Порядок: последовательно, сборка/тесты по очереди; после каждого шага — точечные тесты.

1. Разведка: `AiSetupViewModel`/тесты, `ShellView`/тесты старта, `MainViewModel`/`AiTurnConcurrencyTests`, `WheelPicker`/headless-тесты, `GlossaryLine`/`GlossaryViewModelTests`, TestRunner.
2. Пункт 1: падающий тест `Без_Модели_Смена_Размера_Обновляет_Подсказку` → правка `NotifyAvailabilityChanged` → зелёный.
3. Пункт 2: падающий тест отмены старта во время применения настроек → проверки версии до/после `await` в `StartGameFromSetupAsync` → зелёный.
4. Пункт 3: падающий тест исключения в обработчике после поиска → очистка в `finally`/`FinishAiRequest` → зелёный.
5. Пункт 4: обновить/добавить тесты WheelPicker (имя со значением, HelpText, Focusable, AutomationPeer) → правка `WheelPicker` → зелёные.
6. Пункт 5: тест `GlossaryLine.ToString() == Name` в `GlossaryViewModelTests`.
7. Сборка `dotnet build src/GoEngine.sln --nologo` (0 ошибок/0 предупреждений); точечные тесты через TestRunner; полные наборы по возможности.
8. Отчёт: файлы, команды и вывод, что не удалось и почему.

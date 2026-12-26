# План: QA-тесты партий на 8 кю (9×9, 13×13, 19×19)

**Дата:** 2026-12-26. **Спецификация:** `docs/superpowers/specs/2026-12-26-human-like-gameplay-qa-design.md`.

1. [x] Прочитать `backend.md`, `AGENTS.md`, стратегию QA (раздел 3), API `MainViewModel`/`Core`/`AI`.
2. [x] Создать `src/GoEngine.App.Tests/ViewModels/HumanLikeGameplayQaTests.cs`:
   - `[Theory]` 9/13/19: доступность 8 кю с моделью (`HasModelFor`, `LevelOptions`, подпись, `AiFactory`);
   - `[Theory]` 9/13/19: партия ≥ 50 полуходов, отмена/возврат каждые 10, территория 3 раза,
     счёт, завершение `FinishGameAsync`, запрет хода после конца, `StartNewGame`;
   - короткие сценарии: захват/пленные, самоубийство/занятая точка/ко в интерфейсе,
     два паса, простая позиция территории.
3. [x] Собрать `dotnet build src/GoEngine.sln --nologo` (0 предупреждений).
4. [x] Прогнать новые тесты через `GoEngine.Tools.TestRunner` (фильтр по имени класса): 9/9.
5. [x] Разобрать падения: ошибок теста и дефектов не обнаружено; production-код не менялся.
6. [x] Полные прогоны `GoEngine.App.Tests` (1981/5 известных среды) и `GoEngine.App.Headless.Tests` (110/110).
7. [x] Отчёт: число ходов по доскам, что проверено, находки, команды и вывод.

# T-086: план исправлений по ревью фазы B

## Порядок

1. `src/GoEngine.AI/Selectors/DifficultyLevel.cs` — переставить бюджеты `Kyu5`/`Kyu1`,
   поправить XML-доки обеих ступеней.
2. `src/GoEngine.Tests/AI/NeuralLevelTests.cs` — вернуть проверку ранга и бюджета,
   переписать тест возрастания силы.
3. Зависимые тесты раскладки: `DifficultyLevelTests.cs`, `LevelLadderTests.cs`,
   `LevelChooserTests.cs` — порядок `Kyu5 < Kyu1` вместо обратного.
4. `src/GoEngine.AI/Selectors/AiFactory.cs` — XML про модель и Даны по факту.
5. `src/GoEngine.App/ViewModels/MainViewModel.cs` — подсказка без модели: «30–8 кю и 1 дан».
6. `src/GoEngine.AI/Mcts/MctsNode.cs` — сохранять пас при отсечении топ-8;
   тест `Пас_сохраняется_при_отсечении_топ_8` в `MctsTreeTests.cs`.
7. `docs/08-known-issues.md` — убрать BOM.
8. `src/GoEngine.App/Calibration/CalibrationOptions.cs` — верхняя граница `--games`;
   `CalibrationRunner.cs` — разные seed у чёрных и белых; тест разбора в `CalibrationOptionsTests.cs`.

## Проверки

- Сборка: `dotnet build src/GoEngine.sln -c Debug -p:NuGetAudit=false -nodeReuse:false` — 0/0.
- `git diff --check` — без ошибок пробелов.
- Полные тесты — Тестер.

## Риски

- Сборка одна на репозиторий: параллельный прогон другого агента может дать MSB3027.
- Тесты силы, зависящие от бюджета `Kyu5`, отмечены `Skip` и на раскладку не влияют.

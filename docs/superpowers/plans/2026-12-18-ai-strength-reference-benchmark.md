# План: эталонные модели и повторяемый стенд `--strength`

1. Скопировать эталонные ассеты в `models/reference/` (`human-sl/`, `normal/`, `katago/`, `gnugo/`),
   добавить `models/reference/README.md` с источниками, размерами, SHA-256 и лицензиями.
   Проверка: `git check-ignore` не считает их игнорируемыми; размеры/хеши совпадают.
2. Добавить контрактный тест `ReferenceAssetFile`/`ReferenceAssetFilesTests` (наличие + размер + SHA-256,
   негативный тест подмены на маленьком файле) в `GoEngine.Tests`.
3. Добавить в `GoEngine.App/Strength`: `StrengthOptions`, `StrengthPlan`, `StrengthGameOutcome`,
   `IStrengthGameRunner`, `StrengthRunner`, `StrengthReport`, `GtpProtocol` с русской XML-документацией.
4. Добавить тесты в `GoEngine.App.Tests/Strength`: разбор аргументов (включая ошибки), план
   (детерминизм seed/цветов), GTP-координаты/pass/resign/ошибки, отчёт (CSV/Markdown/сводка/аборты)
   на подставном исполнителе.
5. Добавить `StrengthMode` и GTP-клиент KataGo в `GoEngine.App.Desktop/Diagnostics`, подключить
   `--strength` в `ModeArguments`/`ModeRunner`; авто-распаковка zip KataGo в `artifacts/strength`.
6. Добавить скрипты запуска (`strength.ps1`, `strength.sh`) и документацию: `models/README.md`,
   `docs/05-development.md`, запись `D-162` в `DECISIONS.md`.
7. Собрать решение, прогнать новые тесты и короткий живой прогон `--strength`; зафиксировать вывод
   в ответе и отчёте.

Критерий: повторный запуск одной и той же команды `--strength` даёт одинаковый план партий и
воспроизводимые условия; ассеты лежат в репозитории и проверяются тестом; исходные уровни
и поведение приложения не меняются.

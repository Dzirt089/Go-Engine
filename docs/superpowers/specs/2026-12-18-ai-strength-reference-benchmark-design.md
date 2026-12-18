# Эталонные модели и повторяемый стенд замера силы ИИ — дизайн

Дата: 2026-12-18. Задача: добавить в репозиторий эталонные ассеты, с которыми проводились
замеры силы (KataGo Human SL, обычная модель KataGo, сборка KataGo, GNU Go), и сделать
повторяемый режим замера силы моделей/уровней.

## Ассеты

Каталог `models/reference/` (не попадает под `models/*.bin.gz` в `.gitignore`):

- `human-sl/b18c384nbt-humanv0.bin.gz` — 99 066 230 Б, SHA-256
  `637746E44F0EFE00AD1245A50AA9BBF0716EFE364C43965EAD97BD6835D84AB5`,
  https://github.com/lightvector/KataGo/releases/download/v1.15.0/b18c384nbt-humanv0.bin.gz
- `normal/g170e-b10c128-s1141046784-d204142634.txt.gz` — 14 466 254 Б, SHA-256
  `3D8A24697BA25FE4DA39AF4C2B6BD405907B0AD8295322F5A550FA2D8FE4A2F4`,
  https://github.com/lightvector/KataGo/releases/download/v1.3/g170e-b10c128-s1141046784-d204142634.txt.gz
- `katago/katago-v1.19.0-eigenavx2-windows-x64.zip` — 6 051 263 Б, SHA-256
  `7588BD946392F8D7F6DC84BBF4420BCD03C6176BB31A2CA38E69DB63A23A89ED`,
  https://github.com/lightvector/KataGo/releases/download/v1.19.0/katago-v1.19.0-eigenavx2-windows-x64.zip
- `katago/gtp_human5k_example.cfg` — конфиг human SL из релиза KataGo v1.19.0.
- `gnugo/gnugo_3.8-13_amd64.deb` — 1 563 570 Б, SHA-256
  `A6A0FA9419C85DE3C655BA3D8665D6CF36CAA7EAA2D489C9208738D7F37B160B`,
  https://archive.ubuntu.com/ubuntu/pool/universe/g/gnugo/gnugo_3.8-13_amd64.deb (вспомогательный ориентир).
- `README.md` — источник, размер, SHA-256, лицензия, назначение.

Замечание: human SL весит 94,5 МиБ (< 100 МиБ лимита GitHub на файл), поэтому лежит в git;
отдельные `.bin.gz` в корне `models/` остаются игнорируемыми (существующая политика D-117
для основных моделей не меняется).

## Повторяемый стенд `--strength`

Режим головы Desktop (рядом с `--calibrate`), без окна и в `check.ps1` не входит (партии идут
минуты). Аргументы разбирает `StrengthOptions` в `GoEngine.App/Strength`:
`--size 9|13|19`, `--level <DifficultyLevel>`, `--profile <human SL profile>`,
`--games N`, `--seed N`, `--max-visits N`, `--eigen-threads N`, `--out <csv>`,
опциональные `--katago <exe>`, `--katago-config <cfg>`, `--human-model <path>`, `--normal-model <path>`.
Значения по умолчанию: 13×13, `Kyu15`, `rank_15k`, 2 партии, seed 20261218, 1 visit, 8 потоков,
`artifacts/strength/strength-<size>-<level>-<profile>.csv`.

План `StrengthPlan`: партии фиксированы seed (FNV-смешивание базового seed и номера партии),
приложение чередует цвет (чётные — чёрные, нечётные — белые); из номера партии выводится
seed для `Random` приложения и для `searchRandSeed`/`nnRandSeed` KataGo.

Матч: приложение играет своим уровнем через `AiFactory` и ONNX-модель размера доски;
соперник — KataGo v1.19.0 GTP с human SL моделью, конфиг `gtp_human5k_example.cfg`, оверрайды:
`humanSLProfile=<profile>`, `rules=tromp-taylor`, `allowResignation=false`,
`maxVisits=<maxVisits>`, `numSearchThreads=1`, `numEigenThreadsPerModel=<threads>`,
`humanSLChosenMoveIgnorePass=false`, `rootNumSymmetriesToSample=1`,
`delayMoveScale=0,delayMoveMax=0` (без искусственной задержки), `logAllGTPCommunication=false`,
`logSearchInfo=false`, `logToStderr=false`, `searchRandSeed`/`nnRandSeed` = seed партии.
Правила и коми как в приложении (Tromp-Taylor/area, коми `Komi.For(size)`), счёт и победитель —
из `GameState.Finish()` после двух пасов/лимита ходов. Цвета чередуются; результат партии:
победитель, счёт, число ходов, время, ходы, причина аборта.

Отчёт `StrengthReport`: Markdown-сводка в консоль и CSV (колонки как в прошлых замерах:
`game;size;app_level;profile;app_color;winner;app_won;black;white;moves;seconds;abort;moves_text`),
плюс сводные винрейт/запас/аборты.

Чистые части (`StrengthOptions`, `StrengthPlan`, `StrengthReport`, `StrengthRunner`,
`GtpProtocol`) живут в `GoEngine.App/Strength` и покрыты быстрыми тестами в `GoEngine.App.Tests`.
Процесс KataGo и чтение/запись GTP — в `GoEngine.App.Desktop/Diagnostics/StrengthMode.cs`.
Контракт эталонных файлов (наличие, размер, SHA-256) проверяет `ReferenceAssetFilesTests`
в `GoEngine.Tests` (как `ModelFilesTests` для основных моделей).

## Проверки

- `dotnet build src/GoEngine.sln` без предупреждений;
- новые тесты `GoEngine.App.Tests` (разбор, план, отчёт, GTP) и `GoEngine.Tests` (контракт ассетов);
- короткий живой прогон `--strength --size 9 --level Kyu30 --profile rank_20k --games 1` —
  проверка запуска и повторяемости (одинаковый seed → одинаковый план; фактическая партия
  сохраняется в CSV).

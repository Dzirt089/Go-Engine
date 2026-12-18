# Инструкция: эталонные ассеты и повторяемый замер `--strength`

Дата: 2026-12-18.

Готово. Эталонные ассеты добавлены в репозиторий и проверяются тестом, а для замеров силы
сделан повторяемый режим `--strength`.

## Добавленные эталонные ассеты — `Go-Engine/models/reference/`

- `human-sl/b18c384nbt-humanv0.bin.gz` — 99 066 230 Б (SHA-256 в README)
- `normal/g170e-b10c128-s1141046784-d204142634.txt.gz` — обычная модель KataGo для оценки паса/сдачи
- `katago/katago-v1.19.0-eigenavx2-windows-x64.zip` + `gtp_human5k_example.cfg`
- `gnugo/gnugo_3.8-13_amd64.deb` и `gnugo-3.8.tar.gz` — вспомогательный ориентир GNU Go
- `models/reference/README.md` — источники, размеры, SHA-256, лицензии и ограничения Human SL

Файлы больше не игнорируются git (`git check-ignore` пуст) и проверяются контрактным тестом
`ReferenceAssetFilesTests` (наличие, размер, SHA-256, негативный тест подмены).

## Повторяемый замер `--strength`

```powershell
dotnet run --project src/GoEngine.App.Desktop --no-build -- --strength `
  --size 13 --level Kyu15 --profile rank_15k --games 2 --seed 20261218 `
  --out artifacts/strength/13x13-kyu15-vs-rank15k.csv
```

или `./strength.ps1 …`, `./strength.sh …`.

Что делает:
- играет уровень приложения против KataGo Human SL по GTP (Tromp-Taylor, коми приложения, цвета чередуются);
- seed партий детерминирован и передаётся приложению и KataGo (`searchRandSeed`, `nnRandSeed`);
- по умолчанию `--eigen-threads 1` — при нескольких потоках Eigen повтор давал другую партию;
  задержка ответа KataGo отключена;
- пишет Markdown-сводку и CSV с колонками как в прошлых замерах;
- аргументы: `--size`, `--level`, `--profile`, `--games`, `--seed`, `--max-visits`,
  `--eigen-threads`, `--out`, опционально `--katago/--katago-config/--human-model/--normal-model`;
- Human SL — доп. модель KataGo (`-human-model`), вероятностный ориентир, а не абсолютный ранг;
  оговорка про 1 visit и 9×9/13×13 зафиксирована в `models/reference/README.md`,
  `docs/05-development.md` и в примечании к `docs/tasks/T-087-ai-strength-verification.md`.

## Проверки

- `dotnet build src/GoEngine.sln` — 0 предупреждений / 0 ошибок.
- `GoEngine.Tests`: 1421 пройдено, 2 пропущено, всего 1423 (2 мин 44 с).
- `GoEngine.App.Tests`: 1274/1274 (45 с).
- Живой прогон: `--strength --size 9 --level Kyu30 --profile rank_20k --games 1
  --seed 20261218` — партия доиграна за 8,6 с, CSV записан; два повтора с настройками
  по умолчанию дали одинаковые 100 ходов и счёт `30 : 56.5`.

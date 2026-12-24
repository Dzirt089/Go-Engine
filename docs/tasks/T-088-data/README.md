# Данные калибровки рангов T-088

Каталог для воспроизводимых артефактов калибровки силы уровней по доскам и моделям.
Файлы отслеживаются git, чтобы результаты можно было проверить на другой машине.

## Что здесь будет

- `9x9-*.csv`, `9x9-*.log` — подтверждающие матчи против KataGo Human SL для 9×9 (`Finetuned9x9`);
  для внутренних соседних пар 9×9 (`9x9-adjacent-g10.csv`, `9x9-adjacent-kyu30-kyu25-g10.csv`)
  сохранены только CSV — логи этих прогонов не сохранялись;
- `13x13-*.csv`, `13x13-*.log` — для 13×13 (`Main19x19`), включая логи соседних пар
  (`13x13-adjacent-first-run.log`, `13x13-adjacent-mid-g6.log`);
- `19x19-*.csv`, `19x19-*.log` — для 19×19 (`Main19x19`), включая лог соседних пар
  `19x19-adjacent.log`;
- `run-strength-batch.ps1` — параллельный запуск заданий `--strength` (создаётся в Task 4).

Пилотные прогоны и временные файлы можно складывать в `artifacts/rank-calibration/`
(этот каталог игнорируется git). В `docs/tasks/T-088-data/` попадают только итоговые
подтверждающие CSV, логи и скрипт.

Логи `--calibrate` для 13×13: `13x13-adjacent-first-run.log` — лог первого полного прогона
(`13x13-adjacent-first-run.csv`), `13x13-adjacent-mid-g6.log` — лог добора
(`13x13-adjacent-mid-g6.csv`). У сведённого итогового `13x13-adjacent.csv` отдельного лога нет:
он объединяет строки первого прогона и добора; поэтому прежний 13x13-adjacent.log переименован
в `13x13-adjacent-first-run.log`, а не оставлен под итоговым именем (в логе первый прогон указан
с путём `13x13-adjacent.csv`: он писался под этим именем до сведения).

## Протокол запуска

1. Собрать решение: `dotnet build src/GoEngine.sln --nologo` (сборка — один раз, последовательно).
2. Один раз последовательно прогнать `--strength`, чтобы распаковался KataGo в
   `artifacts/strength/katago-v1.19.0/` (скрипт делает это сам как warm-up).
3. Запускать `run-strength-batch.ps1` с уникальными `outName` для каждого задания.
   Параллелизм (`-Parallel`) и `--eigen-threads` подбираются под машину: суммарно не более
   числа логических ядер; фактические значения записываются в отчёт.
4. Для `--calibrate` (внутренние пары) и финальных `--strength` сохранять команды, seed,
   число партий и потоки в отчёт `docs/tasks/T-088-rank-calibration.md`.

## Формат CSV заданий

`size,level,profile,games,seed,outName`

Пример строки:

```csv
13,Kyu15,rank_15k,10,20261218,13x13-kyu15-rank15k-g10.csv
```

`outName` должен быть уникальным (скрипт проверяет повторы): у каждого процесса свой `--out`.

## Командная строка

```powershell
pwsh -NoProfile -File docs/tasks/T-088-data/run-strength-batch.ps1 `
  -JobsPath <csv> -OutputDirectory artifacts/rank-calibration/out `
  -LogDirectory artifacts/rank-calibration/logs -EigenThreads 8 -Parallel 2 `
  -ExePath src/GoEngine.App.Desktop/bin/Debug/net8.0/GoEngine.App.Desktop.exe
```

- `-EigenThreads` по умолчанию 1, `-Parallel` по умолчанию 1.
- `-ExePath` — необязательный путь к `GoEngine.App.Desktop.exe`; без него скрипт ищет
  `src/GoEngine.App.Desktop/bin/Debug/net8.0/GoEngine.App.Desktop.exe`, затем
  `.../bin/Release/net8.0/GoEngine.App.Desktop.exe` относительно корня репозитория.
  Нет файла — сначала `dotnet build src/GoEngine.sln --nologo`.
- Пути в аргументах `Start-Process` квотируются, чтобы каталоги с пробелами работали.
- Скрипт сам делает обязательный последовательный прогрев: одна партия 9×9 (`Kyu30` против
  `rank_20k`, `--games 1 --seed 20261218`) — она распаковывает KataGo в
  `artifacts/strength/katago-v1.19.0/`. Провал или таймаут прогрева (`-WarmupTimeoutSeconds`,
  по умолчанию 600 с) останавливает запуск; при ошибке/отмене запущенные процессы останавливаются
  в `finally`.
- Каждое задание пишет `--out <OutputDirectory>/<outName>` и лог `<LogDirectory>/<outName>.log`;
  после нулевого кода скрипт проверяет, что CSV существует и непуст. При ненулевом коде или
  отсутствии/пустом CSV хотя бы одного задания скрипт возвращает 1.
- `outName = warmup.csv` зарезервирован за прогревом и запрещён в CSV заданий.

## Важно

- `--eigen-threads > 1` ускоряет партии, но может менять их при одном seed (T-087);
  это условие измерения, а не ошибка. В отчёте обязательно указывать потоки.
- Не запускать сборку/тесты в той же рабочей копии одновременно с калибровочными процессами,
  если сборка или тесты пишут в общие `bin/`/`obj/`; для тестов использовать `--no-build`
  и отдельные `TEMP`/`TMP`.
- Для внутренних пар (`--calibrate`) отдельного скрипта нет: команда записывается в отчёт
  вместе с seed, числом партий и `--out`.

## Внутренние пары (`--calibrate`) и доборы

Точные команды, которыми получены файлы `*-adjacent*.csv` (запуск из корня репозитория после
`dotnet build src/GoEngine.sln --nologo`):

```powershell
# 9x9: полный прогон соседних пар и добор пары Kyu30–Kyu25 после исправления Kyu30
dotnet run --project src/GoEngine.App.Desktop --no-build -- --calibrate --size 9 --pairs adjacent --games 10 --seed 20261213 --out docs/tasks/T-088-data/9x9-adjacent-g10.csv
dotnet run --project src/GoEngine.App.Desktop --no-build -- --calibrate --size 9 --levels Kyu30,Kyu25 --pairs adjacent --games 10 --seed 20261213 --out docs/tasks/T-088-data/9x9-adjacent-kyu30-kyu25-g10.csv

# 13x13: первый полный прогон и добор трёх затронутых пар (Kyu15–Kyu10, Kyu10–Kyu8, Kyu8–Kyu5)
dotnet run --project src/GoEngine.App.Desktop --no-build -- --calibrate --size 13 --pairs adjacent --games 6 --seed 20261213 --out docs/tasks/T-088-data/13x13-adjacent-first-run.csv
dotnet run --project src/GoEngine.App.Desktop --no-build -- --calibrate --size 13 --levels Kyu15,Kyu10,Kyu8,Kyu5 --pairs adjacent --games 6 --seed 20261213 --out docs/tasks/T-088-data/13x13-adjacent-mid-g6.csv

# 19x19: итоговый прогон соседних пар
dotnet run --project src/GoEngine.App.Desktop --no-build -- --calibrate --size 19 --pairs adjacent --games 4 --seed 20261213 --out docs/tasks/T-088-data/19x19-adjacent.csv
```

`13x13-adjacent.csv` — сведённый результат: строки Kyu30–Kyu20 и Kyu5–Dan5 взяты из
`13x13-adjacent-first-run.csv`, строки Kyu15–Kyu10, Kyu10–Kyu8 и Kyu8–Kyu5 — из
`13x13-adjacent-mid-g6.csv`; отдельной команды и отдельного лога у сведённого файла нет.

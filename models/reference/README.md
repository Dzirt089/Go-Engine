# Эталонные ассеты для замеров силы ИИ

Файлы лежат в репозитории, чтобы повторный замер силы уровней не зависел от внешних
загрузок. Проверяются `ReferenceAssetFilesTests` (наличие, размер, SHA-256).

| Файл | Размер, Б | SHA-256 | Источник | Назначение |
|---|---:|---|---|---|
| `human-sl/b18c384nbt-humanv0.bin.gz` | 99 066 230 | `637746E44F0EFE00AD1245A50AA9BBF0716EFE364C43965EAD97BD6835D84AB5` | https://github.com/lightvector/KataGo/releases/download/v1.15.0/b18c384nbt-humanv0.bin.gz | Human SL модель KataGo: имитация игроков рангов `rank_20k…rank_9d` (внешний ориентир человеческой шкалы) |
| `normal/g170e-b10c128-s1141046784-d204142634.txt.gz` | 14 466 254 | `3D8A24697BA25FE4DA39AF4C2B6BD405907B0AD8295322F5A550FA2D8FE4A2F4` | https://github.com/lightvector/KataGo/releases/download/v1.3/g170e-b10c128-s1141046784-d204142634.txt.gz | Обычная (commonsense) модель KataGo — нужна только для оценки паса/сдачи в human SL GTP |
| `katago/katago-v1.19.0-eigenavx2-windows-x64.zip` | 6 051 263 | `7588BD946392F8D7F6DC84BBF4420BCD03C6176BB31A2CA38E69DB63A23A89ED` | https://github.com/lightvector/KataGo/releases/download/v1.19.0/katago-v1.19.0-eigenavx2-windows-x64.zip | Исполняемый файл KataGo v1.19.0 (Eigen/CPU, Windows x64); распаковывается стендом `--strength` в `artifacts/strength/` |
| `katago/gtp_human5k_example.cfg` | 12 246 | `B82B4420A0793874E747AC7D4960C1FC82331DB1CBA835F0BC7420CDF91D8357` | из релиза KataGo v1.19.0 (внутри zip) | Базовая конфигурация human SL; стенд переопределяет профиль, правила, визиты и seed |
| `gnugo/gnugo_3.8-13_amd64.deb` | 1 563 570 | `A6A0FA9419C85DE3C655BA3D8665D6CF36CAA7EAA2D489C9208738D7F37B160B` | https://archive.ubuntu.com/ubuntu/pool/universe/g/gnugo/gnugo_3.8-13_amd64.deb | Вспомогательный ориентир GNU Go 3.8 для Linux x64 (использовался в ручных проверках, не является эталоном человеческих рангов) |
| `gnugo/gnugo-3.8.tar.gz` | 3 200 454 | `DA68D7A65F44DCF6CE6E4E630B6F6DD9897249D34425920BFDD4E07FF1866A72` | https://ftp.gnu.org/gnu/gnugo/gnugo-3.8.tar.gz | Исходный код GNU Go 3.8 (GPL) к пакету выше |

Лицензии: код и веса KataGo — MIT с оговорками третьих сторон (LICENSE репозитория
lightvector/KataGo; среди зависимостей есть компоненты со своими лицензиями), GNU Go 3.8 —
GPLv3 (проверено по `COPYING` в `gnugo-3.8.tar.gz`). Human SL модель — 94,5 МиБ, меньше лимита
GitHub 100 МиБ на файл; `.bin.gz` в корне `models/` по-прежнему не индексируются (D-117).

**Лицензионный риск и поставка.** Эти файлы — dev-only эталоны для замеров силы: релизные архивы,
установщик и APK их не содержат (`build.yml` копирует только `models/*.onnx`, а не `models/reference/`).
Тем не менее GPLv3-бинарник и исходники GNU Go лежат в git-репозитории с MIT-лицензией проекта;
распространение таких файлов в репозитории/автоматических source-архивах GitHub и условия
совместимости требуют юридической оценки (варианты: вынести `models/reference/` в отдельный
репозиторий/релиз, пометить отдельной лицензией, удалить после завершения замеров). Решение не
принято; зафиксировано в `THIRD-PARTY-NOTICES.md` и `docs/tasks/T-089-unverified-device-only.md`.

## Ограничения Human SL

Human SL — не отдельный движок, а дополнительная модель KataGo, предсказывающая ходы людей
указанного ранга. Профиль задаёт целевой стиль/уровень, но это вероятностный ориентир, а не
абсолютный Elo. При одном визите сырая human-политика может недотягивать до заявленной метки;
модель обучалась преимущественно на 19×19, поэтому на 9×9/13×13 соответствие рангу особенно
условно. Матчи `--strength` годятся для сравнения и поиска грубых расхождений (например,
«15 кю» уверенно бьёт профили 15k/10k), но не для точной аттестации человеческого ранга;
число визитов настраивается `--max-visits`.

## Повторяемый замер

```powershell
dotnet run --project src/GoEngine.App.Desktop --no-build -- --strength `
  --size 13 --level Kyu15 --profile rank_15k --games 2 --seed 20261218 `
  --out artifacts/strength/13x13-kyu15-vs-rank15k.csv
```

Описание режима, аргументов и отчёта — `docs/05-development.md`. Для Linux/macOS нужен
свой бинарник KataGo: путь передаётся через `--katago <exe>` (и при необходимости
`--katago-config`); ассеты моделей от платформы не зависят.

Калибровка рангов T-088 выполнена по этой методике: таблица `RankCalibration`
(`src/GoEngine.AI/Selectors/RankCalibration.cs`), отчёт и данные —
`docs/tasks/T-088-rank-calibration.md`, `docs/tasks/T-088-data/`, решение — `DECISIONS.md` D-163.

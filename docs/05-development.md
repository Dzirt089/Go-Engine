# 05. Разработка: окружение, сборка, тесты, проверки

## Что нужно

| Инструмент | Версия | Зачем |
|---|---|---|
| .NET SDK | 8.0.x (CI и Android-голова; у головы свой `global.json`); корневой `global.json` допускает более новый SDK для настольной части (`rollForward: latestMajor`) | сборка и тесты |
| PowerShell 7 (`pwsh`) | любая | `check.ps1`, вспомогательные скрипты (Windows) |
| Android SDK + workload `android` | для APK | штатная цель проекта — `net8.0-android34.0` (`csproj`, `build.yml`, `global.json` головы). В среде без .NET SDK 8 APK под неё не собирается; в T-086 Debug-APK был собран временной головой `net10.0-android36.0`. В CI `build.yml` собирает подписанный Release под `net8.0-android34.0`, а `ci.yml` — Debug-сборку головы без подписи |
| Эмулятор Android | AVD `Android_Emulator_35` | живые проверки |

Остальное — пакеты NuGet, версии централизованы в `Directory.Packages.props`.

## Быстрый старт

```powershell
# сборка
dotnet build src/GoEngine.sln

# тесты (основной путь)
dotnet test src/GoEngine.sln

# приложение настольное
dotnet run --project src/GoEngine.App.Desktop

# полная проверка проекта (definition of done)
./check.ps1
./check.sh            # Linux/macOS
```

Если `dotnet test` в среде падает до запуска тестов (Win32Exception (5) в vstest), используйте
запасной прогон через `src/GoEngine.Tools.TestRunner`:

```powershell
$env:TEMP='artifacts/test-temp'; $env:TMP=$env:TEMP
dotnet build src/GoEngine.sln
dotnet run --project src/GoEngine.Tools.TestRunner --no-build -- src/GoEngine.Tests/bin/Debug/net8.0/GoEngine.Tests.dll
dotnet run --project src/GoEngine.Tools.TestRunner --no-build -- src/GoEngine.App.Tests/bin/Debug/net8.0/GoEngine.App.Tests.dll
dotnet run --project src/GoEngine.Tools.TestRunner --no-build -- src/GoEngine.App.Headless.Tests/bin/Debug/net8.0/GoEngine.App.Headless.Tests.dll
```

## Что делает `check.ps1`

1. Собирает решение без предупреждений (warnings-as-errors).
2. Гоняет **три** набора тестов: домен (`GoEngine.Tests`), приложение (`GoEngine.App.Tests`) и headless-UI (`GoEngine.App.Headless.Tests`).
3. Прогоняет проверочные режимы приложения без окна: список — в `check.ps1`, описание — ниже.
4. Опционально `--stress` — много партий подряд.

Код возврата ≠ 0 — проверка не пройдена. CI (`ci.yml`) выполняет те же шаги раздельно, чтобы в списке шагов было видно, что упало: Linux — сборка, `dotnet test`, те же проверочные режимы (включая `--stress`) и аудит пакетов; Windows — `./check.ps1` целиком. Android-голова собирается в `ci.yml` Debug-сборкой без подписи; релизная сборка APK и установщика — в `build.yml` (вызывается из `latest.yml` после `verify` с `check.sh` и из `release.yml` по тегу).

## Проверочные режимы без окна

Реализация — `src/GoEngine.App.Desktop/Diagnostics` (`ModeArguments`, `ModeRunner`, `CheckModes`).
Запуск: `dotnet run --project src/GoEngine.App.Desktop --no-build -- --mode`.

| Режим | Что проверяет |
|---|---|
| `--smoke` | запуск без окна: сборка и точка входа целы |
| `--check` | попадание щелчка в точку доски |
| `--state` | данные панели статуса |
| `--settings` | запись/чтение настроек |
| `--sgf` | запись/чтение партии по линейному пути SGF (`SgfStore.Save`/`Load`) |
| `--animation` | анимация камней |
| `--e2e` | полный сценарий партии |
| `--stress` | нагрузка: много партий подряд |
| `--render`, `--render-anim`, `--render-territory` | рендер PNG тем же рендерером, что на экране |
| `--result` | баннер итога: победа/поражение/ничья |
| `--problems` | задачи: подписи, линия решения, отказ постороннему ходу |
| `--territory` | подсчёт: территория, пленные, мёртвые |
| `--clock` | часы партии: старт, пауза, возобновление, отмена |
| `--update` | обновление на подставном ответе сервера |
| `--calibrate` | ручная калибровка силы уровней: матрица «уровень против уровня» (в `check` не входит: часы) |
| `--strength` | ручной замер силы уровня против эталонного KataGo Human SL (в `check` не входит: минуты) |
| `--crash-test` | проверка лога падений (в `check` не входит: падает намеренно) |

Новый проверочный режим: константа в `ModeArguments`, ветка в `ModeRunner`, запуск в `check.ps1`, `check.sh` и в `ci.yml`.
Ручные режимы (`--calibrate`, `--strength`, `--crash-test`) в `check` не входят.
`check.ps1` на Windows дополнительно имеет запасной прогон через `GoEngine.Tools.TestRunner`, если
хост vstest не стартует в среде (раздел «Быстрый старт»); на Linux-агенте используется обычный `dotnet test`.

Калибровка: `dotnet run --project src/GoEngine.App.Desktop --no-build -- --calibrate --size 9 --games 10 --pairs all --seed 20261213 --out artifacts/calibration-9x9.csv`.
Аргументы `--size 9|13|19`, `--games N`, `--pairs all|adjacent`, `--seed N`, `--out <путь>`;
необязательный `--levels Kyu30,Kyu25` сужает лестницу (короткий смоук, точечный замер).
Неизвестный аргумент — ошибка и код 1. Таблица печатается в консоль, CSV пишется в `--out`.

Повторяемый замер силы против эталона:
`dotnet run --project src/GoEngine.App.Desktop --no-build -- --strength --size 13 --level Kyu15 --profile rank_15k --games 2 --seed 20261218 --out artifacts/strength/13x13-kyu15-vs-rank15k.csv`
(или `./strength.ps1 --size 13 --level Kyu15 --profile rank_15k --games 2`, `./strength.sh …`).
Аргументы: `--size 9|13|19`, `--level <имя DifficultyLevel>`, `--profile <rank_*/preaz_*/proyear_*>`,
`--games 1..1000` (по умолчанию 2), `--seed` (20261218), `--max-visits 1..1000` (1),
`--eigen-threads 1..64` (1 — ради повторяемости; при нескольких потоках Eigen порядок сложений
может меняться и тот же seed даёт другую партию), `--out <csv>`; опционально `--katago <exe>`, `--katago-config <cfg>`,
`--human-model <path>`, `--normal-model <path>`. Значения по умолчанию — 13×13, `Kyu15`,
`rank_15k`, CSV в `artifacts/strength/strength-<size>-<level>-<profile>.csv`.
Цвета чередуются (чётные партии — чёрные), seed партии выводится из базового seed, тот же seed
передаётся KataGo в `searchRandSeed`/`nnRandSeed`; правила Tromp-Taylor (площадь, позиционное
суперко), коми как в приложении; задержка ответа KataGo отключена (`delayMoveScale=0`).
Эталонные файлы — в `models/reference/` (см. `models/reference/README.md`): при первом
запуске Windows-архив KataGo распаковывается в `artifacts/strength/katago-v1.19.0/`.
Для Linux/macOS нужен свой бинарник KataGo через `--katago`.
Отчёт печатается в консоль (Markdown) и пишется в CSV с колонками
`game;size;app_level;profile;app_color;winner;app_won;black;white;moves;seconds;abort;moves_text`.
Оговорка: Human SL — дополнительная модель KataGo (`-human-model`), имитирующая ходы людей
профиля `humanSLProfile`; это вероятностный ориентир, а не абсолютный ранг. При `--max-visits 1`
сырая human-политика может недотягивать до заявленной метки, а на 9×9/13×13 модель обучалась
преимущественно вне этих размеров; результаты годятся для сравнительной проверки и поиска
грубых расхождений, а не для точной аттестации человеческого ранга.

Сила нейросетевых уровней калибруется отдельно по доскам: таблица `RankCalibration`
(`src/GoEngine.AI/Selectors/RankCalibration.cs`, `LevelStrength` — итерации MCTS с сетью и доля
случайности) — единственный источник силы на сетевом пути для пар «ступень × доска».
9×9 калибруется под `kata9x9-finetuned`, 13×13 и 19×19 — под `kata1-b28c512nbt` (`Main19x19`),
но отдельными строками таблицы. Без модели ранги остаются номинальными: работает перебор
`PlayoutBudget`/`TimeBudget`, а не таблица. Таблица откалибрована под текущие файлы моделей
(T-088, D-163); смена модели или появление второй модели на той же доске требует
перекалибровки и расширения ключа таблицы. `AiFactory` на сетевом пути берёт итерации и долю
случайности из `RankCalibration.For(level, boardSize)`, путь без модели не меняется.
Повторная калибровка: пилоты и подтверждение — `--strength` (профили `rank_*`; 9×9 и 13×13 —
10 партий на точку, 19×19 — не меньше 6), внутренние пары — `--calibrate --pairs adjacent`;
условия (seed, `--eigen-threads`, выборка) и результаты — в `docs/tasks/T-088-rank-calibration.md`
и `docs/tasks/T-088-data/`. Калибровочные матчи можно параллелить отдельными процессами
с уникальными `--out`/логами (`docs/tasks/T-088-data/run-strength-batch.ps1`), после одного
прогревочного запуска; `check.ps1` остаётся итоговым последовательным гейтом.

SGF: старый линейный путь (`SgfStore.Save`/`Load`) проверяет режим `--sgf`; дерево вариантов
(`SgfStore.SaveTree`/`LoadTree`, `SgfReader.ReadTree`) в проверочный режим не входит — его держат
тесты `SgfTreeTests`, а живой обмен с чужими программами (Sabaki) не проверялся — см. `docs/tasks/T-086-report.md`, §8.

## Как писать код: краткая выжимка Style Bible

Полностью — `AGENTS.md` (обязателен). Самое важное:

- слои `Core ← AI ← Problems ← App` и `Core ← Multiplayer ← App`; нарушение — критический дефект;
- `sealed`, file-scoped namespace, `_camelCase`, `[]` для коллекций, `IReadOnlyList<T>` наружу;
- доменные типы — `Enumeration`, не `enum`;
- ожидаемые исходы — `Result`, `DomainException` только на инварианты;
- `TimeProvider` вместо `DateTime.Now`; инжектированный `Random`;
- логи только в `App` и через `[LoggerMessage]`; в `Core`/`AI` — никаких;
- XML-доки и комментарии на русском, объясняют **почему**;
- тесты: xUnit, имена на русском, один тест — одно утверждение, регрессии подписываются.

Формат ответа при генерации кода: слой → папка → имя файла → **полный файл** → тесты →
«какие правила Style Bible применены». Если правило противоречит запросу — спросить.

## Git и задачи

- Ветки и пуш — по `docs/00-setup.md` (раздел «Схема remote — по факту»): remote один,
  `origin` → GitHub; пуш в `main` — это выпуск. Сообщение — по сути изменения, ссылка на `D-xxx`/`T-xxx`.
- Задачи — `docs/tasks/T-0NN-*.md` (в git); отчёты QA — `artifacts/` локально, в git не входят.
- Решение оформляется как `## D-0xx. Название` в `DECISIONS.md` (причина, последствия, альтернативы).
- `artifacts/`, `tools/` и рабочие документы агента (`.gitignore`) в git не входят.
- Перед коммитом: `./check.ps1`, `git add src <документы>`, осмысленное сообщение.

## Общие ресурсы (важно)

1. **Сборка и тесты — один ресурс.** Параллельный `dotnet build`/`dotnet test` в одной рабочей копии
   валит копирование dll (MSB3027). Запускать по очереди.
2. **Живой интерфейс — один на машину.** Блокировка `%TEMP%\goengine-ui.lock`: занял → сделал →
   освободил. Не убивать чужие процессы по имени — только свой по PID.
3. **Эмулятор — один на агента.** Каждому прогону свой AVD или последовательная работа;
   переключение задач на чужом экране делает прогон невалидным.
4. **Параллельный запуск.** После одного `dotnet build src/GoEngine.sln` проекты тестов можно
   запускать параллельно с `--no-build` и раздельными `TEMP`/`TMP`. Матчи `--strength` —
   отдельными процессами с уникальными `--out` и логами; `--eigen-threads > 1` может менять
   партию при том же seed, значение потоков и seed фиксируются в отчёте. Итоговый гейт —
   последовательный `check.ps1` в PowerShell 7.

## Типовые проблемы

| Симптом | Причина | Что делать |
|---|---|---|
| MSB3027/MSB3021 «файл занят» | параллельная сборка/зависший TestRunner | закрыть зависший процесс по PID, пересобрать |
| `dotnet test` падает с Win32Exception (5) | хост vstest не стартует в среде | `TestRunner` (см. выше) |
| XAML-ошибки AVLN2000 | неверное свойство у контрола (например, `ItemSpacing` у `WrapPanel`) | читать сообщение, заменить на поддерживаемое |
| `CS0246`/`CS0103` в Android-коде | имя `Android` перекрыто пространством `GoEngine.App.Android` | писать `global::Android...` |
| промахи тапов на Android | смещение отрисовки/касаний на высоту статус-бара | цели ≥64 dp; см. D-107 |
| «висит на стартовой картинке» | правки в подготовке или создании оболочки | проверить на эмуляторе до выпуска |

## Полезные артефакты

- логи приложения: каталог данных (`AppDataPaths`), на Android — `Android/data/com.goengine.app/files/logs/`;
- отчёты QA и ревизий: `artifacts/qa*/`, `artifacts/fix*/` (не в git);
- скриншоты живых прогонов: рядом с отчётами;
- PNG проверочного рендера: режимы `--render*`.

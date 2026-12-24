# Сторонние компоненты и лицензии Go Engine

> Документ собран по `src/Directory.Packages.props`, `LICENSE`, `models/README.md`,
> `models/reference/README.md` и лицензиям первоисточников на 2026-12-23. Это **не юридическое
> заключение**: перед коммерческим распространением нужна проверка юристом, а полные тексты
> лицензий следует брать из пакетов NuGet и исходных репозиториев (при необходимости — включать
> в поставку и экран «О программе»). См. `docs/tasks/T-089-unverified-device-only.md`.

## Проект

Go Engine — лицензия MIT, `LICENSE` (Copyright (c) 2026 Dzirt089).

## Компоненты, входящие в поставку (настольные архивы/установщик, APK)

| Компонент | Версия | Лицензия | Примечание |
|---|---|---|---|
| .NET Runtime 8 | 8.x (self-contained publish) | MIT | входит в self-contained сборки |
| Avalonia, Avalonia.Skia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Android | 11.3.23 | MIT | UI-фреймворк и платформенные пакеты |
| SkiaSharp | 3.116.1 | MIT | управляемая обёртка; нативные библиотеки Skia распространяются под своей лицензией (BSD-3-Clause) |
| SkiaSharp.NativeAssets.Linux | 3.116.1 | MIT | нативная библиотека Skia для Linux (в настольной сборке Linux) |
| Microsoft.ML.OnnxRuntime | 1.20.1 | MIT | вывод ONNX-моделей; в APK используется android-сборка из AAR |
| Microsoft.Extensions.Logging, Microsoft.Extensions.Logging.Abstractions | 8.0.1 / 8.0.2 | MIT | логирование |
| Microsoft.Extensions.DependencyInjection | 8.0.1 | MIT | композиционный корень |
| Модель `kata1-b28c512nbt-adam-s11165M-d5387M.uint8.onnx` | 75 176 902 Б | MIT (по карточке модели) | веса KataGo (lightvector/KataGo, MIT) и ONNX-конвертация kaya-go; карточка https://huggingface.co/kaya-go/kaya заявляет MIT, репозиторий `kaya-go/kaya` — AGPL-3.0 (вопрос применимости к производной модели требует юридической проверки) |
| Модель `kata9x9-finetuned.uint8.onnx` | 26 831 536 Б | MIT (веса KataGo) | производная от нативной модели KataGo `kata9x9-b18c384nbt-20231025.bin.gz` (релиз `v1.13.2-kata9x9` lightvector/KataGo), конвертация скриптами проекта |

## Компоненты только для тестов и разработки (в продуктовые архивы/APK не входят)

| Компонент | Версия | Лицензия |
|---|---|---|
| xunit, xunit.runner.utility, xunit.runner.visualstudio | 2.9.3 / 2.9.3 / 2.8.2 | Apache-2.0 |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT |
| Microsoft.Extensions.TimeProvider.Testing | 9.0.0 | MIT |
| Avalonia.Headless, Avalonia.Headless.XUnit | 11.3.23 | MIT |
| SkiaSharp.NativeAssets.Linux (в тестовом проекте) | 3.116.1 | MIT |

## Эталонные ассеты `models/reference/` (dev-only, в поставку не входят)

По `build.yml` в релизные архивы, установщик и APK попадают только `models/*.onnx`, а не
`models/reference/`. Файлы используются стендом `--strength` и ручными замерами.

| Файл | Лицензия | Примечание |
|---|---|---|
| `human-sl/b18c384nbt-humanv0.bin.gz` | MIT (модели KataGo) | Human SL модель светлого вектора (lightvector/KataGo), источник в `models/reference/README.md` |
| `normal/g170e-b10c128-s1141046784-d204142634.txt.gz` | MIT (модели KataGo) | обычная модель KataGo для оценки паса/сдачи |
| `katago/katago-v1.19.0-eigenavx2-windows-x64.zip` | MIT с оговорками | сборка KataGo v1.19.0; в репозитории KataGo есть сторонние компоненты со своими лицензиями (см. LICENSE и `cpp/external`) |
| `katago/gtp_human5k_example.cfg` | MIT (в составе релиза KataGo) | конфигурация human SL |
| `gnugo/gnugo_3.8-13_amd64.deb`, `gnugo/gnugo-3.8.tar.gz` | **GPLv3** | GNU Go 3.8; проверено по `COPYING` в архиве исходников. GPL-бинарник и исходники лежат в репозитории с MIT-лицензией проекта — риск и варианты (вынести/пометить/удалить) описаны в `models/reference/README.md` и T-089 |

## Примечания

- Версии прямых зависимостей объявлены в `src/Directory.Packages.props` (Central Package Management);
  транзитивные пакеты приходят из NuGet и могут иметь собственные лицензии — их тексты находятся
  в пакетах/репозиториях.
- `LICENSE` и этот файл копируются в настольные архивы и установщик шагом `build.yml`;
  для APK и экрана «О программе» включение уведомлений — открытый пункт (T-089).
- Лицензии весов и производных моделей, а также совместимость GPLv3-ассетов с MIT-репозиторием
  требуют внешней юридической оценки; документ не заменяет её.

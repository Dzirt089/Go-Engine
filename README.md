# Го: настольная игра

Офлайн-приложение для игры в го и обучения: партия против ИИ, партия двух людей по локальной
Wi-Fi, задачи, уроки, партии-разборы, словарь терминов. Windows, Linux, macOS, Android.

**Стек:** C# 12, .NET 8, Avalonia UI 11, SkiaSharp, xUnit. ИИ — MCTS внутри процесса, нейросетевая
оценка по моделям ONNX (v2).

## Быстрый старт

```powershell
dotnet build src/GoEngine.sln
dotnet run --project src/GoEngine.App.Desktop
./check.ps1          # полная проверка: сборка, тесты, режимы
```

## Документация

- [Материалы для разработчиков](docs/README.md) — с чего начать и что где искать.
- [Вводная презентация](docs/GoEngine-onboarding.pptx) — 12 слайдов для кик-оффа.
- [Онбординг чек-лист](docs/onboarding-checklist.md) — первая неделя.
- [PROJECT.md](PROJECT.md) — манифест проекта.
- [AGENTS.md](AGENTS.md) — Style Bible (обязательна для кода).
- [AGENTS_GO.md](AGENTS_GO.md) — Go-специфика кода и тестов: дополнение к Style Bible.
- [docs/00-setup.md](docs/00-setup.md) — первый день на новой машине: окружение, клон, remote, выпуск.
- [GO_RULES.md](GO_RULES.md) — правила го и их понимание в продукте.
- [DECISIONS.md](DECISIONS.md) — архитектурные решения.
- [REQUIREMENTS.md](REQUIREMENTS.md) — реестр требований: что просили, статус, критерий приёмки.
- [docs/10-implementation-log.md](docs/10-implementation-log.md) — хронология реализации.
- [PRIVACY.md](PRIVACY.md) — что приложение делает с данными (черновик фактов, не юридическое заключение).
- [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) — сторонние компоненты и лицензии.
- [docs/tasks/T-089-unverified-device-only.md](docs/tasks/T-089-unverified-device-only.md) — что не
  проверено без устройства и какие внешние ограничения остаются.

## Выпуск

Push в `main` запускает CI и сборку `latest` (публикация — только после зелёной проверки `verify`);
релиз `v0.2.<N>` (плавающий `latest`, `update.json`) собирается из `main`, а версионная веха — по тегу
(ассеты существующего релиза тега не перезаписываются). APK — `com.goengine.app-Signed.apk` из релиза.
Перед публикацией обязателен смоук на устройстве — подробно в
[docs/06-release-and-quality.md](docs/06-release-and-quality.md).

## Обратная связь

О проблемах и предложениях — [Issues репозитория](https://github.com/Dzirt089/Go-Engine/issues)
или письмом/через владельца проекта. В приложении на экране «О программе» есть раздел
«Как сообщить о проблеме»: инструкция, кнопка «Скопировать сведения о проблеме» и ссылка на
Issues; на Android там же — кнопка «Поделиться логом» (системное меню отправки через
`FileProvider`).

## Лицензия

Проект распространяется по лицензии MIT — полный текст в [LICENSE](LICENSE). Сторонние компоненты
и их лицензии перечислены в [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md); файлы `models/reference/`
(в том числе GNU Go под GPLv3) — dev-only и в релизные архивы/установщик/APK не входят.

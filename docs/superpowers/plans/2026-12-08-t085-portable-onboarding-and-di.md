# T-085. План выполнения (A–E)

**Ветка:** `task/T-085-portable-onboarding-and-di`. **База:** `a156ec8` / `v0.2.138`.
**Дизайн:** `docs/superpowers/specs/2026-12-08-t085-portable-onboarding-and-di-design.md`.
**Правила:** фаза = набор задач; после каждой фазы сборка, тесты, `check.ps1`, коммит с `D-141+`.

## Общие правила

- Тесты не ослаблять и не переписывать под код. Сначала падающий тест, потом код.
- Сборка и тесты — один ресурс: только последовательно, в одной рабочей копии.
- Живой интерфейс — один на машину: блокировка `%TEMP%\goengine-ui.lock`, свой PID, свой каталог `artifacts/`.
- `main` не пушим. Ветку и PR — можно.
- `CommunityToolkit.Mvvm` не внедряем; модели остаются в git, LFS не вводим.

## T0. Базовая линия
**Файлы:** нет. **Делать:** `git log -1`, `dotnet build src/GoEngine.sln`, `dotnet test`, `./check.ps1`,
`Get-FileHash models/*.onnx`. **Проверка:** всё зелёное, 0 предупреждений, числа тестов записаны в отчёт.
Красное — стоп и доклад, а не «лечим по пути».

## Фаза A — переносимость и документы

### T1. Style Bible и рабочие документы в git (D-141)
**Файлы:** `.gitignore`, `AGENTS.md`, `backend.md`, `prompts.md`, `samples/`.
**Делать:** убрать из `.gitignore` строки `/AGENTS.md` и `/AGENTS_GO.md` (остальное не трогать), добавить всё в индекс.
**Проверка:** `git ls-files` содержит эти пути; `git check-ignore -v` по ним пуст; `git status` чист.

### T2. AGENTS.md: ссылки и таблица слоёв (D-141)
**Файлы:** `AGENTS.md`. **Делать:** таблица слоёв по факту (`Core`, `AI`, `Problems`, `Multiplayer`, `App`, `Tests`);
`STATE.md` → `docs/08-known-issues.md`; `samples/` → `docs/05-development.md` и `src`; `GIT.md` → `docs/00-setup.md`.
**Проверка:** все упомянутые файлы существуют; `git grep -n -E 'STATE\.md|GIT\.md|TASKS/' -- AGENTS.md` пуст.

### T3. AGENTS_GO.md (D-141)
**Файлы:** `AGENTS_GO.md` (новый). **Делать:** перенести Приложение B задачи, починить ссылки, добавить `Multiplayer`.
**Проверка:** файл в git; относительные ссылки ведут в существующие файлы.

### T4. backend.md под .NET 8 и Avalonia (D-142)
**Файлы:** `backend.md`. **Делать:** заменить чужой стек (.NET 10, DDD, SQL Server 2012, xunit.v3, WPF, Blazor) на фактические
правила проекта: net8.0, C# 12, Avalonia 11, xUnit 2.9.3, SkiaSharp, слои Core/AI/Problems/Multiplayer/App, `Result`/`DomainException`.
Сохранить форму: разделы, таблицы, стоп-лист. **Проверка:** `grep -iE 'sql server|openjson|ddd|blazor|wpf|xunit\.v3|net ?10'` пуст;
`AGENTS.md` ссылается на существующий файл.

### T5. LICENSE (D-143)
**Файлы:** `LICENSE`, `README.md`. **Делать:** MIT, `Copyright (c) 2026 Dzirt089`; раздел «Лицензия» в `README.md`.
**Проверка:** файл в git; ссылка из README открывается; `PROJECT.md` упоминает лицензию.

### T6. docs/00-setup.md (D-143)
**Файлы:** `docs/00-setup.md` (новый). **Делать:** 13 разделов из задачи: требования, клон, remote (по факту: `origin` → GitHub),
сборка/тесты/`check`, модели и SHA, Android (workload/JDK/SDK/подпись секретами CI), CI и релиз, живые проверки, что не в git,
известные ограничения, типовые проблемы, чек-лист первого дня. **Проверка:** ≥150 строк; каждая команда выполнена на этой ревизии;
ни одной ссылки на отсутствующий файл.

### T7. Чистка ссылок (D-143)
**Файлы:** `README.md`, `docs/README.md`, `docs/05`, `docs/06`, `docs/07`, `docs/08`, `docs/onboarding-checklist.md`, `PROJECT.md`.
**Делать:** `git grep -n -E 'AGENTS\.md|AGENTS_GO\.md|GIT\.md|STATE\.md|TASKS/|REPORTS/|samples/|models-v1'` и обработать каждое упоминание.
**Проверка:** по относительным ссылкам нет 404; `docs/00-setup.md` и `AGENTS_GO.md` упомянуты в `README` и `docs/README`.

### T8. Модели: README и тест SHA-256 (D-144)
**Файлы:** `models/README.md`, `src/GoEngine.Tests/Support/ModelFile.cs`, `src/GoEngine.Tests/ModelFilesTests.cs` (новый).
**Делать:** убрать ложь про хеши в `ModelFile.cs` и про отсутствующий 9×9; тест проверяет существование и SHA-256 обоих файлов.
**Проверка:** тест падает на испорченном файле (проверить подменой байта во временной копии) и зелёный на текущих.

## Фаза B — DI и композиционный корень

### T9. Пакет и композиционный корень (D-145)
**Файлы:** `src/Directory.Packages.props`, `src/GoEngine.App/GoEngine.App.csproj`, `src/GoEngine.App/Composition/AppComposition.cs`,
`PROJECT.md`, `src/GoEngine.App/App.axaml.cs`.
**Делать:** `Microsoft.Extensions.DependencyInjection` 8.0.x; регистрации синглтонов (настройки, тема, прогресс, обновления, оболочка,
главная/задачная/урочная/разборная модели, `GlossaryViewModel` transient); `ValidateOnBuild`/`ValidateScopes` в DEBUG; один `BuildServiceProvider`.
**Проверка:** `dotnet build` без предупреждений; `dotnet list package` без лишних пакетов.

### T10. Desktop-голова (D-145)
**Файлы:** `src/GoEngine.App.Desktop/Program.cs`, `src/GoEngine.App/App.axaml.cs`, `src/GoEngine.App/Views/MainWindow.axaml(.cs)`.
**Делать:** голова регистрирует платформенные зависимости (оценщик, модели, звук, установщик обновлений, каталоги, выход, подготовку);
`App` собирает провайдер и резолвит `MainWindow`/`ShellView`. Статические `App.*` удаляются из прод-пути.
**Проверка:** `grep` по `new ShellViewModel|ShellViewModel.Create` в прод-путях пуст; Desktop запускается, экран загрузки сменяется оболочкой.

### T11. Android-голова (D-145)
**Файлы:** `src/GoEngine.App.Android/MainActivity.cs`, `AndroidModelStartup.cs`.
**Делать:** те же регистрации через `ISingleViewApplicationLifetime`; освобождение провайдера в `OnDestroy`.
**Проверка:** `dotnet build src/GoEngine.App.Android/...csproj -c Debug` (если есть .NET 8 SDK и workload; иначе — «не проверено»).

### T12. Тесты композиции (D-145)
**Файлы:** `src/GoEngine.App.Tests/Composition/CompositionTests.cs` (новый).
**Делать:** провайдер собирается, `ShellViewModel` резолвится, ключевые сервисы — одиночки, зависимости не `null`.
**Проверка:** тест краснеет при удалённой регистрации и зеленеет после возврата.

## Фаза C — качество UI

### T13. Avalonia до последней 11.x (D-146)
**Файлы:** `src/Directory.Packages.props`, `PROJECT.md`. **Делать:** поднять все `Avalonia*` до последней стабильной 11.x.
**Проверка:** сборка, все тесты, `check.ps1`, живой запуск Desktop; 12.x не берём.

### T14. Headless: пакеты и стенд (D-147)
**Файлы:** `src/Directory.Packages.props`, `src/GoEngine.App.Tests/GoEngine.App.Tests.csproj`, `src/GoEngine.App.Tests/Support/HeadlessApp.cs`.
**Делать:** `Avalonia.Headless`, `Avalonia.Headless.XUnit` той же версии; стенд с `FluentTheme` и стилями `App.axaml`, Skia-рендер.
**Проверка:** тест со скриншотом кадра проходит без окна; в отчёте — что окно не появлялось.

### T15. Headless UI-тесты (D-147)
**Файлы:** `src/GoEngine.App.Tests/Views/ShapeChipHeadlessTests.cs`, `BoardInputHeadlessTests.cs`, `ShellNavigationHeadlessTests.cs`.
**Делать:** клик по чипу меняет выбор и класс `selected`; смена свойств доски инвалидирует кадр; клик по доске ставит камень;
переключение экранов не теряет состояние. **Проверка:** каждый тест краснеет на снятом поведении и зеленеет на текущем.

### T16. Доступность (D-148)
Файлы: разметка чипов и доски. **Делать:** семантика выбора, имя и состояние для диктора, клавиатура и фокус.
**Проверка:** тест на automation-имя/состояние; ручная проверка Narrator (или явная запись «отложено» с причиной).

## Фаза D — CI и модели

### T17. CI берёт модели из репозитория (D-149)
**Файлы:** `.github/workflows/build.yml`, `docs/06`, `models/README.md`.
**Делать:** desktop и android — копирование `models/*.onnx` из checkout; отдельный шаг SHA-256 до сборок; `models-v1` — только архив.
**Проверка:** CI на ветке зелёный; `unzip -l`/`7z l` по артефактам содержит модели; проверки не ослаблены.

## Фаза E — приёмка

### T18. Синхронизация документов (D-150)
**Файлы:** `docs/03-application.md`, `docs/05`, `docs/06`, `docs/08`, `AGENTS.md`, `PROJECT.md`, `docs/00-setup.md`.
**Проверка:** описание DI, headless и CI совпадает с кодом.

### T19. Свежий клон и отчёт (D-150)
**Файлы:** `docs/tasks/T-085-report.md`. **Делать:** `git clone --no-local` в пустой каталог, SHA, build, тесты, `check`.
**Проверка:** клон зелёный без внешних загрузок; отчёт с числами; PR открыт, `main` не тронут.

## Порядок

T1 → T2 → T3 → T4 → T5 → T6 → T7 → T8 (фаза A, коммит).
T9 → T10 → T12 → T11 (фаза B, коммит). T13 → T14 → T15 → T16 (фаза C).
T17 (фаза D). T18 → T19 (фаза E).
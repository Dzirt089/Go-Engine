# Дизайн: StudyGlossaryHeadlessTests — создание оболочки после старта headless-сессии (CI Linux)

> Дата: 2026-12-27. Ветка `main`, база `9894680`. Причина: CI (ubuntu, run 52138912978) уронил
> 2 теста в `GoEngine.App.Headless.Tests`: `StudyGlossaryHeadlessTests.Клик_По_Кнопке_Словаря_Открывает_Словарь_И_Назад_Возвращает_В_Ту_Же_Вкладку`
> и `StudyGlossaryHeadlessTests.Кнопка_Словаря_И_Вкладки_На_380x780_Не_Перекрываются_И_Не_Обрезаются` —
> `System.InvalidOperationException: Unable to locate 'Avalonia.Platform.IPlatformRenderInterface'` в `ShellView..ctor` (XamlIlPopulate, Geometry.Parse).

## Причина

Оба теста создавали `ShellView`/`ShellViewModel` через `Create()` **до** `HeadlessSession.Start()`.
`ShellView` — Avalonia-вид: конструктор XamlIlPopulate резолвит `Geometry.Parse` и другие
объекты платформы, которым нужен рендер-интерфейс. До старта headless-сессии платформа не
инициализирована, поэтому на Linux (а также в изоляции теста) бросается `InvalidOperationException`.
На Windows маскировалось порядком тестов: кто-то из предыдущих тестов успевал инициализировать
платформу; на Linux стабильно воспроизводится, потому что xUnit изолирует сборку по классам.

Остальные headless-тесты строят вид уже внутри `session.Run(...)` после `HeadlessSession.Start()`
(см. `ShellEscapeHeadlessTests`, `ActiveGameHeadlessTests`, `AiColorDrawHeadlessTests`):
модель — конструктором до `Start()` (она не требует платформы), вид — внутри `Run`.

## Решение

В обоих тестах:

- `Create()` возвращает модель (`ShellViewModel`) и всё содержимое модели — до `Start()`;
- `ShellView` создаётся внутри `session.Run(...)` сразу после старта сессии, как в остальных тестах.

Поведение тестов не ослабляется: сценарии, утверждения, порядок действий, размеры (380×780),
`using var session` и `window.Close()` в `finally` остаются без изменений.

## Тесты

- Оба теста `StudyGlossaryHeadlessTests`: `2/2` через TestRunner (`TEMP`/`TMP` = `artifacts\test-temp`),
  поодиночке (фильтр) и в полном прогоне `GoEngine.App.Headless.Tests` (161).
- `dotnet build src\GoEngine.sln` — 0 предупреждений/ошибок.

# Дизайн: исправление Important финального ревью и попутных мелочей

> Дата: 2026-12-27. Ветка: `main`, HEAD `42ed8f3`. Задача: финальная фикс-волна №2.
> Ограничения: без push, своих субагентов не запускать, другие задачи не трогать.

## 1. Important: сырой `exception.Message` в тексте для игрока

По `backend.md` §3 тексты ошибок для игрока — русские и пригодные для показа, технические
подробности — в лог. Финальное ревью нашло утечки через `ProblemReportBuilder.Build()` и
`ActiveGameStore.Save()`. Аудит `rg` по UI-проектам показал и другие места того же класса:

- `ProblemReportBuilder.Build()` (`:101`) и `ReadTailLines()` (`:148`) — возвращать русские
  константы (`ProblemReportTexts.BuildFailed`, новая `ProblemReportTexts.ReadFailed`), причина
  исключения — в `ReportBuildFailed`.
- `ActiveGameStore.Save()`/`Clear()` — русские константы `SaveFailedText`/`ClearFailedText`,
  технические подробности — в `ActiveGameSaveFailed`. `ActiveGameSnapshot` не бросает и не
  возвращает `exception.Message` в UI.
- `ShellView.axaml.cs:1425` и `BoardView.axaml.cs:2805` — это вызовы `AppLogMessages.NetworkError`
  (лог, не UI): технический текст там допустим, пользовательский путь ошибки не показывает.
- `BoardView.SaveGameAsync`/`LoadGameAsync` (`:1104`, `:1127`) — `ShowHint` с русской константой,
  текст исключения остаётся только в `SgfFailed`.
- `SettingsStore.Save`, `ThemeStore.Save`, `SgfStore` — ошибки показываются в `ShowHint`/
  `ShowThemeError`; возвращать русские константы, технические подробности писать в
  `AppLogMessages` (новые `SettingsSaveFailed`, `ThemeSaveFailed` и существующий `SgfFailed`).
- Обновление: `UpdateViewModel` (catch), `UpdateChecker`, `UpdateDownloader`, `UpdateManifest`,
  `DesktopUpdateInstaller`, `AndroidUpdateInstaller` — ошибки идут в `UpdateViewModel.SetFailure`;
  вернуть русские константы, `exception.Message` писать в `UpdateFailed`.
- `MainViewModel.Network.cs:1308` — `AbortColorDraw` с русской константой «Розыгрыш цвета прерван:
  связь потеряна.»; техническое — в `NetworkError`.
- `MainViewModel.cs:3147` — игроку общая русская причина вместо `exception.Message`;
  `MainViewModel.ActiveGame.cs:137`, `ReviewViewModel.cs:1038` — русские константы в `Result`.
- `AndroidModelStartup`: строка о загрузке нативной библиотеки в описании моделей — без
  `exception.Message`, подробности — в `ModelsUnavailable`.
- Логи/консольные диагностические режимы (`Program.cs`, `Diagnostics/*`, `CalibrationRunner`,
  `MainActivity.LogReportFailure`, `AboutView`/`DesktopReportChannel`/`ProblemReportChannel` и т. п.)
  не трогаются: технические подробности там разрешены.

Тесты по образцу `ProblemReportChannelTests`: в `Result.Error` нет сырого текста исключения
(латинского пути/сообщения), возвращается точная русская константа. Для `ActiveGameStore` —
аналогично; для `SettingsStore`/`ThemeStore`/`SgfStore` — проверка констант отказа.

## 2. Попутные Minor

- **Minor 6:** `GameHistory.TryFromDocument` валидирует размер доски по `BoardSizes.All` и
  запрещает `PlayerColor = StoneColor.Empty`; тест в `GameHistoryStoreTests` (записи с `boardSize`
  7 и пустым цветом пропускаются).
- **Minor 8:** `ReviewViewModel.AssessmentHint` — «Оценка — вероятность победы стороны, сделавшей
  ход»; `FormatPointsCost` около нуля — «Цена хода: 0,0 очка — ход оптимален». Обновить
  `ReviewViewModelTests` (ожидания и проверку подсказки без «ИИ»).
- **Minor 11:** `PROJECT.md` — упомянуть `Headless.Tests` в строке про
  `Microsoft.Extensions.TimeProvider.Testing`.
- **Minor 5:** `docs/03-application.md` и `docs/README.md` — убрать устаревшее описание старого UI
  (бренд «Го: настольная игра», без eyebrow/словаря в меню, актуальные оверлеи и разделы).

## 4. Фикс после `./check.ps1` (2026-12-27)

Полный гейт выявил регрессию `MainViewModelTests.Отказ_Сети_В_Ходе_AI_Не_Вешает_Партию`:
`HandleAiFailureAsync` показывал общую «ошибка расчёта» вместо русского сообщения ожидаемого
`AiException`/`DomainException` («Сеть не оценила позицию…»). Сообщения ожидаемых доменных
исключений — это русские тексты приложения, их нужно сохранять; общая константа остаётся
только для непредвиденных исключений. Аналогично в `MainViewModel.ActiveGame.cs` для
`DomainException` восстанавливается `RestoreFailed(exception.Message)`. Технические .NET/Java-
исключения в `BoardView`, хранилищах, обновлении и установщиках по-прежнему отдаются общими
русскими константами.

## 3. Проверки

- `dotnet build src\GoEngine.sln` — 0 предупреждений/ошибок.
- TestRunner (`TEMP`/`TMP = artifacts\test-temp`): `ProblemReportBuilderTests`,
  `ProblemReportChannelTests`, `AboutViewTests`, `ActiveGameStoreTests`, `ActiveGameFlowTests`,
  `GameHistoryStoreTests`, `ReviewViewModelTests`, `ReviewViewTests`, `ShellStartTests`,
  `SaveFeedbackViewTests`, `SettingsTests`, `ThemeStoreTests`, `SgfStoreTests`,
  `UpdateViewModelTests`, `UpdateCheckerTests`, `UpdateDownloaderTests`, `UpdateManifestTests`,
  полный `GoEngine.App.Headless.Tests`.
- `rg -n "exception\.Message" src\GoEngine.App src\GoEngine.App.Android src\GoEngine.App.Desktop`
  с разбором: в UI-путях не осталось, только лог/консоль/диагностика.

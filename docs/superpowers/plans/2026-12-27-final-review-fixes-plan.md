# План: финальная фикс-волна №2 (Important + Minor 5/6/8/11)

> Спека: `docs/superpowers/specs/2026-12-27-final-review-fixes-design.md`. Ветка `main`, HEAD `42ed8f3`.
> Своих субагентов не запускать; сборки/тесты — последовательно (AGENTS.md §14).

1. **Отчёт о проблеме.** `ProblemReportBuilder`: `Build()` → `ProblemReportTexts.BuildFailed`,
   `ReadTailLines()` → `ProblemReportTexts.ReadFailed` + лог технической причины. Тест в
   `ProblemReportBuilderTests`: точная константа и отсутствие латинского пути исключения.
2. **Снимок партии.** `ActiveGameStore`: константы `SaveFailedText`/`ClearFailedText`,
   техническое в `ActiveGameSaveFailed`; тест в `ActiveGameStoreTests` на отсутствие текста
   исключения/пути.
3. **Виды и хранилища.**
   - `BoardView`: `ShowHint` при исключениях сохранения/загрузки SGF — русские константы.
   - `SettingsStore`/`ThemeStore`: русские константы и логи `SettingsSaveFailed`/`ThemeSaveFailed`
     (`AppLogMessages`).
   - `SgfStore`: русские константы вместо `exception.Message`, техническое в `SgfFailed`.
   - `ShellView:1425` и `BoardView:2805` — убедиться, что это только лог (UI не затронут).
4. **Обновление.** `UpdateViewModel` catch — русские константы; `UpdateChecker`, `UpdateDownloader`,
   `UpdateManifest`, `DesktopUpdateInstaller`, `AndroidUpdateInstaller` — русские тексты, техническое
   в `UpdateFailed`.
5. **Прочие UI-пути.** `MainViewModel.Network` (`AbortColorDraw` — константа, лог технического),
   `MainViewModel.HandleAiFailure`, `MainViewModel.ActiveGame` (`DomainException`),
   `ReviewViewModel.AnalyzeAsync` Result; `AndroidModelStartup` — без `exception.Message` в строке
   статуса моделей.
6. **Minor 6.** `GameHistory.TryFromDocument`: `BoardSizes.All` + запрет `StoneColor.Empty`;
   тест в `GameHistoryStoreTests`.
7. **Minor 8.** `ReviewViewModel`: `AssessmentHint` («…победы стороны, сделавшей ход»),
   `FormatPointsCost` («Цена хода: 0,0 очка — ход оптимален»); обновить `ReviewViewModelTests`.
8. **Minor 11.** `PROJECT.md`: добавить `Headless.Tests` в строку про `TimeProvider.Testing`.
9. **Minor 5.** `docs/03-application.md`, `docs/README.md`: актуальные названия/экраны/меню.
10. **Проверки.** `dotnet build src\GoEngine.sln`; TestRunner (TEMP/TMP = `artifacts\test-temp`)
    для затронутых классов и полного `GoEngine.App.Headless.Tests`; `rg` по `exception.Message`.
11. **Коммит и отчёт.** `fix(ui): русские тексты ошибок отчёта, снимка партии и выхода из сети`;
    отчёт `.superpowers\sdd\2026-12-26-rustore-ux-overhaul\final-review-fix-report.md`.
12. **Фикс после `./check.ps1`.** Вернуть `exception.Message` ожидаемых `AiException`/
    `DomainException` в `HandleAiFailureAsync` и `MainViewModel.ActiveGame.cs`; проверить
    остальные замены f6f65e8; прогнать `MainViewModelTests`, затронутые классы, полный
    `GoEngine.App.Headless.Tests` и полный `GoEngine.App.Tests`; коммит
    `fix(ai): вернуть русскую причину отказа оценщика в сообщении игроку`.

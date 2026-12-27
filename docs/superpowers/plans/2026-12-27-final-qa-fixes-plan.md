# План: финальная фикс-волна финального QA

> Спека: `docs/superpowers/specs/2026-12-27-final-qa-fixes-design.md`. Ветка `main`, HEAD `571c6cb`.
> Своих субагентов не запускать; сборки/тесты/живые прогоны — последовательно (AGENTS.md §14).

1. **Android chooser (Critical).** `MainActivity.SendReport`/`ShareLog`: добавить
   `ActivityFlags.NewTask` chooser-intent из `Intent.CreateChooser(...)`.
2. **Русские тексты отказа.** `ProblemReportTexts`: `SendFailed`, `ShareLogFailed`.
   `MainActivity`, `ProblemReportChannel`: техническое в `AppLog`, наружу русская константа.
   `AboutView.InvokeChannel`: запасной русский текст вместо `exception.Message`.
   Обновить `ProblemReportChannelTests`.
3. **Подпись карточки «Меню».** `HomeView.axaml`: «Оформление, статистика и выход»;
   `HomeViewTests`: 2 ожидания.
4. **График «Партии по дням».** `StatsChartRenderer.DrawDaily`: измерение ширины,
   прижатие подписей к границам, последняя — `Right` у `bounds.Right - 2`, пропуск
   перекрывающейся подписи сетки. Новый тест в `StatsChartRenderTests` (280×190, 30 столбцов).
5. **Пилюля хода на 360dp.** `BoardView.axaml`: базовые `FontSize=12`/`Margin=9` текста
   в стиль, компакт — поля `6,4`, зазор `4`, кегль `11`. Новый headless-тест на 360×780.
6. **Сборка и тесты.** `dotnet build src\GoEngine.sln`; TestRunner (`TEMP`/`TMP` =
   `artifacts\test-temp`) для затронутых классов и полного `GoEngine.App.Headless.Tests`.
7. **Android APK и живой прогон.** `%TEMP%\sdk8` (SDK 8.0.428), `dotnet publish ... -o
   artifacts\fix-final\android`; `adb install -r` на `WKUYD22914002755`; «Меню → О программе»
   → «Отправить отчёт на почту» (chooser + скриншот + `dumpsys`/UIA, закрыть) → «Поделиться
   логом» (chooser + скриншот); `logcat` без `AndroidRuntimeException`; проверить пилюлю,
   подпись карточки «Меню», дату на графике; `adb shell am force-stop com.goengine.app`.
8. **Desktop-мини-прогон.** Своя сборка `artifacts\fix-final\desktop`, `GOENGINE_DATA`
   абсолютным путём, `%TEMP%\goengine-ui.lock`: «О программе → Поделиться логом», статус
   появляется (ждать до ~40 с).
9. **Коммит и отчёт.** `fix(android): chooser отчёта и лога через FLAG_ACTIVITY_NEW_TASK
   и мелочи финального QA`; отчёт `.superpowers\sdd\2026-12-26-rustore-ux-overhaul\final-fixes-report.md`;
   скриншоты в `artifacts\fix-final\`.

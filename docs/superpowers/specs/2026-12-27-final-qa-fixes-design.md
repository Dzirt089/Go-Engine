# Дизайн: финальная фикс-волна финального QA (Android chooser, тексты ошибок, мелочи)

> Дата: 2026-12-27. Ветка: `main`, HEAD `571c6cb`. Задача: финальный QA, Critical + Important + мелочи.
> Ограничения: без push, своих субагентов не запускать, другие задачи не трогать.

## 1. Critical: chooser отчёта и лога на Android

**Причина.** В `src/GoEngine.App.Android/MainActivity.cs` (`SendReport`, `ShareLog`) флаг
`ActivityFlags.NewTask` добавлен целевому intent, но не intent'у из `Intent.CreateChooser(...)`,
который запускается из `Android.App.Application.Context`. Android бросает
`AndroidRuntimeException: Calling startActivity() from outside of an Activity context requires
the FLAG_ACTIVITY_NEW_TASK flag`, chooser не открывается.

**Решение.** После `Intent.CreateChooser(...)` добавлять `ActivityFlags.NewTask` самому
chooser-intent и запускать его из `Application.Context`. Целевой intent сохраняет
`GrantReadUriPermission`, `ClipData` и `NewTask` (для получателя). Это сохраняет статические
делегаты канала (без удержания Activity после `OnDestroy`) и даёт работоспособный chooser.

Проверяемые действия:
- «Отправить отчёт на почту»: `ActionSend`, `application/zip`, `EXTRA_EMAIL`
  `suoza089@gmail.com`, `EXTRA_SUBJECT` «Отчёт о проблеме — Го: настольная игра»,
  `EXTRA_STREAM` zip через `FileProvider`, `ClipData` с grant.
- «Поделиться логом»: `ActionSend`, `text/plain`, `EXTRA_STREAM` лог через `FileProvider`,
  тема «Лог — Го: настольная игра».

## 2. Important: только русский текст в UI при отказе

Сырое `exception.Message` (английское на Android) попадало в статус UI двумя путями:
`MainActivity` (`Не удалось поделиться логом: {exception.Message}`) и
`ProblemReportChannel` (то же для обоих действий), а `AboutView.InvokeChannel` возвращал
`exception.Message`. По `backend.md` §3 технические подробности идут в `AppLog`, игроку —
понятный русский текст.

**Решение.**
- `ProblemReportTexts`: константы `SendFailed = "Не удалось открыть почтовое приложение."`
  и `ShareLogFailed = "Не удалось открыть выбор приложения."`.
- `MainActivity`: в `catch (Java.Lang.Exception)` писать в `AppLog` (`exception.Message`),
  возвращать `Result.Fail(константа)`.
- `ProblemReportChannel`: то же — техническое в лог, наружу русская константа.
- `AboutView.InvokeChannel`: принимает запасной русский текст, исключение логирует,
  наружу отдаёт русскую константу. `FinishShareLog`/`ApplyShareLogFallback` уже склеивают
  «{ошибка} Хвост лога скопирован в буфер обмена — отправьте его на suoza089@gmail.com…»,
  что даёт понятное сообщение.

## 3. Мелочи финального QA

- **Главная:** подпись карточки «Меню» — «Оформление, статистика и выход» (словарь переехал
  в «Обучение»). Обновить `HomeView.axaml` и ожидания `HomeViewTests` (2 места).
- **Статистика, «Партии по дням»:** крайняя правая подпись даты обрезается правым краем.
  В `StatsChartRenderer.DrawDaily` последняя подпись для 30-дневного графика рисуется
  с центром `min(lastCenter, bounds.Right - labelSize)` — при центрировании половина ширины
  текста выходит за границу. Решение: измерять ширину текста (`SKFont.MeasureText`),
  последнюю подпись рисовать с выравниванием `Right` у `bounds.Right - 2`, обычные подписи
  зажимать в `[bounds.Left + half + 2, bounds.Right - half - 2]`; подпись из сетки,
  которая перекрыла бы последнюю, пропускать. Рендер-тест на узком графике (280×190,
  30 столбцов): в нижней полосе подписей нет пикселей у правого края (`x > Width - 2`)
  и подпись последней даты присутствует.
- **Игровой экран, пилюля хода на 360dp:** на 360dp не хватает ширины («Ход 0 · Ч…»).
  В компактном стиле (`Border.game-topbar.compact`) уменьшить поля пилюли до `6,4`,
  зазор текста до `4`, кегль текста до `11`; исходные `FontSize`/`Margin` текста перенести
  из локальных атрибутов в стили (иначе стиль компакта их не переопределяет). Десктопная
  раскладка (920×720) не меняется, 380×780 остаётся с запасом. Headless-тест на 360×780:
  текст пилюли виден целиком (ширина текста не меньше измеренной), пилюля не налезает
  на кнопки. Проверка на устройстве скриншотом.

## 4. Проверки

- `dotnet build src\GoEngine.sln` — 0 предупреждений/ошибок.
- TestRunner: `HomeViewTests`, `HomeViewStyleTests`, `AppMenuViewTests`, `StatsChartRenderTests`,
  `BoardViewTests`, `TargetSizeMarkupTests`, `ProblemReportChannelTests`, `AboutViewTests`,
  полный `GoEngine.App.Headless.Tests`.
- Android APK (SDK 8.0.428 из `%TEMP%\sdk8\global.json`), `adb install -r`, живой прогон
  «Меню → О программе → Отправить отчёт на почту / Поделиться логом», скриншоты,
  `logcat` без `AndroidRuntimeException`, проверка пилюли/подписи карточки/графика.
- Desktop-мини-прогон из своей сборки: «О программе → Поделиться логом», статус
  появляется в итоге (ждать до ~40 с).

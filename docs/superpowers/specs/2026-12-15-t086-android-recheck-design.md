# T-086 — актуализация документации по ADB-перепроверке и внешним пунктам (дизайн)

Дата: 2026-12-15. Ветка `task/T-086-review-followups`, HEAD `6f9cc23` (PR #3).
Правило `backend.md` §5: ссылки на решения (`D-…`) по делу; §10: без секретов и машинных путей.

Код не меняется: правки только в документации по фактам ADB-перепроверки телефона владельца
(`WKUYD22914002755`, HUAWEI CTR-LX1 (CTR-L21), Android 12 API 31, 1080×2388, 480 dpi) и коротких
прогонов 13×13/19×19.

## Что фиксируем

1. **PR #2 и PR #3.** PR #2 слит в `main` 2026-12-15 (merge-коммит `624d067`). Открыт PR #3
   (ветка `task/T-086-review-followups`, HEAD `6f9cc23`): рекомендации ревью — внешняя отмена
   `_isEvaluating` (`ResetExternalCancellation`), лог причины отказа
   `AppLogMessages.ReviewCostFailed` (EventId 1045; штатная отмена не логируется), 9×9 VM-тест
   (`Девять_на_девять_с_оценщиком_показывает_недоступность_и_лучший_ход`), уборка платформы в
   `HeadlessSession.Dispose` при faulted-задаче/таймауте (`ResetPlatform()` в `finally`, исходное
   исключение через `ExceptionDispatchInfo`, при таймауте `_session.Dispose()` не вызывается,
   ссылка на D-161), `ScriptedEvaluator` → `AiException`, синхронный прогресс 100/0. Проверки:
   build 0/0; `GoEngine.Tests` 1410 (1399/0/11), `GoEngine.App.Tests` 1209/0/0 (×3),
   `GoEngine.App.Headless.Tests` 44/0/0 (×3), `check.ps1` зелёный (~310 с); CI PR #3 run
   `49623551816` на `6f9cc23` — успех (Linux/Windows/GitGuardian).
2. **Android** (артефакты `artifacts/android-reverify/`): установлена версия 1.0 (versionCode 1),
   DEBUGGABLE, отладочная подпись (`CN=Android Debug`, SHA-256 `c69d3b24…118895`); base.apk
   побайтно совпадает с `artifacts/android-publish-embedded/com.goengine.app-Signed.apk`
   (146 970 710 Б, SHA-256 `F974343E6DDDF8F8DF28A0F05F5FF0B52515834FAC5E04E72666F8F3161B0DE1`);
   `adb install -r` → `Performing Streamed Install` → `Success`, данные сохранены. Холодный старт
   (3×): `LaunchState: COLD`, `TotalTime` 2692 / 2663 / 2695 мс, `WaitTime` 2697 / 2668 / 2700 мс.
   Тёплый возврат (HOME → am start): `HOT`, `TotalTime` 188 / 150 / 153 мс, `WaitTime`
   193 / 155 / 157 мс. Память: до вмешательства 291 870 КБ, после холодного старта с моделями
   260 200 КБ, после смоука 292 286 КБ; загрузка PSS 42 585 → 159 752 (≈3,1 с) → 260 248 (≈4,5 с).
   AppLog — файл `/storage/emulated/0/Android/data/com.goengine.app/files/logs/goengine-20261215.log`,
   не logcat; смоук `E5` → `Белые G6 … 1044.5972 мс`, после `install -r` `E5` → `Белые E3 …
   1568.1328 мс`; 0 совпадений `FATAL EXCEPTION` / `SIGABRT` / `ANR`; тег `AndroidRuntime` — обычный
   `RuntimeInit` приложения при холодном старте (PID приложения) и строки `uiautomator`. UI: доска
   9×9, `text="Доска 9×9, ход чёрных"`,
   `content-desc="Стрелки двигают курсор, Enter или пробел ставят камень."`; смоук с тапом в центр.
   Бэкап `artifacts/device-backup/com.goengine.app-installed.apk` — 0.2.138 (versionCode 138),
   targetSdk 29, подпись `CN=Go Engine`, 139 275 955 Б, SHA-256
   `F5F2D173D0078CBCFBAE0AFFE0649EE0D8A5DA3BB9805DA306968BD347A67659`. Подписи разные
   (обновление поверх релиза было бы несовместимо), но `INSTALL_FAILED_UPDATE_INCOMPATIBLE` сейчас
   не воспроизводился; прямого лога удаления 0.2.138 нет. Прежние цифры (3031 мс, 251 мс,
   `157 223 → 292 982 КБ`, `E5→J1`, `1071.6108`, «logcat AndroidRuntime пусто») не
   воспроизвелись/уточнены — заменяются новыми с пояснением.
3. **13×13/19×19 sanity после D-155** (режим `--calibrate`, seed `20261213`, модель
   `kata1-b28c512nbt-adam-s11165M-d5387M.uint8.onnx`, 75 176 902 Б, загружалась для 13×13 и 19×19;
   артефакты `artifacts/calibration/13x13-sanity.{csv,log}`, `19x19-sanity.{csv,log}`):
   13×13 — `--levels Kyu5,Kyu1,Dan1 --pairs adjacent --games 4`, 64 мин 33 с; Kyu5–Kyu1: 4 партии,
   Kyu1 0.750, +31.75; Kyu1–Dan1: 4 партии, Dan1 1.000, +39.0; абортов 0. 19×19 — по 2 партии на
   пару (два запуска: Kyu5,Kyu1 — 33 мин 50 с; Kyu1,Dan1 — 33 мин 43 с); Kyu5–Kyu1: Kyu1 1.000,
   +120.0; Kyu1–Dan1: Dan1 1.000, +105.5; абортов 0, падений нет. Инверсии нет; 19×19 — только
   sanity, статистически ничего не доказывает.
4. **TalkBack/Narrator.** TalkBack на телефоне не установлен (`pm list packages` по
   talkback/accessibility/marvin — 0; настройки доступности `enabled_accessibility_services=null`,
   `accessibility_enabled=0`, `touch_exploration_enabled=0` — не менялись); найдена отключённая
   штатная служба Huawei `com.bjbyhd.screenreader_huawei/.ScreenReaderService` (12.0.0.342) — это
   не TalkBack. Разметка доступности доски 9×9 подтверждена. Реальная озвучка TalkBack не
   проверялась (нет службы). Narrator Windows `C:\Windows\System32\Narrator.exe` (10.0.26100.10248)
   доступен; ручная проверка озвучивания человеком не выполнялась. Артефакты
   `artifacts/android-reverify/talkback-*.txt`, `narrator-windows.txt`.
5. **Sabaki** не установлен (нет в PATH, Program Files, LocalAppData\Programs, меню «Пуск»,
   реестре Uninstall, `winget list`); живой SGF-обмен не проверялся; ничего не устанавливалось
   (`artifacts/android-reverify/sabaki-presence.txt`).

## Файлы

- `docs/tasks/T-086-report.md` — шапка, §4, §7, §8, §9, §10.
- `docs/tasks/T-086-game-quality-and-interop.md` — статус `:8`, чек-лист `:348`, `:349`, `:351`, `:360`.
- `docs/08-known-issues.md` — раздел T-086.
- `DECISIONS.md` — примечание в конец D-155.
- `docs/tasks/T-086-accessibility-checklist.md` — статус ручной проверки диктором.

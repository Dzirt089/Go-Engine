# Task 11 — карточка «О программе» по макету about

**Дата:** 2026-12-25
**Основание:** `docs/superpowers/plans/2026-12-25-redesign-completion.md`, Task 11;
`docs/superpowers/specs/2026-12-25-redesign-completion-design.md`, ruling 1–6, 10;
спека концепции `2026-12-24-whole-game-visual-redesign-design.md`, раздел 10;
прототип `design/game-redesign-prototype.html`, `data-modal="about"`, превью
`design/previews/game-about-cedar-desktop.png`.

## Решение

- `AboutView` показывает модальную карточку `Border.app-modal-card` (`MaxWidth=460`):
  шапка со знаком-камнем 34×34, `AboutTitle` «Go Engine {версия}», `AboutSubtitle`
  «Игра го · офлайн» и круглая иконочная кнопка закрытия; строки сведений «Модели ИИ»
  (`ModelsText`), «Лицензии», «Обновления» (`UpdateStatusText`), `LogsText`;
  тонкая полоса прогресса (`Height=5`), подпись о проверке по нажатию; кнопки
  «Проверить обновления» (`app-primary`), «Скопировать сведения о проблеме»,
  «Открыть папку с логами»/«Поделиться логом»; сбой прошлого запуска — чип
  `Border.app-chip` (`CrashChip`), не красный блок; «Закрыть» (`app-ghost`) и
  иконочная кнопка поднимают `CloseRequested`.
- `AboutWindow` — окно-обёртка шириной 460 без отдельного футера: закрытие идёт через
  `AboutView.CloseRequested`.
- `ShellView` показывает `AboutView` в оверлее `Border.app-overlay` по центру (на телефоне —
  шторка снизу по `ApplyLayout`), убирает старую верхнюю полосу «О программе»; закрытие —
  `CloseRequested`, `HandleBack()` сохранён.
- Удаляются «Открыть Issues» и старая строка «Версия: …» из разметки; `VersionLine` остаётся
  для совместимости/проверок. «Скачать и установить» заменяется на «Обновить сейчас».
- Проверки обновлений, копирование сведений о проблеме, логи/шаринг, сбой, оба скина и
  цели 48 DIP сохраняются.

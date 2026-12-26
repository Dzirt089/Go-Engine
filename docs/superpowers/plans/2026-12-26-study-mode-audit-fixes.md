# План: исправление дефектов режимов обучения

Дата: 2026-12-26. Спецификация: `docs/superpowers/specs/2026-12-26-study-mode-audit-fixes-design.md`.

Порядок: последовательно, сборка/тесты по очереди; после каждого шага — точечные тесты.

1. Прочитать точные фрагменты `ReviewViewModel`, `LessonViewModel`, `ProblemSession`, `ProblemViewModel`, `ProblemView`, `ShellView`, `StudyProgress` и профильных тестов.
2. P1-1/P1-4 (ReviewViewModel): тесты на восстановление выбранной партии, сохранение `✓`/`ListCaption`, `LastMove` после `Back`/восстановления → код: `Resume`, `SaveProgress`, `Remember` в `Back`/`Resume`.
3. P1-2 (ProblemSession): тест `Back` → повторное решение → `Replies` без дублей и разбор без лишних ходов → код: пересборка `_replies` в `Replay()`.
4. P1-3 (ShellView): headless-тест Escape на словаре/обучении/задаче/разборе → код: `OnKeyDown` с `Key.Escape` → `HandleBack()`.
5. P1-5 (ProblemView): тест сброса прокрутки условия при смене задачи → код: `PanelScroll.Home(_conditionsScroll)`.
6. P1-6 (LessonView/ReviewView): тесты обновления `ItemsSource` после `Next`/завершения → код: `nameof(ViewModel.Labels)` в условии.
7. P1-7 (ProblemView): обновить `ProblemVerdictBarTests` под документацию (`MaxLines=2`, `CharacterEllipsis` в закреплённой полосе, полный текст в прокрутке) → код разметки.
8. P2: анимация последнего хода только при смене; `PropertyNames` (`IsLessonCompleted`, `IsGameCompleted`, `Cost`); общий `StudyProgress` в `ShellViewModel.Create(progress: null)` — с тестами, если безопасно.
9. Сборка `dotnet build src/GoEngine.sln --nologo`; точечные тесты; полный `GoEngine.App.Tests` (5 известных TLS-падений допустимы) и `GoEngine.App.Headless.Tests` через `GoEngine.Tools.TestRunner` при необходимости.
10. Отчёт: файлы, пункты, команды и вывод, риски.

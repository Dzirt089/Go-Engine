# План: StudyGlossaryHeadlessTests — создание оболочки после старта headless-сессии

> Спека: `docs/superpowers/specs/2026-12-27-study-glossary-headless-session-design.md`. База: `9894680`.
> Сборки/тесты — последовательно (AGENTS.md §14).

1. `src/GoEngine.App.Headless.Tests/Headless/StudyGlossaryHeadlessTests.cs`:
   - `Create()` возвращает `ShellViewModel` (модель) без вида — вызов до `HeadlessSession.Start()`;
   - в обоих тестах `ShellView` создаётся внутри `session.Run(...)` (как в `ShellEscapeHeadlessTests`);
   - `shell.ShowStudy(StudyPart.Lessons)` переносится внутрь `Run` вместе с созданием вида;
   - утверждения, размеры, `using var session` и `window.Close()` в `finally` — без изменений.
2. Проверки: `dotnet build src\GoEngine.sln` (0/0); TestRunner (`TEMP`/`TMP` = `artifacts\test-temp`):
   `StudyGlossaryHeadlessTests` по фильтру, затем полный `GoEngine.App.Headless.Tests` (161).
3. Коммит локально: `test(headless): StudyGlossaryHeadlessTests создаёт оболочку после старта headless-сессии`.
4. Отчёт: раздел «Фикс после CI (Linux, StudyGlossaryHeadlessTests)» в
   `.superpowers\sdd\2026-12-26-rustore-ux-overhaul\final-fixes-report.md`.

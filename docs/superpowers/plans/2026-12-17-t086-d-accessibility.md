# T-086, фаза D — план работ

Дата: 2026-12-17. Спека: `docs/superpowers/specs/2026-12-17-t086-d-accessibility-design.md`.

## Этап 1. D1 + D2 (эта итерация)

- [x] D1. `BoardControl`: `Focusable`/`IsTabStop`, `StyledProperty<GoPoint?> CursorPoint`
      в `DrawingProperties`; стрелки двигают курсор в границах доски; Enter/Space поднимают
      `MoveRequested` для точки курсора; необработанные клавиши не глотаются.
- [x] D1. `BoardRenderer`/`BoardGeometry`: маркер курсора клавиатуры поверх позиции —
      угловые скобки с контрастной обводкой, отличен от hover и виден формой.
- [x] D1. `BoardView.axaml`/`BoardView.axaml.cs`: связь курсера и фокуса с экраном;
      `AutomationProperties.Name`/`ItemStatus` доски обновляются (координата курсора,
      состояние точки, на русском); пас и отмена достижимы по Tab + Enter/Space.
- [x] D1. Headless-тесты в `GoEngine.App.Headless.Tests` (новый файл): фокус, стрелки
      (включая границы), Enter/Space ставят камень в модель, пас и отмена с клавиатуры.
- [x] D1. `BoardControlRenderRegistrationTests` — осознанно обновить под новое рисуемое
      свойство; тест на отрисовку маркера курсора в `GoEngine.App.Tests`.
- [x] D2. `BoardGeometry`: `TapToleranceRatio = 1f / 3f`, проверка допуска в `PointAt`;
      тесты `BoardGeometryTapTests` (в пределах допуска, за допуском → `null`, между
      соседями не в соседнюю, roundtrip центра на 9×9/13×13/19×19).
- [x] D2. Запись `D-157` в `DECISIONS.md` (значение допуска и почему).
- [x] Проверки последовательно: `dotnet build src/GoEngine.sln` (0/0); `GoEngine.Tests`,
      `GoEngine.App.Tests`, `GoEngine.App.Headless.Tests` через `GoEngine.Tools.TestRunner`
      с `TEMP/TMP=artifacts/test-temp`; `git diff --check`. Числа тестов — в отчёт.

## Этап 2. D3 (следующая итерация)

- [ ] Поднять цели интерактивных элементов до 48 px (в первую очередь чипы формы 36 px)
      или обосновать исключение решением `D-xxx`.
- [ ] Проверить экраны: главный, партия, задача, урок, меню, настройки; зазоры между целями.
- [ ] Тесты размеров/зазоров и раскладки телефона.

## Этап 3. D4 (следующая итерация)

- [ ] Убрать обязательные одновременные действия (клик + перетаскивание).
- [ ] Видимый фокус на всех клавиатурных элементах; озвучка выбранного элемента.
- [ ] Ручная проверка Narrator/TalkBack — только с разрешения владельца; иначе «отложено».

## Этап 4. D5 (следующая итерация)

- [ ] Чек-лист Game Accessibility Guidelines (базовый уровень): сделано / отложено
      с причиной; продвинутые пункты не выдавать за сделанные.
- [ ] Отчёт в `docs/tasks/T-086-report.md` с числами тестов и командами.

# План Task 4 — модальные окна партии

1. Разметка `src/GoEngine.App/Views/BoardView.axaml`:
   - добавить локальные стили `Border.modal-card`, `Border.modal-card.bottom-sheet`;
   - добавить `DesktopHeaderRow` с `DesktopDetailsButton` и `DesktopSettingsButton`;
   - убрать старую кнопку `DesktopDetailsButton` из нижней части панели;
   - перенести содержимое `DesktopDetailsPanel` в `DetailsOverlay` (карточка, заголовок,
     статус, прокрутка, `×` и «Закрыть»);
   - обернуть `SettingsOverlay` в модальную подложку с `SettingsDialog` и крестиком
     `SettingsCloseButton`, сохранив `SettingsCard`/`SettingsArea`;
   - добавить `MobileDetailsButton` и `MobileSettingsButton` в `MobileStatus`.
2. Code-behind `src/GoEngine.App/Views/BoardView.axaml.cs`:
   - найти новые элементы (`DetailsOverlay`, `DetailsDialog`, `SettingsDialog`,
     `DetailsStatusText`, кнопки закрытия);
   - добавить `ModalFocus` для подробностей и настроек, методы `ShowDetails/HideDetails`,
     `ShowSettingsModal`, `OnDetailsClick`, `OnDetailsCloseClick`, `OnSettingsCloseClick`;
   - подключить кнопки шапки; `OnDetailsToggleClick` открывает/закрывает `DetailsOverlay`;
   - в `ApplyMode` переключать класс `bottom-sheet` у `DetailsDialog`/`SettingsDialog`;
   - `ApplyNetworkLayout` не прячет `DesktopDetailsPanel`, пока открыт `DetailsOverlay`;
   - `HideSettings`/`CancelSettings` не трогают партию; закрытие по `×` = отмена.
3. Тесты `src/GoEngine.App.Tests/Views/BoardViewTests.cs` (и при необходимости новый
   `BoardCompactPanelTests.cs`):
   - кнопки «Подробности»/«Настройки» есть в шапке Desktop и Mobile, доступные имена;
   - открытие подробностей показывает окно, партия не сбрасывается, закрытие скрывает;
   - переключатель территории в подробностях синхронизируется с `TerritoryButton`;
   - открытие/закрытие настроек кнопкой шапки, отмена/крестик откатывают, сохранение
     применяет и не сбрасывает партию при неизменных свойствах;
   - мобильные кнопки открывают те же слои, у модальных карточек класс шторки на Mobile.
4. Проверка под мьютексом `GoEngineBuild`: `dotnet build src/GoEngine.sln --nologo` и
   `dotnet run --project src/GoEngine.Tools.TestRunner --no-build -- ... BoardView`.
5. Отчёт `artifacts/agent-reports/task-4-report.md`.

# Спецификация Task 4 — модальные окна «Подробности» и «Настройки» в активной партии

## Цель

Из активной партии (`BoardView`) открывать отдельные модальные окна:
«Подробности партии» и «Настройки». Партия при открытии и закрытии не сбрасывается.

## Решение

1. **Подробности.** Существующий контейнер `DesktopDetailsPanel` переносится внутрь
   модального слоя `DetailsOverlay` (`Border` с классом `app-overlay` и карточкой
   `modal-card`). Слой открывается кнопкой `DesktopDetailsButton` (Desktop) и
   `MobileDetailsButton` (Mobile), закрывается кнопкой `×` (`DetailsCloseIconButton`)
   и `Закрыть` (`DetailsCloseButton`). Внутри также показывается статус партии
   (`DetailsStatusText`, привязка к `MainViewModel.Status`).
2. **Настройки.** Заготовка `SettingsOverlay` превращается в модальную подложку с
   центрированной карточкой `SettingsDialog` (`modal-card`); существующий `SettingsCard`
   остаётся растянутым внутри и сохраняет все имена и тесты. В заголовке появляется
   крестик `SettingsCloseButton`, который вызывает отмену (откат снимка настроек).
   Кнопки `DesktopSettingsButton` и `MobileSettingsButton` открывают именно этот
   модальный экран через `ShowSettingsModal()`, переиспользуя существующую логику
   `SettingsView` (`Initialize`, `Accepted`/`Cancelled`, `ApplyScoringRuleOnChange`).
   Существующий путь `ShowSettings()` для меню и настольного `SettingsWindow` сохранён.
3. **Шапка.** На Desktop вверху панели — ряд `DesktopHeaderRow` с
   `DesktopDetailsButton` и `DesktopSettingsButton`. На Mobile в `MobileStatus`
   добавляются компактные `MobileDetailsButton` и `MobileSettingsButton` с
   `AutomationProperties.Name="Подробности"` и `"Настройки"`.
4. **Адаптация модальных карточек.** На мобильной раскладке карточки получают класс
   `bottom-sheet` (выравнивание по низу, скруглены верхние углы), на настольной —
   центр. Переключение делает `ApplyMode`/`ApplyLayout`.
5. **Тесты.** Обновить `Шапка_Телефона_Не_Перегружена` (теперь кнопки есть, но
   `MobilePauseButton` по-прежнему отсутствует), добавить тесты на кнопки шапки,
   открытие/закрытие подробностей и настроек, сохранение партии, работу переключателя
   территории в подробностях и мобильные шторки.

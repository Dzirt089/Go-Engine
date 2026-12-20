# Перетаскивание камня при ходе Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:test-driven-development (or superpowers:executing-plans) to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Ход по доске фиксируется на отпускании указателя (ЛКМ/палец), пока камень можно водить по доске.

**Architecture:** `BoardControl` владеет состоянием перетаскивания и захватом указателя, `BoardGeometry.NearestPoint` даёт ближайшую точку, `BoardRenderer` рисует полупрозрачный камень, модели представления отдают цвет очереди хода.

**Tech Stack:** .NET 8, Avalonia 11.3.23, SkiaSharp, xUnit, Avalonia.Headless.

**Spec:** `docs/superpowers/specs/2026-12-20-drag-stone-placement-design.md`

## Global Constraints

- Не менять `Core`, правила, настройки, зависимости, имена/порядок уровней.
- Одиночный тап и клавиатура (Enter/Space) работают как раньше (D-159).
- Правая/средняя кнопки мыши ход не делают (D-084).
- Публичные члены — с русскими XML-доками; новые рисуемые свойства — в `DrawingProperties`.
- `dotnet test` в среде падает; тесты — через `GoEngine.Tools.TestRunner --no-build` и `check.ps1`.

## Review Focus

- Отпускание на занятой точке или вне доски не должно отправлять ход.
- Потеря захвата указателя (скролл/системное прерывание) должна отменять предпросмотр без хода.
- Второй палец во время перетаскивания не должен начинать второй камень.
- После смены доски/размера старый предпросмотр не должен оставаться на экране.
- Клавиатурный Enter/Space не должен требовать отпускания.

## File Structure

- Modify: `src/GoEngine.App/Rendering/BoardGeometry.cs` — `NearestPoint`.
- Modify: `src/GoEngine.App/Rendering/BoardRenderer.cs` — `preview`/`previewColor` и рисование камня в руке.
- Modify: `src/GoEngine.App/Controls/BoardControl.cs` — свойства `PreviewPoint`/`PreviewColor`, захват и перенос фиксации хода на `PointerReleased`.
- Modify: `src/GoEngine.App/ViewModels/{Main,Problem,Lesson,Review}ViewModel.cs` — `ToMoveColor` и оповещения.
- Modify: `src/GoEngine.App/Views/{Board,Problem,Lesson,Review}View.axaml` — привязка `PreviewColor`.
- Test: `src/GoEngine.App.Tests/Rendering/BoardGeometryTapTests.cs`, `BoardPreviewRenderTests.cs`, `Views/BoardControlRenderRegistrationTests.cs`.
- Test: `src/GoEngine.App.Headless.Tests/Support/HeadlessScreen.cs`, `Headless/BoardInputHeadlessTests.cs`.

---

### Task 1: Геометрия ближайшей точки и рисование камня в руке

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Rendering/BoardGeometry.cs`
- Modify: `src/GoEngine.App/Rendering/BoardRenderer.cs`
- Test: `src/GoEngine.App.Tests/Rendering/BoardGeometryTapTests.cs`
- Test: `src/GoEngine.App.Tests/Rendering/BoardPreviewRenderTests.cs`

**Interfaces:**
- Produces: `BoardGeometry.NearestPoint(float x, float y) -> Point`
- Produces: `BoardRenderer.Draw(..., Point? preview = null, StoneColor? previewColor = null)`

- [x] **Step 1: Написать падающие тесты `NearestPoint` и рендера камня в руке**
- [x] **Step 2: Убедиться, что тесты падают (метод и параметры отсутствуют)**
- [x] **Step 3: Реализовать `NearestPoint` (округление и прижатие к краям 0..size-1) и `DrawPreviewStone` (альфа 150, обводка для белого)**
- [x] **Step 4: Прогнать тесты — зелёные**

### Task 2: BoardControl — захват, предпросмотр, фиксация на отпускании

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/Controls/BoardControl.cs`
- Test: `src/GoEngine.App.Tests/Views/BoardControlRenderRegistrationTests.cs`
- Test: `src/GoEngine.App.Headless.Tests/Support/HeadlessScreen.cs`
- Test: `src/GoEngine.App.Headless.Tests/Headless/BoardInputHeadlessTests.cs`

**Interfaces:**
- Produces: `BoardControl.PreviewPointProperty` (`GoPoint?`), `BoardControl.PreviewColorProperty` (`StoneColor?`)
- Consumes: `BoardGeometry.NearestPoint`, `BoardRenderer.Draw(..., preview, previewColor)`

- [x] **Step 1: Тест регистрации свойств перерисовки и headless-тесты перетаскивания/отмены/правой кнопки**
- [x] **Step 2: Убедиться, что тесты падают**
- [x] **Step 3: Реализовать PointerPressed/Moved/Released/CaptureLost/Exited, `EmptyPointNear`, сброс при смене доски; передать свойства в `BoardDrawOperation` и `BoardRenderer.Draw`**
- [x] **Step 4: Прогнать тесты — зелёные**

### Task 3: Цвет очереди хода на всех экранах

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/GoEngine.App/ViewModels/{Main,Problem,Lesson,Review}ViewModel.cs`
- Modify: `src/GoEngine.App/Views/{Board,Problem,Lesson,Review}View.axaml`
- Test: `src/GoEngine.App.Tests/ViewModels/ProblemViewModelTests.cs` (при необходимости — тесты свойств)

**Interfaces:**
- Produces: `ToMoveColor` (`StoneColor`) в каждой модели представления; `PreviewColor="{Binding ToMoveColor}"`.

- [x] **Step 1: Добавить `ToMoveColor` и оповещения, привязки XAML**
- [x] **Step 2: Собрать решение и прогнать тесты моделей/видов — зелёные**

### Task 4: Итоговая проверка

- [x] **Step 1: `dotnet build src/GoEngine.sln --nologo` — 0 предупреждений/ошибок**
- [x] **Step 2: `pwsh -NoProfile -File ./check.ps1` — код 0, «всё зелёное»**
- [x] **Step 3: `git diff --check` — чисто**

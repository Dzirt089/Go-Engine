# Спека T-086 C — разбор партии с ценой ошибки (2026-12-14)

## Текущее состояние (разведка2026-12-13, файлы перечитать перед правкой)
- `src/GoEngine.Problems/Reviews/ReviewSession.cs:19-23,68-70` — хранит только ходы (`_moves`),
  позиции выбрасывает; `Verify` поверх.
- `src/GoEngine.Problems/Reviews/ReviewViewModel.cs:59-97,195` — пошаговый разбор; оценщик не
  подключён (нет `IPositionEvaluator`), нет дельты/кэша/фона.
- `src/GoEngine.App/Composition/AppComposition.cs:174,190-192` — ONNX регистрируется платформо-
  зависимо как `OnnxModel`; `IPositionEvaluator` не регистрируется.
- `src/GoEngine.AI/Evaluation/IPositionEvaluator.cs:9` — `PositionEvaluation`/`Policy` объявлены;
  `OnnxEvaluator.Evaluate` возвращает `Result<OnnxEvaluation>` (не `PositionEvaluation`) —
  нужен адаптер/метод в `AI`, без нового пакета.
- `src/GoEngine.AI.Onnx/EvaluationReader.cs:56-58` — `ScoreLead = boardlead − komi` чёрным,
  `+komi` белым; `ownership/scoring` только у 19×19-модели (9×9 — `null`).
- `Games/game-01.json … game-05.json` — эталонные разборы: политика на каждом ходе,
  правильный ответ, жёсткий комментарий.

## Требования
1. История позиций: `ReviewSession` после каждого хода хранит `Board` (позиция до хода).
   `ReviewGame.Verify` возвращает `List<Board>` в сессию (не выбрасывает).
2. Цена ошибки: дельта `ScoreLead` (или win-prob из value) между лучшим ходом политики и
   сыгранным, на одной глубине. Число в очках только при 13×13/19×19 + модель; иначе
   «оценка недоступна» (9×9, нет модели, падение ONNX) — честный текст, без числа.
3. Кэш по позиции (не пересчитывать одну позицию дважды в сессии).
4. Фон: `CancellationToken` + прогресс; без `async void`, без `.Result`.
5. Кнопка «ещё раз»: пересчёт дельты на текущей позиции.
6. Экспорт SGF главной линии с комментариями-дельтами (линейный `SgfGame.Write`, не дерево).

## Границы
- `IPositionEvaluator` живёт в `GoEngine.AI` (не `AI.Onnx`) — `Problems` может ссылаться.
  Платформо-зависимый `OnnxEvaluator` регистрируется как `IPositionEvaluator?` в `AppComposition`
  (Desktop/Android) — как `OnnxModel` (withFallback:null).
- Никакого нового пакета; `Reviews` не получает `AI.Onnx`.
- Цена ошибки — дельта; абсолютный счёт не обещается (D-153).
- `ReviewView.axaml` не меняем; связывание через VM.

## Тесты (усиление)
- `ReviewSession_хранит_позиции_на_каждый_ход` (N позиций на N ходов).
- `Цена_хода_разница_ScoreLead_на_одной_глубине` (FakeEvaluator, фиксированный seed).
- `Девять_на_девять_оценка_недоступна_без_числа`.
- `Без_модели_честный_текст_без_падения`.
- `Отмена_токена_не_оставляет_частичную_позицию`.
- `Падение_ONNX_Result_с_ошибкой_сессия_жива`.
- `Экспорт_SGF_главной_линии_с_комментариями_дельт`.
- Существующие `ReviewSessionTests`/`ReviewViewModelTests` не ослаблены.

## Не входит
- Живой экран Desktop (фаза D, разрешение владельца).
- TalkBack (фаза D, телефон).
- Дерево вариантов в разборе (только главная линия; дерево — A-готово, здесь не трогаем).
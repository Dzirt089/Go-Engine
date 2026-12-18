namespace GoEngine.App.Diagnostics;

/// <summary>Аргументы командной строки, включающие проверочные режимы приложения.</summary>
/// <remarks>
/// Проверочные режимы не открывают окно, поэтому работают на сборочном агенте — их и вызывает
/// `check.ps1` / `check.sh` (`PROJECT.md`, раздел «Как проверять проект»). Здесь только имена
/// аргументов: разбор и поведение — в `Program` и `CheckModes`.
/// </remarks>
internal static class ModeArguments
{
    /// <summary>Проверка запуска без окна: сборка и точка входа целы.</summary>
    public const string Smoke = "--smoke";

    /// <summary>Проверка попадания щелчка в точку доски.</summary>
    public const string Check = "--check";

    /// <summary>Проверка данных панели статуса.</summary>
    public const string State = "--state";

    /// <summary>Проверка записи и чтения настроек.</summary>
    public const string Settings = "--settings";

    /// <summary>Проверка записи и чтения партии в SGF.</summary>
    public const string Sgf = "--sgf";

    /// <summary>Проверка анимации камней.</summary>
    public const string Animation = "--animation";

    /// <summary>Финальный smoke-тест: полный сценарий партии.</summary>
    public const string EndToEnd = "--e2e";

    /// <summary>Проверка нагрузки: много партий подряд.</summary>
    public const string Stress = "--stress";

    /// <summary>Проверочный рендер доски в PNG.</summary>
    public const string Render = "--render";

    /// <summary>Проверочный рендер кадра анимации.</summary>
    public const string RenderAnimation = "--render-anim";

    /// <summary>Проверочный рендер заключительной позиции: разметка территории, мёртвые камни и итог.</summary>
    /// <remarks>
    /// Режим пишет PNG тем же рендерером, что и экран, и берёт данные у модели представления:
    /// это проверка картинки подсчёта без окна. Числа проверяет режим <c>--territory</c>.
    /// </remarks>
    public const string RenderTerritory = "--render-territory";

    /// <summary>Проверка баннера итога: как называется выигрыш, проигрыш и ничья.</summary>
    /// <remarks>
    /// Режим печатает строки итога, которые вид показывает игроку: слова «Вы победили» и «Вы
    /// проиграли» — это то, что жаловались не видеть (жалоба 2026-09-30). Тона берутся у модели
    /// представления: цвет победителя сам по себе игроку ничего не говорит.
    /// </remarks>
    public const string Result = "--result";

    /// <summary>Проверка режима задач: подписи списка, линия решения и отказ постороннего хода.</summary>
    /// <remarks>
    /// Режим идёт через ту же модель представления, что и вид, но без окна: так проверка работает
    /// и на сборочном агенте, и там, где экран занят другим приложением.
    /// </remarks>
    public const string Problems = "--problems";

    /// <summary>Проверка подсчёта: территория, пленные и согласование мёртвых групп.</summary>
    /// <remarks>
    /// Режим идёт через ту же модель представления, что и вид: счёт, разбор площади, строка пленных
    /// и итог после подтверждения. Нужен потому, что жалоба «подсчёт на доске ведётся некорректно»
    /// про числа, а не про пиксели, и проверяться обязана числами.
    /// </remarks>
    public const string Territory = "--territory";

    /// <summary>Проверка часов партии: старт, пауза, продолжение, отмена партии.</summary>
    /// <remarks>
    /// Часы — это время партии. Проверяются без окна: старт, пауза, возобновление, отмена
    /// и то, что на паузе ходы не принимаются.
    /// </remarks>
    public const string Clock = "--clock";

    /// <summary>Проверка обновления: приглашение, прогресс скачивания и отказ без сети.</summary>
    /// <remarks>Режим не ходит в интернет: логика службы проверяется на подставном ответе сервера.</remarks>
    public const string Update = "--update";

    /// <summary>Ручная калибровка силы уровней: матрица «уровень против уровня».</summary>
    /// <remarks>
    /// Режим играет часы и в <c>check.ps1</c> / CI не входит: его запускают вручную, а таблица
    /// винрейтов попадает в отчёт задачи. Фиксированный seed делает прогон воспроизводимым;
    /// аргументы режима разбирает <see cref="GoEngine.App.Calibration.CalibrationOptions"/>.
    /// </remarks>
    public const string Calibrate = "--calibrate";

    /// <summary>Ручной замер силы уровня против эталонного KataGo Human SL.</summary>
    /// <remarks>
    /// Режим играет партии против внешнего соперника и в <c>check.ps1</c> / CI не входит.
    /// Seed партий, цвета, правила и эталонные модели фиксированы, поэтому повторный запуск
    /// воспроизводит те же условия. Аргументы разбирает <see cref="GoEngine.App.Strength.StrengthOptions"/>.
    /// </remarks>
    public const string Strength = "--strength";

    /// <summary>Проверка лога падений: пишет события и намеренно падает.</summary>
    /// <remarks>
    /// Режим не входит в <c>check.ps1</c>: он завершается падением по замыслу, а проверка проекта
    /// требует нулевого кода возврата. Его запускают вручную, чтобы убедиться, что после сбоя
    /// появляются копия лога и файл-признак, а следующий запуск показывает сообщение.
    /// </remarks>
    public const string CrashTest = "--crash-test";
}

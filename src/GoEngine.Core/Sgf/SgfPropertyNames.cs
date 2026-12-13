namespace GoEngine.Core;

/// <summary>Имена свойств SGF, с которыми работает проект.</summary>
/// <remarks>
/// Имена вынесены в одно место: читатель, писатель и дерево пользуются ими, а не строками
/// по месту. Так опечатка в имени становится ошибкой компиляции, а не молча потерянным свойством.
/// </remarks>
public static class SgfPropertyNames
{
    /// <summary>Тип игры (<c>GM</c>); у Go значение <c>1</c>.</summary>
    public const string GameInfo = "GM";

    /// <summary>Версия формата (<c>FF</c>).</summary>
    public const string FileFormat = "FF";

    /// <summary>Кодировка текста (<c>CA</c>).</summary>
    public const string Charset = "CA";

    /// <summary>Размер доски (<c>SZ</c>).</summary>
    public const string Size = "SZ";

    /// <summary>Коми партии (<c>KM</c>).</summary>
    public const string Komi = "KM";

    /// <summary>Комментарий узла (<c>C</c>).</summary>
    public const string Comment = "C";

    /// <summary>Ход чёрных (<c>B</c>).</summary>
    public const string BlackMove = "B";

    /// <summary>Ход белых (<c>W</c>).</summary>
    public const string WhiteMove = "W";

    /// <summary>Фора в камнях (<c>HA</c>).</summary>
    public const string Handicap = "HA";

    /// <summary>Цвет, который ходит первым (<c>PL</c>).</summary>
    public const string PlayerToMove = "PL";

    /// <summary>Начальные чёрные камни (<c>AB</c>).</summary>
    public const string AddBlack = "AB";

    /// <summary>Начальные белые камни (<c>AW</c>).</summary>
    public const string AddWhite = "AW";

    /// <summary>Снятие камня в расстановке (<c>AE</c>).</summary>
    public const string AddEmpty = "AE";

    /// <summary>Территория чёрных (<c>TB</c>).</summary>
    public const string BlackTerritory = "TB";

    /// <summary>Территория белых (<c>TW</c>).</summary>
    public const string WhiteTerritory = "TW";

    /// <summary>Результат партии (<c>RE</c>).</summary>
    public const string Result = "RE";
}

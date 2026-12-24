using System.IO;

namespace GoEngine.Problems;

/// <summary>Образец нарушения: чтение файла по пути под именем <c>LoadEmbedded</c>.</summary>
internal static class ProblemPathResourceProbe
{
    /// <summary>Читает файл по пути — это не встроенный ресурс.</summary>
    /// <param name="path">Путь к файлу.</param>
    /// <returns>Содержимое файла.</returns>
    public static string LoadEmbedded(string path)
    {
        using var reader = new StreamReader(path);
        return reader.ReadToEnd();
    }
}

/// <summary>Образец допустимого чтения встроенного ресурса из потока.</summary>
internal static class ProblemStreamResourceProbe
{
    /// <summary>Читает поток ресурса.</summary>
    /// <param name="stream">Поток встроенного ресурса.</param>
    /// <returns>Содержимое ресурса.</returns>
    public static string LoadEmbedded(Stream stream)
    {
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

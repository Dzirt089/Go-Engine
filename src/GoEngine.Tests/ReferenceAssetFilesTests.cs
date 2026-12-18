namespace GoEngine.Tests;

/// <summary>Контракт эталонных ассетов замеров силы в <c>models/reference</c>.</summary>
public sealed class ReferenceAssetFilesTests
{
    /// <summary>Эталонный файл лежит в репозитории.</summary>
    /// <param name="relativePath">Путь относительно <c>models/reference</c>.</param>
    [Theory]
    [MemberData(nameof(AssetPaths))]
    public void Файл_Лежит_В_Репозитории(string relativePath)
    {
        Assert.True(File.Exists(ReferenceAssetFile.PathOf(relativePath)), $"нет эталонного файла: {relativePath}");
    }

    /// <summary>Размер и SHA-256 эталонного файла совпадают с контрактом.</summary>
    /// <param name="relativePath">Путь относительно <c>models/reference</c>.</param>
    [Theory]
    [MemberData(nameof(AssetPaths))]
    public void Файл_Совпадает_С_Контрактом(string relativePath)
    {
        Assert.True(
            ReferenceAssetFile.VerifySha256(ReferenceAssetFile.PathOf(relativePath)),
            $"файл {relativePath} не совпал с размером и SHA-256 из ReferenceAssetFile");
    }

    /// <summary>Копия эталонного файла с изменённым байтом не проходит проверку.</summary>
    [Fact]
    public void Подменённая_Копия_Эталона_Не_Проходит_Проверку()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"go-engine-reference-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        try
        {
            var source = ReferenceAssetFile.PathOf(ReferenceAssetFile.GnuGoDeb);
            var copy = Path.Combine(directory, Path.GetFileName(source));
            File.Copy(source, copy);

            using (var stream = new FileStream(copy, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var offset = stream.Length / 2;
                stream.Position = offset;
                var original = stream.ReadByte();
                stream.Position = offset;
                stream.WriteByte((byte)(original ^ 0xFF));
            }

            Assert.False(ReferenceAssetFile.VerifySha256(copy), "подменённая копия эталона прошла проверку");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Пути эталонных файлов для параметризованных тестов.</summary>
    public static TheoryData<string> AssetPaths()
    {
        var data = new TheoryData<string>();

        foreach (var (relativePath, _, _) in ReferenceAssetFile.All)
        {
            data.Add(relativePath);
        }

        return data;
    }
}

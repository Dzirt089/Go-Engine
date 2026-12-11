namespace GoEngine.Tests;

/// <summary>Контракт файлов моделей в репозитории — фаза A5 задачи T-085.</summary>
/// <remarks>
/// Модели закоммичены в git (D-117), поэтому их наличие и SHA-256 — свойство репозитория,
/// а не внешней среды. Тесты намеренно не помечены <see cref="ModelFactAttribute"/>:
/// пропуск скрыл бы пропажу или подмену файла, а для контракта это дефект, а не отсутствие
/// окружения. Тесты, которым модель нужна для вычислений, без файла по-прежнему пропускаются.
/// </remarks>
public sealed class ModelFilesTests
{
    /// <summary>Файл модели лежит в репозитории.</summary>
    /// <param name="fileName">Имя файла модели.</param>
    [Theory]
    [InlineData(ModelFile.Name)]
    [InlineData(ModelFile.Finetuned9x9Name)]
    public void Модель_Лежит_В_Репозитории(string fileName)
    {
        Assert.True(File.Exists(ModelFile.PathOf(fileName)), $"нет файла модели: {fileName}");
    }

    /// <summary>Размер и SHA-256 файла модели совпадают с контрактом.</summary>
    /// <param name="fileName">Имя файла модели.</param>
    [Theory]
    [InlineData(ModelFile.Name)]
    [InlineData(ModelFile.Finetuned9x9Name)]
    public void Модель_Совпадает_С_Контрактом(string fileName)
    {
        Assert.True(
            ModelFile.VerifySha256(ModelFile.PathOf(fileName)),
            $"файл {fileName} не совпал с размером и SHA-256 из ModelFile");
    }

    /// <summary>Копия модели с одним изменённым байтом не проходит проверку.</summary>
    /// <remarks>
    /// Неуспешный сценарий обязателен: без него тест хеша доказывал бы только то, что
    /// правильный файл проходит, и пропустил бы подмену. Копия лежит во временном каталоге,
    /// её длина не меняется — расхождение обязано поймать сравнение SHA-256, а не размера.
    /// </remarks>
    [Fact]
    public void Подменённая_Копия_Модели_Не_Проходит_Проверку()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"go-engine-model-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        try
        {
            var copy = Path.Combine(directory, ModelFile.Name);
            File.Copy(ModelFile.FullPath, copy);

            using (var stream = new FileStream(copy, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var offset = stream.Length / 2;
                stream.Position = offset;
                var original = stream.ReadByte();
                stream.Position = offset;
                stream.WriteByte((byte)(original ^ 0xFF));
            }

            Assert.False(ModelFile.VerifySha256(copy), "подменённая копия прошла проверку контракта");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

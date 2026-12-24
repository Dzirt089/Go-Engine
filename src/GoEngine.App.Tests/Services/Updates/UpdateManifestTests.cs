using System.Text.Json;
using GoEngine.App.Services.Updates;

namespace GoEngine.App.Tests;

/// <summary>Тесты разбора манифеста обновления: формат — публичный контракт.</summary>
public sealed class UpdateManifestTests
{
    private static readonly string ShaA = new('A', 64);
    private static readonly string ShaB = new('B', 64);

    private static readonly string Valid = $$"""
        {
          "version": "0.2.15",
          "tag": "v0.2.15",
          "publishedAt": "2026-09-28T12:00:00Z",
          "assets": {
            "win-x64": { "name": "GoEngine-Setup.exe", "url": "https://github.com/Dzirt089/Go-Engine/releases/download/v0.2.15/GoEngine-Setup.exe", "size": 1234, "sha256": "{{ShaA}}" },
            "android": { "name": "app.apk", "url": "https://github.com/Dzirt089/Go-Engine/releases/download/v0.2.15/app.apk", "size": 4321, "sha256": "{{ShaB}}" }
          }
        }
        """;

    [Fact]
    public void Разбор_Читает_Версию_Тег_И_Файлы()
    {
        var parsed = UpdateManifest.Parse(Valid);

        Assert.True(parsed.IsSuccess, parsed.Error);

        var manifest = parsed.Value!;
        Assert.Equal(new AppVersion(0, 2, 15), manifest.Version);
        Assert.Equal("v0.2.15", manifest.Tag);
        Assert.Equal(2, manifest.Assets.Count);

        var windows = manifest.AssetFor("win-x64");
        Assert.True(windows.IsSuccess);
        Assert.Equal("GoEngine-Setup.exe", windows.Value!.Name);
        Assert.Equal(1234, windows.Value.Size);
        Assert.Equal(ShaA, windows.Value.Sha256);
    }

    [Fact]
    public void Разбор_Отказывает_Для_Чужой_Платформы()
    {
        var manifest = UpdateManifest.Parse(Valid).Value!;
        var asset = manifest.AssetFor("plan9");

        Assert.False(asset.IsSuccess);
        Assert.Contains("plan9", asset.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("не json")]
    [InlineData("[1,2,3]")]
    [InlineData("""{ "version": "0.2.15" }""")]
    [InlineData("""{ "tag": "v1", "assets": {} }""")]
    [InlineData("""{ "version": "abc", "assets": { "win-x64": { "name": "a", "url": "u", "sha256": "s" } } }""")]
    [InlineData("""{ "version": "1.0.0", "assets": { "win-x64": { "name": "a", "url": "u" } } }""")]
    public void Разбор_Отказывает_На_Битом_Манифесте(string? json)
    {
        var parsed = UpdateManifest.Parse(json);

        Assert.False(parsed.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    [Fact]
    public void Разбор_Прощает_Отсутствие_Даты()
    {
        var json = WithAsset("a.apk", "https://github.com/Dzirt089/Go-Engine/releases/download/v1.0.0/a.apk");

        var parsed = UpdateManifest.Parse(json);

        Assert.True(parsed.IsSuccess, parsed.Error);
        Assert.Equal(DateTimeOffset.UnixEpoch, parsed.Value!.PublishedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(400L * 1024 * 1024)]
    public void Разбор_Отказывает_Без_Допустимого_Размера(long? size)
    {
        // Регрессия G2#12: размер обязателен и ограничен сверху — иначе загрузка идёт до конца потока.
        var parsed = UpdateManifest.Parse(WithAsset(
            "update.bin",
            "https://github.com/Dzirt089/Go-Engine/releases/download/v1.0.0/update.bin",
            size: size));

        Assert.False(parsed.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    [Theory]
    [InlineData("")]
    [InlineData("s")]
    [InlineData("AA11")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("ZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZ")]
    public void Разбор_Отказывает_На_Недопустимой_Контрольной_Сумме(string sha)
    {
        // Регрессия G2#12: SHA-256 обязан быть 64 шестнадцатеричными символами.
        var parsed = UpdateManifest.Parse(WithAsset(
            "update.bin",
            "https://github.com/Dzirt089/Go-Engine/releases/download/v1.0.0/update.bin",
            sha: sha));

        Assert.False(parsed.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    [Theory]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("1.0.0")]
    [InlineData("v1.0")]
    [InlineData("v1.0.0/../x")]
    [InlineData("v1.0.0?x")]
    public void Разбор_Отказывает_На_Недопустимом_Теге(string tag)
    {
        // Регрессия G2#12: тег подставляется в адрес страницы выпуска — только vX.Y.Z.
        var parsed = UpdateManifest.Parse(WithAsset(
            "update.bin",
            "https://github.com/Dzirt089/Go-Engine/releases/download/v1.0.0/update.bin",
            tag: tag));

        Assert.False(parsed.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    [Fact]
    public void Разбор_Отказывает_На_Чужом_Ключе_Платформы()
    {
        // Регрессия G2#12: лишние ключи платформ не принимаются.
        var json = WithAsset(
            "update.bin",
            "https://github.com/Dzirt089/Go-Engine/releases/download/v1.0.0/update.bin",
            platformKey: "plan9");

        var parsed = UpdateManifest.Parse(json);

        Assert.False(parsed.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    [Fact]
    public void Разбор_Отказывает_На_Слишком_Большом_Манифесте()
    {
        // Регрессия G2#12: манифест ограничен по размеру до разбора.
        var json = WithAsset(
            "update.bin",
            "https://github.com/Dzirt089/Go-Engine/releases/download/v1.0.0/update.bin",
            padding: new string('a', 70_000));

        var parsed = UpdateManifest.Parse(json);

        Assert.False(parsed.IsSuccess);
        Assert.Contains("больш", parsed.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("..\\..\\evil.exe")]
    [InlineData("/abs/evil.exe")]
    [InlineData("sub/evil.exe")]
    [InlineData("..")]
    public void Разбор_Отказывает_На_Враждебном_Имени_Файла(string name)
    {
        var parsed = UpdateManifest.Parse(WithAsset(name, "https://github.com/Dzirt089/Go-Engine/releases/download/v1.0.0/update.bin"));

        Assert.False(parsed.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    [Theory]
    [InlineData("http://github.com/Dzirt089/Go-Engine/releases/download/v1.0.0/update.bin")]
    [InlineData("file:///C:/evil.exe")]
    [InlineData("мусор")]
    [InlineData("https://updates.invalid/update.bin")]
    [InlineData("https://github.com/Other/Repo/releases/download/v1.0.0/update.bin")]
    [InlineData("https://github.com/Dzirt089/Go-Engine/releases/latest/update.bin")]
    [InlineData("https://evil.githubusercontent.com/github-production-release-asset/update.bin")]
    [InlineData("https://objects.githubusercontent.com/other/update.bin")]
    [InlineData("https://user:pass@github.com/Dzirt089/Go-Engine/releases/download/v1.0.0/update.bin")]
    public void Разбор_Отказывает_На_Недопустимом_Адресе(string url)
    {
        var parsed = UpdateManifest.Parse(WithAsset("update.bin", url));

        Assert.False(parsed.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    [Fact]
    public void Разбор_Принимает_Ссылку_На_GitHubusercontent()
    {
        var parsed = UpdateManifest.Parse(WithAsset(
            "update.bin",
            "https://objects.githubusercontent.com/github-production-release-asset/update.bin"));

        Assert.True(parsed.IsSuccess, parsed.Error);
    }

    private static string WithAsset(
        string name,
        string url,
        long? size = 100,
        string? sha = null,
        string? tag = "v1.0.0",
        string? platformKey = "win-x64",
        string? padding = null)
    {
        var asset = new Dictionary<string, object?>
        {
            ["name"] = name,
            ["url"] = url,
            ["sha256"] = sha ?? ShaA
        };

        if (size is { } bytes)
        {
            asset["size"] = bytes;
        }

        var manifest = new Dictionary<string, object?>
        {
            ["version"] = "1.0.0",
            ["tag"] = tag,
            ["assets"] = new Dictionary<string, object?>
            {
                [platformKey ?? "win-x64"] = asset
            }
        };

        if (padding is not null)
        {
            manifest["padding"] = padding;
        }

        return JsonSerializer.Serialize(manifest);
    }
}

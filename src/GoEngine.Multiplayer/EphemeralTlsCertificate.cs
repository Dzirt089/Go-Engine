using System.Net.Security;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoEngine.Multiplayer;

/// <summary>Эфемерный self-signed TLS-сертификат для локальной сети (ECDSA P-256).</summary>
/// <remarks>
/// <para>
/// Долгосрочных ключей в сетевом режиме нет: сертификат живёт ограниченное время и только шифрует
/// канал. Хозяин комнаты создаёт один сертификат на комнату и использует его для всех её соединений;
/// при остановке комнаты сертификат освобождается. Гость создаёт отдельный сертификат на каждое
/// исходящее соединение и освобождает его вместе с соединением. Хозяина подтверждает отпечаток
/// открытого ключа из объявления комнаты, который гость сверяет после TLS-рукопожатия (G2#2).
/// </para>
/// <para>
/// Windows Schannel не принимает сертификаты с ephemeral CNG-ключами, поэтому на Windows PFX
/// переимпортируется. На профилях, где импорт PFX запрещён политикой (NTE_PERM), сертификат
/// создаётся средствами .NET в пользовательском хранилище с неэкспортируемым ключом CNG и
/// удаляется при освобождении. Внешние процессы (PowerShell) больше не запускаются (G2#6).
/// </para>
/// </remarks>
internal sealed class EphemeralTlsCertificate : IDisposable
{
    private const string StoreSubject = "CN=goengine-lan";
    private const string KeyNamePrefix = "goengine-lan-";
    private readonly X509Certificate2 _certificate;
    private readonly string? _persistedKeyName;
    private bool _disposed;

    private EphemeralTlsCertificate(X509Certificate2 certificate, string? persistedKeyName = null)
    {
        _certificate = certificate;
        _persistedKeyName = persistedKeyName;
        PublicKeyFingerprint = TlsCertificateValidator.GetPublicKeyFingerprint(certificate)
            ?? throw new CryptographicException("TLS-сертификат должен содержать ключ ECDSA P-256.");
    }

    internal X509Certificate2 Certificate => _certificate;

    /// <summary>SHA-256 hex открытого ключа сертификата.</summary>
    internal string PublicKeyFingerprint { get; }

    internal static EphemeralTlsCertificate Create(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        try
        {
            return CreateFromPfx(timeProvider);
        }
        catch (CryptographicException)
        {
            if (!OperatingSystem.IsWindows())
            {
                throw;
            }

            return CreateFromWindowsUserStore(timeProvider);
        }
    }

    internal SslStreamCertificateContext CreateContext() =>
        SslStreamCertificateContext.Create(_certificate, additionalCertificates: null, offline: true);

    private static EphemeralTlsCertificate CreateFromPfx(TimeProvider timeProvider)
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = CreateRequest(ecdsa, timeProvider);
        var certificate = request.CreateSelfSigned(
            timeProvider.GetUtcNow().AddHours(-1),
            timeProvider.GetUtcNow().AddHours(24));
        try
        {
            var keyStorageFlags = OperatingSystem.IsWindows()
                ? X509KeyStorageFlags.DefaultKeySet
                : X509KeyStorageFlags.EphemeralKeySet;
            var pfx = certificate.Export(X509ContentType.Pfx);
            try
            {
                var imported = new X509Certificate2(pfx, (string?)null, keyStorageFlags);
                return new EphemeralTlsCertificate(imported);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(pfx);
            }
        }
        finally
        {
            certificate.Dispose();
        }
    }

    [SupportedOSPlatform("windows")]
    private static EphemeralTlsCertificate CreateFromWindowsUserStore(TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();
        var keyName = KeyNamePrefix + Guid.NewGuid().ToString("N");
        CngKey? key = null;
        X509Certificate2? added = null;
        try
        {
            // Неэкспортируемый ключ в Microsoft Software KSP: Schannel на Windows умеет
            // работать с ним без PowerShell и без долгоживущего переиспользуемого сертификата.
            key = CngKey.Create(CngAlgorithm.ECDsaP256, keyName, new CngKeyCreationParameters
            {
                ExportPolicy = CngExportPolicies.None,
                KeyCreationOptions = CngKeyCreationOptions.None,
                Provider = CngProvider.MicrosoftSoftwareKeyStorageProvider,
                KeyUsage = CngKeyUsages.Signing
            });
            using var ecdsa = new ECDsaCng(key);
            var request = CreateRequest(ecdsa, timeProvider);
            added = request.CreateSelfSigned(now.AddHours(-1), now.AddHours(24));

            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadWrite);
            store.Add(added);
            var persisted = FindByThumbprint(added.Thumbprint);
            if (persisted is null)
            {
                store.Remove(added);
                throw new CryptographicException("Не удалось подготовить TLS-сертификат в хранилище пользователя Windows.");
            }

            added.Dispose();
            added = null;
            return new EphemeralTlsCertificate(persisted, keyName);
        }
        catch
        {
            added?.Dispose();
            DeletePersistedKey(keyName);
            throw;
        }
        finally
        {
            key?.Dispose();
        }
    }

    [SupportedOSPlatform("windows")]
    private static X509Certificate2? FindByThumbprint(string thumbprint)
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        var found = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false);
        return found.Count == 0 ? null : found[0];
    }

    [SupportedOSPlatform("windows")]
    private static void DeletePersistedKey(string keyName)
    {
        try
        {
            using var key = CngKey.Open(keyName, CngProvider.MicrosoftSoftwareKeyStorageProvider);
            key.Delete();
        }
        catch (CryptographicException)
        {
            // Ключ мог не создаться или уже удалён: освобождению сертификата это не мешает.
        }
    }

    private static CertificateRequest CreateRequest(ECDsa key, TimeProvider timeProvider)
    {
        _ = timeProvider;
        var request = new CertificateRequest(StoreSubject, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection
            {
                new(TlsCertificateValidator.ServerAuthenticationOid),
                new(TlsCertificateValidator.ClientAuthenticationOid)
            },
            critical: false));
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: false));
        return request;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_persistedKeyName is not null && OperatingSystem.IsWindows())
        {
            RemoveFromStoreAndDeleteKey(_certificate, _persistedKeyName);
        }

        _certificate.Dispose();
    }

    [SupportedOSPlatform("windows")]
    private static void RemoveFromStoreAndDeleteKey(X509Certificate2 certificate, string keyName)
    {
        try
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadWrite);
            store.Remove(certificate);
        }
        catch (CryptographicException)
        {
            // Сертификат уже мог быть удалён вручную: ключ всё равно чистим.
        }

        DeletePersistedKey(keyName);
    }
}

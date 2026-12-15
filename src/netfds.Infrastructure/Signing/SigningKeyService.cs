using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Netfds.Core.Abstractions;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Data;

namespace Netfds.Infrastructure.Signing;

public sealed class SigningKeyService : ISigningKeyService
{
    private readonly NetfdsDbContext _db;
    private readonly IDataProtector _protector;

    public SigningKeyService(NetfdsDbContext db, IDataProtectionProvider dataProtectionProvider)
    {
        _db = db;
        _protector = dataProtectionProvider.CreateProtector("netfds.signing-key");
    }

    public async Task<SigningKey> GenerateAsync(
        Guid repositoryId,
        string subject,
        CancellationToken cancellationToken = default)
    {
        using var rsa = RSA.Create(3072);
        var request = new CertificateRequest(
            string.IsNullOrWhiteSpace(subject) ? "CN=netfds repository, O=netfds" : subject,
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, false));

        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(30));
        var password = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var pfx = certificate.Export(X509ContentType.Pfx, password);

        var key = new SigningKey
        {
            RepositoryId = repositoryId,
            Alias = "NETFDS",
            Subject = certificate.Subject,
            CertificateSha256 = Fingerprint(certificate),
            Algorithm = "RSA",
            KeySize = 3072,
            EncryptedPfx = _protector.Protect(pfx),
            ProtectedPfxPassword = ProtectString(password),
            CreatedAt = DateTimeOffset.UtcNow,
        };

        await ReplaceExistingAsync(key, cancellationToken);
        return key;
    }

    public async Task<SigningKey> ImportPkcs12Async(
        Guid repositoryId,
        Stream pfx,
        string password,
        string alias,
        CancellationToken cancellationToken = default)
    {
        using var memory = new MemoryStream();
        await pfx.CopyToAsync(memory, cancellationToken);
        var bytes = memory.ToArray();
        using var certificate = X509CertificateLoader.LoadPkcs12(
            bytes,
            password,
            X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);

        if (!certificate.HasPrivateKey)
        {
            throw new InvalidDataException("The PKCS#12 certificate has no private key.");
        }

        var newPassword = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var normalized = certificate.Export(X509ContentType.Pfx, newPassword);
        var key = new SigningKey
        {
            RepositoryId = repositoryId,
            Alias = string.IsNullOrWhiteSpace(alias) ? "NETFDS" : alias,
            Subject = certificate.Subject,
            CertificateSha256 = Fingerprint(certificate),
            Algorithm = certificate.PublicKey.Oid.Value == "1.2.840.10045.2.1" ? "EC" : "RSA",
            KeySize = certificate.PublicKey.GetRSAPublicKey()?.KeySize ?? 256,
            EncryptedPfx = _protector.Protect(normalized),
            ProtectedPfxPassword = ProtectString(newPassword),
            CreatedAt = DateTimeOffset.UtcNow,
        };

        await ReplaceExistingAsync(key, cancellationToken);
        return key;
    }

    public Task<SigningMaterial> GetMaterialAsync(SigningKey key, CancellationToken cancellationToken = default)
    {
        var certificate = LoadCertificate(key);
        return Task.FromResult(new SigningMaterial(key.Alias, certificate));
    }

    public Task<X509Certificate2> GetCertificateAsync(SigningKey key, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(LoadCertificate(key));
    }

    public Task<byte[]> ExportPfxAsync(SigningKey key, string password, CancellationToken cancellationToken = default)
    {
        using var certificate = LoadCertificate(key);
        return Task.FromResult(certificate.Export(X509ContentType.Pfx, password));
    }

    public static string Fingerprint(X509Certificate2 certificate)
    {
        return Convert.ToHexStringLower(SHA256.HashData(certificate.RawData));
    }

    private X509Certificate2 LoadCertificate(SigningKey key)
    {
        var pfx = _protector.Unprotect(key.EncryptedPfx);
        var password = UnprotectString(key.ProtectedPfxPassword);
        var certificate = X509CertificateLoader.LoadPkcs12(
            pfx,
            password,
            X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);
        if (!certificate.HasPrivateKey)
        {
            throw new InvalidDataException("Signing key has no private key.");
        }

        return certificate;
    }

    private async Task ReplaceExistingAsync(SigningKey key, CancellationToken cancellationToken)
    {
        var existing = await _db.SigningKeys
            .Where(x => x.RepositoryId == key.RepositoryId)
            .ToListAsync(cancellationToken);
        if (existing.Count > 0)
        {
            _db.SigningKeys.RemoveRange(existing);
        }

        _db.SigningKeys.Add(key);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private string ProtectString(string value)
    {
        return Convert.ToBase64String(_protector.Protect(Encoding.UTF8.GetBytes(value)));
    }

    private string UnprotectString(string value)
    {
        return Encoding.UTF8.GetString(_protector.Unprotect(Convert.FromBase64String(value)));
    }
}

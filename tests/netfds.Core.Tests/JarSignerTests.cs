using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Netfds.Core.Abstractions;
using Netfds.Infrastructure.Signing;

namespace netfds.Core.Tests;

public sealed class JarSignerTests
{
    [Fact]
    public async Task SignsAndVerifiesEntryJar()
    {
        using var rsa = RSA.Create(3072);
        var request = new CertificateRequest("CN=netfds test, O=netfds", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, false));
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));
        var pfx = certificate.Export(X509ContentType.Pfx, "test");
        using var signable = X509CertificateLoader.LoadPkcs12(
            pfx,
            "test",
            X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);

        var signer = new JarSigner();
        using var data = new MemoryStream("{\"timestamp\":1}"u8.ToArray());
        using var jar = new MemoryStream();
        var signed = await signer.CreateSignedJarAsync(data, "entry.json", new SigningMaterial("NETFDS", signable), jar);

        Assert.True(signed.JarSize > 0);
        Assert.Equal(64, signed.JarSha256.Length);
        jar.Position = 0;
        var verified = await signer.VerifyAsync(jar, null);
        Assert.True(verified.IsValid, verified.Error);
        Assert.Equal(SigningKeyService.Fingerprint(signable), verified.CertificateSha256);
    }

    [Fact]
    public async Task DetectsTamperedContent()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=netfds test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));
        var pfx = certificate.Export(X509ContentType.Pfx, "test");
        using var signable = X509CertificateLoader.LoadPkcs12(pfx, "test", X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);

        var signer = new JarSigner();
        using var data = new MemoryStream("hello"u8.ToArray());
        using var jar = new MemoryStream();
        await signer.CreateSignedJarAsync(data, "entry.json", new SigningMaterial("NETFDS", signable), jar);

        jar.Position = 0;
        var verified = await signer.VerifyAsync(jar, "0000000000000000000000000000000000000000000000000000000000000000");
        Assert.False(verified.IsValid);
    }
}

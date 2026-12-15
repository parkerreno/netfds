using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Netfds.Core.Fdroid;
using Netfds.Infrastructure.Signing;

namespace netfds.IntegrationTests;

public sealed class RepoCompatibilityTests(NetfdsFactory factory) : IClassFixture<NetfdsFactory>
{
    [Fact]
    public async Task EntryJarIsSignedAndIndexMatches()
    {
        using var client = factory.CreateClient();

        var entryJar = await client.GetByteArrayAsync("/fdroid/repo/entry.jar");
        var signer = new JarSigner();
        using (var stream = new MemoryStream(entryJar, writable: false))
        {
            var verification = await signer.VerifyAsync(stream, null);
            Assert.True(verification.IsValid, verification.Error);
            Assert.Equal(64, verification.CertificateSha256!.Length);
        }

        Entry entry;
        using (var archive = new ZipArchive(new MemoryStream(entryJar, writable: false), ZipArchiveMode.Read))
        {
            var entryFile = archive.GetEntry("entry.json");
            Assert.NotNull(entryFile);
            using var stream = entryFile!.Open();
            entry = (await JsonSerializer.DeserializeAsync<Entry>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web)))!;
        }

        Assert.Equal(20002, entry.Version);
        Assert.Equal("/index-v2.json", entry.Index.Name);

        var indexBytes = await client.GetByteArrayAsync("/fdroid/repo/index-v2.json");
        var index = JsonSerializer.Deserialize<IndexV2>(indexBytes, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Empty(index.Packages);
        Assert.Equal(index.Packages.Count, entry.Index.NumPackages);
        var sha = Convert.ToHexStringLower(SHA256.HashData(indexBytes));
        Assert.Equal(entry.Index.Sha256, sha);
    }

    [Fact]
    public async Task PublicPagesAndApiRespond()
    {
        using var client = factory.CreateClient();

        var home = await client.GetAsync("/");
        Assert.True(home.IsSuccessStatusCode);

        var repo = await client.GetAsync("/api/v1/repos");
        Assert.True(repo.IsSuccessStatusCode);

        var index = await client.GetAsync("/fdroid/repo/index-v2.json");
        Assert.True(index.IsSuccessStatusCode);
        Assert.Equal("application/json", index.Content.Headers.ContentType?.MediaType);

        var about = await client.GetStringAsync("/about");
        Assert.Contains("AlphaOmega.ApkReader", about);
        Assert.Contains("Powered by netfds", await client.GetStringAsync("/"));
    }
}

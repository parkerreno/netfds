using System.Security.Cryptography.X509Certificates;
using Netfds.Core.Domain;
using Netfds.Core.Models;

namespace Netfds.Core.Abstractions;

public sealed record BlobWriteResult(string Sha256, long Size, string RelativePath);

public interface IBlobStore
{
    Task<BlobWriteResult> SaveAsync(Stream source, string? originalFileName, string contentType, CancellationToken cancellationToken = default);
    Task<BlobWriteResult> SaveBytesAsync(byte[] bytes, string? originalFileName, string contentType, CancellationToken cancellationToken = default);
    Task<Stream?> OpenReadAsync(string sha256, CancellationToken cancellationToken = default);
    string GetFullPath(string sha256);
    bool Exists(string sha256);
}

public interface IApkInspector
{
    Task<ApkInspectionResult> InspectAsync(Stream apk, CancellationToken cancellationToken = default);
}

public interface IBlobService
{
    Task<Blob> SaveAsync(Stream source, string? originalFileName, string contentType, CancellationToken cancellationToken = default);
    Task<Blob> SaveBytesAsync(byte[] bytes, string? originalFileName, string contentType, CancellationToken cancellationToken = default);
    Task<Stream?> OpenReadAsync(string sha256, CancellationToken cancellationToken = default);
}

public sealed record ApkImportResult(
    Guid AppId,
    Guid VersionId,
    string PackageName,
    long VersionCode,
    bool AppCreated,
    bool VersionCreated,
    IReadOnlyList<string> Warnings);

public interface IApkImportService
{
    Task<ApkImportResult> ImportAsync(
        Guid repositoryId,
        Stream apk,
        string fileName,
        bool publishImmediately = false,
        string? sourceUrl = null,
        IReadOnlyList<string>? releaseChannels = null,
        CancellationToken cancellationToken = default);
}

public interface ISigningKeyService
{
    Task<SigningKey> GenerateAsync(Guid repositoryId, string subject, CancellationToken cancellationToken = default);
    Task<SigningKey> ImportPkcs12Async(Guid repositoryId, Stream pfx, string password, string alias, CancellationToken cancellationToken = default);
    Task<SigningMaterial> GetMaterialAsync(SigningKey key, CancellationToken cancellationToken = default);
    Task<X509Certificate2> GetCertificateAsync(SigningKey key, CancellationToken cancellationToken = default);
    Task<byte[]> ExportPfxAsync(SigningKey key, string password, CancellationToken cancellationToken = default);
}

public sealed record SigningMaterial(string Alias, X509Certificate2 Certificate);

public sealed record JarSignResult(string JarSha256, long JarSize);

public sealed record JarVerificationResult(bool IsValid, string? CertificateSha256, string? Error);

public interface IJarSigner
{
    Task<JarSignResult> CreateSignedJarAsync(
        Stream data,
        string entryName,
        SigningMaterial signingMaterial,
        Stream output,
        CancellationToken cancellationToken = default);

    Task<JarVerificationResult> VerifyAsync(
        Stream jar,
        string? expectedCertificateSha256,
        CancellationToken cancellationToken = default);
}

public sealed record RepoFilePlan(string Sha256, string RelativePath, string ContentType);

public sealed record IndexBuildResult(
    long Timestamp,
    string IndexPath,
    string IndexSha256,
    long IndexSize,
    int NumPackages,
    string EntryPath,
    string EntryJson,
    string EntrySha256,
    long EntrySize,
    IReadOnlyList<RepoFilePlan> Files);

public interface IIndexV2Builder
{
    Task<IndexBuildResult> BuildAsync(
        Guid repositoryId,
        string outputDirectory,
        long timestamp,
        CancellationToken cancellationToken = default);
}

public interface IRepositoryPublisher
{
    Task PublishAsync(Guid repositoryId, string trigger, CancellationToken cancellationToken = default);
    string GetRepositoryRoot(Guid repositoryId);
    string? GetCurrentVersionDirectory(Guid repositoryId);
}

public interface IJobQueue
{
    Task<Guid> EnqueueAsync(string type, object payload, string? coalescingKey = null, int priority = 0, TimeSpan? delay = null, CancellationToken cancellationToken = default);
    Task<BackgroundJob?> ClaimNextAsync(string workerId, TimeSpan lease, CancellationToken cancellationToken = default);
    Task CompleteAsync(Guid jobId, CancellationToken cancellationToken = default);
    Task CompleteWithWarningsAsync(Guid jobId, string summary, CancellationToken cancellationToken = default);
    Task FailAsync(Guid jobId, string error, TimeSpan? retryDelay = null, CancellationToken cancellationToken = default);
    Task UpdateProgressAsync(Guid jobId, string progress, CancellationToken cancellationToken = default);
}

public interface IAdminAudit
{
    Task RecordAsync(string action, string summary, string? entityType = null, string? entityId = null, object? data = null, CancellationToken cancellationToken = default);
}

using Microsoft.EntityFrameworkCore;
using Netfds.Core.Domain;

namespace Netfds.Infrastructure.Data;

public sealed class NetfdsDbContext(DbContextOptions<NetfdsDbContext> options) : DbContext(options)
{
    public DbSet<Repository> Repositories => Set<Repository>();
    public DbSet<RepositoryMirror> RepositoryMirrors => Set<RepositoryMirror>();
    public DbSet<RepositoryCategory> RepositoryCategories => Set<RepositoryCategory>();
    public DbSet<RepositoryAntiFeature> RepositoryAntiFeatures => Set<RepositoryAntiFeature>();
    public DbSet<RepositoryReleaseChannel> RepositoryReleaseChannels => Set<RepositoryReleaseChannel>();
    public DbSet<SigningKey> SigningKeys => Set<SigningKey>();
    public DbSet<Blob> Blobs => Set<Blob>();
    public DbSet<App> Apps => Set<App>();
    public DbSet<AppCategory> AppCategories => Set<AppCategory>();
    public DbSet<AppScreenshot> AppScreenshots => Set<AppScreenshot>();
    public DbSet<AppVersion> AppVersions => Set<AppVersion>();
    public DbSet<RepositorySnapshot> RepositorySnapshots => Set<RepositorySnapshot>();
    public DbSet<ImportSource> ImportSources => Set<ImportSource>();
    public DbSet<ImportSourceRun> ImportSourceRuns => Set<ImportSourceRun>();
    public DbSet<BackgroundJob> BackgroundJobs => Set<BackgroundJob>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<AdminUser> AdminUsers => Set<AdminUser>();
    public DbSet<Setting> Settings => Set<Setting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Repository>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.SlugNormalized).IsUnique();
            entity.Property(x => x.DefaultName).HasMaxLength(200);
            entity.Property(x => x.Slug).HasMaxLength(80);
            entity.Property(x => x.SlugNormalized).HasMaxLength(80);
            entity.Property(x => x.ConcurrencyStamp).IsConcurrencyToken();
            entity.HasOne(x => x.IconBlob).WithMany().HasForeignKey(x => x.IconBlobId).OnDelete(DeleteBehavior.SetNull);
            entity.HasMany(x => x.Mirrors).WithOne(x => x.Repository).HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(x => x.Categories).WithOne(x => x.Repository).HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(x => x.AntiFeatures).WithOne(x => x.Repository).HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(x => x.ReleaseChannels).WithOne(x => x.Repository).HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(x => x.Apps).WithOne(x => x.Repository).HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RepositoryMirror>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.RepositoryId, x.Url }).IsUnique();
            entity.Property(x => x.Url).HasMaxLength(1000);
        });

        modelBuilder.Entity<RepositoryCategory>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.RepositoryId, x.Key }).IsUnique();
            entity.Property(x => x.Key).HasMaxLength(80);
        });

        modelBuilder.Entity<RepositoryAntiFeature>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.RepositoryId, x.Key }).IsUnique();
            entity.Property(x => x.Key).HasMaxLength(80);
        });

        modelBuilder.Entity<RepositoryReleaseChannel>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.RepositoryId, x.Key }).IsUnique();
            entity.Property(x => x.Key).HasMaxLength(80);
        });

        modelBuilder.Entity<SigningKey>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.RepositoryId).IsUnique();
            entity.Property(x => x.Alias).HasMaxLength(80);
            entity.Property(x => x.CertificateSha256).HasMaxLength(64);
            entity.HasOne(x => x.Repository).WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Blob>(entity =>
        {
            entity.HasKey(x => x.Sha256);
            entity.Property(x => x.Sha256).HasMaxLength(64);
            entity.Property(x => x.RelativePath).HasMaxLength(500);
            entity.Property(x => x.ContentType).HasMaxLength(200);
            entity.Property(x => x.OriginalFileName).HasMaxLength(500);
        });

        modelBuilder.Entity<App>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.RepositoryId, x.PackageNameNormalized }).IsUnique();
            entity.HasIndex(x => new { x.RepositoryId, x.IsPublished, x.LastUpdated });
            entity.HasIndex(x => new { x.RepositoryId, x.DefaultName });
            entity.Property(x => x.PackageName).HasMaxLength(255);
            entity.Property(x => x.PackageNameNormalized).HasMaxLength(255);
            entity.Property(x => x.DefaultName).HasMaxLength(300);
            entity.Property(x => x.License).HasMaxLength(200);
            entity.HasOne<Blob>().WithMany().HasForeignKey(x => x.IconBlobId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Blob>().WithMany().HasForeignKey(x => x.FeatureGraphicBlobId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Blob>().WithMany().HasForeignKey(x => x.PromoGraphicBlobId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Blob>().WithMany().HasForeignKey(x => x.TvBannerBlobId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.ImportSource).WithMany().HasForeignKey(x => x.ImportSourceId).OnDelete(DeleteBehavior.SetNull);
            entity.HasMany(x => x.Versions).WithOne(x => x.App).HasForeignKey(x => x.AppId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(x => x.Screenshots).WithOne(x => x.App).HasForeignKey(x => x.AppId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(x => x.CategoryLinks).WithOne(x => x.App).HasForeignKey(x => x.AppId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AppCategory>(entity =>
        {
            entity.HasKey(x => new { x.AppId, x.CategoryKey });
            entity.Property(x => x.CategoryKey).HasMaxLength(80);
        });

        modelBuilder.Entity<AppScreenshot>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.AppId, x.FormFactor, x.Locale, x.SortOrder });
            entity.Property(x => x.FormFactor).HasMaxLength(20);
            entity.Property(x => x.Locale).HasMaxLength(20);
            entity.HasOne(x => x.Blob).WithMany().HasForeignKey(x => x.BlobId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AppVersion>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.AppId, x.VersionCode, x.Sha256 }).IsUnique();
            entity.HasIndex(x => new { x.AppId, x.VersionCode, x.IsPublished });
            entity.HasIndex(x => x.Sha256);
            entity.Property(x => x.VersionName).HasMaxLength(200);
            entity.Property(x => x.FileName).HasMaxLength(300);
            entity.Property(x => x.Sha256).HasMaxLength(64);
            entity.Property(x => x.VerificationStatus).HasMaxLength(40);
            entity.HasOne(x => x.ApkBlob).WithMany().HasForeignKey(x => x.ApkBlobId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RepositorySnapshot>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.RepositoryId, x.Timestamp }).IsUnique();
            entity.Property(x => x.OutputDirectory).HasMaxLength(500);
            entity.HasOne(x => x.Repository).WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ImportSource>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.IsEnabled, x.NextRunAtMs });
            entity.Property(x => x.Name).HasMaxLength(200);
            entity.Property(x => x.Type).HasConversion<string>().HasMaxLength(40);
            entity.HasOne(x => x.Repository).WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.App).WithMany().HasForeignKey(x => x.AppId).OnDelete(DeleteBehavior.SetNull);
            entity.HasMany(x => x.Runs).WithOne(x => x.ImportSource).HasForeignKey(x => x.ImportSourceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ImportSourceRun>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.ImportSourceId, x.StartedAt });
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<BackgroundJob>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.Status, x.RunAtMs, x.Priority });
            entity.HasIndex(x => x.CoalescingKey);
            entity.Property(x => x.Type).HasMaxLength(100);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<AuditEntry>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.CreatedAt);
            entity.Property(x => x.Action).HasMaxLength(100);
            entity.Property(x => x.Summary).HasMaxLength(1000);
        });

        modelBuilder.Entity<AdminUser>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Subject).IsUnique();
            entity.Property(x => x.Subject).HasMaxLength(300);
            entity.Property(x => x.Email).HasMaxLength(300);
        });

        modelBuilder.Entity<Setting>(entity =>
        {
            entity.HasKey(x => x.Key);
            entity.Property(x => x.Key).HasMaxLength(200);
        });
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace netfds.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261214180002_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AdminUsers",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Subject = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                Email = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                DisplayName = table.Column<string>(type: "TEXT", nullable: true),
                IsAdmin = table.Column<bool>(type: "INTEGER", nullable: false),
                LastLoginAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdminUsers", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "AuditEntries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                ActorSubject = table.Column<string>(type: "TEXT", nullable: true),
                ActorEmail = table.Column<string>(type: "TEXT", nullable: true),
                Action = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                EntityType = table.Column<string>(type: "TEXT", nullable: true),
                EntityId = table.Column<string>(type: "TEXT", nullable: true),
                Summary = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                DataJson = table.Column<string>(type: "TEXT", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditEntries", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "BackgroundJobs",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Type = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                PayloadJson = table.Column<string>(type: "TEXT", nullable: false),
                CoalescingKey = table.Column<string>(type: "TEXT", nullable: true),
                Priority = table.Column<int>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                MaxAttempts = table.Column<int>(type: "INTEGER", nullable: false),
                RunAtMs = table.Column<long>(type: "INTEGER", nullable: false),
                LeaseUntilMs = table.Column<long>(type: "INTEGER", nullable: true),
                LeaseOwner = table.Column<string>(type: "TEXT", nullable: true),
                LastError = table.Column<string>(type: "TEXT", nullable: true),
                Progress = table.Column<string>(type: "TEXT", nullable: true),
                CreatedAtMs = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAtMs = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BackgroundJobs", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Blobs",
            columns: table => new
            {
                Sha256 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Size = table.Column<long>(type: "INTEGER", nullable: false),
                RelativePath = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                ContentType = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                OriginalFileName = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Blobs", x => x.Sha256);
            });

        migrationBuilder.CreateTable(
            name: "Settings",
            columns: table => new
            {
                Key = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Value = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Settings", x => x.Key);
            });

        migrationBuilder.CreateTable(
            name: "Repositories",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Slug = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                SlugNormalized = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                DefaultName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                NameJson = table.Column<string>(type: "TEXT", nullable: false),
                DescriptionJson = table.Column<string>(type: "TEXT", nullable: false),
                Address = table.Column<string>(type: "TEXT", nullable: true),
                WebBaseUrl = table.Column<string>(type: "TEXT", nullable: true),
                IconBlobId = table.Column<string>(type: "TEXT", nullable: true),
                Timestamp = table.Column<long>(type: "INTEGER", nullable: false),
                IndexVersion = table.Column<int>(type: "INTEGER", nullable: false),
                MaxAge = table.Column<int>(type: "INTEGER", nullable: true),
                IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                KeepVersions = table.Column<int>(type: "INTEGER", nullable: false),
                PublishState = table.Column<int>(type: "INTEGER", nullable: false),
                LastPublishedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Repositories", x => x.Id);
                table.ForeignKey(
                    name: "FK_Repositories_Blobs_IconBlobId",
                    column: x => x.IconBlobId,
                    principalTable: "Blobs",
                    principalColumn: "Sha256",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "RepositoryAntiFeatures",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                RepositoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Key = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                NameJson = table.Column<string>(type: "TEXT", nullable: false),
                DescriptionJson = table.Column<string>(type: "TEXT", nullable: false),
                IconBlobId = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RepositoryAntiFeatures", x => x.Id);
                table.ForeignKey(
                    name: "FK_RepositoryAntiFeatures_Repositories_RepositoryId",
                    column: x => x.RepositoryId,
                    principalTable: "Repositories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RepositoryCategories",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                RepositoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Key = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                NameJson = table.Column<string>(type: "TEXT", nullable: false),
                DescriptionJson = table.Column<string>(type: "TEXT", nullable: false),
                IconBlobId = table.Column<string>(type: "TEXT", nullable: true),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RepositoryCategories", x => x.Id);
                table.ForeignKey(
                    name: "FK_RepositoryCategories_Repositories_RepositoryId",
                    column: x => x.RepositoryId,
                    principalTable: "Repositories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RepositoryMirrors",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                RepositoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Url = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                CountryCode = table.Column<string>(type: "TEXT", nullable: true),
                DnsAJson = table.Column<string>(type: "TEXT", nullable: true),
                DnsAaaaJson = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RepositoryMirrors", x => x.Id);
                table.ForeignKey(
                    name: "FK_RepositoryMirrors_Repositories_RepositoryId",
                    column: x => x.RepositoryId,
                    principalTable: "Repositories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RepositoryReleaseChannels",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                RepositoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Key = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                NameJson = table.Column<string>(type: "TEXT", nullable: false),
                DescriptionJson = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RepositoryReleaseChannels", x => x.Id);
                table.ForeignKey(
                    name: "FK_RepositoryReleaseChannels_Repositories_RepositoryId",
                    column: x => x.RepositoryId,
                    principalTable: "Repositories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RepositorySnapshots",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                RepositoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Timestamp = table.Column<long>(type: "INTEGER", nullable: false),
                IndexSha256 = table.Column<string>(type: "TEXT", nullable: false),
                IndexSize = table.Column<long>(type: "INTEGER", nullable: false),
                EntrySha256 = table.Column<string>(type: "TEXT", nullable: false),
                EntrySize = table.Column<long>(type: "INTEGER", nullable: false),
                NumPackages = table.Column<int>(type: "INTEGER", nullable: false),
                DiffFilesJson = table.Column<string>(type: "TEXT", nullable: true),
                OutputDirectory = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Status = table.Column<string>(type: "TEXT", nullable: false),
                Error = table.Column<string>(type: "TEXT", nullable: true),
                PublishedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RepositorySnapshots", x => x.Id);
                table.ForeignKey(
                    name: "FK_RepositorySnapshots_Repositories_RepositoryId",
                    column: x => x.RepositoryId,
                    principalTable: "Repositories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "SigningKeys",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                RepositoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Alias = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                Subject = table.Column<string>(type: "TEXT", nullable: false),
                CertificateSha256 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                EncryptedPfx = table.Column<byte[]>(type: "BLOB", nullable: false),
                ProtectedPfxPassword = table.Column<string>(type: "TEXT", nullable: false),
                Algorithm = table.Column<string>(type: "TEXT", nullable: false),
                KeySize = table.Column<int>(type: "INTEGER", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SigningKeys", x => x.Id);
                table.ForeignKey(
                    name: "FK_SigningKeys_Repositories_RepositoryId",
                    column: x => x.RepositoryId,
                    principalTable: "Repositories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AppCategories",
            columns: table => new
            {
                AppId = table.Column<Guid>(type: "TEXT", nullable: false),
                CategoryKey = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AppCategories", x => new { x.AppId, x.CategoryKey });
            });

        migrationBuilder.CreateTable(
            name: "Apps",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                RepositoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                PackageName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                PackageNameNormalized = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                DefaultName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                NameJson = table.Column<string>(type: "TEXT", nullable: false),
                SummaryJson = table.Column<string>(type: "TEXT", nullable: false),
                DescriptionJson = table.Column<string>(type: "TEXT", nullable: false),
                Added = table.Column<long>(type: "INTEGER", nullable: false),
                LastUpdated = table.Column<long>(type: "INTEGER", nullable: false),
                License = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                SourceCode = table.Column<string>(type: "TEXT", nullable: true),
                IssueTracker = table.Column<string>(type: "TEXT", nullable: true),
                Changelog = table.Column<string>(type: "TEXT", nullable: true),
                WebSite = table.Column<string>(type: "TEXT", nullable: true),
                Translation = table.Column<string>(type: "TEXT", nullable: true),
                VideoJson = table.Column<string>(type: "TEXT", nullable: true),
                AuthorName = table.Column<string>(type: "TEXT", nullable: true),
                AuthorEmail = table.Column<string>(type: "TEXT", nullable: true),
                AuthorWebSite = table.Column<string>(type: "TEXT", nullable: true),
                AuthorPhone = table.Column<string>(type: "TEXT", nullable: true),
                DonateJson = table.Column<string>(type: "TEXT", nullable: true),
                Bitcoin = table.Column<string>(type: "TEXT", nullable: true),
                Litecoin = table.Column<string>(type: "TEXT", nullable: true),
                Liberapay = table.Column<string>(type: "TEXT", nullable: true),
                OpenCollective = table.Column<string>(type: "TEXT", nullable: true),
                Flattr = table.Column<string>(type: "TEXT", nullable: true),
                PreferredSigner = table.Column<string>(type: "TEXT", nullable: true),
                CategoriesJson = table.Column<string>(type: "TEXT", nullable: false),
                AntiFeaturesJson = table.Column<string>(type: "TEXT", nullable: false),
                ReleaseChannelsJson = table.Column<string>(type: "TEXT", nullable: false),
                IconBlobId = table.Column<string>(type: "TEXT", nullable: true),
                FeatureGraphicBlobId = table.Column<string>(type: "TEXT", nullable: true),
                PromoGraphicBlobId = table.Column<string>(type: "TEXT", nullable: true),
                TvBannerBlobId = table.Column<string>(type: "TEXT", nullable: true),
                IsPublished = table.Column<bool>(type: "INTEGER", nullable: false),
                IsArchived = table.Column<bool>(type: "INTEGER", nullable: false),
                ImportSourceId = table.Column<Guid>(type: "TEXT", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Apps", x => x.Id);
                table.ForeignKey(
                    name: "FK_Apps_Blobs_FeatureGraphicBlobId",
                    column: x => x.FeatureGraphicBlobId,
                    principalTable: "Blobs",
                    principalColumn: "Sha256",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Apps_Blobs_IconBlobId",
                    column: x => x.IconBlobId,
                    principalTable: "Blobs",
                    principalColumn: "Sha256",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Apps_Blobs_PromoGraphicBlobId",
                    column: x => x.PromoGraphicBlobId,
                    principalTable: "Blobs",
                    principalColumn: "Sha256",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Apps_Blobs_TvBannerBlobId",
                    column: x => x.TvBannerBlobId,
                    principalTable: "Blobs",
                    principalColumn: "Sha256",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Apps_Repositories_RepositoryId",
                    column: x => x.RepositoryId,
                    principalTable: "Repositories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AppScreenshots",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                AppId = table.Column<Guid>(type: "TEXT", nullable: false),
                FormFactor = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                Locale = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                BlobId = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AppScreenshots", x => x.Id);
                table.ForeignKey(
                    name: "FK_AppScreenshots_Apps_AppId",
                    column: x => x.AppId,
                    principalTable: "Apps",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AppScreenshots_Blobs_BlobId",
                    column: x => x.BlobId,
                    principalTable: "Blobs",
                    principalColumn: "Sha256",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AppVersions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                AppId = table.Column<Guid>(type: "TEXT", nullable: false),
                VersionCode = table.Column<long>(type: "INTEGER", nullable: false),
                VersionName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                ApkBlobId = table.Column<string>(type: "TEXT", nullable: false),
                FileName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                Sha256 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Size = table.Column<long>(type: "INTEGER", nullable: false),
                Added = table.Column<long>(type: "INTEGER", nullable: false),
                MinSdk = table.Column<int>(type: "INTEGER", nullable: true),
                TargetSdk = table.Column<int>(type: "INTEGER", nullable: true),
                MaxSdk = table.Column<int>(type: "INTEGER", nullable: true),
                NativeCodesJson = table.Column<string>(type: "TEXT", nullable: false),
                SignerSha256Json = table.Column<string>(type: "TEXT", nullable: false),
                HasMultipleSigners = table.Column<bool>(type: "INTEGER", nullable: false),
                PermissionsJson = table.Column<string>(type: "TEXT", nullable: false),
                PermissionsSdk23Json = table.Column<string>(type: "TEXT", nullable: false),
                FeaturesJson = table.Column<string>(type: "TEXT", nullable: false),
                ReleaseChannelsJson = table.Column<string>(type: "TEXT", nullable: false),
                WhatsNewJson = table.Column<string>(type: "TEXT", nullable: false),
                AntiFeaturesJson = table.Column<string>(type: "TEXT", nullable: false),
                SourceUrl = table.Column<string>(type: "TEXT", nullable: true),
                IsPublished = table.Column<bool>(type: "INTEGER", nullable: false),
                IsDraft = table.Column<bool>(type: "INTEGER", nullable: false),
                VerificationStatus = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AppVersions", x => x.Id);
                table.ForeignKey(
                    name: "FK_AppVersions_Apps_AppId",
                    column: x => x.AppId,
                    principalTable: "Apps",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AppVersions_Blobs_ApkBlobId",
                    column: x => x.ApkBlobId,
                    principalTable: "Blobs",
                    principalColumn: "Sha256",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ImportSources",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                RepositoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Type = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                ConfigJson = table.Column<string>(type: "TEXT", nullable: false),
                AppId = table.Column<Guid>(type: "TEXT", nullable: true),
                IntervalMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                NextRunAtMs = table.Column<long>(type: "INTEGER", nullable: true),
                LastRunAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                LastETag = table.Column<string>(type: "TEXT", nullable: true),
                LastSeenReleaseId = table.Column<string>(type: "TEXT", nullable: true),
                AutoPublish = table.Column<bool>(type: "INTEGER", nullable: false),
                IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ImportSources", x => x.Id);
                table.ForeignKey(
                    name: "FK_ImportSources_Apps_AppId",
                    column: x => x.AppId,
                    principalTable: "Apps",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_ImportSources_Repositories_RepositoryId",
                    column: x => x.RepositoryId,
                    principalTable: "Repositories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ImportSourceRuns",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                ImportSourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                StartedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                FinishedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                Message = table.Column<string>(type: "TEXT", nullable: true),
                Error = table.Column<string>(type: "TEXT", nullable: true),
                Imported = table.Column<int>(type: "INTEGER", nullable: false),
                Skipped = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ImportSourceRuns", x => x.Id);
                table.ForeignKey(
                    name: "FK_ImportSourceRuns_ImportSources_ImportSourceId",
                    column: x => x.ImportSourceId,
                    principalTable: "ImportSources",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AdminUsers_Subject",
            table: "AdminUsers",
            column: "Subject",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Apps_FeatureGraphicBlobId",
            table: "Apps",
            column: "FeatureGraphicBlobId");

        migrationBuilder.CreateIndex(
            name: "IX_Apps_IconBlobId",
            table: "Apps",
            column: "IconBlobId");

        migrationBuilder.CreateIndex(
            name: "IX_Apps_ImportSourceId",
            table: "Apps",
            column: "ImportSourceId");

        migrationBuilder.CreateIndex(
            name: "IX_Apps_PromoGraphicBlobId",
            table: "Apps",
            column: "PromoGraphicBlobId");

        migrationBuilder.CreateIndex(
            name: "IX_Apps_RepositoryId_DefaultName",
            table: "Apps",
            columns: new[] { "RepositoryId", "DefaultName" });

        migrationBuilder.CreateIndex(
            name: "IX_Apps_RepositoryId_IsPublished_LastUpdated",
            table: "Apps",
            columns: new[] { "RepositoryId", "IsPublished", "LastUpdated" });

        migrationBuilder.CreateIndex(
            name: "IX_Apps_RepositoryId_PackageNameNormalized",
            table: "Apps",
            columns: new[] { "RepositoryId", "PackageNameNormalized" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Apps_TvBannerBlobId",
            table: "Apps",
            column: "TvBannerBlobId");

        migrationBuilder.CreateIndex(
            name: "IX_AppScreenshots_AppId_FormFactor_Locale_SortOrder",
            table: "AppScreenshots",
            columns: new[] { "AppId", "FormFactor", "Locale", "SortOrder" });

        migrationBuilder.CreateIndex(
            name: "IX_AppScreenshots_BlobId",
            table: "AppScreenshots",
            column: "BlobId");

        migrationBuilder.CreateIndex(
            name: "IX_AppVersions_ApkBlobId",
            table: "AppVersions",
            column: "ApkBlobId");

        migrationBuilder.CreateIndex(
            name: "IX_AppVersions_AppId_VersionCode_IsPublished",
            table: "AppVersions",
            columns: new[] { "AppId", "VersionCode", "IsPublished" });

        migrationBuilder.CreateIndex(
            name: "IX_AppVersions_AppId_VersionCode_Sha256",
            table: "AppVersions",
            columns: new[] { "AppId", "VersionCode", "Sha256" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AppVersions_Sha256",
            table: "AppVersions",
            column: "Sha256");

        migrationBuilder.CreateIndex(
            name: "IX_AuditEntries_CreatedAt",
            table: "AuditEntries",
            column: "CreatedAt");

        migrationBuilder.CreateIndex(
            name: "IX_BackgroundJobs_CoalescingKey",
            table: "BackgroundJobs",
            column: "CoalescingKey");

        migrationBuilder.CreateIndex(
            name: "IX_BackgroundJobs_Status_RunAtMs_Priority",
            table: "BackgroundJobs",
            columns: new[] { "Status", "RunAtMs", "Priority" });

        migrationBuilder.CreateIndex(
            name: "IX_ImportSourceRuns_ImportSourceId_StartedAt",
            table: "ImportSourceRuns",
            columns: new[] { "ImportSourceId", "StartedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ImportSources_AppId",
            table: "ImportSources",
            column: "AppId");

        migrationBuilder.CreateIndex(
            name: "IX_ImportSources_IsEnabled_NextRunAtMs",
            table: "ImportSources",
            columns: new[] { "IsEnabled", "NextRunAtMs" });

        migrationBuilder.CreateIndex(
            name: "IX_ImportSources_RepositoryId",
            table: "ImportSources",
            column: "RepositoryId");

        migrationBuilder.CreateIndex(
            name: "IX_Repositories_IconBlobId",
            table: "Repositories",
            column: "IconBlobId");

        migrationBuilder.CreateIndex(
            name: "IX_Repositories_SlugNormalized",
            table: "Repositories",
            column: "SlugNormalized",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RepositoryAntiFeatures_RepositoryId_Key",
            table: "RepositoryAntiFeatures",
            columns: new[] { "RepositoryId", "Key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RepositoryCategories_RepositoryId_Key",
            table: "RepositoryCategories",
            columns: new[] { "RepositoryId", "Key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RepositoryMirrors_RepositoryId_Url",
            table: "RepositoryMirrors",
            columns: new[] { "RepositoryId", "Url" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RepositoryReleaseChannels_RepositoryId_Key",
            table: "RepositoryReleaseChannels",
            columns: new[] { "RepositoryId", "Key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RepositorySnapshots_RepositoryId_Timestamp",
            table: "RepositorySnapshots",
            columns: new[] { "RepositoryId", "Timestamp" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SigningKeys_RepositoryId",
            table: "SigningKeys",
            column: "RepositoryId",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_AppCategories_Apps_AppId",
            table: "AppCategories",
            column: "AppId",
            principalTable: "Apps",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_Apps_ImportSources_ImportSourceId",
            table: "Apps",
            column: "ImportSourceId",
            principalTable: "ImportSources",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ImportSources_Apps_AppId",
            table: "ImportSources");

        migrationBuilder.DropTable(
            name: "AdminUsers");

        migrationBuilder.DropTable(
            name: "AppCategories");

        migrationBuilder.DropTable(
            name: "AppScreenshots");

        migrationBuilder.DropTable(
            name: "AppVersions");

        migrationBuilder.DropTable(
            name: "AuditEntries");

        migrationBuilder.DropTable(
            name: "BackgroundJobs");

        migrationBuilder.DropTable(
            name: "ImportSourceRuns");

        migrationBuilder.DropTable(
            name: "RepositoryAntiFeatures");

        migrationBuilder.DropTable(
            name: "RepositoryCategories");

        migrationBuilder.DropTable(
            name: "RepositoryMirrors");

        migrationBuilder.DropTable(
            name: "RepositoryReleaseChannels");

        migrationBuilder.DropTable(
            name: "RepositorySnapshots");

        migrationBuilder.DropTable(
            name: "Settings");

        migrationBuilder.DropTable(
            name: "SigningKeys");

        migrationBuilder.DropTable(
            name: "Apps");

        migrationBuilder.DropTable(
            name: "ImportSources");

        migrationBuilder.DropTable(
            name: "Repositories");

        migrationBuilder.DropTable(
            name: "Blobs");
    }
}

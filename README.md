> [!WARNING]
> This is not a stable/ usable project - this is just a fun experiment I've been playing with in my spare time.  Use at your own risk.

# netfds

[![CI](https://github.com/parkerreno/netfds/actions/workflows/ci.yml/badge.svg)](https://github.com/parkerreno/netfds/actions/workflows/ci.yml)

A self-hosted, F-Droid-compatible repository server.

netfds publishes the files the official F-Droid client expects (`entry.jar`, signed `index-v2.json`, APKs, icons and screenshots), provides a public app browser and an admin UI, and can import APKs manually or from GitHub releases and other F-Droid repositories.

## Features

- F-Droid-compatible signed repository (`entry.jar` + `index-v2.json`)
- Multi-repository support with a default repository at `/fdroid/repo`
- Public web UI: search, categories, app details, screenshots, versions, downloads, add-to-F-Droid QR/deep link
- Admin UI: dashboard, APK upload, app/version metadata, graphics, publishing, import sources, jobs, audit log and repository settings
- OIDC admin login, with an environment-configured admin username/password fallback
- GitHub release watcher with optional token, asset globs, prerelease handling and beta-channel tagging, ETag caching and draft/auto-publish modes
- Mirror import from other F-Droid repositories (signed index verification, selective packages, provenance)
- SQLite by default; PostgreSQL supported through the optional compose override
- Background job queue with retries, leases and coalescing
- Published multi-arch container image, Dockerfile and compose examples

## Quick start (development)

```powershell
dotnet run --project src/netfds
```

Open http://localhost:5240. The development configuration signs in with:

- username: `admin`
- password: `netfds-dev-password`

The repository is served at http://localhost:5240/fdroid/repo and the admin UI is at http://localhost:5240/admin.

The first start creates `src/netfds/data/` (SQLite database, blobs, generated repository output and signing key). Delete that directory to start over.

## Add the repository to F-Droid

1. Open the public site and choose **Add to F-Droid**.
2. Add the displayed repository URL in F-Droid (or scan the QR code / open the `fdroidrepos://` link).
3. Confirm the SHA-256 fingerprint shown by netfds.

The default repository address is `https://your-host/fdroid/repo`. If you enter only `https://your-host`, F-Droid automatically appends `/fdroid/repo`.

## Configuration

Configuration comes from `appsettings.json`, `appsettings.{Environment}.json`, environment variables and user secrets. Docker uses environment variables with double underscores for nesting.

Key settings:

| Setting | Description |
|---|---|
| `Netfds:PublicBaseUrl` | External base URL used for repository addresses and links |
| `Netfds:DataDirectory` | Data root (default `data`) |
| `Netfds:RepoPathPrefix` | URL path prefix (default `/fdroid`) |
| `Netfds:DefaultRepoSlug` | Slug of the default repository |
| `Netfds:MaxUploadBytes` | APK upload limit |
| `Database:Provider` | `Sqlite` (default) or `Postgres` |
| `ConnectionStrings:netfds` | SQLite path or PostgreSQL connection string |

### Authentication

`Auth:Mode` is `Auto` by default:

- **Auto** uses OIDC when `Auth:Oidc:Authority` and `Auth:Oidc:ClientId` are set; otherwise it uses the configured admin account.
- **Oidc** requires OIDC.
- **Password** forces the env-configured admin account (useful as an emergency fallback).

OIDC settings: `AUTH__OIDC__AUTHORITY`, `AUTH__OIDC__CLIENT_ID`, `AUTH__OIDC__CLIENT_SECRET`, `AUTH__OIDC__ADMIN_EMAILS__0`. Register `<public base URL>/signin-oidc` as the redirect URI with your provider, for example `https://fdroid.example.org/signin-oidc`. Set `AUTH__OIDC__LOGOUT_URL` to the provider's RP-initiated logout endpoint so the admin **Sign out** button also ends the identity-provider session. Behind a reverse proxy, forward `X-Forwarded-Proto` and `X-Forwarded-Host` so the generated callback URL uses the public scheme and host.

Password fallback: `AUTH__ADMIN__USERNAME`, `AUTH__ADMIN__PASSWORD` (or `AUTH__ADMIN__PASSWORD_HASH`). Passwords are compared in constant time and login is rate-limited.

## Docker

The default compose file pulls the published image:

```powershell
Copy-Item .env.example .env
# edit .env with your public URL, admin password or OIDC settings
docker compose up -d
```

If the GHCR package is private, run `docker login ghcr.io` first or make the package public. To update an existing deployment, run `docker compose pull` before `docker compose up -d`.

To build the image locally from this checkout instead, use the development compose file:

```powershell
docker compose -f docker-compose.dev.yml up -d --build
```

The app is available on port 8080. Data is stored in the `netfds-data` volume. Compose service keys use uppercase ASP.NET Core configuration names with `__` nesting, such as `NETFDS__PUBLIC_BASE_URL`; the `NETFDS_*` values in `.env` are Compose-only inputs. Put a TLS-terminating reverse proxy (Caddy, Traefik, nginx) in front and set `NETFDS_PUBLIC_BASE_URL` to the external HTTPS URL.

For PostgreSQL, add the override to either file:

```powershell
docker compose -f docker-compose.yml -f docker-compose.postgres.yml up -d

# or, building locally:
docker compose -f docker-compose.dev.yml -f docker-compose.postgres.yml up -d --build
```

Set `NETFDS_DB_PASSWORD` in `.env` first.

### Container images

CI publishes multi-arch images (`linux/amd64`, `linux/arm64`) to GitHub Container Registry after every successful build on `main` and for `v*` tags:

```powershell
docker pull ghcr.io/parkerreno/netfds:latest
```

`latest` tracks the default branch and the newest stable `v*` release (prereleases do not move it). Other image tags are the branch name, `sha-<short>`, and `X.Y.Z` / `X.Y` for `vX.Y.Z` releases.

## Imports

### GitHub releases

Admin → **Import sources** → **Add source**. Choose **GitHub releases**, enter `owner/repository`, an asset glob such as `*.apk`, and whether imports should auto-publish. A token is optional but recommended and can be supplied through `GITHUB__TOKEN`.

Set **Max APK size (MB)** to the largest asset the source may download (200 MB by default). Larger assets are skipped, the reason is recorded on the job, and the run is marked **Succeeded with warnings** in Admin → **Background jobs** instead of **Succeeded**. Source rows and the source edit page link directly to that source's job history.

Enable **Include prereleases** to import GitHub releases marked as prereleases. Enable **Treat prereleases as beta** as well to tag those imports with the F-Droid `Beta` release channel; clients then hide them unless the user allows beta updates. Prereleases imported before this option is enabled are retagged on the next run. Channel keys are matched case-insensitively and normalized to `Beta`, which is the key the official client compares against.

### Mirror another F-Droid repository

Admin → **Import sources** → **Add source**. Choose **F-Droid mirror**, enter the remote repository URL (for example `https://microg.org/fdroid/repo`), optionally the expected fingerprint, and package names. netfds verifies the remote `entry.jar`, downloads and checks the index/APKs, imports selected metadata and graphics, and re-signs its own index.

## Development notes

```powershell
dotnet build netfds.slnx
dotnet test netfds.slnx
```

CI runs in `.github/workflows/ci.yml`. Pull requests build, test and package the app; pushes to `main` and `v*` tags additionally publish the container image. Test results appear as a check run on the workflow, with TRX and coverage files available as artifacts.

EF Core migrations live in `src/netfds.Infrastructure/Data/Migrations` and are applied on startup.

The F-Droid integration tests verify that generated `entry.jar` files are signed, that `entry.json` references the correct index hash, and that the repository serves the expected content types.

## Architecture

- `src/netfds` — ASP.NET Core MVC host, public/admin UI, API, repository file endpoints
- `src/netfds.Core` — domain entities, F-Droid index models, options and abstractions
- `src/netfds.Infrastructure` — EF Core, blob storage, APK inspection, index writer, JAR signing, publishing, importers and jobs
- `tests/netfds.Core.Tests` — index, signing and domain tests
- `tests/netfds.IntegrationTests` — end-to-end repository compatibility tests

## License

AGPL-3.0. Third-party packages and their license terms are listed in [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) and on the site’s `/about` page.


using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Netfds.Core.Configuration;

namespace Netfds.Infrastructure.Import;

public sealed class GitHubReleaseClient(HttpClient httpClient, IOptions<GitHubOptions> options, ILogger<GitHubReleaseClient> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<GitHubReleasesResult> GetReleasesAsync(
        string owner,
        string repository,
        string? etag,
        CancellationToken cancellationToken = default)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://api.github.com/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repository)}/releases?per_page=30");
        AddHeaders(request);
        if (!string.IsNullOrWhiteSpace(etag))
        {
            request.Headers.IfNoneMatch.Add(ParseEntityTag(etag));
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotModified)
        {
            return new GitHubReleasesResult(true, etag, []);
        }

        await EnsureSuccessAsync(response, cancellationToken);
        var releases = await response.Content.ReadFromJsonAsync<List<GitHubRelease>>(JsonOptions, cancellationToken) ?? [];
        return new GitHubReleasesResult(false, response.Headers.ETag?.ToString(), releases);
    }

    public async Task<GitHubRepositoryInfo?> GetRepositoryAsync(
        string owner,
        string repository,
        CancellationToken cancellationToken = default)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://api.github.com/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repository)}");
        AddHeaders(request);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("GitHub repository lookup for {Owner}/{Repository} failed with {Status}", owner, repository, response.StatusCode);
            return null;
        }

        return await response.Content.ReadFromJsonAsync<GitHubRepositoryInfo>(JsonOptions, cancellationToken);
    }

    public async Task<byte[]> DownloadAssetAsync(string url, long maxBytes, CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var contentLength = response.Content.Headers.ContentLength;
        if (contentLength is > 0 && contentLength > maxBytes)
        {
            throw new InvalidOperationException($"Asset is larger than the configured limit ({contentLength} > {maxBytes}).");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var memory = new MemoryStream();
        var buffer = new byte[128 * 1024];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                throw new InvalidOperationException($"Asset is larger than the configured limit ({total} > {maxBytes}).");
            }

            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }

    private static EntityTagHeaderValue ParseEntityTag(string value)
    {
        var text = value.Trim();
        var isWeak = text.StartsWith("W/", StringComparison.OrdinalIgnoreCase);
        if (isWeak)
        {
            text = text[2..].Trim();
        }

        if (!text.StartsWith('"'))
        {
            text = $"\"{text}\"";
        }

        return new EntityTagHeaderValue(text, isWeak);
    }

    private void AddHeaders(HttpRequestMessage request)
    {
        request.Headers.UserAgent.ParseAdd(options.Value.UserAgent);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (!string.IsNullOrWhiteSpace(options.Value.Token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.Token);
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (body.Length > 1000)
        {
            body = body[..1000];
        }

        throw new HttpRequestException($"GitHub request failed with {(int)response.StatusCode}: {body}");
    }
}

public sealed record GitHubReleasesResult(bool NotModified, string? ETag, IReadOnlyList<GitHubRelease> Releases);

public sealed class GitHubRelease
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("tag_name")]
    public string TagName { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("draft")]
    public bool Draft { get; set; }

    [JsonPropertyName("prerelease")]
    public bool Prerelease { get; set; }

    [JsonPropertyName("published_at")]
    public DateTimeOffset? PublishedAt { get; set; }

    [JsonPropertyName("assets")]
    public List<GitHubAsset> Assets { get; set; } = [];
}

public sealed class GitHubAsset
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("browser_download_url")]
    public string BrowserDownloadUrl { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("content_type")]
    public string? ContentType { get; set; }
}

public sealed class GitHubRepositoryInfo
{
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("homepage")]
    public string? Homepage { get; set; }

    [JsonPropertyName("html_url")]
    public string? HtmlUrl { get; set; }

    [JsonPropertyName("license")]
    public GitHubLicense? License { get; set; }

    [JsonPropertyName("owner")]
    public GitHubOwner? Owner { get; set; }
}

public sealed class GitHubLicense
{
    [JsonPropertyName("spdx_id")]
    public string? SpdxId { get; set; }
}

public sealed class GitHubOwner
{
    [JsonPropertyName("login")]
    public string? Login { get; set; }

    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }
}

using System.Net.Http;
using System.Text.Json;
using CAP_Core.Update;

namespace CAP_DataAccess.Updates;

/// <summary>
/// Checks GitHub Releases API for newer application versions.
/// Compares versions and returns structured release metadata.
/// </summary>
public class UpdateChecker : IReleaseCatalog
{
    private readonly HttpClient _httpClient;
    private readonly string _owner;
    private readonly string _repo;

    /// <summary>How many recent releases are scanned for the newest preview build.</summary>
    private const int RecentReleasePageSize = 30;

    /// <summary>
    /// Initializes a new instance of <see cref="UpdateChecker"/>.
    /// </summary>
    /// <param name="httpClient">Configured HTTP client with User-Agent header set.</param>
    /// <param name="owner">GitHub repository owner (e.g. "aignermax").</param>
    /// <param name="repo">GitHub repository name (e.g. "Connect-A-PIC-Pro").</param>
    public UpdateChecker(HttpClient httpClient, string owner, string repo)
    {
        _httpClient = httpClient;
        _owner = owner;
        _repo = repo;
    }

    /// <summary>
    /// Fetches the latest non-prerelease release from GitHub Releases API.
    /// Returns null if the request fails or no release exists.
    /// </summary>
    public async Task<GitHubReleaseInfo?> GetLatestReleaseAsync(CancellationToken cancellationToken = default)
    {
        var url = $"https://api.github.com/repos/{_owner}/{_repo}/releases/latest";

        try
        {
            using var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            return ParseReleaseJson(json);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>
    /// Fetches the newest preview build (a prerelease tagged <c>vX.Y.Z-dev.N</c>) among the most
    /// recent releases. Returns null if the request fails or no preview build exists.
    /// </summary>
    public async Task<GitHubReleaseInfo?> GetLatestPreviewReleaseAsync(CancellationToken cancellationToken = default)
    {
        var url = $"https://api.github.com/repos/{_owner}/{_repo}/releases?per_page={RecentReleasePageSize}";

        try
        {
            using var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            return ReleaseChannelPolicy.NewestPreview(ParseReleaseListJson(json));
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>
    /// Parses a GitHub Releases API JSON response into a <see cref="GitHubReleaseInfo"/>.
    /// Returns null if parsing fails.
    /// </summary>
    public static GitHubReleaseInfo? ParseReleaseJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return ParseRelease(doc.RootElement);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Parses a GitHub "list releases" JSON array. Entries that cannot be parsed are skipped;
    /// an unparseable document yields an empty list.
    /// </summary>
    public static IReadOnlyList<GitHubReleaseInfo> ParseReleaseListJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return Array.Empty<GitHubReleaseInfo>();
            var releases = new List<GitHubReleaseInfo>();
            foreach (var element in doc.RootElement.EnumerateArray())
            {
                try { releases.Add(ParseRelease(element)); }
                catch (Exception error) when (error is KeyNotFoundException or InvalidOperationException
                    or FormatException) { }
            }
            return releases;
        }
        catch (JsonException)
        {
            return Array.Empty<GitHubReleaseInfo>();
        }
    }

    private static GitHubReleaseInfo ParseRelease(JsonElement root)
    {
        var tagName = root.GetProperty("tag_name").GetString() ?? "";
        var name = root.GetProperty("name").GetString() ?? "";
        var body = root.GetProperty("body").GetString() ?? "";
        var isPrerelease = root.GetProperty("prerelease").GetBoolean();
        var publishedAt = root.GetProperty("published_at").GetDateTimeOffset();

        var assets = new List<GitHubReleaseAsset>();
        if (root.TryGetProperty("assets", out var assetsElement))
        {
            foreach (var asset in assetsElement.EnumerateArray())
            {
                assets.Add(new GitHubReleaseAsset
                {
                    Name = asset.GetProperty("name").GetString() ?? "",
                    BrowserDownloadUrl = asset.GetProperty("browser_download_url").GetString() ?? "",
                    Size = asset.GetProperty("size").GetInt64(),
                    ContentType = asset.GetProperty("content_type").GetString() ?? "",
                });
            }
        }

        return new GitHubReleaseInfo
        {
            TagName = tagName,
            Name = name,
            Body = body,
            IsPrerelease = isPrerelease,
            PublishedAt = publishedAt,
            Assets = assets,
        };
    }
}

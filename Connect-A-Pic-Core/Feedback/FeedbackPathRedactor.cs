using System.Text.RegularExpressions;

namespace CAP_Core.Feedback;

/// <summary>
/// Removes folders and the user's name from log lines before they go into a public report.
/// An absolute path (Windows drive, UNC, file:// URI, Unix or macOS home and system roots, ~) becomes
/// <c>&lt;path&gt;/file.ext</c>, keeping only the file name, or <c>&lt;path&gt;</c> for a folder.
/// The user's home folders are replaced first, so a user name with spaces cannot survive a split.
/// </summary>
public sealed class FeedbackPathRedactor
{
    /// <summary>Stands for a removed folder.</summary>
    public const string PathPlaceholder = "<path>";

    /// <summary>Stands for the removed user name.</summary>
    public const string UserPlaceholder = "<user>";

    private const string HomeMarker = "\u0001HOME\u0001";
    private const int MinimumUserNameLength = 3;
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(200);
    private const string Stop = "\\s\"'<>|*?";

    private static readonly Regex AbsolutePath = new(
        "(?:file:/{1,3}[^" + Stop + "]+)" +
        "|(?:\\\\\\\\[^" + Stop + "\\\\/]+[\\\\/][^" + Stop + "]*)" +
        "|(?:(?<![A-Za-z0-9])[A-Za-z]:[\\\\/][^" + Stop + "]*)" +
        "|(?:" + HomeMarker + "(?:[\\\\/][^" + Stop + "]*)?)" +
        "|(?:(?<![\\w.:/~-])~[\\\\/][^" + Stop + "]*)" +
        "|(?:(?<![\\w.:/-])/(?:Users|home|root|tmp|var|private|opt|mnt|media|Volumes|Library|Applications|etc|usr|srv|run|data)(?:/[^" + Stop + "]*)?)",
        RegexOptions.CultureInvariant, MatchTimeout);

    private readonly IReadOnlyList<string> _homeFolders;
    private readonly Regex? _userName;

    /// <summary>Creates a redactor for the given home folders and user name.</summary>
    /// <param name="homeFolders">Folders that identify the user (profile, home); longest first is not required.</param>
    /// <param name="userName">The account name, removed wherever it still appears; null to skip.</param>
    public FeedbackPathRedactor(IEnumerable<string?> homeFolders, string? userName)
    {
        _homeFolders = homeFolders
            .Where(folder => !string.IsNullOrWhiteSpace(folder) && folder!.Trim().Length > 1)
            .Select(folder => folder!.Trim().TrimEnd('\\', '/'))
            .SelectMany(folder => new[] { folder, folder.Replace('\\', '/'), folder.Replace('/', '\\') })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(folder => folder.Length)
            .ToArray();
        _userName = userName is { Length: >= MinimumUserNameLength }
            ? new Regex($"(?<![A-Za-z0-9]){Regex.Escape(userName)}(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout)
            : null;
    }

    /// <summary>A redactor for the account running Lunima.</summary>
    public static FeedbackPathRedactor ForCurrentUser() => new(
        new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetEnvironmentVariable("HOME"),
            Environment.GetEnvironmentVariable("USERPROFILE"),
        },
        Environment.UserName);

    /// <summary>Returns <paramref name="text"/> without folders or the user's name.</summary>
    public string Redact(string text)
    {
        var marked = text;
        foreach (var home in _homeFolders)
            marked = marked.Replace(home, HomeMarker, StringComparison.OrdinalIgnoreCase);
        string redacted;
        try { redacted = AbsolutePath.Replace(marked, match => Replace(match.Value)); }
        catch (RegexMatchTimeoutException) { return PathPlaceholder; }
        redacted = redacted.Replace(HomeMarker, PathPlaceholder, StringComparison.Ordinal);
        return _userName?.Replace(redacted, UserPlaceholder) ?? redacted;
    }

    private static string Replace(string path)
    {
        var trimmed = path.TrimEnd('.', ',', ';', ':', ')', ']', '}');
        var trailing = path[trimmed.Length..];
        var name = trimmed.Replace('\\', '/').TrimEnd('/').Split('/').LastOrDefault() ?? "";
        var isFile = name != trimmed && name.Contains('.') && !name.Contains(HomeMarker, StringComparison.Ordinal);
        return (isFile ? $"{PathPlaceholder}/{name}" : PathPlaceholder) + trailing;
    }
}

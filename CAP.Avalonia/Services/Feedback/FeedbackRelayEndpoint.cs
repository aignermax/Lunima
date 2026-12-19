using System.Reflection;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>
/// Where the feedback relay lives. Empty by default, so a build without a relay falls back to the
/// GitHub draft link. Set it at build time (<c>dotnet build -p:FeedbackRelayUrl=https://…</c>, stored
/// as assembly metadata) or per machine with the <see cref="EnvironmentVariable"/> (for staging tests).
/// </summary>
public static class FeedbackRelayEndpoint
{
    /// <summary>Environment variable that overrides the build-time relay URL.</summary>
    public const string EnvironmentVariable = "LUNIMA_FEEDBACK_RELAY_URL";

    /// <summary>Assembly-metadata key written by the <c>FeedbackRelayUrl</c> build property.</summary>
    public const string MetadataKey = "FeedbackRelayUrl";

    /// <summary>The configured relay, or null when none (or an invalid one) is configured.</summary>
    public static Uri? Resolve(Func<string, string?>? environment = null, Assembly? assembly = null)
    {
        var fromEnvironment = (environment ?? Environment.GetEnvironmentVariable)(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
            return Parse(fromEnvironment);
        var fromBuild = (assembly ?? typeof(FeedbackRelayEndpoint).Assembly)
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == MetadataKey)?.Value;
        return Parse(fromBuild);
    }

    /// <summary>An absolute https URL, or null for anything else (never plain http).</summary>
    public static Uri? Parse(string? value) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
}

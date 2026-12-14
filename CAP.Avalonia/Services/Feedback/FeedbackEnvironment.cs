using System.Reflection;
using System.Runtime.InteropServices;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>Allow-listed environment fields; never reads document or user data.</summary>
public sealed record FeedbackEnvironment(string Version, string OperatingSystem)
{
    /// <summary>Uses the host application version, rather than the UI library version.</summary>
    public static FeedbackEnvironment Capture()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(FeedbackEnvironment).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString() ?? "unknown";
        return new(version, RuntimeInformation.OSDescription);
    }
}

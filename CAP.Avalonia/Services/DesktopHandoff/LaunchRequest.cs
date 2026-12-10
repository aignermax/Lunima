namespace CAP.Avalonia.Services.DesktopHandoff;

/// <summary>
/// What a start or activation of the app asks for: a design file, a design carried by a link,
/// a design handed over on the clipboard, or a link too damaged to open.
/// </summary>
public abstract record LaunchRequest
{
    private LaunchRequest()
    {
    }

    /// <summary>A <c>.lun</c> file to open as the current file (command line, file association).</summary>
    public sealed record DesignFile(string Path) : LaunchRequest;

    /// <summary>A design decoded from a link, opened as an unsaved copy.</summary>
    public sealed record SharedDesign(string DesignJson) : LaunchRequest;

    /// <summary>A share link waiting on the clipboard; its SHA-256 must start with <paramref name="Hash"/>.</summary>
    public sealed record ClipboardHandoff(string Hash) : LaunchRequest;

    /// <summary>A link that should carry a design but does not decode.</summary>
    public sealed record DamagedLink : LaunchRequest;
}

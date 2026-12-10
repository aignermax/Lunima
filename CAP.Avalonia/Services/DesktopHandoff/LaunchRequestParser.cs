namespace CAP.Avalonia.Services.DesktopHandoff;

/// <summary>
/// Reads what the app was started or activated with: a <c>lunima://</c> link, a share link
/// (<c>https://…#design=…</c>) or a <c>.lun</c> file. The first argument that is one of these wins.
/// </summary>
public static class LaunchRequestParser
{
    private const string DesignFileExtension = ".lun";
    private const string FileUriPrefix = "file:";
    private const string DesignFragment = "#design=";
    private static readonly string[] DesignMarkerVariants = ["%23design=", "?design=", "&design="];

    /// <summary>The request in <paramref name="args"/>, or <c>null</c> for a plain start.</summary>
    /// <param name="args">Command-line arguments or activation URIs/paths.</param>
    /// <param name="workingDirectory">Resolves relative file paths.</param>
    public static LaunchRequest? Parse(IEnumerable<string> args, string workingDirectory)
    {
        foreach (var arg in args)
        {
            if (string.IsNullOrEmpty(arg))
                continue;
            if (DesktopLaunchLink.IsLaunchLink(arg) && ParseLaunchLink(arg) is { } launch)
                return launch;
            if (IsWebShareLink(arg))
                return ReadDesign(arg);
            if (FindDesignFile(arg, workingDirectory) is { } path)
                return new LaunchRequest.DesignFile(path);
        }
        return null;
    }

    /// <summary>Whether <paramref name="args"/> ask for anything beyond a plain start.</summary>
    public static bool HasRequest(IEnumerable<string> args, string workingDirectory) => Parse(args, workingDirectory) != null;

    private static LaunchRequest? ParseLaunchLink(string link)
    {
        if (DesktopLaunchLink.ReadHandoffHash(link) is { } hash)
            return new LaunchRequest.ClipboardHandoff(hash);
        return CarriesDesign(link) ? ReadDesign(link) : null;
    }

    private static bool IsWebShareLink(string arg) =>
        (arg.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || arg.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        && CarriesDesign(arg);

    private static bool CarriesDesign(string link) =>
        DesignShareLink.CarriesDesign(link) || DesignMarkerVariants.Any(marker => link.Contains(marker, StringComparison.Ordinal));

    /// <summary>Accepts the fragment escaped or turned into a query, as some launchers pass it.</summary>
    private static LaunchRequest ReadDesign(string link)
    {
        var normalized = link;
        if (!DesignShareLink.CarriesDesign(normalized))
        {
            var marker = DesignMarkerVariants.First(variant => link.Contains(variant, StringComparison.Ordinal));
            normalized = link.Replace(marker, DesignFragment, StringComparison.Ordinal);
        }
        return DesignShareLink.ReadDesign(normalized) is { } json
            ? new LaunchRequest.SharedDesign(json)
            : new LaunchRequest.DamagedLink();
    }

    /// <summary>A path, or a <c>file://</c> URI as Linux desktops pass files to a <c>%u</c> handler.</summary>
    private static string? FindDesignFile(string arg, string workingDirectory)
    {
        if (arg.StartsWith(FileUriPrefix, StringComparison.OrdinalIgnoreCase)
            && Uri.TryCreate(arg, UriKind.Absolute, out var uri) && uri.IsFile)
            arg = uri.LocalPath;
        if (!arg.EndsWith(DesignFileExtension, StringComparison.OrdinalIgnoreCase))
            return null;
        try
        {
            var fullPath = Path.GetFullPath(arg, workingDirectory);
            return File.Exists(fullPath) ? fullPath : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}

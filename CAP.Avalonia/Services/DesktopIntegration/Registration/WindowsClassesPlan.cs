namespace CAP.Avalonia.Services.DesktopIntegration.Registration;

/// <summary>
/// The registry values under <c>Software\Classes</c> that make an executable the handler for
/// <c>lunima://</c> links and <c>.lun</c> files on Windows: the same keys the MSI writes machine-wide,
/// written per user by a portable copy.
/// </summary>
public static class WindowsClassesPlan
{
    /// <summary>Key of the URL scheme; its <c>shell\open\command</c> names the handler.</summary>
    public const string SchemeKey = "lunima";

    /// <summary>Key holding the command that opens links.</summary>
    public const string SchemeCommandKey = SchemeKey + @"\shell\open\command";

    /// <summary>The file type <c>.lun</c> points at.</summary>
    public const string DesignProgId = "Lunima.Design";

    /// <summary>Key holding the command that opens <c>.lun</c> files.</summary>
    public const string DesignCommandKey = DesignProgId + @"\shell\open\command";

    /// <summary>One value to write: <paramref name="Key"/> below <c>Software\Classes</c>, <c>null</c> name for the default.</summary>
    public sealed record Value(string Key, string? Name, string Data);

    /// <summary>Everything to write for <paramref name="executable"/>.</summary>
    public static IReadOnlyList<Value> For(string executable)
    {
        var command = HandlerCommand.ForWindows(executable);
        var icon = $"\"{executable}\",0";
        return
        [
            new(SchemeKey, null, "URL:Lunima link"),
            new(SchemeKey, "URL Protocol", ""),
            new(SchemeKey + @"\DefaultIcon", null, icon),
            new(SchemeCommandKey, null, command),
            new(".lun", null, DesignProgId),
            new(".lun", "Content Type", LinuxDesktopEntry.DesignMimeType),
            new(@".lun\OpenWithProgids", DesignProgId, ""),
            new(DesignProgId, null, "Lunima design"),
            new(DesignProgId + @"\DefaultIcon", null, icon),
            new(DesignCommandKey, null, command),
        ];
    }
}

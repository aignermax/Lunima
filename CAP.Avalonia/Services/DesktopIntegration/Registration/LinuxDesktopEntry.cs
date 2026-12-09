namespace CAP.Avalonia.Services.DesktopIntegration.Registration;

/// <summary>
/// The freedesktop files that make Lunima the handler for <c>lunima://</c> links and <c>.lun</c>
/// designs on Linux desktops: an application entry and a MIME type for the file extension.
/// </summary>
public static class LinuxDesktopEntry
{
    /// <summary>File name of the application entry (also its id for <c>xdg-mime</c>).</summary>
    public const string FileName = "lunima.desktop";

    /// <summary>File name of the MIME package declaring <c>.lun</c>.</summary>
    public const string MimePackageFileName = "lunima.xml";

    /// <summary>MIME type browsers and <c>xdg-open</c> use for <c>lunima://</c> links.</summary>
    public const string SchemeMimeType = "x-scheme-handler/lunima";

    /// <summary>MIME type of <c>.lun</c> design files.</summary>
    public const string DesignMimeType = "application/x-lunima-design";

    /// <summary>The application entry starting <paramref name="executable"/>, with <paramref name="icon"/> when there is one.</summary>
    public static string Create(string executable, string? icon)
    {
        var lines = new List<string>
        {
            "[Desktop Entry]",
            "Type=Application",
            "Name=Lunima",
            "GenericName=Photonic circuit design",
            "Comment=Design and simulate photonic integrated circuits",
            "Exec=" + HandlerCommand.ForDesktopEntry(executable),
            "Terminal=false",
            "Categories=Science;Engineering;Education;",
            $"MimeType={SchemeMimeType};{DesignMimeType};",
            "StartupWMClass=Lunima",
        };
        if (icon != null)
            lines.Insert(lines.Count - 1, "Icon=" + icon);
        return string.Join('\n', lines) + "\n";
    }

    /// <summary>The MIME package that maps <c>*.lun</c> to <see cref="DesignMimeType"/>.</summary>
    public static string MimePackage() =>
        $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <mime-info xmlns="http://www.freedesktop.org/standards/shared-mime-info">
          <mime-type type="{DesignMimeType}">
            <comment>Lunima design</comment>
            <sub-class-of type="application/json"/>
            <glob pattern="*.lun"/>
          </mime-type>
        </mime-info>

        """;
}

namespace CAP.Avalonia.Services.DesktopHandoff;

/// <summary>The operating system the browser runs on, as far as the page can tell.</summary>
public enum ClientPlatform
{
    /// <summary>Windows.</summary>
    Windows,

    /// <summary>macOS.</summary>
    MacOS,

    /// <summary>Linux (not Android).</summary>
    Linux,

    /// <summary>A phone, tablet or anything else Lunima Desktop does not run on.</summary>
    Other,
}

/// <summary>What the page saw after asking the system to open a <c>lunima://</c> link.</summary>
public enum DesktopLaunchOutcome
{
    /// <summary>The page lost focus: the browser's "open with" prompt or the app took over.</summary>
    Opened,

    /// <summary>Nothing took the focus in time: most likely the app is not installed.</summary>
    NotDetected,

    /// <summary>The browser refused the clipboard write a long design needs; nothing was launched.</summary>
    ClipboardFailed,
}

/// <summary>
/// Hands a <c>lunima://</c> link to the system from the web app. Browsers report neither success
/// nor failure for an external link, so the outcome is inferred from the page losing focus.
/// </summary>
public interface IDesktopLauncher
{
    /// <summary>The visitor's operating system, to offer the matching download.</summary>
    ClientPlatform Platform { get; }

    /// <summary>
    /// Writes <see cref="DesktopLaunch.ClipboardText"/> (when set) and then opens
    /// <see cref="DesktopLaunch.Url"/>. Must be called while a click is handled: browsers allow
    /// clipboard writes and external links only then. <paramref name="onOutcome"/> runs once with
    /// the first outcome and may run once more with <see cref="DesktopLaunchOutcome.Opened"/>
    /// when the app takes the focus late.
    /// </summary>
    void Launch(DesktopLaunch launch, Action<DesktopLaunchOutcome> onOutcome);
}

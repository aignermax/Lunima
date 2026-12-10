namespace CAP.Avalonia.ViewModels.Sharing;

/// <summary>Where the "Open in Lunima Desktop" handoff stands.</summary>
public enum OpenInDesktopState
{
    /// <summary>Nothing asked yet.</summary>
    Idle,

    /// <summary>The link went out; waiting to see whether the page loses focus.</summary>
    Opening,

    /// <summary>The browser's prompt or the app took the focus: the design is on its way.</summary>
    Opened,

    /// <summary>Nothing answered: offer the installer.</summary>
    NotDetected,

    /// <summary>The design could not be handed over; offer it as a file instead.</summary>
    Failed,
}

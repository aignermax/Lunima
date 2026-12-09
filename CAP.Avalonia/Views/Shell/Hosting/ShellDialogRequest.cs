using Avalonia.Controls;

namespace CAP.Avalonia.Views.Shell.Hosting;

/// <summary>What a dialog shows and how its frame is sized; the same for windows and in-page frames.</summary>
/// <param name="Title">Title bar text.</param>
/// <param name="Content">The dialog's content; it closes the dialog through <see cref="ShellDialogs.Close"/>.</param>
public sealed record ShellDialogRequest(string Title, Control Content)
{
    /// <summary>The default dialog width in device-independent pixels.</summary>
    public const double DefaultWidth = 480;

    /// <summary>Frame width.</summary>
    public double Width { get; init; } = DefaultWidth;

    /// <summary>Frame height; <c>null</c> sizes the frame to its content.</summary>
    public double? Height { get; init; }

    /// <summary>Whether the user may resize a desktop dialog window; in-page frames fit the page instead.</summary>
    public bool CanResize { get; init; }

    /// <summary>The control focused when the dialog opens, typically its default button.</summary>
    public Control? InitialFocus { get; init; }
}

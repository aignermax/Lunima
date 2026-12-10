namespace CAP.Avalonia.Views.Shell.Hosting;

/// <summary>
/// Shows dialog content over the editor: in a real window on the desktop, in an in-page frame in
/// the browser (which has no windows). Content closes itself with <see cref="ShellDialogs.Close"/>.
/// </summary>
public interface IShellDialogPresenter
{
    /// <summary>Shows modal content and completes when it is closed.</summary>
    Task ShowModalAsync(ShellDialogRequest request);

    /// <summary>Shows modeless content, like a tool window, and returns at once.</summary>
    void ShowModeless(ShellDialogRequest request);
}

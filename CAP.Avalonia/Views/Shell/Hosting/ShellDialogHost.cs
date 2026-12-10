namespace CAP.Avalonia.Views.Shell.Hosting;

/// <summary>
/// The dialog presenter of the editor shell on screen. The shell sets it when it loads; services
/// created before the shell (DI singletons such as the input dialog) resolve it when they show.
/// </summary>
public sealed class ShellDialogHost
{
    /// <summary>The shell's presenter, or <c>null</c> before a shell has loaded.</summary>
    public IShellDialogPresenter? Presenter { get; set; }

    /// <summary>The shell's presenter, falling back to the desktop main window.</summary>
    public IShellDialogPresenter? Resolve() => Presenter ?? WindowDialogPresenter.ForMainWindow();
}

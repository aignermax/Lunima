using CAP.Avalonia.Services;

namespace CAP.Avalonia.Views.Shell.Hosting;

/// <summary>What the hosting app gives the editor shell beyond its view model.</summary>
/// <param name="Dialogs">Receives the shell's dialog presenter for services created before the shell.</param>
/// <param name="Urls">Opens links (the desktop app's download page, documentation).</param>
/// <param name="Input">Text-input dialogs.</param>
/// <param name="FileDialogs">
/// The host's file picker for a shell without a window (the web app); <c>null</c> on the desktop,
/// where the picker belongs to the main window.
/// </param>
public sealed record ShellHostContext(ShellDialogHost Dialogs, IUrlLauncher Urls, IInputDialogService Input,
    IFileDialogService? FileDialogs = null);

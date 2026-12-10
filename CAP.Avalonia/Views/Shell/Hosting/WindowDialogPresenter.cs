using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace CAP.Avalonia.Views.Shell.Hosting;

/// <summary>Desktop presenter: every dialog is a window owned by the main window.</summary>
public sealed class WindowDialogPresenter(Window owner) : IShellDialogPresenter
{
    /// <summary>A presenter for the desktop main window, or <c>null</c> when there is none.</summary>
    public static IShellDialogPresenter? ForMainWindow() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } window }
            ? new WindowDialogPresenter(window)
            : null;

    /// <inheritdoc />
    public Task ShowModalAsync(ShellDialogRequest request) => CreateWindow(request).ShowDialog(owner);

    /// <inheritdoc />
    public void ShowModeless(ShellDialogRequest request) => CreateWindow(request).Show(owner);

    /// <summary>Builds the window for a request; separate so headless tests can render it.</summary>
    internal static Window CreateWindow(ShellDialogRequest request)
    {
        var window = new Window
        {
            Title = request.Title,
            Content = request.Content,
            Width = request.Width,
            SizeToContent = request.Height == null ? SizeToContent.Height : SizeToContent.Manual,
            CanResize = request.CanResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        if (request.Height is { } height)
            window.Height = height;
        if (request.InitialFocus is { } focus)
            window.Opened += (_, _) => focus.Focus();
        return window;
    }
}

using System.Globalization;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Threading;
using CAP.Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CAP_Contracts.Logger;
using CAP_Core;
using Microsoft.Extensions.DependencyInjection;

[assembly: SupportedOSPlatform("browser")]

namespace CAP.Browser;

internal sealed partial class Program
{
    private static async Task Main(string[] args)
    {
        // Same invariant number formatting as the desktop host: serialized designs must round-trip.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.Error.WriteLine($"[Lunima] Unhandled: {e.ExceptionObject}");
        try
        {
            var bundledPdks = BundledPdkInstaller.Install(AppContext.BaseDirectory);
            await BrowserInterop.LoadAsync();
            App.ConfigureHostServices = services => services.AddBrowserHost();
            await BuildAvaloniaApp().StartBrowserAppAsync("out");
            MirrorErrorConsole(App.Services.GetRequiredService<ErrorConsoleService>());
            AnnounceWhenShellRendered(bundledPdks);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Lunima] Startup failed: {ex}");
            throw;
        }
    }

    /// <summary>
    /// Copies the in-app error console to the browser's developer console, where a web user (or a
    /// boot smoke test) can see it without opening the app's own panel. Only errors go to stderr.
    /// </summary>
    private static void MirrorErrorConsole(ErrorConsoleService errors)
    {
        foreach (var entry in errors.Entries)
            Mirror(entry);
        errors.EntryAdded += (_, entry) => Mirror(entry);
    }

    private static void Mirror(Log entry)
    {
        var line = $"[Lunima] {entry.Level}: {entry.Message}";
        if (entry.Level >= LogLevel.Error)
            Console.Error.WriteLine(line);
        else
            Console.WriteLine(line);
    }

    /// <summary>
    /// Logs the ready line once the editor shell is loaded and has rendered a frame; the boot smoke
    /// test (scripts/web/run_web.py --smoke) waits for it.
    /// </summary>
    private static void AnnounceWhenShellRendered(int bundledPdks)
    {
        var shell = (Application.Current?.ApplicationLifetime as ISingleViewApplicationLifetime)?.MainView;
        if (shell == null)
        {
            Console.Error.WriteLine("[Lunima] Startup failed: no main view.");
            return;
        }
        // The second animation-frame callback runs after the first frame with the shell was drawn.
        void Announce() => TopLevel.GetTopLevel(shell)?.RequestAnimationFrame(_ =>
            TopLevel.GetTopLevel(shell)?.RequestAnimationFrame(_ =>
                Console.WriteLine($"[Lunima] Ready: editor shell rendered with {bundledPdks} bundled PDKs.")));
        if (shell.IsLoaded)
            Announce();
        else
            shell.Loaded += (_, _) => Announce();
    }

    /// <summary>The shared application on Avalonia's browser backend.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .AfterSetup(_ =>
        {
            BrowserSynchronizationContextGuard.Install();
            Dispatcher.UIThread.UnhandledException += (_, e) => Console.Error.WriteLine($"[Lunima] UI thread: {e.Exception}");
        });
}

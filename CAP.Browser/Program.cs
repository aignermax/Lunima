using System.Globalization;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Threading;
using CAP.Avalonia;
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
            await BuildAvaloniaApp().StartBrowserAppAsync("out");
            Dispatcher.UIThread.UnhandledException += (_, e) => Console.Error.WriteLine($"[Lunima] UI thread: {e.Exception}");
            MirrorErrorConsole(App.Services.GetRequiredService<ErrorConsoleService>());
            // The boot smoke test (scripts/web/run_web.py --smoke) waits for this line.
            Console.WriteLine($"[Lunima] Started with {bundledPdks} bundled PDKs.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Lunima] Startup failed: {ex}");
            throw;
        }
    }

    /// <summary>
    /// Copies the in-app error console to the browser's developer console, where a web user (or a
    /// boot smoke test) can see it without opening the app's own panel.
    /// </summary>
    private static void MirrorErrorConsole(ErrorConsoleService errors)
    {
        foreach (var entry in errors.Entries)
            Console.Error.WriteLine($"[Lunima] {entry.Level}: {entry.Message}");
        errors.EntryAdded += (_, entry) => Console.Error.WriteLine($"[Lunima] {entry.Level}: {entry.Message}");
    }

    /// <summary>The shared application on Avalonia's browser backend.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .AfterSetup(_ => BrowserSynchronizationContextGuard.Install());
}

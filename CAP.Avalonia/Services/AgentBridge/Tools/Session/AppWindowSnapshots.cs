using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using CAP.Avalonia.Views;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Session;

/// <summary>Inspects live Avalonia windows on the bridge's UI-dispatcher turn.</summary>
public sealed class AppWindowSnapshots
{
    private const double LogicalDpi = 96;
    private readonly ConditionalWeakTable<Window, WindowIdentity> _identities = new();
    private readonly Func<IClassicDesktopStyleApplicationLifetime?> _desktop;
    private sealed record WindowIdentity(string Id);

    /// <summary>Uses the running application's desktop lifetime when available.</summary>
    public AppWindowSnapshots() : this(() => Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime) { }

    /// <summary>Uses the supplied host lifetime; window membership remains owned by Avalonia.</summary>
    internal AppWindowSnapshots(Func<IClassicDesktopStyleApplicationLifetime?> desktop) => _desktop = desktop;

    /// <summary>Lists only open windows belonging to this application lifetime.</summary>
    public AgentToolResult List() => AgentToolResult.Json(
        (_desktop()?.Windows ?? Array.Empty<Window>()).Where(w => w.IsVisible)
        .Select(w => new { id = Id(w), title = w.Title, kind = Kind(w) }).ToArray());

    /// <summary>Captures the client area using Avalonia rendering, never desktop capture.</summary>
    public AgentToolResult Capture(string id)
    {
        if (_desktop() is not { } desktop)
            return AgentToolResult.Error("Window capture is unsupported in this windowless host. Use screenshot without window for the design canvas.");
        var window = desktop.Windows.FirstOrDefault(w => w.IsVisible && Id(w) == id);
        if (window == null)
            return AgentToolResult.Error($"Window '{id}' is no longer open or is unknown. Call list_windows and use a current id.");
        window.UpdateLayout();
        var size = window.ClientSize;
        if (size.Width <= 0 || size.Height <= 0)
            return AgentToolResult.Error("The window has no drawable client area. Restore it and call list_windows again.");
        var pixels = PixelSize.FromSize(size, window.RenderScaling);
        using var bitmap = new RenderTargetBitmap(pixels, new Vector(LogicalDpi, LogicalDpi) * window.RenderScaling);
        bitmap.Render(window);
        using var stream = new MemoryStream();
        bitmap.Save(stream);
        if (!window.IsVisible || !desktop.Windows.Contains(window))
            return AgentToolResult.Error("The window closed during capture. Call list_windows and use a current id.");
        return AgentToolResult.Png(stream.ToArray(), $"Window {id}: {window.Title}, {pixels.Width}x{pixels.Height} px (client area).");
    }

    private string Id(Window window) =>
        _identities.GetValue(window, _ => new WindowIdentity(Guid.NewGuid().ToString("N"))).Id;

    private static string Kind(Window window) => window switch
    {
        NewComponentWindow => "component_editor",
        ComponentSettingsDialog => "fdtd",
        MainWindow => "main",
        _ => "window",
    };
}

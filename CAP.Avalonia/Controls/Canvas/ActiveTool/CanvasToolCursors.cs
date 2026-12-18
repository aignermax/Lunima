using Avalonia.Input;
using CAP.Avalonia.ViewModels.Panels;

namespace CAP.Avalonia.Controls.Canvas.ActiveTool;

/// <summary>
/// Per-tool canvas cursors. Only standard cursor types are used: each maps to a native cursor
/// on Windows, macOS and Linux (X11), so no bitmap cursor has to be shipped per platform.
/// One instance per canvas caches the native cursor objects, so a pointer move never allocates one.
/// </summary>
public sealed class CanvasToolCursors
{
    /// <summary>Cursor while the view is panned with the right or middle mouse button.</summary>
    public const StandardCursorType PanCursorType = StandardCursorType.SizeAll;

    private readonly Dictionary<StandardCursorType, Cursor> _cache = new();

    /// <summary>The standard cursor type of <paramref name="mode"/>.</summary>
    public static StandardCursorType TypeFor(InteractionMode mode) => mode switch
    {
        // Aiming tools act on the exact point under the cursor: a crosshair.
        InteractionMode.PlaceComponent or InteractionMode.PlaceGroupTemplate => StandardCursorType.Cross,
        InteractionMode.Connect => StandardCursorType.Cross,
        InteractionMode.Probe => StandardCursorType.Cross,
        InteractionMode.Cut => StandardCursorType.Cross,
        // Pick-one-object tools: the pointing hand says "click the thing you mean".
        InteractionMode.Delete => StandardCursorType.Hand,
        InteractionMode.PickAnalysisOutput => StandardCursorType.Hand,
        _ => StandardCursorType.Arrow,
    };

    /// <summary>The cached cursor for <paramref name="mode"/>.</summary>
    public Cursor For(InteractionMode mode) => Get(TypeFor(mode));

    /// <summary>The cached pan cursor.</summary>
    public Cursor Pan => Get(PanCursorType);

    /// <summary>The cached cursor of <paramref name="type"/>, created on first use.</summary>
    public Cursor Get(StandardCursorType type)
    {
        if (!_cache.TryGetValue(type, out var cursor))
            _cache[type] = cursor = new Cursor(type);
        return cursor;
    }
}

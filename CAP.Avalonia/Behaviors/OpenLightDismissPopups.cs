using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace CAP.Avalonia.Behaviors;

/// <summary>
/// Tracks the open light-dismiss popups (context menus, flyouts, drop-downs) so a window-wide
/// gesture such as Esc or a click on the dim behind the Home card leaves its first press to the
/// popup instead of acting on what lies underneath. Tooltips are not light-dismiss and never block.
/// </summary>
public static class OpenLightDismissPopups
{
    private static readonly HashSet<Popup> Open = new();

    static OpenLightDismissPopups()
    {
        Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((popup, _) => Track(popup));
    }

    /// <summary>Starts tracking; call before the first popup can open. Idempotent.</summary>
    public static void EnsureTracking()
    {
    }

    /// <summary>True when a light-dismiss popup is open over the top level that hosts <paramref name="visual"/>.</summary>
    public static bool AnyOpenOver(Visual visual)
    {
        var topLevel = TopLevel.GetTopLevel(visual);
        return topLevel != null && Open.Any(popup => TopLevel.GetTopLevel(popup.PlacementTarget ?? popup) == topLevel);
    }

    private static void Track(Popup popup)
    {
        if (popup.IsOpen && popup.IsLightDismissEnabled)
            Open.Add(popup);
        else
            Open.Remove(popup);
    }
}

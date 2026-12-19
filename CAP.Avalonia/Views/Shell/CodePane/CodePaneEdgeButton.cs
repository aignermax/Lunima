using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace CAP.Avalonia.Views.Shell.CodePane;

/// <summary>
/// The small <c>&lt;/&gt;</c> button at the canvas's top-right edge, where the code pane appears.
/// It stays invisible and click-through until the pointer comes near it, so it never covers the
/// design; the style class <see cref="NearClass"/> fades it in.
/// </summary>
internal static class CodePaneEdgeButton
{
    /// <summary>Style class set while the pointer is near the corner.</summary>
    public const string NearClass = "near";

    /// <summary>How close (px) the pointer must come to the button for it to show.</summary>
    public const double NearDistance = 72;

    /// <summary>
    /// Shows <paramref name="button"/> while the pointer is near it. <paramref name="area"/> is the
    /// button's parent, so the button's bounds and the pointer share one coordinate space.
    /// </summary>
    public static void Attach(Control area, Button button)
    {
        area.AddHandler(InputElement.PointerMovedEvent,
            (_, e) => button.Classes.Set(NearClass, IsNear(button.Bounds, e.GetPosition(area))),
            RoutingStrategies.Bubble, handledEventsToo: true);
        area.PointerExited += (_, _) => button.Classes.Set(NearClass, false);
    }

    /// <summary>True when <paramref name="point"/> is within <see cref="NearDistance"/> of <paramref name="button"/>.</summary>
    public static bool IsNear(Rect button, Point point) => button.Inflate(NearDistance).Contains(point);
}

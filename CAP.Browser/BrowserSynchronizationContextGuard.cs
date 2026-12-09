using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace CAP.Browser;

/// <summary>
/// Gives browser callbacks the UI synchronization context. The browser runs everything on one
/// thread and the runtime clears <see cref="SynchronizationContext.Current"/> after thread-pool
/// work, so Avalonia's resize and input callbacks can arrive without it — and Avalonia's
/// animations need it to schedule their completion. Installing it where those callbacks enter
/// (a top-level resize, the first routing step of an input event) keeps them identical to the
/// desktop, where the UI thread always carries the context.
/// </summary>
internal static class BrowserSynchronizationContextGuard
{
    private static readonly RoutedEvent[] InputEvents =
    [
        InputElement.PointerPressedEvent, InputElement.PointerReleasedEvent, InputElement.PointerMovedEvent,
        InputElement.PointerWheelChangedEvent, InputElement.KeyDownEvent, InputElement.KeyUpEvent,
        InputElement.TextInputEvent,
    ];

    /// <summary>Registers the hooks; call once Avalonia's platform services exist.</summary>
    public static void Install()
    {
        TopLevel.ClientSizeProperty.Changed.AddClassHandler<TopLevel>((_, _) => AvaloniaSynchronizationContext.InstallIfNeeded());
        foreach (var routedEvent in InputEvents)
            routedEvent.AddClassHandler(typeof(TopLevel), (_, _) => AvaloniaSynchronizationContext.InstallIfNeeded(),
                RoutingStrategies.Tunnel, handledEventsToo: true);
    }
}

using System.Collections.ObjectModel;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Canvas.Services;
using CAP_Core.Components.Connections;
using CAP_Core.Documents;
using CAP_Core.Routing;

namespace UnitTests.Helpers.SyntheticRouting;

/// <summary>
/// Routing for fixture bakes, which run on a pool thread: progress frames are dropped instead of
/// posted to the UI dispatcher. A pumping dispatcher (an Avalonia test awaiting the bake) would
/// otherwise apply them while the bake thread edits the same wire list. The final routing result
/// is still committed inline, so the saved fixture is unchanged.
/// </summary>
internal sealed class OfflineBakeRouting(WaveguideRouter router, WaveguideConnectionManager manager,
    ObservableCollection<ComponentViewModel> components, ObservableCollection<WaveguideConnectionViewModel> connections,
    DocumentSession document) : RoutingOrchestrator(router, manager, components, connections, document)
{
    /// <inheritdoc />
    protected override void PostUiUpdate(Action update) { }
}

using System.Collections.ObjectModel;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Canvas.Services;
using CAP_Core.Components.Connections;
using CAP_Core.Documents;
using CAP_Core.Routing;
using CAP_Core.Routing.Snapshots;

namespace UnitTests.AgentBridge;

/// <summary>
/// Routing orchestrator whose route calculation throws while armed, the way a stale pin id in a
/// frozen route makes the snapshot graph throw a <see cref="KeyNotFoundException"/>.
/// </summary>
internal sealed class FailingRoutingWorker(WaveguideRouter router, WaveguideConnectionManager manager,
    ObservableCollection<ComponentViewModel> components, ObservableCollection<WaveguideConnectionViewModel> connections,
    DocumentSession document) : RoutingOrchestrator(router, manager, components, connections, document)
{
    internal const string FailureText = "stale route pin";

    internal bool FailRoutes { get; set; }

    internal static DesignCanvasViewModel CreateCanvas() => new(new WaveguideRouter(),
        (router, manager, components, connections, document) =>
            new FailingRoutingWorker(router, manager, components, connections, document));

    protected override Task<RoutingPassResult?> RunSnapshotAsync(RoutingInputSnapshot input,
        RoutingProgressMailbox progress, CancellationToken token, bool calculateRoutes = true)
    {
        if (!calculateRoutes || !FailRoutes) return base.RunSnapshotAsync(input, progress, token, calculateRoutes);
        return Task.FromException<RoutingPassResult?>(new KeyNotFoundException(FailureText));
    }
}

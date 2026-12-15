using CAP.Avalonia.ViewModels.Canvas.Services;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Routing.CrossingInsertion;

namespace CAP.Avalonia.ViewModels.Canvas.CrossingInsertion;

/// <summary>Exact topology and geometry at a crossing deletion history boundary in the active editing scope.</summary>
internal sealed class CrossingDeletionSnapshot
{
    private readonly ComponentViewModel[] _crossings;
    private readonly WaveguideConnection[] _connections;
    private readonly CrossingRecord[] _records;
    private readonly RouteGeometrySnapshot _geometry;
    private readonly ComponentGroup? _scope;
    private readonly ComponentGroup[] _scopePath;

    internal CrossingDeletionSnapshot(DesignCanvasViewModel canvas)
    {
        _scope = canvas.Groups.CurrentEditGroup;
        _scopePath = canvas.Groups.BreadcrumbPath.ToArray();
        _crossings = canvas.Components.Where(vm => CrossingComponentCatalog.IsCrossing(vm.Component)).ToArray();
        _connections = CrossingCanvasSync.SnapshotConnections(canvas).ToArray();
        _records = canvas.ConnectionManager.CrossingService?.Records.ToArray() ?? [];
        _geometry = RouteGeometrySnapshot.Capture(canvas);
    }

    internal void ActivateScope(DesignCanvasViewModel canvas)
    {
        if (ReferenceEquals(_scope, canvas.Groups.CurrentEditGroup)) return;
        canvas.Groups.ExitToRoot();
        foreach (var group in _scopePath) canvas.EnterGroupEditMode(group);
    }

    internal void Restore(DesignCanvasViewModel canvas)
    {
        if (!ReferenceEquals(_scope, canvas.Groups.CurrentEditGroup))
            throw new InvalidOperationException("The crossing deletion belongs to another editing scope.");
        canvas.BeginCommandExecution();
        try
        {
            RestoreTopology(canvas);
        }
        finally
        {
            canvas.EndCommandExecution();
        }
    }

    private void RestoreTopology(DesignCanvasViewModel canvas)
    {
        var manager = canvas.ConnectionManager;
        var original = _crossings.Select(vm => vm.Component).ToHashSet();
        foreach (var vm in canvas.Components.Where(vm => CrossingComponentCatalog.IsCrossing(vm.Component)
                     && !original.Contains(vm.Component)).ToArray())
        {
            canvas.Router.RemoveComponentObstacle(vm.Component);
            CrossingCanvasSync.RemoveCrossing(canvas, vm.Component);
        }
        foreach (var vm in _crossings)
        {
            CrossingCanvasSync.AddCrossing(canvas, vm.Component, vm.TemplateName, vm.TemplatePdkSource);
            canvas.Router.AddComponentObstacle(vm.Component);
        }
        lock (manager.SyncRoot)
        {
            foreach (var connection in manager.Connections)
                canvas.Router.PathfindingGrid?.RemoveWaveguideObstacle(connection.Id);
            manager.Connections.Clear();
            manager.Connections.AddRange(_connections);
        }
        if (manager.CrossingService is { } service)
        {
            service.Reset();
            foreach (var record in _records) service.RestoreRecord(record);
        }
        CrossingCanvasSync.SyncConnections(canvas, _connections);
        _geometry.Restore(canvas);
    }
}

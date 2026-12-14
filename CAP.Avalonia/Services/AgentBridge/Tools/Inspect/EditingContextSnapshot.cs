using CAP_Core.Components.Core;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Inspect;

/// <summary>Detached, read-only context of the scope currently projected on the canvas.</summary>
internal sealed class EditingContextSnapshot
{
    internal sealed record GroupIdentity(string Id, string Name);
    internal sealed record SelectionIds(string[] ComponentIds, Guid[] ConnectionIds, Guid[] FrozenPathIds);
    internal sealed record ViewportState(double Zoom, double PanXPx, double PanYPx,
        double WidthPx, double HeightPx);

    internal EditingContextSnapshot(AgentDesignSession session)
    {
        var canvas = session.Canvas;
        var main = session.Main;
        var selectedConnections = canvas.Selection.SelectedConnections.ToHashSet();
        var selectedFrozenPaths = canvas.Selection.SelectedFrozenPaths.ToHashSet();
        EditingGroup = canvas.Groups.CurrentEditGroup is { } group ? Identity(group) : null;
        GroupPath = canvas.Groups.BreadcrumbPath.Select(Identity).ToArray();
        Selection = new SelectionIds(
            canvas.Selection.SelectedComponents.Intersect(canvas.Components.Concat(canvas.InteractiveComponents))
                .Select(c => c.Component.Identifier).ToArray(),
            canvas.Connections.Where(c => selectedConnections.Contains(c)
                || c == main?.CanvasInteraction.SelectedWaveguideConnection)
                .Select(c => c.Connection.Id).ToArray(),
            canvas.CanvasFrozenPaths.Where(p => !canvas.IsInGroupEditMode
                && selectedFrozenPaths.Contains(p)).Select(p => p.Path.PathId).ToArray());
        ActiveTool = main?.CanvasInteraction.CurrentMode.ToString();
        ActiveWorkspace = main?.WorkspaceSwitch.Current.ToString();
        if (main?.ViewportControl.GetViewportSize?.Invoke() is { width: > 0, height: > 0 } size)
            Viewport = new(main.ViewportControl.ZoomLevel, canvas.PanX, canvas.PanY, size.width, size.height);
        UnavailableFields = main == null
            ? ["active_tool", "active_workspace", "viewport"]
            : Viewport == null ? ["viewport"] : [];
    }

    public GroupIdentity? EditingGroup { get; }
    public GroupIdentity[] GroupPath { get; }
    public SelectionIds Selection { get; }
    public string? ActiveTool { get; }
    public string? ActiveWorkspace { get; }
    public ViewportState? Viewport { get; }
    public string[] UnavailableFields { get; }

    private static GroupIdentity Identity(ComponentGroup group) => new(group.Identifier, group.GroupName);
}

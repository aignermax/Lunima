using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.Workspaces.ToolSets;

/// <summary>
/// Which workspace-dependent entries the canvas context menu shows for the element under the
/// cursor. "Edit Component" (component / S-matrix editor) applies only to real components and
/// only where the workspace's tool set offers it (Layout, Optics) — never to groups or dies.
/// Editing entries (copy, group, delete …) stay in every workspace.
/// </summary>
public partial class CanvasContextMenuViewModel : ObservableObject
{
    /// <summary>True when "Edit Component…" is offered.</summary>
    [ObservableProperty]
    private bool _showsEditComponent;


    /// <summary>Recomputes the entries for <paramref name="workspace"/> and the element under the cursor.</summary>
    /// <param name="workspace">The active workspace.</param>
    /// <param name="target">The selected (right-clicked) element; null on empty canvas.</param>
    public void Refresh(Workspace workspace, ComponentViewModel? target)
    {
        var toolSet = WorkspaceProfile.For(workspace).ToolSet;
        var component = target?.Component;
        ShowsEditComponent = toolSet.AllowsComponentEditor && component is not null and not ComponentGroup;
    }
}

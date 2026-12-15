using System.ComponentModel;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.ViewModels.Workspaces;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.ViewModels;

/// <summary>
/// What the active workspace changes around the canvas besides Run and the dock: the left
/// rail's default section and icon order (Chiplets in System) and the Probe tool (Layout and
/// Optics only).
/// </summary>
public partial class MainViewModel
{
    /// <summary>Builds the contextual panels and follows workspace switches; call after <see cref="InitializeWorkspaces"/>.</summary>
    private void InitializeWorkspaceContext()
    {
        SystemOverview.ChipletActivated = SelectAndShowChiplet;
        WorkspaceSwitch.PropertyChanged += OnWorkspaceContextChanged;
        LeftRail.PropertyChanged += OnLeftRailChanged;
        LeftRail.ApplyWorkspace(WorkspaceSwitch.Current);
    }

    private void OnWorkspaceContextChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WorkspaceViewModel.Current))
            return;
        LeftRail.ApplyWorkspace(WorkspaceSwitch.Current);
        if (!WorkspaceSwitch.ShowsProbeTool && CanvasInteraction.CurrentMode == InteractionMode.Probe)
            CanvasInteraction.SetSelectModeCommand.Execute(null);
    }

    private void UnwireWorkspaceContext()
    {
        WorkspaceSwitch.PropertyChanged -= OnWorkspaceContextChanged;
        LeftRail.PropertyChanged -= OnLeftRailChanged;
        SystemOverview.ChipletActivated = null;
    }

    private void OnLeftRailChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Shell.LeftRailViewModel.IsChipletsActive) && LeftRail.IsChipletsActive)
            RefreshSystemOverview();
    }

    /// <summary>Chiplets panel click: selects the chiplet's group and centers the canvas on it.</summary>
    private void SelectAndShowChiplet(ComponentGroup group)
    {
        if (group.IsDie)
        {
            ZoomToDie(group);
            return;
        }
        var groupVm = Canvas.Components.FirstOrDefault(c => ReferenceEquals(c.Component, group));
        if (groupVm == null)
            return;
        Canvas.Selection.SelectSingle(groupVm);
        Canvas.SelectedComponent = groupVm;
        CanvasInteraction.SelectedComponent = groupVm;
        ViewportControl.NavigateCanvasTo(
            group.PhysicalX + group.WidthMicrometers / 2,
            group.PhysicalY + group.HeightMicrometers / 2);
    }
}

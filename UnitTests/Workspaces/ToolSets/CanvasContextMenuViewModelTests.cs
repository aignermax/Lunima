using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Workspaces;
using CAP.Avalonia.ViewModels.Workspaces.ToolSets;
using CAP_Core.Components.Core;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.Workspaces.ToolSets;

/// <summary>
/// Canvas context menu per workspace and target: "Edit Component" only for real components in
/// Layout and Optics; System hides component editing.
/// </summary>
public class CanvasContextMenuViewModelTests
{
    private static ComponentViewModel Part() => new(TestComponentFactory.CreateStraightWaveGuide());

    private static ComponentViewModel Group() => new(LinearGroupFixtureFactory.CreateCombinerGroup());

    [Theory]
    [InlineData(Workspace.Layout, true)]
    [InlineData(Workspace.Optics, true)]
    [InlineData(Workspace.System, false)]
    public void EditComponent_OnARealComponent_OnlyInLayoutAndOptics(Workspace workspace, bool expected)
    {
        var menu = new CanvasContextMenuViewModel();

        menu.Refresh(workspace, Part());

        menu.ShowsEditComponent.ShouldBe(expected);
    }

    [Theory]
    [InlineData(Workspace.Layout)]
    [InlineData(Workspace.Optics)]
    public void EditComponent_NeverForGroupsOrEmptyCanvas(Workspace workspace)
    {
        var menu = new CanvasContextMenuViewModel();

        menu.Refresh(workspace, Group());
        menu.ShowsEditComponent.ShouldBeFalse("a group is not a component");
        menu.Refresh(workspace, null);
        menu.ShowsEditComponent.ShouldBeFalse();
    }

    [Fact]
    public void MainViewModel_RefreshesTheMenu_OnSelectionAndWorkspace()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var part = vm.Canvas.AddComponent(TestComponentFactory.CreateStraightWaveGuide());

        vm.CanvasInteraction.SelectedComponent = part;
        vm.CanvasContextMenu.ShowsEditComponent.ShouldBeTrue();

        vm.WorkspaceSwitch.Current = Workspace.System;
        vm.CanvasContextMenu.ShowsEditComponent.ShouldBeFalse();

        vm.WorkspaceSwitch.Current = Workspace.Layout;
        vm.CanvasContextMenu.ShowsEditComponent.ShouldBeTrue();
    }
}

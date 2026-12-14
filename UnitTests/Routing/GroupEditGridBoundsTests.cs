using Avalonia.Headless.XUnit;
using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Canvas.Services;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation;
using CAP_Core.Routing;
using CAP_Core.Tiles;
using Shouldly;

namespace UnitTests.Routing;

/// <summary>
/// Entering an ordinary group must give the router a grid that covers the group's content,
/// wherever on the chip the group sits; otherwise every reroute after a move runs outside
/// the grid and ends as a blocked fallback.
/// </summary>
public class GroupEditGridBoundsTests
{
    private const double ComponentSize = 15;
    private const double GroupOriginX = 13_000;
    private const double GroupOriginY = 1_000;
    private const double ComponentSpacing = 200;
    private const double MoveDistance = 20;
    private const double WideChipWidth = 20_000;
    private const double ChipHeight = 5_000;
    private const double FarOriginX = 1_000_000;
    private const double RootOriginMicrometers = 500;
    private static readonly TimeSpan WorkTimeout = TimeSpan.FromSeconds(60);

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GroupBeyondDefaultGrid_MovedComponent_ReroutesWithoutBlocking(bool chipCoversGroup)
    {
        var canvas = new DesignCanvasViewModel();
        if (chipCoversGroup)
            canvas.SetRootChipSize(WideChipWidth, ChipHeight);
        var (group, left, right) = CreateGroupWithStraightWire();
        canvas.AddComponent(group);

        canvas.EnterGroupEditMode(group);
        await SettleAsync(canvas);

        var grid = canvas.Router.PathfindingGrid.ShouldNotBeNull();
        grid.MinX.ShouldBeLessThanOrEqualTo(left.PhysicalX);
        grid.MaxX.ShouldBeGreaterThanOrEqualTo(right.PhysicalX + right.WidthMicrometers);
        grid.MinY.ShouldBeLessThanOrEqualTo(left.PhysicalY);
        grid.MaxY.ShouldBeGreaterThanOrEqualTo(left.PhysicalY + left.HeightMicrometers);

        var moved = canvas.Components.Single(vm => vm.Component == left);
        var command = new MoveComponentCommand(canvas, moved, moved.X, moved.Y, moved.X - MoveDistance, moved.Y);
        command.Execute();
        await SettleAsync(canvas);
        await canvas.RecalculateRoutesAsync().WaitAsync(WorkTimeout);

        var wire = canvas.ConnectionManager.Connections.ShouldHaveSingleItem();
        wire.IsBlockedFallback.ShouldBeFalse($"wire blocked: {wire.FailureReason}");
        wire.IsPathValid.ShouldBeTrue();
        var (startX, _) = wire.StartPin.GetAbsolutePosition();
        wire.RoutedPath!.Segments[0].StartPoint.X.ShouldBe(startX, 1e-6);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LeavingFarGroup_RestoresRootGrid_AndRootWiresStillRoute(bool exitToRoot)
    {
        var canvas = new DesignCanvasViewModel();
        canvas.SetRootChipSize(ChipHeight, ChipHeight);
        var rootLeft = CreateComponentWithPins(RootOriginMicrometers, RootOriginMicrometers, "rootLeft");
        var rootRight = CreateComponentWithPins(RootOriginMicrometers + ComponentSpacing, RootOriginMicrometers, "rootRight");
        canvas.AddComponent(rootLeft);
        canvas.AddComponent(rootRight);
        canvas.ConnectionManager.AddConnectionDeferred(rootLeft.PhysicalPins[1], rootRight.PhysicalPins[0]);
        var (group, _, _) = CreateGroupWithStraightWire();
        canvas.AddComponent(group);
        await SettleAsync(canvas);
        var rootGrid = GridBounds(canvas);

        canvas.EnterGroupEditMode(group);
        await SettleAsync(canvas);
        GridBounds(canvas).ShouldNotBe(rootGrid);
        if (exitToRoot) canvas.ExitToRoot(); else canvas.ExitGroupEditMode();
        await SettleAsync(canvas);

        GridBounds(canvas).ShouldBe(rootGrid);
        await canvas.RecalculateRoutesAsync().WaitAsync(WorkTimeout);
        var rootWire = canvas.ConnectionManager.Connections
            .Single(c => c.StartPin.ParentComponent == rootLeft);
        rootWire.IsBlockedFallback.ShouldBeFalse($"root wire blocked: {rootWire.FailureReason}");
    }

    [AvaloniaFact]
    public async Task GroupFarBeyondChip_GetsBoundedGridAroundItsContent()
    {
        var canvas = new DesignCanvasViewModel();
        var (group, left, right) = CreateGroupWithStraightWire(FarOriginX);
        canvas.AddComponent(group);

        canvas.EnterGroupEditMode(group);
        await SettleAsync(canvas);

        var grid = canvas.Router.PathfindingGrid.ShouldNotBeNull();
        ((double)grid.Width * grid.Height).ShouldBeLessThanOrEqualTo(GroupRoutingBounds.MaxGridCells);
        grid.MinX.ShouldBeLessThanOrEqualTo(left.PhysicalX);
        grid.MaxX.ShouldBeGreaterThanOrEqualTo(right.PhysicalX + right.WidthMicrometers);
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) GridBounds(DesignCanvasViewModel canvas)
    {
        var grid = canvas.Router.PathfindingGrid.ShouldNotBeNull();
        return (grid.MinX, grid.MinY, grid.MaxX, grid.MaxY);
    }

    private static async Task SettleAsync(DesignCanvasViewModel canvas)
    {
        await canvas.Dies.PendingGridRebuild.WaitAsync(WorkTimeout);
        await canvas.Routing.DrainPendingWorkAsync().WaitAsync(WorkTimeout);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private static (ComponentGroup Group, Component Left, Component Right) CreateGroupWithStraightWire(
        double originX = GroupOriginX)
    {
        var left = CreateComponentWithPins(originX, GroupOriginY, "left");
        var right = CreateComponentWithPins(originX + ComponentSpacing, GroupOriginY, "right");
        var group = new ComponentGroup("FarGroup");
        group.AddChild(left);
        group.AddChild(right);
        var (startX, startY) = left.PhysicalPins[1].GetAbsolutePosition();
        var (endX, endY) = right.PhysicalPins[0].GetAbsolutePosition();
        var path = new RoutedPath();
        path.Segments.Add(new StraightSegment(startX, startY, endX, endY, 0));
        group.AddInternalPath(new FrozenWaveguidePath
        {
            StartPin = left.PhysicalPins[1],
            EndPin = right.PhysicalPins[0],
            Path = path
        });
        return (group, left, right);
    }

    private static Component CreateComponentWithPins(double x, double y, string id)
    {
        var pins = new List<PhysicalPin>
        {
            new() { Name = "left", OffsetXMicrometers = 0, OffsetYMicrometers = ComponentSize / 2,
                AngleDegrees = 180, LogicalPin = new Pin("left", 0, MatterType.Light, RectSide.Left) },
            new() { Name = "right", OffsetXMicrometers = ComponentSize, OffsetYMicrometers = ComponentSize / 2,
                AngleDegrees = 0, LogicalPin = new Pin("right", 1, MatterType.Light, RectSide.Right) }
        };
        return new Component(
            new Dictionary<int, SMatrix>(), new List<Slider>(), "test", "",
            new Part[1, 1] { { new Part() } }, -1, id, new DiscreteRotation(), pins)
        {
            PhysicalX = x, PhysicalY = y, WidthMicrometers = ComponentSize, HeightMicrometers = ComponentSize
        };
    }
}

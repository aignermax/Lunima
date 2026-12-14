using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Connections.Ownership;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation.BendLoss;
using CAP_Core.Routing;
using CAP_Core.Routing.CrossingInsertion;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Inspect;

/// <summary>Axis-aligned bounds in µm.</summary>
public sealed record BoundsInfo(double MinX, double MinY, double MaxX, double MaxY);

/// <summary>Agent-facing description of a top-level canvas component.</summary>
public sealed record ComponentInfo(
    string Id, string Name, string? Type, double X, double Y, double Rotation,
    string? Group, bool IsGroup, int ChildCount, bool Locked, BoundsInfo Bounds);

/// <summary>Agent-facing description of a waveguide connection.</summary>
public sealed record ConnectionInfo(
    string Id, string Start, string End, string StartComponent, string EndComponent,
    double LengthUm, bool Blocked, string? FailureReason, bool IsCrossingPiece, bool Locked,
    LossInfo Loss, string? Owner = null, bool StoredInGroup = false);

/// <summary>
/// Itemized insertion loss of a connection (dB) — lets an agent see which wires lose light in
/// tight bends and move components so the router can use gentler curves.
/// </summary>
public sealed record LossInfo(
    double TotalDb, double PropagationDb, double BendsDb, double JunctionsDb,
    int BendCount, int JunctionCount, double? MinBendRadiusUm, string WaveguideFamily);

/// <summary>
/// Maps canvas view-models to the plain records the agent-bridge tools serialize.
/// Endpoints are written as <c>component.pin</c> with the leaf component that owns the pin;
/// <c>StartComponent</c>/<c>EndComponent</c> name the top-level component (or group) to
/// move or delete when acting on that endpoint.
/// </summary>
public static class DesignDescriber
{
    private const int Decimals = 3;

    /// <summary>Describes one top-level component.</summary>
    public static ComponentInfo Describe(ComponentViewModel vm)
    {
        var component = vm.Component;
        var bounds = BoundingBoxCalculator.Calculate(new[] { vm }) is { } box
            ? new BoundsInfo(Round(box.MinX), Round(box.MinY), Round(box.MaxX), Round(box.MaxY))
            : new BoundsInfo(Round(vm.X), Round(vm.Y), Round(vm.X + vm.Width), Round(vm.Y + vm.Height));
        var group = component as ComponentGroup;

        return new ComponentInfo(
            component.Identifier,
            vm.Name,
            vm.TemplateName ?? vm.ComponentTypeName,
            Round(vm.X),
            Round(vm.Y),
            Round(component.RotationDegrees),
            (component.ParentGroup as ComponentGroup)?.Identifier,
            group != null,
            group?.ChildComponents.Count ?? 0,
            component.IsLocked,
            bounds);
    }

    /// <summary>
    /// Describes one connection. A piece of a recorded crossing (<paramref name="isCrossingPiece"/>,
    /// from the crossing registry) and a piece docked on any crossing component — chain
    /// crossings carry no record — both count as crossing pieces.
    /// </summary>
    public static ConnectionInfo Describe(WaveguideConnection connection, bool isCrossingPiece)
    {
        isCrossingPiece |= CrossingComponentCatalog.IsCrossing(connection.StartPin.ParentComponent)
            || CrossingComponentCatalog.IsCrossing(connection.EndPin.ParentComponent);
        var blocked = connection.IsBlockedFallback;
        return new ConnectionInfo(
            connection.Id.ToString(),
            Endpoint(connection.StartPin),
            Endpoint(connection.EndPin),
            TopLevelOf(connection.StartPin.ParentComponent).Identifier,
            TopLevelOf(connection.EndPin.ParentComponent).Identifier,
            Round(connection.PathLengthMicrometers),
            blocked,
            blocked ? DescribeFailure(connection) : null,
            isCrossingPiece,
            connection.IsLocked,
            DescribeLoss(connection.LossBreakdown),
            OwnerName(ConnectionOwnership.OwnerOf(connection)));
    }

    /// <summary>
    /// Describes a wire stored inside a group (frozen geometry, edited inside that group):
    /// <paramref name="owner"/> is the group holding it.
    /// </summary>
    public static ConnectionInfo Describe(FrozenWaveguidePath path, ComponentGroup owner)
    {
        var start = path.StartPin!;
        var end = path.EndPin!;
        return new ConnectionInfo(
            path.PathId.ToString(),
            Endpoint(start),
            Endpoint(end),
            TopLevelOf(start.ParentComponent).Identifier,
            TopLevelOf(end.ParentComponent).Identifier,
            Round(path.Path?.Segments.Sum(s => s.LengthMicrometers) ?? 0),
            false,
            null,
            false,
            false,
            DescribeLoss(path.LossBreakdown),
            OwnerName(owner),
            StoredInGroup: true);
    }

    /// <summary>The owning group's name path ("M" or "Die 1/M"), or null for the design root.</summary>
    private static string? OwnerName(ComponentGroup? owner) =>
        owner == null ? null : CAP_Core.Analysis.Hierarchy.DesignHierarchy.PathOf(owner);

    /// <summary>Rounds a connection's loss breakdown for the agent (6 decimals: bend losses are often µdB).</summary>
    public static LossInfo DescribeLoss(ConnectionLossBreakdown loss) => new(
        Math.Round(loss.TotalLossDb, LossDecimals),
        Math.Round(loss.PropagationLossDb, LossDecimals),
        Math.Round(loss.BendLossDb, LossDecimals),
        Math.Round(loss.JunctionLossDb, LossDecimals),
        loss.BendCount,
        loss.JunctionCount,
        loss.MinBendRadiusMicrometers is double r ? Round(r) : null,
        loss.Family.ToString());

    private const int LossDecimals = 6;

    private static string DescribeFailure(WaveguideConnection connection)
    {
        if (connection.FailureReason is not (RoutingFailureReason.Contention or RoutingFailureReason.Unknown))
            return DescribeFailure(connection.FailureReason);
        var blockers = connection.RoutedPath!.BlockingConnectionIds;
        return blockers.IsEmpty
            ? "unknown: no search blocker identified"
            : $"contention: routed wire(s) {string.Join(", ", blockers)} cross or lie near the fallback geometry; search blockers are unknown";
    }

    /// <summary>Snake-case failure reason with a short explanation the agent can act on.</summary>
    public static string DescribeFailure(RoutingFailureReason reason) => reason switch
    {
        RoutingFailureReason.EndpointBlocked =>
            "endpoint_blocked: a component body seals a pin's escape corridor; move a component",
        RoutingFailureReason.Contention =>
            "contention: other routed waveguides block the path; reroute or make room",
        _ => "unknown: the router found no valid path",
    };

    /// <summary>The outermost group containing <paramref name="component"/> (or the component itself).</summary>
    public static Component TopLevelOf(Component component)
    {
        var current = component;
        while (current.ParentGroup is ComponentGroup parent)
            current = parent;
        return current;
    }

    private static string Endpoint(PhysicalPin pin) => $"{pin.ParentComponent.Identifier}.{pin.Name}";

    private static double Round(double value) => Math.Round(value, Decimals);
}

using System.Collections.ObjectModel;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;
using CAP_Core.Documents;
using CAP_Contracts;

namespace CAP.Avalonia.ViewModels.Canvas.Services;

/// <summary>
/// Decides which rectangle bounds placement and routing on the canvas. A single-die design
/// keeps the classic chip rectangle (the root chip size). Inside a die (group edit mode on
/// a die) everything is bounded by that die's outline. At the root of a multi-die assembly
/// the bound is the carrier around all dies, with room to move dies apart.
/// </summary>
public sealed class DieScopeService
{
    /// <summary>Free space kept around the dies of an assembly so they can be dragged apart.</summary>
    public const double CarrierMarginMicrometers = 2_000.0;

    /// <summary>
    /// Free space the routing grid keeps around the content of an ordinary group that lies
    /// (partly) outside the chip, so its wires can still detour around their components.
    /// </summary>
    public const double GroupContentMarginMicrometers = 500.0;

    private const double DefaultRootChipMicrometers = 5_000.0;

    private readonly ObservableCollection<ComponentViewModel> _components;
    private readonly GroupEditService _groups;
    private readonly ComponentPlacementService _placement;
    private readonly RoutingOrchestrator _routing;

    /// <summary>Creates the service over the canvas collections and services it scopes.</summary>
    public DieScopeService(
        ObservableCollection<ComponentViewModel> components,
        GroupEditService groups,
        ComponentPlacementService placement,
        RoutingOrchestrator routing)
    {
        _components = components;
        _groups = groups;
        _placement = placement;
        _routing = routing;
    }

    private double _rootChipWidth = DefaultRootChipMicrometers;
    private double _rootChipHeight = DefaultRootChipMicrometers;

    /// <summary>
    /// True while the placement bounds hold the single-die chip rectangle. Callers that set
    /// the chip bounds directly (scripted designs, older code paths) then define the root
    /// chip size, exactly as before dies existed.
    /// </summary>
    private bool _placementHoldsRootChip = true;

    /// <summary>Width of the single-die chip (the design's chip size setting).</summary>
    public double RootChipWidthMicrometers => _placementHoldsRootChip ? _placement.ChipMaxX : _rootChipWidth;

    /// <summary>Height of the single-die chip (the design's chip size setting).</summary>
    public double RootChipHeightMicrometers => _placementHoldsRootChip ? _placement.ChipMaxY : _rootChipHeight;

    /// <summary>
    /// The die the user works inside: the die around the group being edited (a group on a
    /// die is entered straight from the assembly), or null at the root and inside ordinary
    /// groups of a single-die design.
    /// </summary>
    public ComponentGroup? ActiveDie =>
        _groups.IsInGroupEditMode
            ? _groups.BreadcrumbPath.FirstOrDefault(g => g.IsDie) ?? DieAssembly.DieOf(_groups.CurrentEditGroup)
            : null;

    /// <summary>True at the root of a multi-die assembly (dies shown side by side).</summary>
    public bool IsAssemblyRoot =>
        !_groups.IsInGroupEditMode && DieAssembly.IsAssembly(_components.Select(c => c.Component));

    /// <summary>The die groups at the root, empty inside a die or in a single-die design.</summary>
    public IReadOnlyList<ComponentGroup> RootDies =>
        _groups.IsInGroupEditMode
            ? Array.Empty<ComponentGroup>()
            : DieAssembly.DiesOf(_components.Select(c => c.Component));

    /// <summary>
    /// Records the single-die chip size and, when the root single-die scope is active,
    /// applies it to placement and routing.
    /// </summary>
    public void SetRootChipSize(double widthMicrometers, double heightMicrometers)
    {
        _rootChipWidth = widthMicrometers;
        _rootChipHeight = heightMicrometers;
        _placementHoldsRootChip = false;
        ApplyScopeBounds();
    }

    /// <summary>The rectangle that bounds placement and routing in the current scope.</summary>
    public DieOutline CurrentBounds() => ScopeBounds().Bounds;

    private (DieOutline Bounds, bool IsRootChip) ScopeBounds()
    {
        if (ActiveDie is { } die)
            return (DieAssembly.OutlineOf(die), false);
        if (_groups.IsInGroupEditMode)
            return (RootChipOutline(), true);
        var carrier = DieAssembly.CarrierOutline(RootDies);
        return carrier is { } outline
            ? (new DieOutline(
                outline.X - CarrierMarginMicrometers,
                outline.Y - CarrierMarginMicrometers,
                outline.Width + 2 * CarrierMarginMicrometers,
                outline.Height + 2 * CarrierMarginMicrometers), false)
            : (RootChipOutline(), true);
    }

    /// <summary>Applies <see cref="CurrentBounds"/> to placement and, optionally, the A* grid.</summary>
    public void ApplyScopeBounds(bool reinitializeRouting = true)
    {
        var bounds = RoutingBounds(ApplyPlacementBounds());
        // At the assembly root a waveguide may only run on a die, never across the carrier.
        _routing.SetAllowedRoutingRegions(RoutingRegions());
        if (reinitializeRouting)
            _routing.InitializeAStarRouting(bounds.X, bounds.Y, bounds.Right, bounds.Bottom);
    }

    /// <summary>
    /// The routing grid rebuild still running after <see cref="ApplyScopeBoundsInBackground"/>
    /// (completed when none is pending).
    /// </summary>
    public Task PendingGridRebuild { get; private set; } = Task.CompletedTask;

    private int _boundsDeferralDepth;
    private TaskCompletionSource? _deferredBounds;
    private DocumentOperation? _boundsOperation;
    private ICommitPermission? _boundsPermission;

    /// <summary>Admits a requested grid rebuild only after a synchronous geometry transaction completes.</summary>
    internal BoundsDeferral DeferScopeBoundsUpdates(DocumentOperation? operation = null, ICommitPermission? permission = null)
    {
        if (_boundsDeferralDepth == 0)
        {
            _boundsOperation = operation;
            _boundsPermission = permission;
        }
        _boundsDeferralDepth++;
        return new BoundsDeferral(this);
    }

    internal sealed class BoundsDeferral(DieScopeService owner) : IDisposable
    {
        private DieScopeService? _owner = owner;
        internal Task Completion { get; private set; } = Task.CompletedTask;
        public void Dispose()
        {
            var current = Interlocked.Exchange(ref _owner, null);
            if (current == null) return;
            Completion = current._deferredBounds?.Task ?? Task.CompletedTask;
            if (--current._boundsDeferralDepth != 0) return;
            var completion = current._deferredBounds;
            var operation = current._boundsOperation;
            var permission = current._boundsPermission;
            current._deferredBounds = null;
            current._boundsOperation = null;
            current._boundsPermission = null;
            if (completion == null) return;
            _ = current.CompleteDeferredBoundsAsync(completion, operation, permission);
            current.PendingGridRebuild = completion.Task;
        }
    }

    private async Task CompleteDeferredBoundsAsync(TaskCompletionSource completion,
        DocumentOperation? operation, ICommitPermission? permission)
    {
        try
        {
            DieOutline bounds = default;
            List<(double X, double Y, double Width, double Height)>? regions = null;
            void CaptureBounds()
            {
                void Capture() { bounds = RoutingBounds(ApplyPlacementBounds()); regions = RoutingRegions(); }
                if (operation == null) Capture();
                else if (!operation.TryPublish(Capture)) throw new OperationCanceledException("The bounds edit no longer owns this document.");
            }
            if (permission == null) CaptureBounds(); else permission.Commit(CaptureBounds);
            await _routing.ReinitializeAStarRoutingInBackgroundAsync(
                bounds.X, bounds.Y, bounds.Right, bounds.Bottom, regions, operation, permission);
            completion.TrySetResult();
        }
        catch (OperationCanceledException error) { completion.TrySetCanceled(error.CancellationToken); }
        catch (Exception error) { completion.TrySetException(error); }
    }

    /// <summary>
    /// Like <see cref="ApplyScopeBounds"/>, but only the placement bounds change right away; the
    /// routing regions and A* grid are rebuilt off the UI thread. Used after a die move, where a
    /// synchronous rebuild of the carrier grid stalled the drop for a second or more.
    /// </summary>
    public Task ApplyScopeBoundsInBackground()
    {
        if (_boundsDeferralDepth > 0)
        {
            _deferredBounds ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return PendingGridRebuild = _deferredBounds.Task;
        }
        var bounds = RoutingBounds(ApplyPlacementBounds());
        PendingGridRebuild = _routing.ReinitializeAStarRoutingInBackgroundAsync(
            bounds.X, bounds.Y, bounds.Right, bounds.Bottom, RoutingRegions());
        return PendingGridRebuild;
    }

    private DieOutline ApplyPlacementBounds()
    {
        if (_placementHoldsRootChip)
        {
            _rootChipWidth = _placement.ChipMaxX;
            _rootChipHeight = _placement.ChipMaxY;
        }
        var (bounds, isRootChip) = ScopeBounds();
        _placementHoldsRootChip = isRootChip;
        _placement.ChipMinX = bounds.X;
        _placement.ChipMinY = bounds.Y;
        _placement.ChipMaxX = bounds.Right;
        _placement.ChipMaxY = bounds.Bottom;
        return bounds;
    }

    /// <summary>
    /// The routing grid rectangle for <paramref name="scope"/>: inside an ordinary group (no die)
    /// the scope also grows to cover the group's content, since the grid must hold every pin
    /// it routes from even when the group sits outside the chip rectangle.
    /// </summary>
    private DieOutline RoutingBounds(DieOutline scope)
    {
        if (!_groups.IsInGroupEditMode || ActiveDie != null || _components.Count == 0)
            return scope;
        var parts = _components.Select(c => c.Component).ToList();
        double minX = Math.Min(scope.X, parts.Min(p => p.PhysicalX) - GroupContentMarginMicrometers);
        double minY = Math.Min(scope.Y, parts.Min(p => p.PhysicalY) - GroupContentMarginMicrometers);
        double maxX = Math.Max(scope.Right,
            parts.Max(p => p.PhysicalX + p.WidthMicrometers) + GroupContentMarginMicrometers);
        double maxY = Math.Max(scope.Bottom,
            parts.Max(p => p.PhysicalY + p.HeightMicrometers) + GroupContentMarginMicrometers);
        return new DieOutline(minX, minY, maxX - minX, maxY - minY);
    }

    private List<(double X, double Y, double Width, double Height)>? RoutingRegions() =>
        IsAssemblyRoot
            ? RootDies.Select(DieAssembly.OutlineOf).Select(o => (o.X, o.Y, o.Width, o.Height)).ToList()
            : null;

    private DieOutline RootChipOutline() => new(0, 0, _rootChipWidth, _rootChipHeight);
}

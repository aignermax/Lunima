using System.Collections.Immutable;
using CAP_Core.Routing;
using CAP_Core.Routing.AStarPathfinder;

namespace CAP_Core.Components.Connections;

/// <summary>
/// Targeted rip-up-and-reroute repair for contention-blocked wires, run once after the
/// normal routing passes (issue #1276). The ordering cascade optimizes globally — every
/// permutation re-routes the whole design, so a locally fixable conflict can survive all
/// of them. This pass works locally instead: for a blocked wire whose failure is
/// <see cref="RoutingFailureReason.Contention"/> it rips up only the few routed siblings
/// the wire crosses or crowds at grid resolution, routes the blocked wire first, then
/// re-routes the ripped-up ones. The result is accepted only when the blocked count strictly decreases
/// and no crossing involving a touched wire remains; otherwise the previous routes are restored exactly, so
/// the pass can never make a design worse. Endpoint-blocked wires (a pin sealed by a
/// component footprint) and frozen/manual routes are never touched — no wire ordering
/// can free a footprint, and manual edits are sacred.
/// <para>
/// The budget is hard and deterministic: every route of every attempt charges its A* node
/// expansions to one pass budget, and an attempt routes on that budget's token, so one
/// stubborn in-flight A* search cannot overrun the pass — a budget-cut attempt is restored
/// exactly and the caller's own token stays uncancelled.
/// And an attempt that failed once is not repeated verbatim: its fingerprint (blocked
/// wire, ripped-up siblings, and obstacle scene) is remembered, and an identical
/// attempt is skipped on later passes until the scene changes.
/// </para>
/// </summary>
internal sealed class ContentionRepairService
{
    private readonly WaveguideRouter _router;
    private readonly object _connectionsSync;
    private readonly Func<List<WaveguideConnection>> _snapshotConnections;
    private readonly Func<WaveguideConnection, double> _obstacleWidth;
    private readonly Func<WaveguideConnection, bool> _isCrossingParticipant;

    // Queries preserve the manager's synchronized snapshot boundary and current process settings
    // without giving the repair service access to unrelated connection-manager responsibilities.
    internal ContentionRepairService(WaveguideRouter router, Func<List<WaveguideConnection>> snapshotConnections,
        Func<WaveguideConnection, double> obstacleWidth, Func<WaveguideConnection, bool> isCrossingParticipant,
        object? connectionsSync = null)
    {
        _router = router;
        _connectionsSync = connectionsSync ?? new object();
        _snapshotConnections = snapshotConnections;
        _obstacleWidth = obstacleWidth;
        _isCrossingParticipant = isCrossingParticipant;
    }

    /// <summary>Maximum routed siblings one repair attempt rips up alongside the blocked wire.</summary>
    private const int MaxContentionRipUpSiblings = 3;

    // Candidate discovery and scene hashing do not spend A* expansions.
    private const int MaxContentionRepairAttemptsPerPass = 8;

    /// <summary>
    /// Fingerprints of attempts that failed in this manager. An identical attempt (same
    /// blocked wire, ripped-up siblings, and obstacle scene) is skipped on later passes
    /// until geometry changes or an accepted repair changes occupancy.
    /// </summary>
    private readonly HashSet<ContentionRepairAttemptKey> _knownFailedAttempts = new();

    internal readonly record struct Failure(Guid BlockedId, ImmutableArray<Guid> SiblingIds, int PinPositionHash);

    internal ImmutableArray<Failure> CaptureFailures() =>
        _knownFailedAttempts.Select(key => key.Capture()).ToImmutableArray();

    internal void RestoreFailures(IEnumerable<Failure> failures)
    {
        _knownFailedAttempts.Clear();
        foreach (var failure in failures) _knownFailedAttempts.Add(ContentionRepairAttemptKey.Restore(failure));
    }

    /// <summary>
    /// Default for <see cref="WorkBudget"/>: two worst-case wires, so the Register 2-bit pass
    /// (8.2 M expansions) still ends unchanged in 5.9 s and any pass stops near 8.6 s at its
    /// 1.4 M expansions/s, below the former 10 s wall-clock budget.
    /// </summary>
    internal const long DefaultWorkBudget = 2 * WaveguideRouter.DefaultMaxRouteNodesExpanded;

    /// <summary>
    /// Work budget of one repair pass, in A* node expansions summed over every route of every
    /// attempt (one <see cref="RouteWorkBudget"/> the router charges next to each route's own
    /// budget). Checked before every attempt, and enforced INSIDE one: once spent, the in-flight
    /// route stops as if cancelled and the attempt is restored (<see cref="TryRepairWire"/>).
    /// An attempt that spends the budget's last expansion counts as cut short too: the route
    /// that spent it may have stopped because of it. Counting expansions instead of time
    /// makes the pass repair the same wires on every machine.
    /// </summary>
    internal long WorkBudget { get; set; } = DefaultWorkBudget;

    /// <summary>
    /// Node expansions the last pass charged to its budget. Diagnostic hook for tests and
    /// calibration.
    /// </summary>
    internal long NodesExpanded { get; set; }

    /// <summary>
    /// Number of rip-up-and-reroute attempts the last <c>RecalculateAllTransmissions</c>
    /// pass ran. Diagnostic hook for tests and telemetry.
    /// </summary>
    internal int AttemptCount { get; set; }

    /// <summary>
    /// Number of attempts the last pass accepted (blocked count strictly decreased without
    /// a new crossing). Diagnostic hook for tests and telemetry.
    /// </summary>
    internal int AcceptCount { get; set; }

    /// <summary>
    /// Runs the bounded repair pass over every contention-blocked wire. Must be called
    /// after <c>MarkUnresolvedSiblingCrossings</c> so crossing-stamped wires carry
    /// their contention classification.
    /// </summary>
    internal void Run(bool useSequentialRouting, CancellationToken cancellationToken = default)
    {
        var grid = _router.PathfindingGrid;
        if (!useSequentialRouting || grid == null)
            return;

        AttemptCount = 0;
        AcceptCount = 0;
        using var budget = new RouteWorkBudget(WorkBudget, cancellationToken);
        RunAttempts(grid, budget, cancellationToken);
        NodesExpanded = budget.NodesExpanded;
    }

    /// <summary>Retries cheapest conflicts until no strict improvement remains or the work budget expires.</summary>
    private void RunAttempts(PathfindingGrid grid, RouteWorkBudget budget, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || budget.IsExhausted) return;
        List<WaveguideConnection> all;
        lock (_connectionsSync)
        {
            all = _snapshotConnections();
            foreach (var failed in all.Where(c => c.IsBlockedFallback))
                grid.RemoveWaveguideObstacle(failed.Id);
        }

        bool improved;
        do
        {
            if (AttemptCount >= MaxContentionRepairAttemptsPerPass
                || cancellationToken.IsCancellationRequested || budget.IsExhausted) return;
            all = _snapshotConnections();
            improved = false;
            int sceneHash = ObstacleSceneHash(grid, all);
            var candidates = all.Where(IsContentionRepairCandidate)
                .Select(blocked => (Blocked: blocked, Siblings: BreakoutClusterSiblings(blocked, all)
                    .Concat(FindConflictingSiblings(blocked, all)).Distinct()
                    .Take(MaxContentionRipUpSiblings).ToList()))
                .OrderBy(item => item.Siblings.Count)
                .ThenBy(item => item.Blocked.PathLengthMicrometers).ToList();
            foreach (var (blocked, siblings) in candidates)
            {
                if (AttemptCount >= MaxContentionRepairAttemptsPerPass
                    || cancellationToken.IsCancellationRequested || budget.IsExhausted)
                    return;
                if (!IsContentionRepairCandidate(blocked))
                    continue;
                var attemptKey = ContentionRepairAttemptKey.For(blocked, siblings, sceneHash);
                if (!_knownFailedAttempts.Add(attemptKey))
                    continue;
                AttemptCount++;
                if (!TryRepairWire(blocked, siblings, grid, budget, cancellationToken))
                {
                    if (budget.IsExhausted || cancellationToken.IsCancellationRequested)
                        _knownFailedAttempts.Remove(attemptKey);
                    continue;
                }
                AcceptCount++;
                improved = true;
                // A changed occupancy can free an earlier failed corridor without moving its pins.
                _knownFailedAttempts.Clear();
                break;
            }
        } while (improved);
    }

    private static int ObstacleSceneHash(PathfindingGrid grid, List<WaveguideConnection> all)
    {
        var hash = new HashCode();
        foreach (var component in grid.SnapshotObstacleComponents().OrderBy(c => c.Id))
        {
            hash.Add(component.Id);
            hash.Add(component.PhysicalX);
            hash.Add(component.PhysicalY);
            hash.Add(component.WidthMicrometers);
            hash.Add(component.HeightMicrometers);
            hash.Add(component.RotationDegrees);
        }
        foreach (var wire in all.OrderBy(c => c.Id))
        {
            hash.Add(wire.Id);
            hash.Add(wire.StartPin.GetAbsolutePosition());
            hash.Add(wire.EndPin.GetAbsolutePosition());
            hash.Add(wire.IsBlockedFallback);
            if (wire.RoutedPath is { IsBlockedFallback: false } path)
                foreach (var segment in path.Segments)
                {
                    hash.Add(segment.StartPoint);
                    hash.Add(segment.EndPoint);
                    hash.Add(PathSegmentBounds.Of(segment));
                }
        }
        return hash.ToHashCode();
    }

    /// <summary>
    /// One repair attempt: rip up the blocked wire and its nearest crossing siblings,
    /// route the blocked wire first, re-route the siblings, and keep the result only on
    /// a strict improvement. Returns true when the attempt was accepted.
    /// <para>
    /// Every route of the attempt charges <paramref name="passBudget"/>, and the attempt routes
    /// on its token (linked to the caller's token): once the pass budget is spent, the in-flight
    /// A* search stops instead of overrunning it. A budget-cut (or caller-cancelled) attempt is
    /// restored exactly; the caller's token itself is never cancelled by the budget — only the
    /// budget's own token fires.
    /// </para>
    /// </summary>
    internal bool TryRepairWire(
        WaveguideConnection blocked,
        List<WaveguideConnection> siblings,
        PathfindingGrid grid,
        RouteWorkBudget passBudget,
        CancellationToken cancellationToken)
    {
        var all = _snapshotConnections();
        var touched = new List<WaveguideConnection> { blocked };
        touched.AddRange(siblings);
        if (touched.Any(c => !all.Contains(c))) return false;
        int blockedBefore = touched.Count(c => c.IsBlockedFallback);
        var saved = touched.ToDictionary(c => c, c => c.RoutedPath!.DeepCopy());

        foreach (var connection in touched)
            if (!UpdateLiveObstacle(connection, () => grid.RemoveWaveguideObstacle(connection.Id)))
            {
                RestoreRoutes(touched, saved, grid);
                return false;
            }

        bool completed;
        using (_router.ChargeRoutesTo(passBudget))
            completed = RouteTouched(touched, grid, passBudget.Token);

        all = _snapshotConnections();
        int crossingsAfter = CountCrossingsInvolving(touched, all);
        bool accept = completed
            && !cancellationToken.IsCancellationRequested
            && touched.All(c => all.Contains(c) && c.IsPathValid)
            && touched.Count(c => c.IsBlockedFallback) < blockedBefore
            // Remaining crossings must not lose their blocked stamp after recalculation.
            && crossingsAfter == 0;
        if (!accept)
        {
            RestoreRoutes(touched, saved, grid);
            return false;
        }

        foreach (var connection in touched.Where(c => c.IsBlockedFallback))
            UpdateLiveObstacle(connection, () => grid.RemoveWaveguideObstacle(connection.Id));
        return true;
    }

    /// <summary>
    /// Routes the blocked wire first, then the ripped-up siblings, registering each valid
    /// result as a grid obstacle. False when the attempt token (caller cancellation OR the
    /// spent pass budget) cut the attempt short — the attempt must then be restored,
    /// because an un-rerouted sibling would be missing from the obstacle grid and a
    /// cancelled route's fallback geometry is not a repair result.
    /// </summary>
    private bool RouteTouched(
        List<WaveguideConnection> touched,
        PathfindingGrid grid,
        CancellationToken attemptToken)
    {
        foreach (var connection in touched)
        {
            if (attemptToken.IsCancellationRequested || !_snapshotConnections().Contains(connection))
                return false;
            connection.RecalculateTransmission(_router, cancellationToken: attemptToken);
            if (attemptToken.IsCancellationRequested || !_snapshotConnections().Contains(connection))
                return false;
            if (connection.IsPathValid && connection.RoutedPath != null)
            {
                if (!UpdateLiveObstacle(connection, () => grid.AddWaveguideObstacle(
                    connection.Id, connection.RoutedPath, _obstacleWidth(connection))))
                    return false;
            }
        }
        return true;
    }

    /// <summary>Puts back the exact pre-attempt geometry and its grid registration.</summary>
    private void RestoreRoutes(
        List<WaveguideConnection> touched,
        Dictionary<WaveguideConnection, RoutedPath> saved,
        PathfindingGrid grid)
    {
        foreach (var connection in touched)
        {
            lock (_connectionsSync)
            {
                var live = _snapshotConnections();
                if (!live.Contains(connection))
                {
                    if (!live.Any(c => c.Id == connection.Id))
                        grid.RemoveWaveguideObstacle(connection.Id);
                    continue;
                }
                connection.ReplaceRoutedPath(saved[connection]);
                grid.AddWaveguideObstacle(
                    connection.Id, connection.RoutedPath!, _obstacleWidth(connection));
            }
        }
    }

    private bool UpdateLiveObstacle(WaveguideConnection connection, Action update)
    {
        lock (_connectionsSync)
        {
            if (!_snapshotConnections().Contains(connection)) return false;
            update();
            return true;
        }
    }

    /// <summary>
    /// Counts proper crossings of every routed pair that involves at least one touched
    /// connection. Pairs of untouched connections cannot change during an attempt, so
    /// comparing this count before and after answers "did a new crossing appear".
    /// </summary>
    private static int CountCrossingsInvolving(
        List<WaveguideConnection> touched, List<WaveguideConnection> all)
    {
        int crossings = 0;
        var counted = new HashSet<(Guid, Guid)>();
        foreach (var connection in touched)
        {
            if (connection.RoutedPath == null || !connection.IsPathValid || connection.IsBlockedFallback)
                continue;
            foreach (var other in all)
            {
                if (ReferenceEquals(other, connection) || other.RoutedPath == null || !other.IsPathValid || other.IsBlockedFallback)
                    continue;
                var pair = connection.Id.CompareTo(other.Id) < 0
                    ? (connection.Id, other.Id)
                    : (other.Id, connection.Id);
                if (!counted.Add(pair))
                    continue;
                if (PathIntersectionDetector.Crosses(connection.RoutedPath, other.RoutedPath))
                    crossings++;
            }
        }
        return crossings;
    }

    /// <summary>
    /// A wire the repair pass may work on: an unfrozen AUTO route that is blocked by
    /// contention. Frozen/manual routes and crossing sub-connections (whose geometry is
    /// owned by the crossing record) are never touched.
    /// </summary>
    private bool IsContentionRepairCandidate(WaveguideConnection connection) =>
        connection.Type == WaveguideType.Auto
        && !connection.IsRouteFrozen
        && !connection.IsCrossChipletFacetLink
        && connection.RoutedPath is { IsBlockedFallback: true,
            FailureReason: RoutingFailureReason.Contention or RoutingFailureReason.Unknown }
        && connection.IsPathValid
        && !_isCrossingParticipant(connection);

    /// <summary>An unfrozen AUTO route with valid geometry the attempt may rip up and re-route.</summary>
    private bool IsReroutableSibling(WaveguideConnection connection) =>
        connection.Type == WaveguideType.Auto
        && !connection.IsRouteFrozen
        && !connection.IsCrossChipletFacetLink
        && connection.RoutedPath is { IsBlockedFallback: false, IsPlaceholderGeometry: false }
        && connection.IsPathValid
        && !_isCrossingParticipant(connection);

    /// <summary>
    /// The re-routable wires on the other pins of the blocked wire's breakout clusters: the
    /// wire that took the room is usually one of them, and only re-routing them through
    /// their own breakouts gives every wire of the cluster its lane.
    /// </summary>
    private List<WaveguideConnection> BreakoutClusterSiblings(
        WaveguideConnection blocked, List<WaveguideConnection> all)
    {
        var clusterPins = new[] { blocked.StartPin, blocked.EndPin }
            .Where(p => p != null && _router.PinBreakoutPlans.ContainsKey(p))
            .SelectMany(p => _router.PinBreakoutPlans[p].Cluster.Pins)
            .ToHashSet();
        clusterPins.Remove(blocked.StartPin);
        clusterPins.Remove(blocked.EndPin);
        if (clusterPins.Count == 0) return new List<WaveguideConnection>();
        return all
            .Where(c => !ReferenceEquals(c, blocked) && IsReroutableSibling(c))
            .Where(c => clusterPins.Contains(c.StartPin) || clusterPins.Contains(c.EndPin))
            .ToList();
    }

    /// <summary>
    /// The up-to-<see cref="MaxContentionRipUpSiblings"/> re-routable siblings the blocked
    /// wire conflicts with, nearest first. A conflict is not only a proper crossing: a
    /// sibling whose centerline passes within both obstacle half-bands plus one grid cell
    /// plus the minimum spacing crowds the blocked wire's channel at grid resolution —
    /// the sub-cell contention the rasterized grid reports as blocked although the two
    /// geometries never touch. Distant siblings are skipped on inflated bounds before the
    /// exact polyline distance is computed.
    /// </summary>
    private List<WaveguideConnection> FindConflictingSiblings(
        WaveguideConnection blocked, List<WaveguideConnection> all)
    {
        var blockedBounds = PathBounds(blocked.RoutedPath!);
        var candidates = new List<(WaveguideConnection Connection, double Distance)>();
        foreach (var sibling in all)
        {
            if (ReferenceEquals(sibling, blocked) || !IsReroutableSibling(sibling))
                continue;
            double conflictDistance = ConflictDistanceMicrometers(blocked, sibling);
            if (!BoundsOverlap(Inflate(blockedBounds, conflictDistance), PathBounds(sibling.RoutedPath!)))
                continue;
            double distance = PathIntersectionDetector.MinimumDistance(
                blocked.RoutedPath!, sibling.RoutedPath!);
            if (distance < conflictDistance)
                candidates.Add((sibling, distance));
        }
        return candidates
            .OrderBy(c => c.Distance)
            .Take(MaxContentionRipUpSiblings)
            .Select(c => c.Connection)
            .ToList();
    }

    /// <summary>
    /// Centerline distance below which two wires conflict at grid resolution: each side's
    /// registered obstacle half-band, one pathfinding cell (the rasterization quantum that
    /// decides whether a free lane fits between the bands), and the minimum waveguide
    /// spacing a new route must keep.
    /// </summary>
    private double ConflictDistanceMicrometers(WaveguideConnection first, WaveguideConnection second) =>
        (_obstacleWidth(first) + _obstacleWidth(second)) / 2
        + _router.AStarCellSize
        + _router.MinWaveguideSpacingMicrometers;

    private static (double MinX, double MinY, double MaxX, double MaxY) PathBounds(RoutedPath path)
    {
        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;
        foreach (var segment in path.Segments)
        {
            var bounds = PathSegmentBounds.Of(segment);
            minX = Math.Min(minX, bounds.MinX);
            minY = Math.Min(minY, bounds.MinY);
            maxX = Math.Max(maxX, bounds.MaxX);
            maxY = Math.Max(maxY, bounds.MaxY);
        }
        return (minX, minY, maxX, maxY);
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) Inflate(
        (double MinX, double MinY, double MaxX, double MaxY) bounds, double padding) =>
        (bounds.MinX - padding, bounds.MinY - padding, bounds.MaxX + padding, bounds.MaxY + padding);

    private static bool BoundsOverlap(
        (double MinX, double MinY, double MaxX, double MaxY) first,
        (double MinX, double MinY, double MaxX, double MaxY) second) =>
        first.MinX <= second.MaxX && first.MaxX >= second.MinX
        && first.MinY <= second.MaxY && first.MaxY >= second.MinY;

    /// <summary>
    /// Fingerprint of one repair attempt: the blocked wire's id, the ripped-up siblings'
    /// ids (order-independent), and a quantization of every involved pin position. Two
    /// passes over an unchanged design produce the same fingerprint, so a known failure is
    /// skipped; moving any involved component changes its pins' positions and thereby the
    /// fingerprint, which re-enables the attempt. Route GEOMETRY is deliberately not part
    /// of the key: the re-routes inside an attempt must not wash a failure out of memory.
    /// </summary>
    private readonly struct ContentionRepairAttemptKey : IEquatable<ContentionRepairAttemptKey>
    {
        /// <summary>
        /// Pin positions are quantized to this grid, so sub-quantum float noise in the
        /// pin math cannot fragment an otherwise identical attempt into different keys.
        /// </summary>
        private const double PositionQuantumMicrometers = 0.5;

        private readonly Guid _blockedId;
        private readonly Guid[] _siblingIds;
        private readonly int _pinPositionHash;

        private ContentionRepairAttemptKey(Guid blockedId, Guid[] siblingIds, int pinPositionHash)
        {
            _blockedId = blockedId;
            _siblingIds = siblingIds;
            _pinPositionHash = pinPositionHash;
        }

        internal Failure Capture() => new(_blockedId, _siblingIds.ToImmutableArray(), _pinPositionHash);
        internal static ContentionRepairAttemptKey Restore(Failure value) =>
            new(value.BlockedId, value.SiblingIds.ToArray(), value.PinPositionHash);

        /// <summary>Builds the fingerprint of an attempt over <paramref name="blocked"/> and its siblings.</summary>
        public static ContentionRepairAttemptKey For(
            WaveguideConnection blocked, List<WaveguideConnection> siblings, int sceneHash)
        {
            var ordered = siblings.OrderBy(s => s.Id).ToArray();
            var hash = new HashCode();
            hash.Add(sceneHash);
            AddPinPositions(ref hash, blocked);
            foreach (var sibling in ordered)
                AddPinPositions(ref hash, sibling);
            return new ContentionRepairAttemptKey(
                blocked.Id, ordered.Select(s => s.Id).ToArray(), hash.ToHashCode());

            static void AddPinPositions(ref HashCode hash, WaveguideConnection connection)
            {
                var (startX, startY) = connection.StartPin.GetAbsolutePosition();
                var (endX, endY) = connection.EndPin.GetAbsolutePosition();
                hash.Add(Quantize(startX));
                hash.Add(Quantize(startY));
                hash.Add(Quantize(endX));
                hash.Add(Quantize(endY));
            }

            static long Quantize(double micrometers) =>
                (long)Math.Round(micrometers / PositionQuantumMicrometers);
        }

        public bool Equals(ContentionRepairAttemptKey other) =>
            _blockedId == other._blockedId
            && _pinPositionHash == other._pinPositionHash
            && _siblingIds.SequenceEqual(other._siblingIds);

        public override bool Equals(object? obj) =>
            obj is ContentionRepairAttemptKey other && Equals(other);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_blockedId);
            hash.Add(_pinPositionHash);
            foreach (var id in _siblingIds)
                hash.Add(id);
            return hash.ToHashCode();
        }
    }
}

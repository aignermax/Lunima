using System.Numerics;
using CAP_Core.Routing;
using CAP_Core.Routing.CrossingInsertion;
using CAP_Core.Components.Core;

namespace CAP_Core.Components.Connections;

public partial class WaveguideConnectionManager
{
    private readonly WaveguideRouter _router;

    /// <summary>
    /// Initializes a new instance of <see cref="WaveguideConnectionManager"/> with the given router.
    /// </summary>
    /// <param name="router">The waveguide router used for path calculation and obstacle management.</param>
    public WaveguideConnectionManager(WaveguideRouter router)
    {
        _router = router;
        _contentionRepair = new(router, SnapshotConnections, ObstacleWidthFor, IsCrossingParticipant);
    }

    public List<WaveguideConnection> Connections { get; } = new();

    /// <summary>
    /// Guards <see cref="Connections"/> against the routing race (round-5 review [3]):
    /// UI-thread commands (ungroup, group-edit, undo/redo) mutate the list while a
    /// fire-and-forget routing pass enumerates it on a Task.Run thread — a plain List
    /// enumeration then throws "Collection was modified" and the pass dies with an
    /// unobserved exception. Cancel-and-await before mutating is NOT an option: the
    /// commands are synchronous (IUndoableCommand.Execute) and the routing semaphore is
    /// released on a UI-thread continuation, so blocking the UI thread would deadlock.
    /// Smallest robust fix: every mutation of the list takes this lock, and the routing
    /// passes enumerate a snapshot taken under it. A pass may then work on a momentarily
    /// stale set — harmless, because every mutating command ends with
    /// RecalculateRoutesAsync, which cancels the stale pass and starts a fresh one.
    /// </summary>
    private readonly object _connectionsSync = new();

    /// <summary>
    /// Guards structural mutations of <see cref="Connections"/> that happen on the
    /// routing thread (crossing insertion / dissolution) against UI-thread consumers
    /// that enumerate the list (S-matrix building, save, drop). Aliases the mutation
    /// lock so the crossing pass and the UI commands share ONE lock object.
    /// </summary>
    public object SyncRoot => _connectionsSync;

    /// <summary>Copy of <see cref="Connections"/> taken under the mutation lock.</summary>
    private List<WaveguideConnection> SnapshotConnections()
    {
        lock (_connectionsSync)
        {
            return Connections.ToList();
        }
    }

    /// <summary>
    /// Default propagation loss applied to new connections (dB/cm).
    /// Default: 0.5 dB/cm (high-quality strip waveguide)
    /// </summary>
    public double DefaultPropagationLossDbPerCm { get; set; } = 0.5;

    /// <summary>
    /// Opt-in coherent propagation-phase mode for top-level routed waveguide
    /// connections (issue #1319). When true, the S-matrix transfer of every optical
    /// routed connection carries the propagation phase exp(-i·2π·n_eff(λ)·L/λ) on top
    /// of the loss-only amplitude, so routed-path length differences (e.g. an MZI arm
    /// meander) produce interference. Default false: every existing design, golden
    /// file and logic truth table is unaffected. Frozen paths inside ComponentGroups
    /// are deliberately not phase-aware yet. This flag is the future anchor for a UI
    /// toggle and .lun persistence; it lives here because this manager is shared by
    /// the canvas and every simulation grid built from it.
    /// </summary>
    public bool EnableCoherentPropagationPhase { get; set; } = false;

    /// <summary>
    /// Flat extra bend loss (dB per 90°) applied to new connections on top of their
    /// radius-dependent <see cref="WaveguideConnection.BendLoss"/> model. Default 0.
    /// </summary>
    public double DefaultExcessBendLossDbPer90Deg { get; set; }

    /// <summary>
    /// Whether to use sequential routing with waveguide collision avoidance.
    /// When enabled, already-routed waveguides are marked as obstacles for subsequent routes.
    /// </summary>
    public bool UseSequentialRouting { get; set; } = true;

    /// <summary>
    /// Waveguide width for collision detection (in micrometers).
    /// This is the waveguide core width plus minimum spacing on each side.
    /// Typical: 0.5µm core + 2µm clearance on each side = ~4.5µm total.
    /// </summary>
    public double WaveguideWidthMicrometers { get; set; } = 4.0;

    /// <summary>
    /// Metal trace width for collision detection (in micrometers), sourced from the
    /// active process metal cross-section (<c>MetalRoutingSpec.TraceWidthMicrometers</c>,
    /// issue #854). Electrical connections register grid obstacles at this width instead
    /// of the optical <see cref="WaveguideWidthMicrometers"/> — thick RF traces would
    /// otherwise be under-padded and siblings could route into them.
    /// </summary>
    public double MetalTraceWidthMicrometers { get; set; } =
        CAP_Core.Routing.MetalRouting.MetalRoutingSpec.DefaultTraceWidthMicrometers;

    /// <summary>
    /// Obstacle registration width for a connection: the metal trace width for
    /// electrical connections, the waveguide width otherwise.
    /// </summary>
    public double ObstacleWidthFor(WaveguideConnection connection) =>
        connection.IsElectrical ? MetalTraceWidthMicrometers : WaveguideWidthMicrometers;

    /// <summary>
    /// Optional adaptive crossing-insertion service. When set, a crossing pass runs
    /// after every routing pass and detours may be replaced by real PDK crossing
    /// components (see <see cref="CrossingInsertionService"/>). Null (default) keeps
    /// the classic avoid-only behavior.
    /// </summary>
    public CrossingInsertionService? CrossingInsertion { get; set; }

    /// <summary>Re-entrancy guard: sub-connection recalcs must not trigger nested crossing passes.</summary>
    private bool _isCrossingPassRunning;

    private static void ValidatePlanarEndpoints(PhysicalPin startPin, PhysicalPin endPin)
    {
        if (startPin?.IsPlanarRoutable == false || endPin?.IsPlanarRoutable == false)
            throw new InvalidOperationException("Vertical fiber ports cannot connect to planar waveguides.");
    }

    public WaveguideConnection AddConnection(PhysicalPin startPin, PhysicalPin endPin)
    {
        ValidatePlanarEndpoints(startPin, endPin);
        NoteWireSetChanged();
        var connection = new WaveguideConnection
        {
            StartPin = startPin,
            EndPin = endPin,
            PropagationLossDbPerCm = DefaultPropagationLossDbPerCm,
            ExcessBendLossDbPer90Deg = DefaultExcessBendLossDbPer90Deg,
            BendLoss = ResolveBendLoss(startPin, endPin),
            DispersionModel = ResolveWaveguideDispersion(startPin, endPin)
        };
        lock (_connectionsSync)
        {
            Connections.Add(connection);
        }

        // Recalculate ALL connections sequentially so the new one avoids existing waveguides
        // and existing ones are properly registered in the grid
        RecalculateAllTransmissions();

        return connection;
    }

    /// <summary>
    /// Adds a connection with a pre-computed cached route, bypassing A* routing.
    /// Registers the cached route as an obstacle in the pathfinding grid.
    /// Used when loading designs with cached route data.
    /// </summary>
    /// <param name="startPin">Start pin of the connection.</param>
    /// <param name="endPin">End pin of the connection.</param>
    /// <param name="cachedPath">The route to restore instead of routing.</param>
    /// <param name="connectionId">
    /// Identity to give the connection before its obstacle is registered, so the grid
    /// obstacle stays keyed to the connection's persisted Id; a fresh Id when null.
    /// </param>
    public WaveguideConnection AddConnectionWithCachedRoute(
        PhysicalPin startPin,
        PhysicalPin endPin,
        RoutedPath cachedPath,
        Guid? connectionId = null)
    {
        ValidatePlanarEndpoints(startPin, endPin);
        var connection = new WaveguideConnection
        {
            StartPin = startPin,
            EndPin = endPin,
            PropagationLossDbPerCm = DefaultPropagationLossDbPerCm,
            ExcessBendLossDbPer90Deg = DefaultExcessBendLossDbPer90Deg,
            BendLoss = ResolveBendLoss(startPin, endPin),
            DispersionModel = ResolveWaveguideDispersion(startPin, endPin)
        };

        if (connectionId.HasValue)
            connection.Id = connectionId.Value;
        connection.RestoreCachedPath(cachedPath);
        // The .lun format persists the blocked flag but not the reason — classify the
        // restored blocked fallback so the design checks can say why the wire is blocked.
        if (cachedPath.IsBlockedFallback && cachedPath.FailureReason == RoutingFailureReason.None)
            cachedPath.FailureReason = _router.ClassifyRestoredBlockedFallback(startPin, endPin);
        lock (_connectionsSync)
        {
            Connections.Add(connection);
        }

        // Register cached route as obstacle for future routing
        var router = _router;
        if (UseSequentialRouting && router.PathfindingGrid != null &&
            connection.IsPathValid && connection.RoutedPath != null)
        {
            router.PathfindingGrid.AddWaveguideObstacle(
                connection.Id,
                connection.RoutedPath.Segments,
                ObstacleWidthFor(connection));
        }

        return connection;
    }

    /// <summary>
    /// Resolves the waveguide dispersion model a new connection between the two pins
    /// inherits: the PDK dispersion stamped on an endpoint's component
    /// (<see cref="Core.Component.WaveguideDispersion"/>). The start pin wins when both
    /// endpoints carry a model (mixed-PDK playground designs); null when neither PDK
    /// declares a dispersion block, keeping the documented fallback behaviour.
    /// Electrical connections are metal traces — the optical waveguide dispersion
    /// model does not apply to them.
    /// </summary>
    private static CAP_Core.LightCalculation.MaterialDispersion.IDispersionModel? ResolveWaveguideDispersion(
        PhysicalPin startPin, PhysicalPin endPin)
    {
        bool isElectrical = startPin?.MatterType == MatterType.Electricity ||
                            endPin?.MatterType == MatterType.Electricity;
        if (isElectrical)
            return null;
        return startPin?.ParentComponent?.WaveguideDispersion
            ?? endPin?.ParentComponent?.WaveguideDispersion;
    }

    /// <summary>
    /// Adds a connection without triggering route calculation.
    /// Used for async routing: add connection first, then route asynchronously.
    /// </summary>
    public WaveguideConnection AddConnectionDeferred(PhysicalPin startPin, PhysicalPin endPin)
    {
        ValidatePlanarEndpoints(startPin, endPin);
        NoteWireSetChanged();
        var connection = new WaveguideConnection
        {
            StartPin = startPin,
            EndPin = endPin,
            PropagationLossDbPerCm = DefaultPropagationLossDbPerCm,
            ExcessBendLossDbPer90Deg = DefaultExcessBendLossDbPer90Deg,
            BendLoss = ResolveBendLoss(startPin, endPin),
            DispersionModel = ResolveWaveguideDispersion(startPin, endPin)
        };
        lock (_connectionsSync)
        {
            Connections.Add(connection);
        }
        return connection;
    }

    /// <summary>
    /// Asynchronously recalculates all transmissions on a background thread.
    /// Returns false if cancelled before completion. Never throws on cancellation.
    /// </summary>
    public async Task<bool> RecalculateAllTransmissionsAsync(
        Action? progressCallback = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested) return false;

        return await Task.Run(() =>
        {
            if (cancellationToken.IsCancellationRequested) return false;
            RecalculateAllTransmissions(progressCallback, cancellationToken);
            return !cancellationToken.IsCancellationRequested;
        });
    }

    /// <summary>
    /// Removes every connection with an end on the component or on anything nested in it —
    /// what deleting a group needs, since its wires end at the leaf pins inside it. Crossings
    /// touching the scope are dissolved first. No route recalculation is triggered.
    /// </summary>
    public void RemoveConnectionsForComponentTree(Component component)
    {
        NoteWireSetChanged();
        var scope = new ComponentWireScope(component);
        // A deleted crossing hands its wires back instead of taking them along — whether routing
        // or the user placed it, and whether or not adaptive crossing insertion is switched on.
        var recorded = CrossingService?.Records.Select(r => r.CrossingComponent).ToHashSet() ?? new HashSet<Component>();
        if (ChainCrossingMaintenance.DissolveForDeletion(component, this, _router, recorded, out var rerouteInPlace))
        {
            foreach (var wire in rerouteInPlace)
                RerouteInPlace(wire);
            return;
        }
        CrossingService?.DissolveForScope(scope, this, _router);

        List<WaveguideConnection> removed;
        lock (_connectionsSync)
        {
            removed = Connections.Where(scope.Touches).ToList();
            Connections.RemoveAll(scope.Touches);
        }
        foreach (var connection in removed)
            _router.PathfindingGrid?.RemoveWaveguideObstacle(connection.Id);
    }

    /// <summary>
    /// Removes all connections for a component without triggering route recalculation.
    /// Caller is responsible for triggering RecalculateAllTransmissionsAsync().
    /// </summary>
    public void RemoveConnectionsForComponent(Component component)
    {
        NoteWireSetChanged();
        // Dissolve any crossings touching this component first so their crossing
        // components and sub-connections are cleaned up (no orphaned crossings).
        CrossingService?.DissolveForComponent(component, this, _router);

        var router = _router;
        var connectionsToRemove = SnapshotConnections()
            .Where(c => c.StartPin.ParentComponent == component ||
                        c.EndPin.ParentComponent == component)
            .ToList();

        // Remove waveguide obstacles for removed connections
        if (router.PathfindingGrid != null)
        {
            foreach (var conn in connectionsToRemove)
            {
                router.PathfindingGrid.RemoveWaveguideObstacle(conn.Id);
            }
        }

        lock (_connectionsSync)
        {
            Connections.RemoveAll(c =>
                c.StartPin.ParentComponent == component ||
                c.EndPin.ParentComponent == component);
        }
    }

    public void RemoveConnection(WaveguideConnection connection)
    {
        NoteWireSetChanged();
        // If the connection is part of an inserted crossing, dissolve the crossing:
        // the crossing component and all four sub-connections are removed and the
        // other original connection is restored unsplit.
        if (CrossingService != null &&
            CrossingService.TryDissolveForConnection(connection, this, _router))
        {
            if (Connections.Count > 0)
            {
                RecalculateAllTransmissions();
            }
            return;
        }

        // Remove waveguide obstacle from pathfinding grid
        var router = _router;
        lock (_connectionsSync)
        {
            if (router.PathfindingGrid != null)
            {
                router.PathfindingGrid.RemoveWaveguideObstacle(connection.Id);
            }

            Connections.Remove(connection);
        }

        // Recalculate remaining connections - they might find better routes now
        if (Connections.Count > 0)
        {
            RecalculateAllTransmissions();
        }
    }

    /// <summary>
    /// Removes a connection without triggering route recalculation.
    /// Used for async routing: remove connection first, then route asynchronously.
    /// When the connection participates in an inserted crossing (as a sub-connection
    /// or as a split original), the crossing is dissolved instead: the crossing
    /// component and all four sub-connections are removed and the other original is
    /// restored unsplit — no delete path may leave an orphaned crossing behind.
    /// </summary>
    public void RemoveConnectionDeferred(WaveguideConnection connection)
    {
        NoteWireSetChanged();
        if (CrossingService != null &&
            CrossingService.TryDissolveForConnection(connection, this, _router))
        {
            return;
        }

        var router = _router;
        lock (_connectionsSync)
        {
            if (router.PathfindingGrid != null)
            {
                router.PathfindingGrid.RemoveWaveguideObstacle(connection.Id);
            }
            Connections.Remove(connection);
        }
    }

    public void AddExistingConnection(WaveguideConnection connection)
    {
        ValidatePlanarEndpoints(connection.StartPin, connection.EndPin);
        NoteWireSetChanged();
        lock (_connectionsSync)
        {
            if (!Connections.Contains(connection))
            {
                Connections.Add(connection);
            }
        }
    }

    public void Clear()
    {
        // Drop crossing bookkeeping with the design: stale records must never
        // resurrect dissolved originals into a fresh/loaded design (File → New,
        // project load, group-edit canvas swap).
        CrossingService?.Reset();
        UnroutableWires.Clear();
        lock (_connectionsSync)
        {
            Connections.Clear();
        }
    }

    /// <summary>
    /// Maximum number of ordering permutations to try when routing fails.
    /// </summary>
    public int MaxRoutingAttempts { get; set; } = 6;

    /// <summary>
    /// Number of full-ordering route attempts the last <see cref="RecalculateAllTransmissions"/>
    /// pass ran (1 = the first ordering was enough, or every failure was endpoint-blocked so
    /// further orderings were provably pointless). Diagnostic hook for tests and telemetry.
    /// </summary>
    public int LastOrderingAttemptCount { get; private set; }

    /// <summary>
    /// Invoked on the routing thread when a connection escalates to Phase 2 (complex route).
    /// Wire this to update a UI progress indicator.
    /// </summary>
    public Action? OnComplexRouteStarted { get; set; }

    /// <summary>Reports pass stages without treating speculative searches as completed connections.</summary>
    public Action<RoutingPhase>? OnRoutingPhaseChanged { get; set; }

    /// <summary>
    /// Recalculates transmission for all connections using incremental routing.
    /// Existing valid routes are preserved; only broken or new connections are re-routed.
    /// Falls back to full re-route if incremental routing leaves failed connections.
    /// </summary>
    /// <param name="progressCallback">Optional callback invoked after each connection is routed.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    public void RecalculateAllTransmissions(
        Action? progressCallback = null,
        CancellationToken cancellationToken = default)
    {
        var totalWatch = System.Diagnostics.Stopwatch.StartNew();
        var timings = new RoutingPassTimingsBuilder();
        OnRoutingPhaseChanged?.Invoke(RoutingPhase.Initial);
        BeginUnroutablePass();

        if (!_isCrossingPassRunning)
            timings.CrossingDissolution = MeasurePass(DissolveStaleCrossings);
        if (UseSequentialRouting)
            PlanPinBreakouts();

        RouteAllConnections(timings, progressCallback, cancellationToken);
        timings.CrossingInsertion = MeasurePass(() => RunCrossingInsertionPass(cancellationToken));

        if (UseSequentialRouting && _router.PathfindingGrid != null &&
            !cancellationToken.IsCancellationRequested)
        {
            // Pull auto routes onto their pins now that every sibling is final, grow optical
            // bends to the gentlest radius the remaining free space permits, then flag any
            // crossing that even the collapse could not keep clear (there should be none). The
            // crossing scan must not run on a half-collapsed state if cancellation interrupted it.
            OnRoutingPhaseChanged?.Invoke(RoutingPhase.Finishing);
            timings.PinLeadCollapse = MeasurePass(() => CollapseAutoRoutePinLeads(cancellationToken));
            timings.BendUpsizing = MeasurePass(() => UpsizeAutoRouteBendRadii(cancellationToken));
            if (!cancellationToken.IsCancellationRequested)
                timings.CrossingScan = MeasurePass(MarkUnresolvedSiblingCrossings);
            if (!cancellationToken.IsCancellationRequested)
            {
                OnRoutingPhaseChanged?.Invoke(RoutingPhase.ContentionRepair);
                timings.ContentionRepair = MeasurePass(() => RepairContentionBlockedWires(cancellationToken));
                timings.ContentionRepairAttempts = LastContentionRepairAttemptCount;
                timings.ContentionRepairAccepts = LastContentionRepairAcceptCount;
                timings.ContentionRepairNodesExpanded = LastContentionRepairNodesExpanded;
            }
        }
        RememberPersistentCascadeFailures(cancellationToken);
        PruneReroutesInPlace();

        totalWatch.Stop();
        LastRoutingPassTimings = timings.Build(
            totalWatch.Elapsed, LastOrderingAttemptCount, cancellationToken.IsCancellationRequested);
    }

    /// <summary>
    /// Runs the adaptive crossing-insertion pass after routing when a
    /// <see cref="CrossingInsertion"/> service is configured.
    /// </summary>
    private void RunCrossingInsertionPass(CancellationToken cancellationToken)
    {
        if (CrossingInsertion == null || !UseSequentialRouting || _router.PathfindingGrid == null) return;
        if (cancellationToken.IsCancellationRequested || _isCrossingPassRunning) return;

        _isCrossingPassRunning = true;
        try
        {
            OnRoutingPhaseChanged?.Invoke(RoutingPhase.CrossingInsertion);
            CrossingInsertion.InsertBeneficialCrossings(this, _router, cancellationToken);
        }
        finally
        {
            _isCrossingPassRunning = false;
        }
    }

    /// <summary>
    /// Routes all connections (incremental first, then full re-route with ordering
    /// strategies) without running the crossing-insertion pass. Records the initial-pass
    /// and ordering-cascade wall-clock into <paramref name="timings"/>.
    /// </summary>
    private void RouteAllConnections(
        RoutingPassTimingsBuilder timings,
        Action? progressCallback = null,
        CancellationToken cancellationToken = default)
    {
        var router = _router;

        // Wire the complex-route callback so Phase 2 escalations surface to the UI
        router.OnComplexRouteStarted = OnComplexRouteStarted;

        if (UseSequentialRouting && router.PathfindingGrid != null)
        {
            LastOrderingAttemptCount = 0;
            LastOrderingEarlyStopped = false;

            // Phase 1: Incremental routing — keep valid routes, only re-route broken ones
            var initialWatch = System.Diagnostics.Stopwatch.StartNew();
            var incremental = TryRouteIncremental(router, progressCallback, cancellationToken);
            timings.InitialPass = initialWatch.Elapsed;
            if (cancellationToken.IsCancellationRequested) return;

            if (incremental.allValid)
                return;

            var cascadeWatch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                RouteWithOrderingCascade(router, progressCallback, cancellationToken);
            }
            finally
            {
                timings.OrderingCascade = cascadeWatch.Elapsed;
                timings.OrderingEarlyStopped = LastOrderingEarlyStopped;
            }
        }
        else
        {
            // Simple routing without collision avoidance. Snapshot: see _connectionsSync.
            var simpleWatch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var connection in SnapshotConnections())
            {
                if (cancellationToken.IsCancellationRequested) break;
                connection.RecalculateTransmission(_router, cancellationToken: cancellationToken);
                progressCallback?.Invoke();
            }
            timings.InitialPass = simpleWatch.Elapsed;
        }
    }

    /// <summary>
    /// Tolerance for checking if path endpoints still match pin positions (in µm).
    /// </summary>
    private const double EndpointToleranceMicrometers = CrossingRoutePolicy.EndpointToleranceMicrometers;

    /// <summary>
    /// Incremental routing: preserves existing valid routes, only re-routes broken or new connections.
    /// A route is "still valid" if:
    ///   1. It has a non-null, non-fallback RoutedPath
    ///   2. Its endpoints still match the current pin positions (component wasn't moved)
    ///   3. The path doesn't pass through any component obstacle
    /// </summary>
    private (bool allValid, int failedCount) TryRouteIncremental(
        WaveguideRouter router,
        Action? progressCallback = null,
        CancellationToken cancellationToken = default)
    {
        var grid = router.PathfindingGrid!;

        // After RebuildFromComponents, the grid has ONLY component obstacles (no waveguides).
        // Check each connection's existing route against component obstacles only.
        grid.ClearAllWaveguideObstacles();

        var validConnections = new List<WaveguideConnection>();
        var invalidConnections = new List<WaveguideConnection>();
        var retriedBlocked = new HashSet<WaveguideConnection>();

        // Snapshot: this loop runs on the routing thread while UI commands (ungroup,
        // undo/redo) may add or remove connections — see _connectionsSync.
        foreach (var connection in SnapshotConnections())
        {
            if (cancellationToken.IsCancellationRequested)
                return (false, 0);

            // A wire proven unroutable keeps its placeholder line, which is no geometry: it
            // neither walls in other wires nor counts as a sibling they could cross.
            if (IsKnownUnroutable(connection))
                continue;
            if (CrossingRoutePolicy.IsSettledPiece(connection))
            {
                validConnections.Add(connection);
                continue;
            }
            if (!_wireSetChangedThisPass && IsBlockedAtUnchangedPins(connection))
                retriedBlocked.Add(connection);

            // A joint drag of BOTH connected components is a pure translation: shift the
            // existing route (with all manual bend edits) to the new pin positions BEFORE
            // the validity checks, so collision handling below runs on the translated
            // geometry and can still force a re-route.
            JointMoveRouteTranslator.TryTranslateToPins(connection);

            if (TryUnfreezeCollidedAutoRoute(connection, router))
            {
                // A component overlaps the manually edited geometry: treat it like an
                // endpoint move — the edit is discarded and the connection re-routed.
                invalidConnections.Add(connection);
            }
            else if (IsRouteStillValid(connection, router))
            {
                RefreshStyledObstacleCollision(connection, router);
                validConnections.Add(connection);
            }
            else
            {
                invalidConnections.Add(connection);
            }
        }

        // Register all valid routes as waveguide obstacles first.
        // This ensures new/re-routed connections route around existing infrastructure.
        foreach (var connection in validConnections)
        {
            // A die-to-die facet link may carry no geometry yet (it is never routed).
            if (connection.RoutedPath is not { Segments: not null })
                continue;
            grid.AddWaveguideObstacle(
                connection.Id,
                connection.RoutedPath!.Segments,
                ObstacleWidthFor(connection));
        }

        // Route only the invalid/new connections
        int failedCount = 0;
        var routedSoFar = new List<WaveguideConnection>(validConnections);
        foreach (var connection in invalidConnections)
        {
            if (cancellationToken.IsCancellationRequested)
                return (false, failedCount);

            connection.RecalculateTransmission(_router, cancellationToken: cancellationToken);
            RefreshStyledObstacleCollision(connection, router);
            progressCallback?.Invoke();
            bool provenUnroutable = retriedBlocked.Contains(connection) && IsBlockedAtUnchangedPins(connection)
                && !HitRouteWorkBudget(connection);
            if (provenUnroutable)
                UnroutableWires.Remember(connection);
            // Neither a wire that failed again with unchanged pins (an earlier pass already
            // failed on it) nor a wire just taken out of its crossings (it needs a crossing,
            // which the crossing pass places, or stays blocked) is a reason to re-route the
            // whole design through the ordering cascade.
            bool cascadeWorthy = !provenUnroutable && !_rerouteAfterDissolution.Contains(connection);

            // Register ALL paths with valid geometry as obstacles, including blocked fallbacks.
            // This ensures all routes (A* and Manhattan) are visible to subsequent routing.
            if (connection.IsPathValid && connection.RoutedPath != null)
            {
                grid.AddWaveguideObstacle(
                    connection.Id,
                    connection.RoutedPath.Segments,
                    ObstacleWidthFor(connection));

                // A route that geometrically crosses a sibling counts as a failure so the
                // full re-route with ordering strategies gets a chance to untangle it.
                // Blocked fallbacks are otherwise NOT counted as failures here: they have
                // valid geometry and are registered as obstacles.
                if (cascadeWorthy && RouteCrossingPolicy.CrossesAnyRoutedSibling(connection, routedSoFar))
                    failedCount++;
                routedSoFar.Add(connection);
            }
            else if (cascadeWorthy)
            {
                // Only count connections with NO valid path as failures
                failedCount++;
            }
        }

        return (failedCount == 0, failedCount);
    }

    /// <summary>
    /// Checks if an existing route is still valid (not broken by component changes).
    /// </summary>
    private static bool IsRouteStillValid(WaveguideConnection connection, WaveguideRouter router)
    {
        // A cross-chiplet facet link couples free-space between chiplet edges: its
        // transmission is the ChipletEdgeCouplerCoupling offset × gap model evaluated
        // from live pin positions, not waveguide geometry. Re-routing it as a waveguide
        // would draw a wire through free space and double-count the misalignment loss,
        // so the abutment route is kept no matter how the chiplets move.
        if (connection.IsCrossChipletFacetLink)
            return true;

        if (GeneratedRoutePinDirections.NeedsRepair(connection))
            return false;

        // Frozen paths with matching endpoints are always kept as-is: manual bend edits
        // must survive re-routing. RecalculateTransmission handles the unfreeze case.
        if (connection.IsRouteFrozen && connection.FrozenPathStillMatchesPins())
            return true;

        if (connection.RoutedPath == null || !connection.IsPathValid)
            return false;

        if (connection.RoutedPath.IsBlockedFallback)
            return false;

        if (connection.RoutedPath.Segments.Count == 0)
            return false;

        // Check endpoints still match pin positions (component may have moved)
        var (startX, startY) = connection.StartPin.GetAbsolutePosition();
        var (endX, endY) = connection.EndPin.GetAbsolutePosition();
        var firstSeg = connection.RoutedPath.Segments[0];
        var lastSeg = connection.RoutedPath.Segments[^1];

        double startDist = Distance(firstSeg.StartPoint.X, firstSeg.StartPoint.Y, startX, startY);
        double endDist = Distance(lastSeg.EndPoint.X, lastSeg.EndPoint.Y, endX, endY);

        if (startDist > EndpointToleranceMicrometers || endDist > EndpointToleranceMicrometers)
            return false;

        // Check path doesn't pass through component obstacles
        return !router.IsPathBlockedByComponents(connection.RoutedPath.Segments,
            new[] { connection.StartPin, connection.EndPin });
    }

    private static double Distance(double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1;
        double dy = y2 - y1;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>
    /// Tries to route all connections in the given order (full re-route).
    /// </summary>
    private (bool allValid, int failedCount, List<WaveguideConnection> failedConnections) TryRouteInOrder(
        List<WaveguideConnection> orderedConnections,
        WaveguideRouter router,
        Action? progressCallback = null,
        CancellationToken cancellationToken = default)
    {
        // Clear all waveguide obstacles from previous routing
        router.PathfindingGrid!.ClearAllWaveguideObstacles();
        RegisterCascadeKeptObstacles(router.PathfindingGrid);

        int failedCount = 0;
        var failedConnections = new List<WaveguideConnection>();
        var routedSoFar = new List<WaveguideConnection>();

        // Route each connection sequentially
        foreach (var connection in orderedConnections)
        {
            if (cancellationToken.IsCancellationRequested)
                return (false, failedCount, failedConnections);

            connection.RecalculateTransmission(_router, cancellationToken: cancellationToken);
            RefreshStyledObstacleCollision(connection, router);
            progressCallback?.Invoke();

            // Register ANY path with valid geometry as an obstacle, including blocked fallbacks.
            // This ensures:
            // 1. A* routes see Manhattan fallback paths as obstacles
            // 2. Manhattan fallback paths see other Manhattan paths
            // Paths without valid geometry (empty or disconnected) are not registered.
            if (connection.IsPathValid && connection.RoutedPath != null)
            {
                router.PathfindingGrid.AddWaveguideObstacle(
                    connection.Id,
                    connection.RoutedPath.Segments,
                    ObstacleWidthFor(connection));

                // Count blocked fallbacks and routes that geometrically cross a sibling
                // as routing failures for ordering optimization. Grid obstacles cannot
                // represent sub-cell pin pitches (flat PDK components), so the geometric
                // check decides whether an ordering counts as clean.
                if (connection.IsBlockedFallback || RouteCrossingPolicy.CrossesAnyRoutedSibling(connection, routedSoFar))
                {
                    failedCount++;
                    failedConnections.Add(connection);
                }
                routedSoFar.Add(connection);
            }
            else
            {
                failedCount++;
                failedConnections.Add(connection);
            }
        }

        return (failedCount == 0, failedCount, failedConnections);
    }

    /// <summary>
    /// True when every failed connection of an attempt is endpoint-blocked: its start or
    /// end pin is sealed in by a component footprint, so no wire ordering can free it.
    /// </summary>
    private static bool AllFailuresEndpointBlocked(List<WaveguideConnection> failedConnections) =>
        failedConnections.Count > 0 &&
        failedConnections.All(c => c.FailureReason == RoutingFailureReason.EndpointBlocked);

    /// <summary>
    /// Generates different orderings to try.
    /// Prioritizes connections by complexity (longer paths first, or paths involving blocked pins).
    /// </summary>
    private List<List<WaveguideConnection>> GenerateOrderings(List<WaveguideConnection> connections, int maxOrderings)
    {
        var orderings = new List<List<WaveguideConnection>>();

        if (connections.Count <= 1)
            return orderings;

        // Strategy 1: Reverse order
        var reversed = connections.ToList();
        reversed.Reverse();
        orderings.Add(reversed);

        // Strategy 2: Sort by estimated path length (longer first - they need more space)
        var byLength = connections.OrderByDescending(c =>
        {
            var (x1, y1) = c.StartPin.GetAbsolutePosition();
            var (x2, y2) = c.EndPin.GetAbsolutePosition();
            return Math.Sqrt(Math.Pow(x2 - x1, 2) + Math.Pow(y2 - y1, 2));
        }).ToList();
        orderings.Add(byLength);

        // Strategy 3: Sort by estimated path length (shorter first - they block less)
        var byLengthAsc = connections.OrderBy(c =>
        {
            var (x1, y1) = c.StartPin.GetAbsolutePosition();
            var (x2, y2) = c.EndPin.GetAbsolutePosition();
            return Math.Sqrt(Math.Pow(x2 - x1, 2) + Math.Pow(y2 - y1, 2));
        }).ToList();
        orderings.Add(byLengthAsc);

        // Strategy 4: Shuffle randomly (simple randomization)
        if (connections.Count >= 3 && orderings.Count < maxOrderings)
        {
            var random = new Random(42); // Fixed seed for reproducibility
            var shuffled = connections.OrderBy(_ => random.Next()).ToList();
            orderings.Add(shuffled);
        }

        // Strategy 5: Another random shuffle
        if (connections.Count >= 3 && orderings.Count < maxOrderings)
        {
            var random = new Random(123);
            var shuffled = connections.OrderBy(_ => random.Next()).ToList();
            orderings.Add(shuffled);
        }

        // Remove duplicates and limit to maxOrderings
        return orderings
            .Where(o => !o.SequenceEqual(connections)) // Remove if same as original
            .Distinct(new ListComparer<WaveguideConnection>())
            .Take(maxOrderings)
            .ToList();
    }

    /// <summary>
    /// Reorders the internal Connections list to match the given order. Runs on the
    /// routing thread; connections added by the UI since the snapshot are re-appended
    /// so a concurrent add is never silently dropped by the reorder.
    /// </summary>
    private void ReorderConnections(List<WaveguideConnection> newOrder)
    {
        lock (_connectionsSync)
        {
            var lateAdditions = Connections.Where(c => !newOrder.Contains(c)).ToList();
            Connections.Clear();
            Connections.AddRange(newOrder);
            Connections.AddRange(lateAdditions);
        }
    }

    /// <summary>
    /// Helper class for comparing lists.
    /// </summary>
    private class ListComparer<T> : IEqualityComparer<List<T>>
    {
        public bool Equals(List<T>? x, List<T>? y)
        {
            if (x == null || y == null) return x == y;
            return x.SequenceEqual(y);
        }

        public int GetHashCode(List<T> obj)
        {
            return obj.Aggregate(0, (hash, item) => hash ^ (item?.GetHashCode() ?? 0));
        }
    }

    /// <summary>
    /// Recalculates transmission for connections involving a specific component.
    /// When UseSequentialRouting is enabled, this triggers a full recalculation
    /// to ensure proper collision avoidance.
    /// </summary>
    public void RecalculateTransmissionsForComponent(Component component)
    {
        var router = _router;

        if (UseSequentialRouting && router.PathfindingGrid != null)
        {
            // With sequential routing, we need to recalculate all connections
            // because moving one component might free up space for better routes
            RecalculateAllTransmissions();
        }
        else
        {
            // Simple routing: only recalculate affected connections.
            // Snapshot: callers may run this off the UI thread — see _connectionsSync.
            foreach (var connection in SnapshotConnections())
            {
                if (connection.StartPin.ParentComponent == component ||
                    connection.EndPin.ParentComponent == component)
                {
                    connection.RecalculateTransmission(_router);
                }
            }
        }
    }

    /// <summary>
    /// Converts waveguide connections to S-Matrix compatible dictionary.
    /// Uses the LogicalPin IDOutFlow/IDInFlow for proper S-Matrix integration.
    /// Connections are bidirectional: light can flow in either direction through a waveguide.
    /// Physical pins without linked logical pins are skipped (they don't participate in light simulation).
    /// </summary>
    /// <param name="transmissionFactor">
    /// Optional per-connection multiplier applied to each connection's transmission
    /// (e.g. the cross-chiplet edge-coupler mode-overlap loss, issue #1228). Null keeps
    /// the raw transmission coefficients.
    /// </param>
    /// <param name="wavelengthNm">
    /// Wavelength in nm at which the system matrix is being built. Only used when
    /// <see cref="EnableCoherentPropagationPhase"/> is on, to evaluate n_eff(λ).
    /// </param>
    public Dictionary<(Guid PinIdInflow, Guid PinIdOutflow), Complex> GetConnectionTransfers(
        Func<WaveguideConnection, double>? transmissionFactor = null,
        double wavelengthNm = 1550.0)
    {
        // Snapshot under the lock: the crossing pass may swap connections
        // structurally on the routing thread while the S-matrix is being built.
        var transfers = new Dictionary<(Guid, Guid), Complex>();
        // Snapshot: simulation reads this while routing/commands may mutate the list.
        foreach (var conn in SnapshotConnections())
        {
            // Only include connections where both physical pins have linked logical pins
            if (conn.StartPin.LogicalPin == null || conn.EndPin.LogicalPin == null)
            {
                continue;
            }

            // Metal traces and cross-chiplet free-space facet links are not routed
            // optical waveguides — the waveguide phase model does not apply to them.
            var coefficient = EnableCoherentPropagationPhase && !conn.IsElectrical && !conn.IsCrossChipletFacetLink
                ? conn.GetCoherentTransmission(wavelengthNm)
                : conn.TransmissionCoefficient;
            if (transmissionFactor != null)
            {
                coefficient *= transmissionFactor(conn);
            }

            // Forward: light flows from StartPin OutFlow to EndPin InFlow
            var startPinOutFlow = conn.StartPin.LogicalPin.IDOutFlow;
            var endPinInFlow = conn.EndPin.LogicalPin.IDInFlow;
            transfers[(startPinOutFlow, endPinInFlow)] = coefficient;

            // Reverse: light flows from EndPin OutFlow to StartPin InFlow
            // Waveguide connections are inherently bidirectional
            var endPinOutFlow = conn.EndPin.LogicalPin.IDOutFlow;
            var startPinInFlow = conn.StartPin.LogicalPin.IDInFlow;
            transfers[(endPinOutFlow, startPinInFlow)] = coefficient;
        }
        return transfers;
    }
}

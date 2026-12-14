using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CAP_Core.Components;
using CAP_Core.Components.Core;
using CAP_Core.Components.Connections;
using CAP_Core.Routing;
using CAP.Avalonia.Selection;
using CAP.Avalonia.Visualization;
using CAP.Avalonia.ViewModels.Canvas.Services;

namespace CAP.Avalonia.ViewModels.Canvas;

/// <summary>
/// Thin orchestrator for the design canvas. Delegates to specialized services
/// for routing, placement, group editing, simulation, and pin highlighting.
/// </summary>
public partial class DesignCanvasViewModel : ObservableObject
{
    // ── Collections (bound by AXAML) ──────────────────────────────────────
    public ObservableCollection<ComponentViewModel> Components { get; } = new();
    public ObservableCollection<WaveguideConnectionViewModel> Connections { get; } = new();
    public ObservableCollection<PinViewModel> AllPins { get; } = new();

    /// <summary>
    /// Pin-less frozen waveguide paths living directly on the canvas (issue #856).
    /// Populated when ungrouping releases GDS-imported route geometry that has no
    /// pins to re-expand into a live connection. Rendered and persisted like
    /// group-internal paths; never simulated.
    /// </summary>
    public ObservableCollection<CanvasFrozenPathViewModel> CanvasFrozenPaths { get; } = new();

    // ── Core dependencies ─────────────────────────────────────────────────
    public WaveguideConnectionManager ConnectionManager { get; }
    public WaveguideRouter Router { get; }

    // ── Extracted services ────────────────────────────────────────────────
    public GroupEditService Groups { get; }
    public RoutingOrchestrator Routing { get; }
    public ComponentPlacementService Placement { get; }
    public SimulationCoordinator Simulation { get; }
    public PinHighlightService PinHighlight { get; }
    public CAP_Core.Documents.DocumentSession Document { get; } = new();
    private readonly DocumentStateCoordinator _documentState;

    /// <summary>Placement/routing bounds per scope: single chip, one die, or the die assembly.</summary>
    public DieScopeService Dies { get; }

    // ── UI services (pre-existing) ────────────────────────────────────────
    public SelectionManager Selection { get; } = new();

    /// <summary>
    /// Design-wide designation of THE output coupler evaluated by the Eye/BER and
    /// Transient analyses (issue #754). Single source of truth for both tabs;
    /// persisted with the design file.
    /// </summary>
    public AnalysisOutputDesignation AnalysisOutput { get; } = new();

    /// <summary>
    /// Live logic state (0/1 badge) of every gate group while the Logic panel's
    /// network is built (issue #994). Written by the Logic panel after every
    /// evaluation, cleared when the network is discarded; rendered as small
    /// badges on the gate groups without repainting the groups themselves.
    /// </summary>
    public LogicGateStateOverlay LogicGateStates { get; } = new();

    public ComponentClipboard Clipboard { get; } = new();
    public PowerFlowVisualizer PowerFlowVisualizer { get; } = new();
    public AlignmentGuideViewModel AlignmentGuide { get; } = new();
    public GridSnapSettings GridSnap { get; } = new();

    /// <summary>Workspace-driven, view-only settings: drawing emphasis and design-check markers.</summary>
    public ViewSettings.CanvasViewSettings ViewSettings { get; } = new();

    // ── Observable properties (for AXAML bindings) ────────────────────────
    [ObservableProperty] private bool _showPowerFlow;

    /// <summary>
    /// True while the Transient simulation mode is selected (#690). Transient mode
    /// clears the CW <see cref="ShowPowerFlow"/> overlay, so the canvas needs this
    /// separate flag to keep laser on/off icons visible and clickable during the
    /// transient/eye workflow. Set by MainViewModel when the mode selector changes.
    /// </summary>
    [ObservableProperty] private bool _isTransientModeActive;

    /// <summary>
    /// True when any simulation mode is active on the canvas (CW power-flow overlay
    /// or Transient mode). Used as the visibility condition for laser on/off icons.
    /// </summary>
    public bool IsSimulationModeActive => ShowPowerFlow || IsTransientModeActive;
    [ObservableProperty] private bool _useAStarRouting = true;
    [ObservableProperty] private bool _useDiagonalRouting;

    /// <summary>
    /// Routing policy (issue #860): try the direct styled geometry (straight / S-bend /
    /// sine / cobra) first; A* runs only when obstacles block the styled path. On by
    /// default; Settings → Routing offers the classic grid-first behavior as fallback.
    /// </summary>
    [ObservableProperty] private bool _preferDirectStyledRoutes = true;
    [ObservableProperty] private bool _showGridOverlay;
    [ObservableProperty] private double _minBendRadiusMicrometers = 10.0;
    [ObservableProperty] private ComponentViewModel? _selectedComponent;

    /// <summary>
    /// Keeps the <see cref="Selection"/> set consistent with the primary selection. Selecting a
    /// component that is already part of the current multi-selection (e.g. right-clicking one of
    /// several box-selected components) keeps the set intact.
    /// </summary>
    partial void OnSelectedComponentChanged(ComponentViewModel? value)
    {
        if (value == null)
        {
            // Deselecting the primary must also clear the multi-selection set — otherwise DEL
            // acts on a stale selection and deletes components that appear deselected.
            Selection.ClearSelection();
            return;
        }
        if (!Selection.SelectedComponents.Contains(value))
            Selection.SelectSingle(value);
    }

    [ObservableProperty] private double _panX;

    /// <summary>
    /// The zoom the canvas was last drawn at (screen px per µm), mirrored here by the view
    /// each frame so hit tests can use a tolerance in screen pixels: a fixed world
    /// tolerance shrinks below a pixel when zoomed out.
    /// </summary>
    public double ViewZoom { get; set; } = 1.0;
    [ObservableProperty] private double _panY;
    [ObservableProperty] private bool _isRouting;
    [ObservableProperty] private string _routingStatusText = "";
    [ObservableProperty] private ComponentGroup? _currentEditGroup;

    // ── Callbacks ─────────────────────────────────────────────────────────
    public Action? SimulationRequested
    {
        get => Simulation.SimulationRequested;
        set => Simulation.SimulationRequested = value;
    }

    public Action? RepaintRequested
    {
        get => Routing.RepaintRequested;
        set => Routing.RepaintRequested = value;
    }

    // ── Delegated read-only properties ────────────────────────────────────
    public bool IsInGroupEditMode => Groups.IsInGroupEditMode;
    public ObservableCollection<ComponentGroup> BreadcrumbPath => Groups.BreadcrumbPath;
    public double PinHighlightDistance
    {
        get => PinHighlight.PinHighlightDistance;
        set => PinHighlight.PinHighlightDistance = value;
    }
    public PinViewModel? HighlightedPin => PinHighlight.HighlightedPin;
    public double ChipMinX { get => Placement.ChipMinX; set => Placement.ChipMinX = value; }
    public double ChipMinY { get => Placement.ChipMinY; set => Placement.ChipMinY = value; }
    public double ChipMaxX { get => Placement.ChipMaxX; set => Placement.ChipMaxX = value; }
    public double ChipMaxY { get => Placement.ChipMaxY; set => Placement.ChipMaxY = value; }

    // ── Constructors ──────────────────────────────────────────────────────

    /// <summary>
    /// Initializes a new instance with a fresh <see cref="WaveguideRouter"/>.
    /// </summary>
    public DesignCanvasViewModel() : this(new WaveguideRouter()) { }

    /// <summary>
    /// Initializes a new instance with an injected router.
    /// </summary>
    public DesignCanvasViewModel(WaveguideRouter router) : this(router, null) { }

    internal DesignCanvasViewModel(WaveguideRouter router, CanvasRoutingFactory? routingFactory)
        : this(router, new WaveguideConnectionManager(router), routingFactory, false) { }

    internal DesignCanvasViewModel(WaveguideRouter router, WaveguideConnectionManager manager,
        CanvasRoutingFactory? routingFactory, bool preserveRoutingState)
    {
        Router = router;
        ConnectionManager = manager;

        Routing = routingFactory?.Invoke(router, ConnectionManager, Components, Connections, Document)
            ?? new RoutingOrchestrator(router, ConnectionManager, Components, Connections, Document);
        Placement = new ComponentPlacementService(Components, Connections);
        Simulation = new SimulationCoordinator(PowerFlowVisualizer);
        PinHighlight = new PinHighlightService(AllPins, GetConnectionForPin);
        Groups = new GroupEditService(
            Components, Connections, AllPins, ConnectionManager, router,
            (comp, tpl, pdk) => AddComponent(comp, tpl, pdk),
            BeginCommandExecution, EndCommandExecution,
            InitializeRoutingForEditScope,
            () => Routing.RecalculateRoutesAsync());
        Routing.RouteChangesPublisher = Groups.PublishRouteChanges;
        Dies = new DieScopeService(Components, Groups, Placement, Routing);
        InitializeDieSurface();
        _documentState = new DocumentStateCoordinator(this);

        // Wire service events to observable property updates
        Routing.StateChanged += () =>
        {
            IsRouting = Routing.IsRouting;
            RoutingStatusText = Routing.RoutingStatusText;
        };
        // Pre-change: update VM property BEFORE collections are modified
        // (HierarchyPanelViewModel.RebuildTree reads _canvas.CurrentEditGroup on CollectionChanged)
        Groups.CurrentEditGroupChanging += group =>
        {
            _returningToRoot = CurrentEditGroup != null && group == null;
            Document.ChangeScope(group?.Id);
            CurrentEditGroup = group;
            OnPropertyChanged(nameof(IsInGroupEditMode));
        };
        Groups.EditStateChanged += () =>
        {
            CurrentEditGroup = Groups.CurrentEditGroup;
            OnPropertyChanged(nameof(IsInGroupEditMode));
            ApplyDieScopeAfterEditChange();
        };
        PinHighlight.HighlightChanged += () => OnPropertyChanged(nameof(HighlightedPin));
        // Gate-group map (issue #1398): membership moves with top-level add/remove
        // (group, ungroup, load) — drop the render cache so the next frame re-walks.
        Components.CollectionChanged += (_, _) => LogicGateStates.InvalidateGateGroupMap();
        Simulation.ShowPowerFlowChanged += (value, forceNotify) =>
        {
            if (forceNotify && ShowPowerFlow == value)
                OnPropertyChanged(nameof(ShowPowerFlow));
            else
                ShowPowerFlow = value;
        };

        // Product default: diagonal routing is opt-in (Settings → Routing);
        // the library-level router default is true, so sync it explicitly.
        if (preserveRoutingState)
        {
            _useDiagonalRouting = Router.UseDiagonalRouting;
            _preferDirectStyledRoutes = Router.PreferDirectStyledRoutes;
            _minBendRadiusMicrometers = Router.MinBendRadiusMicrometers;
            Routing.BuildConnectionProcessFloorProvider = () => Router.ConnectionProcessFloorProvider;
        }
        else
        {
            Router.UseDiagonalRouting = UseDiagonalRouting;
            Router.PreferDirectStyledRoutes = PreferDirectStyledRoutes;
            Routing.InitializeAStarRouting();
        }
    }

    // ── Property change handlers ──────────────────────────────────────────

    partial void OnMinBendRadiusMicrometersChanged(double value)
    {
        Router.MinBendRadiusMicrometers = value;
        _ = RecalculateRoutesAsync();
    }

    partial void OnUseAStarRoutingChanged(bool value) => _ = RecalculateRoutesAsync();

    partial void OnShowPowerFlowChanged(bool value) => OnPropertyChanged(nameof(IsSimulationModeActive));

    partial void OnIsTransientModeActiveChanged(bool value) => OnPropertyChanged(nameof(IsSimulationModeActive));

    partial void OnUseDiagonalRoutingChanged(bool value)
    {
        Router.UseDiagonalRouting = value;
        _ = RecalculateRoutesAsync();
    }

    partial void OnPreferDirectStyledRoutesChanged(bool value)
    {
        Router.PreferDirectStyledRoutes = value;
        _ = RecalculateRoutesAsync();
    }

    // ── Simulation delegation ─────────────────────────────────────────────

    public void InvalidateSimulation()
    {
        Groups.MarkCurrentScopeChanged();
        Document.Invalidate();
        Simulation.InvalidateSimulation(ShowPowerFlow);
    }
    public void RequestResimulation()
    {
        Groups.MarkCurrentScopeChanged();
        Document.Invalidate();
        Simulation.RequestResimulation(ShowPowerFlow);
    }
    public void DisposeDocumentBindings()
    {
        Routing.RouteChangesPublisher = null;
        _documentState.Dispose();
        Groups.DisposeDocumentBindings();
    }
    public void RefreshPowerFlowDisplay() => Simulation.RefreshPowerFlowDisplay(ShowPowerFlow);

    // ── Routing delegation ────────────────────────────────────────────────

    public void InitializeAStarRouting() => Routing.InitializeAStarRouting();
    public void InitializeAStarRouting(double minX, double minY, double maxX, double maxY)
        => Routing.InitializeAStarRouting(minX, minY, maxX, maxY);
    public Task RecalculateRoutesAsync() => Routing.RecalculateRoutesAsync();
    internal RouteGeometrySnapshot? DragRouteSnapshot { get; private set; }

    // ── Drag / command execution ──────────────────────────────────────────

    public void BeginDragComponent(ComponentViewModel component)
    {
        DragRouteSnapshot = RouteGeometrySnapshot.Capture(this);
        _dragStart = (component.X, component.Y);
        Placement.BeginDrag(component.Component);
    }
    private int _commandDepth;
    public void BeginCommandExecution()
    {
        _commandDepth++;
        Placement.IsExecutingCommand = true;
        Groups.BeginContentEdit();
    }
    public void EndCommandExecution()
    {
        if (_commandDepth == 0) throw new InvalidOperationException("No canvas command batch is active.");
        Groups.EndContentEdit();
        _commandDepth--;
        Placement.IsExecutingCommand = _commandDepth > 0;
    }

    /// <summary>Retires an unfinished gesture without scheduling work or recording undo.</summary>
    internal void AbandonDrag()
    {
        Placement.EndDrag();
        DragRouteSnapshot = null;
    }

    public async void EndDragComponent(ComponentViewModel component)
    {
        Placement.EndDrag();
        DragRouteSnapshot = null;
        // Complete the edit's revision change before admitting its derived routing/grid work.
        InvalidateSimulation();
        // A die moves rigidly: its wires were translated with it, nothing needs routing.
        if (!OnDieDragEnded(component))
            await RecalculateRoutesAsync();
    }

    // ── Movement / placement delegation ───────────────────────────────────

    public bool CanMoveComponentTo(ComponentViewModel component, double x, double y)
        => CanMoveSurfaceItemTo(component, x, y) ?? Placement.CanMoveComponentTo(component, x, y);

    public void MoveComponent(ComponentViewModel component, double deltaX, double deltaY)
    {
        bool rigid = component.Component is ComponentGroup { IsDie: true } die && (Placement.IsDragging || !DieMoveNeedsRouting(die));
        bool moved = Placement.MoveComponent(component, deltaX, deltaY,
            Groups.IsInGroupEditMode, Groups.CurrentEditGroup,
            Groups.UpdateExternalPinPositions, rigid ? null : Routing.RecalculateRoutesAsync);
        AfterMove(component, moved, deltaX, deltaY);
        OnDieMoved(component);
    }

    /// <summary>
    /// Shifts the routed geometry of connections internal to <paramref name="selection"/> by
    /// the given delta, so waveguides follow a live joint drag of both their components.
    /// </summary>
    public void TranslateInternalConnectionRoutes(
        IEnumerable<ComponentViewModel> selection, double deltaX, double deltaY)
        => Placement.TranslateInternalConnectionRoutes(selection, deltaX, deltaY);

    public bool CanPlaceComponent(double x, double y, double width, double height,
        ComponentViewModel? excludeComponent = null)
        => Placement.CanPlaceComponent(x, y, width, height, excludeComponent);

    public (double x, double y)? FindValidPlacement(double x, double y, double width, double height,
        ComponentViewModel? candidate = null)
        => Placement.FindValidPlacement(x, y, width, height, candidate);

    // ── Group editing delegation ──────────────────────────────────────────

    /// <summary>Enters <paramref name="group"/>; a die is a work surface and is never entered.</summary>
    public void EnterGroupEditMode(ComponentGroup group) { if (group?.IsDie != true) Groups.EnterGroupEditMode(group!); }
    public void ExitGroupEditMode() => Groups.ExitGroupEditMode();
    [RelayCommand] public void ExitToRoot() => Groups.ExitToRoot();
    [RelayCommand] public void NavigateToBreadcrumbLevel(ComponentGroup? group)
        => Groups.NavigateToBreadcrumbLevel(group);

    // ── Routing delegation ────────────────────────────────────────────────

    /// <summary>Cancels the running routing pass (status-bar Stop button).</summary>
    [RelayCommand] public void StopRouting() => Routing.CancelRouting();

    // ── Pin highlight delegation ──────────────────────────────────────────

    public PinViewModel? UpdatePinHighlight(double x, double y, PhysicalPin? excludePin = null)
        => PinHighlight.UpdatePinHighlight(x, y, excludePin);
    public void ClearPinHighlight() => PinHighlight.ClearPinHighlight();
    public PhysicalPin? GetPinAt(double x, double y, double tolerance = 15.0)
        => PinHighlight.GetPinAt(x, y, tolerance);

    // ── Component lifecycle ───────────────────────────────────────────────

    public ComponentViewModel AddComponent(Component component,
        string? templateName = null, string? templatePdkSource = null)
    {
        var vm = new ComponentViewModel(component, templateName, templatePdkSource);
        vm.OnSliderChanged = () => RequestResimulation();
        if (vm.LaserConfig != null)
        {
            // Laser changes (on/off #690, wavelength, power) re-simulate the live
            // overlay and repaint the canvas laser icon.
            vm.LaserConfig.PropertyChanged += (_, e) =>
            {
                // InputPower streams continuously from the panel slider while the CW
                // overlay ignores source power — only role/wavelength changes need work here.
                if (ViewModels.Simulation.LaserConfig.IsPowerOnlyProperty(e.PropertyName))
                    return;
                RequestResimulation();
                RepaintRequested?.Invoke();
            };
        }
        Components.Add(vm);
        Router.AddComponentObstacle(component);

        foreach (var pin in component.PhysicalPins)
            AllPins.Add(new PinViewModel(pin, vm));

        if (component is ComponentGroup group)
        {
            foreach (var groupPin in group.ExternalPins)
                AllPins.Add(new PinViewModel(groupPin.InternalPin, vm));
        }

        return vm;
    }

    /// <summary>
    /// Deletes a component together with every wire to it or to anything nested in it. Unlike
    /// <see cref="RemoveComponent"/> (which ungrouping also uses while the group still lists its
    /// children), a deleted group takes the wires to its gates' pins along.
    /// </summary>
    public void DeleteComponent(ComponentViewModel component)
    {
        ConnectionManager.RemoveConnectionsForComponentTree(component.Component);
        SyncConnectionViewModels();
        RemoveComponent(component);
    }

    public void RemoveComponent(ComponentViewModel component)
    {
        Router.RemoveComponentObstacle(component.Component);
        ConnectionManager.RemoveConnectionsForComponent(component.Component);

        var pinsToRemove = AllPins.Where(p => p.ParentComponentViewModel == component).ToList();
        foreach (var pin in pinsToRemove) AllPins.Remove(pin);

        var connectionsToRemove = Connections
            .Where(c => c.Connection.StartPin.ParentComponent == component.Component ||
                        c.Connection.EndPin.ParentComponent == component.Component).ToList();
        foreach (var conn in connectionsToRemove) Connections.Remove(conn);

        Components.Remove(component);
        if (ConnectionManager.Connections.Count > 0) _ = RecalculateRoutesAsync();
        InvalidateSimulation();
    }

}

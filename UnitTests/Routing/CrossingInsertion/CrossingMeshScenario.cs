using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Canvas.CrossingInsertion;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Routing.CrossingInsertion;
using UnitTests.Helpers;
using UnitTests.Integration;
using UnitTests.Helpers.SyntheticRouting;

namespace UnitTests.Routing.CrossingInsertion;

/// <summary>
/// The crossing mesh fixture (<see cref="RoutingFixture.CrossingMesh"/>) with its router-placed
/// crossing chains, loaded through the real load path with the crossing binder attached
/// (adaptive insertion on or off), plus the move that makes chains stale: the group a chain
/// piece ends at goes 150 µm into the corridor between the two columns.
/// </summary>
internal sealed class CrossingMeshScenario
{
    /// <summary>Far enough that every route ending at the moved group goes stale.</summary>
    public const double MoveDistanceMicrometers = 150;

    private CrossingMeshScenario(DesignCanvasViewModel canvas, CrossingInsertionCanvasBinder binder)
    {
        Canvas = canvas;
        Binder = binder;
    }

    public DesignCanvasViewModel Canvas { get; }
    public CrossingInsertionCanvasBinder Binder { get; }
    public WaveguideConnectionManager Manager => Canvas.ConnectionManager;

    /// <summary>
    /// Loads the mesh, or with <paramref name="sealedWireFixture"/> the variant with one more wire
    /// (an MZI's second output into the 8 µm coupler input pair whose neighbour is taken) sealed
    /// by its block's routes, which cannot be placed (<see cref="RoutingFixture.CrossingMeshSealedWire"/>).
    /// </summary>
    public static async Task<CrossingMeshScenario> LoadAsync(bool adaptive, bool sealedWireFixture = false)
    {
        var (canvas, fileOps, _) = await MziFringeAnalysis.LoadDesignFromPath(await RoutingFixtures.PathAsync(
            sealedWireFixture ? RoutingFixture.CrossingMeshSealedWire : RoutingFixture.CrossingMesh));
        await fileOps.PostLoadRouting;
        var templates = TestPdkLoader.LoadAllTemplates();
        var preferred = CrossingComponentInstance.PreferredPdksOf(canvas.Components.Select(c => c.Component), templates);
        var binder = new CrossingInsertionCanvasBinder(
            canvas, () => CrossingComponentInstance.CreateFromTemplates(templates, preferred), action => action())
        {
            IsEnabled = adaptive,
        };
        var commands = new CAP.Avalonia.Commands.CommandManager();
        binder.UndoJournal.Attach(commands);
        canvas.CommandManager = commands;
        return new CrossingMeshScenario(canvas, binder);
    }

    /// <summary>The undo history the canvas and the crossing journal share.</summary>
    public CAP.Avalonia.Commands.CommandManager Commands => Canvas.CommandManager!;

    /// <summary>Moves <paramref name="group"/> through the undo history, like a drag on the canvas.</summary>
    public async Task MoveWithCommandAsync(ComponentViewModel group)
    {
        double dx = IntoCorridor(Canvas, group, MoveDistanceMicrometers);
        Commands.ExecuteCommand(new CAP.Avalonia.Commands.MoveComponentCommand(
            Canvas, group, group.X, group.Y, group.X + dx, group.Y));
        await Canvas.RecalculateRoutesAsync();
    }

    /// <summary>
    /// The x offset that moves <paramref name="item"/> <paramref name="distance"/> µm into the
    /// corridor between the mesh's two columns (right for the left column, left for the right
    /// one), so the move leaves every neighbour clear.
    /// </summary>
    public static double IntoCorridor(DesignCanvasViewModel canvas, ComponentViewModel item, double distance)
    {
        double centre = (canvas.ChipMinX + canvas.ChipMaxX) / 2;
        return item.X + item.Width / 2 < centre ? distance : -distance;
    }

    /// <summary>What the undo tests compare: crossings, connections, blocked wires and components.</summary>
    public (int Crossings, int Connections, int Blocked, HashSet<Component> Components) State() =>
        (Crossings().Count, Manager.Connections.Count, BlockedCount(),
         Canvas.Components.Select(vm => vm.Component).ToHashSet());

    public List<Component> Crossings() =>
        Canvas.Components.Select(vm => vm.Component).Where(CrossingComponentCatalog.IsCrossing).ToList();

    public int BlockedCount() => Manager.Connections.Count(c => c.IsBlockedFallback);

    /// <summary>
    /// The first group a chain piece leaving a crossing ends at, among the groups no blocked wire
    /// touches: the move makes that group's chains stale and leaves the sealed wire of
    /// <see cref="RoutingFixture.CrossingMeshSealedWire"/> as it is.
    /// </summary>
    public ComponentViewModel GroupToMove()
    {
        var blocked = Manager.Connections.Where(c => c.IsBlockedFallback).ToList();
        return Crossings()
            .SelectMany(Pieces)
            .SelectMany(p => new[] { p.StartPin.ParentComponent, p.EndPin.ParentComponent })
            .Where(c => !CrossingComponentCatalog.IsCrossing(c))
            .Select(TopLevelItemOf)
            .First(vm => !blocked.Any(new ComponentWireScope(vm.Component).Touches));
    }

    private ComponentViewModel TopLevelItemOf(Component part) =>
        Canvas.Components.Single(vm => vm.Component == part
            || (vm.Component is ComponentGroup g && g.GetAllComponentsRecursive().Contains(part)));

    /// <summary>Crossings with a piece ending directly at a pin inside <paramref name="moved"/>.</summary>
    public List<Component> CrossingsDockedTo(ComponentViewModel moved)
    {
        var scope = new ComponentWireScope(moved.Component);
        return Manager.Connections
            .Where(scope.Touches)
            .SelectMany(c => new[] { c.StartPin.ParentComponent, c.EndPin.ParentComponent })
            .Where(CrossingComponentCatalog.IsCrossing)
            .Distinct()
            .ToList();
    }

    public List<WaveguideConnection> Pieces(Component crossing) =>
        Manager.Connections.Where(c => c.StartPin.ParentComponent == crossing || c.EndPin.ParentComponent == crossing).ToList();

    public async Task MoveAndRouteAsync(ComponentViewModel group)
    {
        Canvas.MoveComponent(group, IntoCorridor(Canvas, group, MoveDistanceMicrometers), 0);
        await Canvas.RecalculateRoutesAsync();
    }
}

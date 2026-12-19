using CAP.Avalonia.Services.WaveguideCompanions;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels;
using CAP_Core.Components.Core;
using CAP_Core.Components.Process;
using CAP_Core.Routing.MetalRouting;
using CAP_DataAccess.Components.ComponentDraftMapper;

namespace CAP.Avalonia.ViewModels.Shell;

/// <summary>Live process policy shared by placement, routing, validation and export.</summary>
public sealed class ProcessRoutingContext
{
    private readonly DesignCanvasViewModel _canvas;
    private readonly LeftPanelViewModel _library;
    private readonly Func<ActiveProcessSelection?> _designProcess;

    public ProcessRoutingContext(DesignCanvasViewModel canvas, LeftPanelViewModel library,
        Func<ActiveProcessSelection?> designProcess)
    {
        _canvas = canvas;
        _library = library;
        _designProcess = designProcess;
        Placement = CreatePlacement(canvas, library, designProcess);
        AgentPlacement = CreatePlacement(canvas, library, designProcess);
        CompanionLayers = new WaveguideCompanionLayerProvider(
            () => library.AllTemplates, library.GetLoadedPdkDrafts,
            () => WaveguideCompanionSpecResolver.FromActiveProcess(
                designProcess(), library.GetLoadedPdkDrafts(), LiveMemberPdkNames()));
    }

    /// <summary>
    /// The same process rules as <see cref="Placement"/> without its interactive placement lock:
    /// external agents set the process through their own tools and never see the canvas card.
    /// </summary>
    public PlacementPolicyContext AgentPlacement { get; }

    private PlacementPolicyContext CreatePlacement(DesignCanvasViewModel canvas, LeftPanelViewModel library,
        Func<ActiveProcessSelection?> designProcess) => new(
            getActiveProcess: () => canvas.Dies.ActiveDie?.ProcessBinding ?? designProcess(),
            getProcessAgnosticPdkNames: library.GetProcessAgnosticPdkNames,
            resolveComponentPdkSource: component => ComponentPdkSourceResolver.Resolve(component, library.AllTemplates),
            resolveLiveMemberPdkNames: () => canvas.Dies.ActiveDie is { ProcessBinding: { } process } die
                ? library.DieScopePdkNames(process, die.Die?.EnabledPdkNames)
                : designProcess() is { } active ? library.ResolveLiveMemberPdkNames(active) : null,
            getProcessCatalog: BuildCatalog);

    // Assembly roots have no canvas-wide routing/check process. Placement still uses the
    // design process there; this distinction is intentional and must not be flattened.
    public ActiveProcessSelection? CanvasScopeProcess =>
        _canvas.Dies.ActiveDie is { } die ? die.ProcessBinding
        : _canvas.Dies.IsAssemblyRoot ? null : _designProcess();

    public PlacementPolicyContext Placement { get; }
    public WaveguideCompanionLayerProvider CompanionLayers { get; }
    public IReadOnlyList<ProcessGroup> BuildCatalog() => ProcessCatalog.BuildGroups(_library.GetLoadedPdkProcessEntries());
    public IReadOnlyCollection<string>? LiveMemberPdkNames() =>
        CanvasScopeProcess is { } process ? _library.ResolveLiveMemberPdkNames(process) : null;
    /// <summary>Uses the scoped components' PDKs within the process and explicit die PDK selection.</summary>
    public MetalRoutingSpec MetalSpec() => MetalRoutingSpecFactory.FromActiveProcess(
        CanvasScopeProcess, _library.GetLoadedPdkDrafts(),
        _canvas.Dies.ActiveDie is { ProcessBinding: { } process } die
            ? _library.DieScopePdkNames(process, die.Die?.EnabledPdkNames)
            : LiveMemberPdkNames(), ComponentPdkSources());

    private IEnumerable<string> ComponentPdkSources() => _canvas.Components
        .SelectMany(vm => vm.Component is ComponentGroup group
            ? group.GetAllComponentsRecursive().Where(c => c is not ComponentGroup)
                .Select(c => ComponentPdkSourceResolver.Resolve(c, _library.AllTemplates))
            : new[] { vm.TemplatePdkSource ?? ComponentPdkSourceResolver.Resolve(vm.Component, _library.AllTemplates) })
        .OfType<string>();

    /// <summary>The GDS layer the canvas-scope process draws its waveguide core on, or null.</summary>
    public (int Layer, int DataType)? WaveguideCoreLayer() => WaveguideCoreLayerResolver.FromActiveProcess(
        CanvasScopeProcess, _library.GetLoadedPdkDrafts(), LiveMemberPdkNames());
    public double MinBendRadius() => WaveguideBendRadiusResolver.Resolve(
        CanvasScopeProcess, _library.GetLoadedPdkDrafts(), LiveMemberPdkNames());

    /// <summary>Capture library inputs on the UI thread before routing visits connections.</summary>
    public Func<PhysicalPin, PhysicalPin, double?> BuildConnectionFloorProvider()
    {
        var templates = _library.AllTemplates.ToList();
        var drafts = _library.GetLoadedPdkDrafts().ToList();
        return (start, end) => WaveguideBendRadiusResolver.ResolveForEndpointPdkNames(SourceOf(start), SourceOf(end), drafts);
        string? SourceOf(PhysicalPin pin) => pin.ParentComponent is { } component
            ? ComponentPdkSourceResolver.Resolve(component, templates) : null;
    }
}

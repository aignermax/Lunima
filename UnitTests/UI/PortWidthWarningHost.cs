using Avalonia.Controls;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP.Avalonia.ViewModels.Components.AddCustomComponent;
using CAP.Avalonia.ViewModels.Solvers;
using CAP.Avalonia.Views;
using CAP_Core;
using CAP_Core.Export;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CAP_DataAccess.Persistence.PIR;
using Moq;

namespace UnitTests.UI;

/// <summary>Actual instance and definition hosts with deterministic geometry and solver boundaries.</summary>
internal sealed class PortWidthWarningHost : IAsyncDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lunima-port-width-" + Guid.NewGuid().ToString("N"));
    private readonly IAsyncDisposable _owner;
    private readonly FdtdBackendSelectionViewModel? _selection;
    internal FdtdRunViewModel Run { get; }
    internal Window Window { get; }
    internal ErrorConsoleService Console { get; } = new();
    internal Func<bool> HasResult { get; }

    internal static NazcaPreviewResult Preview() => new()
    {
        Success = true, XMin = -1, XMax = 20, YMin = -0.4, YMax = 0.4,
        Pins = [new() { Name = "in", X = 0, Angle = 180, Width = 0.5 }, new() { Name = "out", X = 20 }],
        Polygons = [new() { Layer = 1, Vertices = [(0, -0.4), (20, -0.4), (20, 0.4), (0, 0.4)] }],
    };

    internal PortWidthWarningHost(bool definition, bool cloud, IFdtdSMatrixService service,
        Func<NazcaPreviewResult>? preview = null)
    {
        preview ??= Preview;
        Directory.CreateDirectory(_root);
        var registry = new FdtdBackendRegistry(new Dictionary<FdtdBackendType, IFdtdSMatrixService>
        {
            [FdtdBackendType.MeepDocker] = service, [FdtdBackendType.Tidy3D] = service,
        }, new UserPreferencesService(Path.Combine(_root, "prefs.json")));
        if (definition)
        {
            var renderer = new Mock<IPdkGeometryRenderer>();
            renderer.Setup(r => r.RenderRawCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => preview());
            var process = new ProcessDefinition { Name = "Lab SOI" };
            var store = new UserPdkStore(_root, new PdkJsonSaver(), new PdkLoader());
            store.SaveToNamedPdk("Lab", process, new PdkComponentDraft
            {
                Name = "Seed", WidthMicrometers = 20, HeightMicrometers = 0.8,
                RawCodeBackend = "gdsfactory", RawCode = "component = fixture()",
                Pins = [new() { Name = "in" }, new() { Name = "out" }],
            }, "gdsfactory", null);
            var editor = new NewComponentViewModel(Helpers.SParameterImportTestCatalog.Create(),
                new ComponentGeometryExtractor(renderer.Object, renderer.Object), service, store, [process],
                Console, registry) { ComponentName = "Straight waveguide", Code = "component = fixture()" };
            Run = editor.FdtdRun;
            Window = new NewComponentWindow { DataContext = editor };
            HasResult = () => editor.HasSMatrix;
            _owner = editor;
        }
        else
        {
            _selection = new FdtdBackendSelectionViewModel(registry);
            var stored = new Dictionary<string, ComponentSMatrixData>();
            var settings = new ComponentSettingsDialogViewModel(Helpers.SParameterImportTestCatalog.Create(),
                Mock.Of<IFileDialogService>(), Console,
                createFdtdRun: host => new FdtdRunViewModel(host, service, _selection, errorConsole: Console),
                fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(
                    ComponentFdtdRequestFactory.BuildFromPreview(preview(), preview().Pins.Select(p => p.Name).ToArray())));
            settings.Configure("guide", "guide", "Straight waveguide", stored,
                liveComponent: TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
            Run = settings.FdtdRun;
            Window = new ComponentSettingsDialog { DataContext = settings };
            HasResult = () => stored.ContainsKey("guide");
            _owner = settings;
        }
        Run.BackendSelection!.SelectedBackend = cloud ? FdtdBackendType.Tidy3D : FdtdBackendType.MeepDocker;
        Run.Mode.AvailableMemoryBytes = () => 64L << 30;
        Run.RefreshRunEstimate();
        Window.Show();
    }

    public async ValueTask DisposeAsync()
    {
        await _owner.DisposeAsync();
        if (_selection != null) await _selection.StopAsync();
        Window.Close();
        Directory.Delete(_root, recursive: true);
    }
}

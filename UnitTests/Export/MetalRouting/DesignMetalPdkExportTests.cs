using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.GdsFactoryExport;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Export;
using CAP.Avalonia.ViewModels.Hierarchy;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.ViewModels.Shell;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Components.Creation;
using CAP_Core.Components.Process;
using CAP_Core.Export;
using CAP_Core.Preferences;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Persistence.NativeDesign;
using Moq;
using Shouldly;

namespace UnitTests.Export.MetalRouting;

/// <summary>Real bundled PDKs retain their routing metal through native persistence and both exporters.</summary>
public class DesignMetalPdkExportTests
{
    /// <summary>An EBeam design exports M2_ROUTER before and after reload, for either PDK load order.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EBeamOnly_SaveReloadAndExport_UsesLayer12(bool reverse)
    {
        var path = Path.Combine(Path.GetTempPath(), $"metal-pdk-{Guid.NewGuid():N}.lun");
        var canvas = new DesignCanvasViewModel();
        var library = Library(canvas, reverse);
        using var files = FileOperations(canvas, library);
        var context = new ProcessRoutingContext(canvas, library, () => files.ActiveProcess);
        files.ProcessCatalogProvider = context.BuildCatalog;
        files.SetActiveProcess(ActiveProcessSelection.ForGroup(context.BuildCatalog()
            .Single(g => g.MemberPdkNames.Contains("SiEPIC EBeam PDK"))));
        files.ActiveProcess!.MemberPdkNames.ShouldContain("Demo PDK");
        var pad = library.AllTemplates.Single(t => t.PdkSource == "SiEPIC EBeam PDK" && t.Name == "Bond Pad");
        AddPad(canvas, pad, 0);
        AddPad(canvas, pad, 300);
        canvas.Connections.Add(new WaveguideConnectionViewModel(new WaveguideConnection
        {
            StartPin = canvas.Components[0].Component.PhysicalPins.Single(),
            EndPin = canvas.Components[1].Component.PhysicalPins.Single()
        }));
        AssertExports(canvas, context);
        try
        {
            (await files.SaveDesignToPathAsync(path)).ShouldBeTrue();
            var reloaded = new DesignCanvasViewModel();
            var reloadedLibrary = Library(reloaded, !reverse);
            using var reloadedFiles = FileOperations(reloaded, reloadedLibrary);
            var reloadedContext = new ProcessRoutingContext(reloaded, reloadedLibrary, () => reloadedFiles.ActiveProcess);
            reloadedFiles.ProcessCatalogProvider = reloadedContext.BuildCatalog;
            (await reloadedFiles.LoadDesignFromPathAsync(path)).ShouldBeTrue();
            await reloadedFiles.PostLoadRouting;
            reloaded.Components.Count.ShouldBe(2);
            reloaded.Components.ShouldAllBe(vm => vm.TemplatePdkSource == "SiEPIC EBeam PDK");
            reloaded.Connections.ShouldHaveSingleItem().Connection.IsElectrical.ShouldBeTrue();
            AssertExports(reloaded, reloadedContext);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Nested group contents count, while a group's library label is not a component vote.</summary>
    [Fact]
    public void NestedEBeamComponents_SelectTheirOwnMetal()
    {
        var canvas = new DesignCanvasViewModel();
        var library = Library(canvas, false);
        var context = new ProcessRoutingContext(canvas, library, () => new ActiveProcessSelection(
            "SOI", null, new[] { "Demo PDK", "SiEPIC EBeam PDK" }, false));
        var pad = library.AllTemplates.Single(t => t.PdkSource == "SiEPIC EBeam PDK" && t.Name == "Bond Pad");
        var inner = new ComponentGroup("inner");
        inner.AddChild(ComponentTemplates.CreateFromTemplate(pad, 0, 0));
        var outer = new ComponentGroup("outer");
        outer.AddChild(inner);
        canvas.Components.Add(new ComponentViewModel(outer, templatePdkSource: "Demo PDK"));

        context.MetalSpec().MetalGdsLayer.ShouldBe(12);
    }

    /// <summary>An empty die honors its explicit enabled PDK subset rather than the process's first member.</summary>
    [Fact]
    public void EmptyDie_UsesExplicitPdkSubset()
    {
        var canvas = new DesignCanvasViewModel();
        var library = Library(canvas, false);
        var process = new ActiveProcessSelection("SOI", null, new[] { "Demo PDK", "SiEPIC EBeam PDK" }, false);
        var context = new ProcessRoutingContext(canvas, library, () => process);
        var die = new ComponentGroup("EBeam die")
        {
            ProcessBinding = process,
            Die = new CAP_Core.Components.Dies.DieDefinition(1000, 1000, EnabledPdkNames: new[] { "SiEPIC EBeam PDK" })
        };
        canvas.Components.Add(new ComponentViewModel(die));
        canvas.Groups.EnterGroupEditMode(die);

        canvas.Dies.ActiveDie.ShouldBeSameAs(die);
        context.MetalSpec().MetalGdsLayer.ShouldBe(12);
    }

    private static void AssertExports(DesignCanvasViewModel canvas, ProcessRoutingContext context)
    {
        var spec = context.MetalSpec();
        spec.MetalGdsLayer.ShouldBe(12);
        spec.MetalGdsDatatype.ShouldBe(0);
        var nazca = new SimpleNazcaExporter().Export(canvas, metalSpec: spec);
        var gdsFactory = new GdsFactoryExporter().Export(canvas,
            new GdsFactoryExportOptions(GdsFactoryComponentMode.StandaloneStubs), metalSpec: spec);
        foreach (var script in new[] { nazca, gdsFactory })
        {
            script.ShouldContain("layer=(12, 0)");
            script.ShouldNotContain("layer=(11, 0)");
        }
    }

    private static void AddPad(DesignCanvasViewModel canvas, ComponentTemplate pad, double x) =>
        canvas.AddComponent(ComponentTemplates.CreateFromTemplate(pad, x, 0), pad.Name, pad.PdkSource);

    private static LeftPanelViewModel Library(DesignCanvasViewModel canvas, bool reverse)
    {
        var groups = new GroupLibraryManager();
        var library = new LeftPanelViewModel(new BundledPdkCatalog(AppContext.BaseDirectory), canvas,
            groups, new PdkLoader(), Mock.Of<IPdkLibraryPreferences>(), Mock.Of<IPanelLayoutPreferences>(),
            new HierarchyPanelViewModel(canvas), new PdkManagerViewModel(), new ComponentLibraryViewModel(groups));
        var names = new[] { "demo-pdk.json", "siepic-ebeam-pdk.json" };
        if (reverse) Array.Reverse(names);
        library.LoadBundledPdkFiles(names.Select(name => Path.Combine(AppContext.BaseDirectory, "PDKs", name)));
        return library;
    }

    private static FileOperationsViewModel FileOperations(DesignCanvasViewModel canvas, LeftPanelViewModel library) =>
        new(Mock.Of<IUrlLauncher>(), new NativeDesignFileStore(), canvas, new CommandManager(),
            new SimpleNazcaExporter(), new SaxExporter(), library.AllTemplates,
            new GdsExportViewModel(new GdsExportService(), new PythonDiscoveryService()),
            new PhotonTorchExportViewModel(Mock.Of<IUrlLauncher>(), new PhotonTorchExporter(), canvas), null!);
}

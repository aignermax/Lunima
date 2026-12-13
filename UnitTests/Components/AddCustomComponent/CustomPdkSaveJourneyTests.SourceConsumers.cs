using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Controls.Canvas.ComponentPreview;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.Services.GdsFactoryExport;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Core;
using CAP_Core.Components.Creation;
using CAP_Core.Export;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.Components.AddCustomComponent;

public sealed partial class CustomPdkSaveJourneyTests
{
    /// <summary>Normalized override geometry aligns with canvas pins despite template calibration.</summary>
    [AvaloniaFact]
    public async Task ComponentSourceBridge_ExportUsesOverrideHeightInsteadOfTemplateAnchor()
    {
        Seed();
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        template.NazcaOriginOffsetX = 7;
        template.NazcaOriginOffsetY = -3;
        initial.Canvas.AddComponent(ComponentTemplates.CreateFromTemplate(template, 10, 10), Guide, PdkName);
        var component = initial.Canvas.Components[0].Component;
        component.HeightMicrometers.ShouldBe(0.5);
        var renderer = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        renderer.Setup(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NazcaPreviewResult
            {
                Success = true, XMin = -6, XMax = 14, YMin = -1, YMax = 3,
                Pins = new List<NazcaPreviewPin>()
                {
                    new() { Name = "a0", X = -6, Y = 1, Angle = 180, Width = 0.5 },
                    new() { Name = "b0", X = 14, Y = 1, Angle = 0, Width = 0.5 }
                },
                Polygons = new List<NazcaPreviewPolygon>()
                {
                    new() { Layer = 1, Vertices = new List<(double, double)> { (-6, -1), (14, -1), (14, 3), (-6, 3) } }
                }
            });
        var bridge = Bridge(initial, new ComponentGeometryExtractor(renderer.Object, renderer.Object));
        Payload(await bridge.Call("set_component_source", new { id = component.Identifier, code = CorrectCode }));
        component.SourceOverride.ShouldNotBeNull().HeightUm.ShouldBe(4);
        var script = new GdsFactoryExporter().Export(initial.Canvas, new(GdsFactoryComponentMode.StandaloneStubs));
        script.ShouldContain("_source_ref.dmove((-_source_ref.dxmin, -_source_ref.dymin))");
        script.ShouldContain("ref_0.move((10.00, -14.00))");
        // The raw output port (14, 1) normalizes to (20, 2) before placement.
        NazcaCoordinateMapper.GetPinNazcaPosition(component.PhysicalPins.Single(p => p.Name == "b0"))
            .ShouldBe((10d + 20, -14d + 2));
    }

    /// <summary>Preview identity, solver geometry and export use the same instance source after repair.</summary>
    [AvaloniaTheory]
    [InlineData("nazca")]
    [InlineData("gdsfactory")]
    public async Task ComponentSourceBridge_ConsumersUseOverride(string backend)
    {
        Seed();
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        template.RawCodeBackend = backend;
        initial.Canvas.AddComponent(ComponentTemplates.CreateFromTemplate(template, 10, 10), Guide, PdkName);
        var component = initial.Canvas.Components[0].Component;
        var oldKey = GdsPreviewKey.ForComponent(component).Hash();
        var bridge = Bridge(initial);
        Payload(await bridge.Call("set_component_source", new { id = component.Identifier, code = CorrectCode }));
        var key = GdsPreviewKey.ForComponent(component);
        key.IsRenderable.ShouldBeTrue();
        key.SourceCode.ShouldBe(CorrectCode);
        key.SourceBackend.ShouldBe(backend);
        key.Hash().ShouldNotBe(oldKey);
        var nazca = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        var gf = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        var selected = backend == "nazca" ? nazca : gf;
        selected.Setup(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>())).ReturnsAsync(Preview(20));
        var request = await new ComponentFdtdRequestFactory(nazca.Object, gf.Object).BuildAsync(component);
        request.ShouldNotBeNull().Ports.Count.ShouldBe(2);
        request.Ports.ShouldAllBe(p => p.Width == 0.5);
        selected.Verify(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>()), Times.Once);
        (backend == "nazca" ? gf : nazca).VerifyNoOtherCalls();
        var script = backend == "nazca"
            ? new SimpleNazcaExporter().Export(initial.Canvas, library: initial.Library.AllTemplates)
            : new GdsFactoryExporter().Export(initial.Canvas, new(GdsFactoryComponentMode.UbcPdkCells));
        script.ShouldContain(backend == "nazca" ? CorrectCode : JsonSerializer.Serialize(CorrectCode));
        var clone = (Component)component.Clone();
        clone.SourceOverride.ShouldBe(component.SourceOverride);
        var group = new ComponentGroup("source prefab");
        group.AddChild(clone);
        var restored = GroupTemplateSerializer.Deserialize(GroupTemplateSerializer.Serialize(group));
        restored.ShouldNotBeNull().ChildComponents.ShouldHaveSingleItem().SourceOverride
            .ShouldNotBeNull().Code.ShouldBe(CorrectCode);
    }
}

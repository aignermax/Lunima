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
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.Components.AddCustomComponent;

public sealed partial class CustomPdkSaveJourneyTests
{
    /// <summary>Normalized override geometry aligns with canvas pins despite template calibration.</summary>
    [AvaloniaTheory]
    [InlineData("nazca")]
    [InlineData("gdsfactory")]
    public async Task ComponentSourceBridge_ExportUsesOverrideHeightInsteadOfTemplateAnchor(string backend)
    {
        Seed();
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        template.RawCodeBackend = backend;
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
        if (backend == "nazca")
        {
            var script = new SimpleNazcaExporter().Export(initial.Canvas, library: initial.Library.AllTemplates);
            script.ShouldContain(".put(-_bb[0], -_bb[1])");
            script.ShouldContain("nd.Pin('a0').put(0.00, 2.00,");
            script.ShouldContain("nd.Pin('b0').put(20.00, 2.00, 0)");
            script.ShouldContain(".put('org', 10.00, -14.00, 0)");
            var anchor = NazcaCoordinateMapper.GetStubAnchor(component);
            anchor.ShouldBe((0d, 4d));
            var placement = NazcaCoordinateMapper.GetCellPlacement(component, null);
            // Raw polygon bounds normalize to (0, 0)-(20, 4), then occupy the canvas footprint.
            (placement.X, placement.Y + 4).ShouldBe((component.PhysicalX, -component.PhysicalY));
            foreach (var pin in component.PhysicalPins)
                (placement.X + pin.OffsetXMicrometers - anchor.OffsetX,
                    placement.Y + anchor.OffsetY - pin.OffsetYMicrometers)
                    .ShouldBe(NazcaCoordinateMapper.GetPinNazcaPosition(pin));
        }
        else
        {
            var script = new GdsFactoryExporter().Export(initial.Canvas, new(GdsFactoryComponentMode.StandaloneStubs));
            script.ShouldContain("_source_ref.dmove((-_source_ref.dxmin, -_source_ref.dymin))");
            script.ShouldContain("ref_0.move((10.00, -14.00))");
        }
        // The raw output port (14, 1) normalizes to (20, 2) before placement.
        NazcaCoordinateMapper.GetPinNazcaPosition(component.PhysicalPins.Single(p => p.Name == "b0"))
            .ShouldBe((10d + 20, -14d + 2));
    }

    /// <summary>Saved source ports survive definition pin renames and additions in both native loaders.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ComponentSourceBridge_ReloadAfterDefinitionPinsChange(bool grouped)
    {
        var path = Seed();
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        var instance = ComponentTemplates.CreateFromTemplate(template, 10, 10);
        instance.PhysicalPins[0].LogicalPin!.MatterType = MatterType.Electricity;
        instance.PhysicalPins[0].PortType = "electrical";
        instance.PhysicalPins[1].LogicalPin!.Polarization = PolarizationKind.TM;
        instance.PhysicalPins[1].PortType = "optical";
        initial.Canvas.AddComponent(instance, Guide, PdkName);
        Payload(await Bridge(initial).Call("set_component_source", new { id = instance.Identifier, code = CorrectCode }));
        var savedPins = instance.SourceOverride!.Pins.ToArray();
        if (grouped)
        {
            initial.Canvas.Components.Clear();
            var group = new ComponentGroup("Source group");
            group.AddChild(instance);
            initial.Canvas.AddComponent(group);
        }
        var file = Path.Combine(_root, "changed-definition.lun");
        using var save = Files(initial.Canvas, initial.Library);
        (await save.SaveDesignToPathAsync(file)).ShouldBeTrue();

        var draft = new PdkLoader().LoadFromFileForEditing(path);
        var definition = draft.Components.Single(c => c.Name == Guide);
        definition.Pins[0].Name = "renamed_input";
        definition.Pins.Add(new PhysicalPinDraft
            { Name = "extra", OffsetXMicrometers = 5, OffsetYMicrometers = 0.25, AngleDegrees = 0 });
        new PdkJsonSaver().SaveToFile(draft, path);
        var fresh = await FreshLibrary();
        var current = fresh.Library.AllTemplates.Single(t => t.Name == Guide);
        current.PinDefinitions.Select(p => p.Name).ShouldBe(new[] { "renamed_input", "b0", "extra" });
        using var load = Files(fresh.Canvas, fresh.Library);
        (await load.LoadDesignFromPathAsync(file)).ShouldBeTrue();
        var restored = fresh.Canvas.Components.ShouldHaveSingleItem().Component;
        if (grouped) restored = ((ComponentGroup)restored).ChildComponents.ShouldHaveSingleItem();
        restored.Id.ShouldBe(instance.Id);
        restored.Identifier.ShouldBe(instance.Identifier);
        restored.SourceOverride.ShouldNotBeNull().Pins.ShouldBe(savedPins);
        restored.PhysicalPins.Select(p => p.Name).ShouldBe(new[] { "a0", "b0" });
        restored.PhysicalPins.Select(p => p.LogicalPin!.Name).ShouldBe(new[] { "a0", "b0" });
        restored.PhysicalPins[1].GetAbsolutePosition().ShouldBe(instance.PhysicalPins[1].GetAbsolutePosition());
        restored.PhysicalPins[1].WaveguideWidthMicrometers.ShouldBe(0.5);
        restored.PhysicalPins[0].LogicalPin!.MatterType.ShouldBe(MatterType.Electricity);
        restored.PhysicalPins[0].PortType.ShouldBe("electrical");
        restored.PhysicalPins[1].LogicalPin!.MatterType.ShouldBe(MatterType.Light);
        restored.PhysicalPins[1].LogicalPin!.Polarization.ShouldBe(PolarizationKind.TM);
        restored.PhysicalPins[1].PortType.ShouldBe("optical");
        restored.WidthMicrometers.ShouldBe(20);
        restored.WaveLengthToSMatrixMap.ShouldBeEmpty();
        ComponentTemplates.CreateFromTemplate(current, 60, 10).PhysicalPins.Select(p => p.Name)
            .ShouldBe(new[] { "renamed_input", "b0", "extra" });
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

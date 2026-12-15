using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Export;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.Components.AddCustomComponent;

public sealed partial class CustomPdkSaveJourneyTests
{
    /// <summary>Both source scopes expose the shared pin findings and clear them after repair.</summary>
    [AvaloniaTheory]
    [InlineData(false, "Away")]
    [InlineData(false, "Inward")]
    [InlineData(false, "Width")]
    [InlineData(true, "Away")]
    [InlineData(true, "Inward")]
    [InlineData(true, "Width")]
    public async Task ComponentSourceBridge_PinFinding_ReadRepairReadAndReload(bool instanceTarget, string fault)
    {
        var path = Seed();
        var before = File.ReadAllBytes(path);
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        foreach (var x in new[] { 10, 60 })
            initial.Canvas.AddComponent(ComponentTemplates.CreateFromTemplate(template, x, 10), Guide, PdkName);
        var instance = initial.Canvas.Components[0].Component;
        var sibling = initial.Canvas.Components[1].Component;
        var polygonLength = fault == "Away" ? "0.5" : "20";
        var angle = fault == "Inward" ? "180" : "0";
        var width = fault == "Width" ? "0.8" : "0.5";
        var brokenCode = "import gdsfactory as gf\ncomponent = gf.Component()\n"
            + $"component.add_polygon([(0, 0), ({polygonLength}, 0), ({polygonLength}, 0.5), (0, 0.5)], layer=(1, 0))\n"
            + "component.add_port('a0', center=(0, 0.25), width=0.5, orientation=180, layer=(1, 0))\n"
            + $"component.add_port('b0', center=(20, 0.25), width={width}, orientation={angle}, layer=(1, 0))";
        const string warning = "Preview polygon warning";
        var preview = PinFaultPreview(fault, warning);
        var renderer = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        renderer.Setup(r => r.RenderRawCodeAsync(brokenCode, It.IsAny<CancellationToken>())).ReturnsAsync(preview);
        renderer.Setup(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>())).ReturnsAsync(Preview(20));
        var bridge = Bridge(initial, new ComponentGeometryExtractor(renderer.Object, renderer.Object));
        object Selector() => instanceTarget ? new { id = instance.Identifier } : new { type = Guide, pdk = PdkName };
        object Update(string code) => instanceTarget ? new { id = instance.Identifier, code } : new { type = Guide, pdk = PdkName, code };

        var written = Payload(await bridge.Call("set_component_source", Update(brokenCode))).GetProperty("source");
        var diagnostics = written.GetProperty("diagnostics");
        diagnostics.GetProperty("accepted").GetBoolean().ShouldBeTrue();
        diagnostics.GetProperty("attempted_code").GetString().ShouldBe(brokenCode);
        var finding = diagnostics.GetProperty("findings").EnumerateArray().ShouldHaveSingleItem();
        finding.GetProperty("pin_name").GetString().ShouldBe("b0");
        finding.GetProperty("line").GetInt32().ShouldBe(5);
        finding.GetProperty("is_error").GetBoolean().ShouldBe(fault != "Width");
        finding.GetProperty("message").GetString().ShouldNotBeNullOrWhiteSpace();
        var expected = CAP.Avalonia.Services.PinGeometry.EditorDiagnostic.FromPreview(brokenCode, preview).Single();
        finding.GetProperty("message").GetString().ShouldBe(expected.Message);
        var read = Payload(await bridge.Call("get_component_source", Selector()));
        read.GetProperty("diagnostics").GetRawText().ShouldBe(diagnostics.GetRawText());
        read.GetProperty("diagnostics_available").GetBoolean().ShouldBeTrue();
        if (instanceTarget) diagnostics.GetProperty("message").GetString().ShouldContain(warning);

        var repaired = Payload(await bridge.Call("set_component_source", Update(CorrectCode))).GetProperty("source");
        repaired.GetProperty("diagnostics").GetProperty("findings").GetArrayLength().ShouldBe(0);
        read = Payload(await bridge.Call("get_component_source", Selector()));
        read.GetProperty("code").GetString().ShouldBe(CorrectCode);
        read.GetProperty("diagnostics").GetRawText().ShouldBe(repaired.GetProperty("diagnostics").GetRawText());
        if (instanceTarget)
        {
            Payload(await bridge.Call("undo", new { }));
            instance.SourceOverride.ShouldNotBeNull().Code.ShouldBe(brokenCode);
            Payload(await bridge.Call("redo", new { }));
            instance.SourceOverride.ShouldNotBeNull().Code.ShouldBe(CorrectCode);
            sibling.SourceOverride.ShouldBeNull();
            template.WidthMicrometers.ShouldBe(10);
            File.ReadAllBytes(path).ShouldBe(before);
            var file = Path.Combine(_root, "pin-repair.lun");
            using var save = Files(initial.Canvas, initial.Library);
            (await save.SaveDesignToPathAsync(file)).ShouldBeTrue();
            var fresh = await FreshLibrary();
            using var load = Files(fresh.Canvas, fresh.Library);
            (await load.LoadDesignFromPathAsync(file)).ShouldBeTrue();
            var restored = fresh.Canvas.Components.Single(v => v.Component.Identifier == instance.Identifier).Component;
            restored.SourceOverride.ShouldNotBeNull().Code.ShouldBe(CorrectCode);
            var freshRead = Payload(await Bridge(fresh).Call("get_component_source", new { id = restored.Identifier }));
            freshRead.GetProperty("diagnostics_available").GetBoolean().ShouldBeFalse();
        }
        else await AssertFreshPlacementRoundTrip(path);
        renderer.Verify(r => r.RenderRawCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    private static NazcaPreviewResult PinFaultPreview(string fault, string warning)
    {
        var length = fault == "Away" ? 0.5 : 20;
        return new()
        {
            Success = true, PolygonWarning = warning, XMin = 0, XMax = 20, YMin = 0, YMax = 0.5,
            Pins = [
                new() { Name = "a0", X = 0, Y = 0.25, Angle = 180, Width = 0.5 },
                new() { Name = "b0", X = 20, Y = 0.25, Angle = fault == "Inward" ? 180 : 0,
                    Width = fault == "Width" ? 0.8 : 0.5 }
            ],
            Polygons = [new() { Layer = 1, Vertices = [(0, 0), (length, 0), (length, 0.5), (0, 0.5)] }]
        };
    }

    /// <summary>A rejected attempt keeps its findings attached to attempted, not stored, source.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ComponentSourceBridge_RejectedPinFinding_RemainsReadable(bool instanceTarget)
    {
        var path = Seed();
        var before = File.ReadAllBytes(path);
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        initial.Canvas.AddComponent(ComponentTemplates.CreateFromTemplate(template, 10, 10), Guide, PdkName);
        var id = initial.Canvas.Components[0].Component.Identifier;
        object selector = instanceTarget ? new { id } : new { type = Guide, pdk = PdkName };
        object update = instanceTarget ? new { id, code = InvalidCode } : new { type = Guide, pdk = PdkName, code = InvalidCode };
        var bridge = Bridge(initial);
        var original = Payload(await bridge.Call("get_component_source", selector)).GetProperty("code").GetString();
        (await bridge.Call("set_component_source", update)).GetProperty("isError").GetBoolean().ShouldBeTrue();
        var read = Payload(await bridge.Call("get_component_source", selector));
        read.GetProperty("code").GetString().ShouldBe(original);
        var diagnostics = read.GetProperty("diagnostics");
        diagnostics.GetProperty("accepted").GetBoolean().ShouldBeFalse();
        diagnostics.GetProperty("attempted_code").GetString().ShouldBe(InvalidCode);
        var finding = diagnostics.GetProperty("findings").EnumerateArray().ShouldHaveSingleItem();
        finding.GetProperty("pin_name").GetString().ShouldBe("b0");
        finding.GetProperty("is_error").GetBoolean().ShouldBeTrue();
        finding.GetProperty("line").ValueKind.ShouldBe(JsonValueKind.Null);
        File.ReadAllBytes(path).ShouldBe(before);
        bridge.Commands.CanUndo.ShouldBeFalse();
    }

    [AvaloniaFact]
    public async Task ComponentSourceBridge_InstanceWarningSurvivesWriteAndRead()
    {
        Seed();
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        initial.Canvas.AddComponent(ComponentTemplates.CreateFromTemplate(template, 10, 10), Guide, PdkName);
        var id = initial.Canvas.Components[0].Component.Identifier;
        const string warning = "Polygon support is unavailable.";
        var renderer = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        renderer.Setup(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Preview(20, warning));
        var bridge = Bridge(initial, new ComponentGeometryExtractor(renderer.Object, renderer.Object));
        var written = Payload(await bridge.Call("set_component_source", new { id, code = CorrectCode }));
        written.GetProperty("source").GetProperty("diagnostics").GetProperty("message").GetString().ShouldContain(warning);
        var read = Payload(await bridge.Call("get_component_source", new { id }));
        read.GetProperty("diagnostics").GetProperty("message").GetString().ShouldContain(warning);
        read.GetProperty("diagnostics").GetProperty("accepted").GetBoolean().ShouldBeTrue();
    }

    /// <summary>A duplicate human-editable identifier cannot select an arbitrary instance.</summary>
    [AvaloniaFact]
    public async Task ComponentSourceBridge_AmbiguousIdentifier_DoesNotEditEitherInstance()
    {
        Seed();
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        foreach (var x in new[] { 10, 60 })
        {
            var component = ComponentTemplates.CreateFromTemplate(template, x, 10);
            component.Identifier = "duplicate";
            initial.Canvas.AddComponent(component, Guide, PdkName);
        }
        var bridge = Bridge(initial);
        var result = await bridge.Call("set_component_source", new { id = "duplicate", code = CorrectCode });
        result.GetProperty("isError").GetBoolean().ShouldBeTrue();
        result.ToString().ShouldContain("Ambiguous");
        initial.Canvas.Components.ShouldAllBe(v => v.Component.SourceOverride == null);
        bridge.Commands.CanUndo.ShouldBeFalse();
    }

    /// <summary>Missing source is explicit and reading it cannot execute a renderer.</summary>
    [AvaloniaFact]
    public async Task ComponentSourceBridge_MissingSource_IsNotSynthesized()
    {
        Seed();
        var initial = await FreshLibrary();
        initial.Library.AllTemplates.Single(t => t.Name == Guide).RawCode = null;
        var renderer = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        var bridge = Bridge(initial, new ComponentGeometryExtractor(renderer.Object, renderer.Object));
        var read = Payload(await bridge.Call("get_component_source", new { type = Guide, pdk = PdkName }));
        read.GetProperty("source_available").GetBoolean().ShouldBeFalse();
        read.GetProperty("code").ValueKind.ShouldBe(JsonValueKind.Null);
        renderer.VerifyNoOtherCalls();
    }

    /// <summary>The bundled definition guard runs before rendering or persistence.</summary>
    [AvaloniaFact]
    public async Task ComponentSourceBridge_BundledDefinition_RequiresNormalFork()
    {
        var path = Seed();
        var before = File.ReadAllBytes(path);
        var initial = await FreshLibrary();
        initial.Library.PdkManager.LoadedPdks.Clear();
        initial.Library.PdkManager.RegisterPdk(PdkName, path, isBundled: true, componentCount: 2);
        var renderer = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        var bridge = Bridge(initial, new ComponentGeometryExtractor(renderer.Object, renderer.Object));
        var result = await bridge.Call("set_component_source", new { type = Guide, pdk = PdkName, code = CorrectCode });
        result.GetProperty("isError").GetBoolean().ShouldBeTrue();
        result.ToString().ShouldContain("fork path");
        File.ReadAllBytes(path).ShouldBe(before);
        renderer.VerifyNoOtherCalls();
    }

    /// <summary>Renderer failures and exceptions are returned without mutating either target.</summary>
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ComponentSourceBridge_PreviewFailure_PreservesSource(bool instanceTarget, bool throws)
    {
        var path = Seed();
        var before = File.ReadAllBytes(path);
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        initial.Canvas.AddComponent(ComponentTemplates.CreateFromTemplate(template, 10, 10), Guide, PdkName);
        var renderer = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        var setup = renderer.Setup(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>()));
        if (throws) setup.ThrowsAsync(new InvalidOperationException("Renderer unavailable"));
        else setup.ReturnsAsync(new NazcaPreviewResult { Success = false, Error = "Renderer unavailable" });
        var bridge = Bridge(initial, new ComponentGeometryExtractor(renderer.Object, renderer.Object));
        object args = instanceTarget ? new { id = initial.Canvas.Components[0].Component.Identifier, code = CorrectCode }
            : new { type = Guide, pdk = PdkName, code = CorrectCode };
        var result = await bridge.Call("set_component_source", args);
        result.GetProperty("isError").GetBoolean().ShouldBeTrue();
        result.ToString().ShouldContain("Renderer unavailable");
        File.ReadAllBytes(path).ShouldBe(before);
        initial.Canvas.Components[0].Component.SourceOverride.ShouldBeNull();
        bridge.Commands.CanUndo.ShouldBeFalse();
    }

    /// <summary>Closing admission during preview revokes the existing save permission.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ComponentSourceBridge_ClosedAdmission_PreventsCommit(bool instanceTarget)
    {
        var path = Seed();
        var before = File.ReadAllBytes(path);
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        initial.Canvas.AddComponent(ComponentTemplates.CreateFromTemplate(template, 10, 10), Guide, PdkName);
        var renderer = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        BridgeHarness? bridge = null;
        Task? close = null;
        renderer.Setup(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>()))
            .Returns(() => { close = bridge!.Catalog.CloseAdmissionAsync(); return Task.FromResult(Preview(20)); });
        bridge = Bridge(initial, new ComponentGeometryExtractor(renderer.Object, renderer.Object));
        object args = instanceTarget ? new { id = initial.Canvas.Components[0].Component.Identifier, code = CorrectCode }
            : new { type = Guide, pdk = PdkName, code = CorrectCode };
        await Should.ThrowAsync<OperationCanceledException>(() => bridge.Catalog.InvokeAsync("set_component_source",
            JsonSerializer.SerializeToElement(args)));
        await close!.WaitAsync(TimeSpan.FromSeconds(5));
        File.ReadAllBytes(path).ShouldBe(before);
        initial.Canvas.Components[0].Component.SourceOverride.ShouldBeNull();
        bridge.Commands.CanUndo.ShouldBeFalse();
    }
}

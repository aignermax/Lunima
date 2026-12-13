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

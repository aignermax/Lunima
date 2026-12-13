using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Controls.Canvas.ComponentPreview;
using CAP.Avalonia.Services;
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

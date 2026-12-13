using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Controls.Canvas.ComponentPreview;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Core;
using CAP_Core.Export.Contracts;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.Components.AddCustomComponent;

public sealed partial class CustomPdkSaveJourneyTests
{
    [AvaloniaTheory]
    [InlineData("nazca", false)]
    [InlineData("gdsfactory", false)]
    [InlineData("nazca", true)]
    [InlineData("gdsfactory", true)]
    public async Task ComponentSourceBridge_LoadedSourceRequiresAuthorizedWriteBeforeAutomaticPreview(
        string backend, bool grouped)
    {
        Seed();
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        template.RawCodeBackend = backend;
        var instance = ComponentTemplates.CreateFromTemplate(template, 10, 10);
        initial.Canvas.AddComponent(instance, Guide, PdkName);
        Payload(await Bridge(initial).Call("set_component_source", new { id = instance.Identifier, code = CorrectCode }));

        var renderer = new Mock<IPdkPreviewBackend>();
        renderer.Setup(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Preview(20));
        await using var previews = new GdsPreviewRenderService(renderer.Object,
            new Mock<IGdsPreviewCache>().Object, renderer.Object);
        previews.TryGetPreview(instance);
        await previews.WaitForPendingAsync();
        renderer.Verify(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>()), Times.Once);
        if (grouped)
        {
            initial.Canvas.Components.Clear();
            var group = new ComponentGroup("Source group");
            group.AddChild(instance);
            initial.Canvas.AddComponent(group);
        }
        var file = Path.Combine(_root, "source-trust.lun");
        using var save = Files(initial.Canvas, initial.Library);
        (await save.SaveDesignToPathAsync(file)).ShouldBeTrue();
        var fresh = await FreshLibrary();
        using var load = Files(fresh.Canvas, fresh.Library);
        (await load.LoadDesignFromPathAsync(file)).ShouldBeTrue();
        var restored = fresh.Canvas.Components.ShouldHaveSingleItem().Component;
        if (grouped) restored = ((ComponentGroup)restored).ChildComponents.ShouldHaveSingleItem();
        restored.SourceOverride.ShouldNotBeNull().Code.ShouldBe(CorrectCode);
        GdsPreviewKey.ForComponent(restored).IsRenderable.ShouldBeFalse();
        previews.TryGetPreview(restored).ShouldBeNull();
        previews.RetryFailedPreviews();
        previews.TryGetPreview(restored).ShouldBeNull();
        await previews.WaitForPendingAsync();
        renderer.Verify(r => r.RenderRawCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);

        const string injectedCode = "raise Exception('loaded file executed')";
        var savedJson = File.ReadAllText(file);
        var tamperedJson = savedJson.Replace(JsonSerializer.Serialize(CorrectCode), JsonSerializer.Serialize(injectedCode));
        tamperedJson.ShouldNotBe(savedJson);
        File.WriteAllText(file, tamperedJson);
        (await load.LoadDesignFromPathAsync(file)).ShouldBeTrue();
        restored = fresh.Canvas.Components.ShouldHaveSingleItem().Component;
        if (grouped) restored = ((ComponentGroup)restored).ChildComponents.ShouldHaveSingleItem();
        restored.SourceOverride.ShouldNotBeNull().Code.ShouldBe(injectedCode);
        previews.TryGetPreview(restored).ShouldBeNull();
        await previews.WaitForPendingAsync();
        renderer.Verify(r => r.RenderRawCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);

        // A forged file flag and a modified record must not inherit session authorization.
        var sourceJson = JsonSerializer.Serialize(instance.SourceOverride);
        restored.SourceOverride = JsonSerializer.Deserialize<ComponentSource>(
            sourceJson.Insert(1, "\"IsExecutionTrusted\":true,"));
        GdsPreviewKey.ForComponent(restored).IsRenderable.ShouldBeFalse();
        restored.SourceOverride = instance.SourceOverride! with { Code = "raise Exception('untrusted')" };
        previews.TryGetPreview(restored).ShouldBeNull();
        await previews.WaitForPendingAsync();
        renderer.Verify(r => r.RenderRawCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);

        if (!grouped)
        {
            var bridge = Bridge(fresh);
            (await bridge.Call("set_component_source", new { id = restored.Identifier, code = InvalidCode }))
                .GetProperty("isError").GetBoolean().ShouldBeTrue();
            GdsPreviewKey.ForComponent(restored).IsRenderable.ShouldBeFalse();
            Payload(await bridge.Call("set_component_source", new { id = restored.Identifier, code = CorrectCode }));
            GdsPreviewKey.ForComponent(restored).IsRenderable.ShouldBeTrue();
            previews.TryGetPreview(restored);
            await previews.WaitForPendingAsync();
            renderer.Verify(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>()), Times.Exactly(2));
            Payload(await bridge.Call("undo", new { }));
            GdsPreviewKey.ForComponent(restored).IsRenderable.ShouldBeFalse();
            Payload(await bridge.Call("redo", new { }));
            GdsPreviewKey.ForComponent(restored).IsRenderable.ShouldBeTrue();
        }
    }

    [Fact]
    public void ComponentSourceBridge_LegacySourcePinsKeepHistoricalDefaults()
    {
        var pin = JsonSerializer.Deserialize<ComponentSourcePin>(
            "{\"Name\":\"a0\",\"XUm\":0,\"YUm\":0,\"AngleDegrees\":180,\"WidthUm\":0.5,\"Layer\":1}")!;
        pin.Kind.ShouldBe(MatterType.Light);
        pin.Polarization.ShouldBe(PolarizationKind.TE);
        pin.PortType.ShouldBeNull();
    }
}

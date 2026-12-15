using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.Services.AgentBridge.Hosting;
using CAP.Avalonia.Services.AgentBridge.Protocol;
using CAP.Avalonia.Services.AgentBridge.Tools;
using CAP.Avalonia.Services.AgentBridge.Tools.Edit;
using CAP.Avalonia.Services.AgentBridge.Tools.Source;
using CAP.Avalonia.Services.AiTools;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_Core.Export;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.Components.AddCustomComponent;

public sealed partial class CustomPdkSaveJourneyTests
{
    /// <summary>Hidden invalid definitions remain repairable through the real bridge dispatch.</summary>
    [AvaloniaFact]
    public async Task ComponentSourceBridge_Recovery_PreservesFileIdentityAndRestoresPlacement()
    {
        var path = Seed();
        var draft = new PdkLoader().LoadFromFileForEditing(path);
        var guide = draft.Components.Single(c => c.Name == Guide);
        guide.WidthMicrometers = 0.5;
        guide.Pins.Single(p => p.Name == "b0").OffsetXMicrometers = 20;
        guide.RawCode = InvalidCode;
        new PdkJsonSaver().SaveToFile(draft, path);
        var before = File.ReadAllBytes(path);
        var initial = await FreshLibrary(expectErrors: true);
        initial.Library.AllTemplates.Select(t => t.Name).ShouldBe(new[] { Sibling });
        var otherPath = Path.Combine(PdkRoot, "other-same-name.json");
        var other = new PdkLoader().LoadFromFileUnvalidated(path);
        other.Components = new() { Straight(Guide) };
        new PdkJsonSaver().SaveToFile(other, otherPath);
        var otherBytes = File.ReadAllBytes(otherPath);
        var bridge = Bridge(initial);
        var read = Payload(await bridge.Call("get_component_source", new { type = Guide, pdk = PdkName }));
        read.GetProperty("code").GetString().ShouldBe(InvalidCode);
        read.GetProperty("backend").GetString().ShouldBe("gdsfactory");
        read.GetProperty("pins").GetArrayLength().ShouldBe(2);
        read.GetProperty("diagnostics_available").GetBoolean().ShouldBeTrue();
        var failure = read.GetProperty("pin_diagnostics").EnumerateArray().Single();
        failure.GetProperty("pin").GetString().ShouldBe("b0");
        failure.GetProperty("axis").GetString().ShouldBe("X");
        failure.GetProperty("position").GetDouble().ShouldBe(20);
        failure.GetProperty("limit").GetDouble().ShouldBe(0.5);
        (await bridge.Call("set_component_source", new { type = Guide, pdk = PdkName, code = InvalidCode }))
            .GetProperty("isError").GetBoolean().ShouldBeTrue();
        File.ReadAllBytes(path).ShouldBe(before);
        initial.Library.PdkManager.LoadedPdks.Single().HasRecovery.ShouldBeTrue();
        var rejected = Payload(await bridge.Call("get_component_source", new { type = Guide, pdk = PdkName }));
        rejected.GetProperty("diagnostics").GetProperty("accepted").GetBoolean().ShouldBeFalse();
        rejected.GetProperty("pin_diagnostics").GetArrayLength().ShouldBe(1);
        var corrected = Payload(await bridge.Call("set_component_source",
            new { type = Guide, pdk = PdkName, code = CorrectCode }));
        corrected.GetProperty("source").GetProperty("code").GetString().ShouldBe(CorrectCode);
        corrected.GetProperty("source").GetProperty("diagnostics").GetProperty("accepted").GetBoolean().ShouldBeTrue();
        initial.Library.PdkManager.LoadedPdks.Single().HasRecovery.ShouldBeFalse();
        Payload(await bridge.Call("get_component_source", new { type = Guide, pdk = PdkName }))
            .GetProperty("pin_diagnostics").GetArrayLength().ShouldBe(0);
        File.ReadAllBytes(otherPath).ShouldBe(otherBytes);
        File.Delete(otherPath);
        await AssertFreshPlacementRoundTrip(path);
    }

    /// <summary>A GUID write stays successful even when the display identifiers collide.</summary>
    [AvaloniaFact]
    public async Task ComponentSourceBridge_DuplicateIdentifiers_GuidWriteReturnsAccepted()
    {
        var path = Seed();
        var before = File.ReadAllBytes(path);
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        foreach (var x in new[] { 10, 60 })
            initial.Canvas.AddComponent(ComponentTemplates.CreateFromTemplate(template, x, 10), Guide, PdkName);
        var instance = initial.Canvas.Components[0].Component;
        var sibling = initial.Canvas.Components[1].Component;
        sibling.Identifier = instance.Identifier;
        var bridge = Bridge(initial);
        (await bridge.Call("set_component_source", new { id = instance.Identifier, code = CorrectCode }))
            .GetProperty("isError").GetBoolean().ShouldBeTrue();
        bridge.Commands.CanUndo.ShouldBeFalse();
        var id = instance.Id.ToString();
        var result = Payload(await bridge.Call("set_component_source", new { id, code = CorrectCode }));
        result.GetProperty("source").GetProperty("diagnostics").GetProperty("accepted").GetBoolean().ShouldBeTrue();
        Payload(await bridge.Call("get_component_source", new { id }))
            .GetProperty("diagnostics").GetProperty("accepted").GetBoolean().ShouldBeTrue();
        instance.SourceOverride.ShouldNotBeNull().Code.ShouldBe(CorrectCode);
        sibling.SourceOverride.ShouldBeNull();
        Payload(await bridge.Call("undo", new { }));
        instance.SourceOverride.ShouldBeNull();
        bridge.Commands.CanUndo.ShouldBeFalse();
        Payload(await bridge.Call("redo", new { }));
        instance.SourceOverride.ShouldNotBeNull().Code.ShouldBe(CorrectCode);
        File.ReadAllBytes(path).ShouldBe(before);
    }

    /// <summary>The MCP dispatch reuses the editor and native persistence journey.</summary>
    [AvaloniaFact]
    public async Task ComponentSourceBridge_RejectsInvalidSave_ThenFreshPlacementRoundTrip()
    {
        var path = Seed();
        var before = File.ReadAllBytes(path);
        var initial = await FreshLibrary();
        var bridge = Bridge(initial);
        var read = Payload(await bridge.Call("get_component_source", new { type = Guide, pdk = PdkName }));
        read.GetProperty("source_scope").GetString().ShouldBe("definition");
        read.GetProperty("source_available").GetBoolean().ShouldBeTrue();
        read.GetProperty("backend").GetString().ShouldBe("gdsfactory");
        read.GetProperty("diagnostics_available").GetBoolean().ShouldBeFalse();
        var originalCode = read.GetProperty("code").GetString();
        var invalid = await bridge.Call("set_component_source", new { type = Guide, pdk = PdkName, code = InvalidCode });
        invalid.GetProperty("isError").GetBoolean().ShouldBeTrue();
        invalid.ToString().ShouldContain(BoundsReason);
        File.ReadAllBytes(path).ShouldBe(before);
        var rejected = Payload(await bridge.Call("get_component_source", new { type = Guide, pdk = PdkName }));
        rejected.GetProperty("code").GetString().ShouldBe(originalCode);
        rejected.GetProperty("diagnostics").GetProperty("accepted").GetBoolean().ShouldBeFalse();
        var corrected = Payload(await bridge.Call("set_component_source", new { type = Guide, pdk = PdkName, code = CorrectCode }));
        corrected.GetProperty("persistence").GetString().ShouldBe("user_pdk_saved");
        var source = corrected.GetProperty("source");
        source.GetProperty("code").GetString().ShouldBe(CorrectCode);
        source.GetProperty("pins")[0].GetProperty("width_um").GetDouble().ShouldBe(0.5);
        source.GetProperty("diagnostics").GetProperty("accepted").GetBoolean().ShouldBeTrue();
        await AssertFreshPlacementRoundTrip(path);
    }

    /// <summary>An instance edit retains identifiers and pins across undo and native persistence.</summary>
    [AvaloniaFact]
    public async Task ComponentSourceBridge_InstanceOverride_IsolatedUndoRedoAndRoundTrip()
    {
        var path = Seed();
        var before = File.ReadAllBytes(path);
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        foreach (var x in new[] { 10, 60 })
            initial.Canvas.AddComponent(ComponentTemplates.CreateFromTemplate(template, x, 10), Guide, PdkName);
        var instance = initial.Canvas.Components[0].Component;
        var sibling = initial.Canvas.Components[1].Component;
        var pin = instance.PhysicalPins[1];
        var wire = initial.Canvas.ConnectPins(pin, sibling.PhysicalPins[0]);
        wire.ShouldNotBeNull();
        await initial.Canvas.RecalculateRoutesAsync();
        var matrices = instance.WaveLengthToSMatrixMap;
        var id = instance.Identifier;
        var bridge = Bridge(initial);
        (await bridge.Call("set_component_source", new { id, code = InvalidCode }))
            .GetProperty("isError").GetBoolean().ShouldBeTrue();
        instance.SourceOverride.ShouldBeNull();
        bridge.Commands.CanUndo.ShouldBeFalse();
        instance.WidthMicrometers.ShouldBe(10);
        var result = Payload(await bridge.Call("set_component_source", new { id, code = CorrectCode }));
        result.GetProperty("persistence").GetString().ShouldBe("design_save_required");
        result.GetProperty("source").GetProperty("source_scope").GetString().ShouldBe("instance_override");
        instance.SourceOverride.ShouldNotBeNull().Code.ShouldBe(CorrectCode);
        instance.WidthMicrometers.ShouldBe(20);
        instance.PhysicalPins[1].ShouldBeSameAs(pin);
        instance.WaveLengthToSMatrixMap.ShouldBeEmpty();
        Payload(await bridge.Call("undo", new { }));
        instance.SourceOverride.ShouldBeNull();
        instance.WidthMicrometers.ShouldBe(10);
        instance.WaveLengthToSMatrixMap.ShouldBeSameAs(matrices);
        Payload(await bridge.Call("redo", new { }));
        instance.SourceOverride.ShouldNotBeNull().Code.ShouldBe(CorrectCode);
        instance.Identifier.ShouldBe(id);
        instance.PhysicalPins[1].ShouldBeSameAs(pin);
        sibling.SourceOverride.ShouldBeNull();
        initial.Canvas.Connections.ShouldHaveSingleItem().ShouldBeSameAs(wire);
        sibling.WidthMicrometers.ShouldBe(10);
        template.WidthMicrometers.ShouldBe(10);
        File.ReadAllBytes(path).ShouldBe(before);
        var file = Path.Combine(_root, "instance.lun");
        using var save = Files(initial.Canvas, initial.Library);
        (await save.SaveDesignToPathAsync(file)).ShouldBeTrue();
        var fresh = await FreshLibrary();
        using var load = Files(fresh.Canvas, fresh.Library);
        (await load.LoadDesignFromPathAsync(file)).ShouldBeTrue();
        var restored = fresh.Canvas.Components.Single(v => v.Component.Identifier == id).Component;
        restored.SourceOverride.ShouldNotBeNull().Code.ShouldBe(CorrectCode);
        restored.WidthMicrometers.ShouldBe(20);
        restored.PhysicalPins[1].WaveguideWidthMicrometers.ShouldBe(0.5);
        fresh.Canvas.Connections.Count.ShouldBe(1);
        fresh.Canvas.Components.Single(v => v.Component.Identifier == sibling.Identifier).Component.SourceOverride.ShouldBeNull();
    }

    /// <summary>Invalid selectors fail before a renderer or persistent mutation can run.</summary>
    [AvaloniaTheory]
    [InlineData("{}")]
    [InlineData("{\"id\":\"missing\"}")]
    [InlineData("{\"type\":\"missing\"}")]
    [InlineData("{\"id\":\"a\",\"type\":\"b\"}")]
    [InlineData("{\"type\":null}")]
    [InlineData("{\"type\":42}")]
    [InlineData("{\"type\":\" \"}")]
    [InlineData("{\"id\":\"a\",\"pdk\":\"b\"}")]
    public async Task ComponentSourceBridge_InvalidSelectors(string json)
    {
        var path = Seed();
        var before = File.ReadAllBytes(path);
        var bridge = Bridge(await FreshLibrary());
        var result = await bridge.Call("get_component_source", JsonSerializer.Deserialize<JsonElement>(json));
        result.GetProperty("isError").GetBoolean().ShouldBeTrue();
        File.ReadAllBytes(path).ShouldBe(before);
    }

    /// <summary>Cancellation after preview prevents both file writes and instance commits.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ComponentSourceBridge_CancelledPreview_DoesNotCommit(bool instanceTarget)
    {
        var path = Seed();
        var before = File.ReadAllBytes(path);
        var initial = await FreshLibrary();
        var template = initial.Library.AllTemplates.Single(t => t.Name == Guide);
        initial.Canvas.AddComponent(ComponentTemplates.CreateFromTemplate(template, 10, 10), Guide, PdkName);
        using var cancellation = new CancellationTokenSource();
        var renderer = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        renderer.Setup(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>()))
            .Returns(() => { cancellation.Cancel(); return Task.FromResult(Preview(20)); });
        var bridge = Bridge(initial, new ComponentGeometryExtractor(renderer.Object, renderer.Object));
        object args = instanceTarget ? new { id = initial.Canvas.Components[0].Component.Identifier, code = CorrectCode }
            : new { type = Guide, pdk = PdkName, code = CorrectCode };
        await Should.ThrowAsync<OperationCanceledException>(() => bridge.Catalog.InvokeAsync("set_component_source",
            JsonSerializer.SerializeToElement(args), cancellation.Token));
        File.ReadAllBytes(path).ShouldBe(before);
        initial.Canvas.Components[0].Component.SourceOverride.ShouldBeNull();
        bridge.Commands.CanUndo.ShouldBeFalse();
    }

    private BridgeHarness Bridge((LeftPanelViewModel Library, DesignCanvasViewModel Canvas) initial,
        ComponentGeometryExtractor? extractor = null)
    {
        var commands = new CommandManager();
        var session = new AgentDesignSession(initial.Canvas, commands, () => null,
            new ExampleDesignsService(new FileExampleCatalog()), () => initial.Library.AllTemplates.ToList());
        var diagnostics = new ComponentSourceDiagnostics();
        var writer = new ComponentSourceWriter(session, extractor ?? Extractor(), Store(),
            global::UnitTests.Helpers.SParameterImportTestCatalog.Create(), new PdkLoader(), initial.Library, diagnostics);
        var catalog = new AgentToolCatalog([new GetComponentSourceTool(session, diagnostics, initial.Library, Store()),
            new SetComponentSourceTool(session, writer), new UndoTool(session), new RedoTool(session)],
            new AiToolRegistry([]), new AvaloniaUiDispatcher());
        return new(catalog, commands);
    }

    private static JsonElement Payload(JsonElement result)
    {
        result.GetProperty("isError").GetBoolean().ShouldBeFalse(result.ToString());
        return JsonDocument.Parse(result.GetProperty("content")[0].GetProperty("text").GetString()!).RootElement.Clone();
    }

    private sealed record BridgeHarness(AgentToolCatalog Catalog, CommandManager Commands)
    {
        public async Task<JsonElement> Call(string name, object arguments)
        {
            var dispatcher = new McpJsonRpcDispatcher(Catalog, "test");
            var request = JsonSerializer.SerializeToElement(new
                { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name, arguments } });
            var reply = await dispatcher.DispatchAsync(request, default);
            return JsonDocument.Parse(reply!).RootElement.GetProperty("result").Clone();
        }
    }
}

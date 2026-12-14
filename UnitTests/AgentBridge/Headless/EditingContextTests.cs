using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Workspaces;
using CAP_Core.Components.Core;
using Shouldly;
using UnitTests.Dies;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>Editing context through the production container, canvas commands and MCP dispatch.</summary>
public class EditingContextTests
{
    [AvaloniaFact]
    public async Task Summary_FollowsNestedScopeSelectionToolAndViewport_WithoutEditing()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Call(session, "new_design");
        var main = session.Main;
        var canvas = main.Canvas;
        var outer = new ComponentGroup("CELL0");
        var inner = new ComponentGroup("CELL0");
        var leaf = new ComponentGroup("leaf");
        inner.AddChild(leaf);
        outer.AddChild(inner);
        canvas.AddComponent(outer);
        main.WorkspaceSwitch.Current = Workspace.System;
        var root = await Summary(session);
        AssertRoot(root);
        root.GetProperty("active_workspace").GetString().ShouldBe("System");

        main.CommandManager.ExecuteCommand(new EnterGroupEditModeCommand(canvas, outer));
        AssertScope(await Summary(session), outer);
        main.CommandManager.ExecuteCommand(new EnterGroupEditModeCommand(canvas, inner));
        var nested = await Summary(session);
        AssertScope(nested, outer, inner);
        outer.Identifier.ShouldNotBe(inner.Identifier);
        canvas.CurrentEditGroup.ShouldBeSameAs(inner);

        main.CanvasInteraction.SelectedComponent = canvas.Components.Single(c => c.Component == leaf);
        var selected = await Summary(session);
        selected.GetProperty("selection").GetProperty("component_ids")[0].GetString().ShouldBe(leaf.Identifier);
        var components = await Call(session, "list_components");
        components.GetProperty("components").EnumerateArray()
            .Select(c => c.GetProperty("id").GetString()).ShouldContain(leaf.Identifier);

        main.CanvasInteraction.SetConnectModeCommand.Execute(null);
        main.WorkspaceSwitch.Current = Workspace.Layout;
        main.ViewportControl.GetViewportSize = () => (800, 600);
        main.ViewportControl.ResetZoomCommand.Execute(null);
        main.ViewportControl.ZoomInCommand.Execute(null);
        main.ViewportControl.NavigateCanvasTo(100, 50);
        var changed = await Summary(session);
        changed.GetProperty("active_tool").GetString().ShouldBe("Connect");
        changed.GetProperty("active_workspace").GetString().ShouldBe("Layout");
        changed.GetProperty("selection").GetProperty("component_ids").GetArrayLength().ShouldBe(0);
        var viewport = changed.GetProperty("viewport");
        viewport.GetProperty("zoom").GetDouble().ShouldBe(1.2);
        viewport.GetProperty("pan_x_px").GetDouble().ShouldBe(canvas.PanX);
        viewport.GetProperty("pan_y_px").GetDouble().ShouldBe(canvas.PanY);
        viewport.GetProperty("width_px").GetDouble().ShouldBe(800);
        viewport.GetProperty("height_px").GetDouble().ShouldBe(600);
        changed.GetProperty("unavailable_fields").GetArrayLength().ShouldBe(0);

        main.CommandManager.ExecuteCommand(new ExitGroupEditModeCommand(canvas, inner));
        AssertScope(await Summary(session), outer);
        main.CommandManager.ExecuteCommand(new ExitGroupEditModeCommand(canvas, outer));
        AssertRoot(await Summary(session));
    }

    [AvaloniaFact]
    public async Task Summary_DocumentReplacementClearsScopeAndSelection_WindowlessViewportIsUnavailable()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Call(session, "new_design");
        var canvas = session.Main.Canvas;
        var group = new ComponentGroup("CELL0");
        group.AddChild(new ComponentGroup("child"));
        canvas.AddComponent(group);
        session.Main.CommandManager.ExecuteCommand(new EnterGroupEditModeCommand(canvas, group));
        session.Main.CanvasInteraction.SelectedComponent = canvas.Components.Single();
        AssertScope(await Summary(session), group);

        session.Main.FileOperations.HasUnsavedChanges = false;
        await Call(session, "new_design");
        var summary = await Summary(session);
        AssertRoot(summary);
        summary.GetProperty("selection").GetProperty("component_ids").GetArrayLength().ShouldBe(0);
        summary.GetProperty("viewport").ValueKind.ShouldBe(JsonValueKind.Null);
        summary.GetProperty("unavailable_fields").EnumerateArray().Select(v => v.GetString()).ShouldBe(new[] { "viewport" });
        summary.GetProperty("active_tool").GetString().ShouldBe(session.Main.CanvasInteraction.CurrentMode.ToString());
        summary.GetProperty("active_workspace").GetString().ShouldBe(session.Main.WorkspaceSwitch.Current.ToString());
        (await Call(session, "list_windows")).GetArrayLength().ShouldBe(0);
    }

    [AvaloniaFact]
    public async Task Summary_ReportsWireAndFrozenPathSelection_PreservingRoutesAndHistory()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Call(session, "new_design");
        await Call(session, "place_component", new { type = "Grating Coupler", pdk = "Demo PDK", x = 0, y = 200, name = "in" });
        await Call(session, "place_component", new { type = "1x2 MMI Splitter", pdk = "Demo PDK", x = 300, y = 180, name = "split" });
        await Call(session, "create_connection", new { from_component = "in", to_component = "split" });
        var canvas = session.Main.Canvas;
        var wire = canvas.Connections.Single();
        var route = wire.Connection.RoutedPath;
        route.ShouldNotBeNull();
        var geometry = await Call(session, "get_connection_geometry", new { id = wire.Connection.Id.ToString() });
        session.Main.CanvasInteraction.SelectedWaveguideConnection = wire;
        var selected = await Summary(session);
        selected.GetProperty("selection").GetProperty("connection_ids")[0].GetGuid().ShouldBe(wire.Connection.Id);

        session.Main.CanvasInteraction.SelectedWaveguideConnection = null;
        canvas.Selection.SelectedConnections.Add(wire);
        var frozen = new CanvasFrozenPathViewModel(new FrozenWaveguidePath { Path = route.DeepCopy() });
        canvas.CanvasFrozenPaths.Add(frozen);
        session.Main.CanvasInteraction.SelectedCanvasFrozenPath = frozen;
        selected = await Summary(session);
        selected.GetProperty("selection").GetProperty("connection_ids")[0].GetGuid().ShouldBe(wire.Connection.Id);
        selected.GetProperty("selection").GetProperty("frozen_path_ids")[0].GetGuid().ShouldBe(frozen.Path.PathId);
        wire.Connection.RoutedPath.ShouldBeSameAs(route);
        (await Call(session, "get_connection_geometry", new { id = wire.Connection.Id.ToString() }))
            .GetRawText().ShouldBe(geometry.GetRawText());

        canvas.Selection.ClearSelection();
        selected = await Summary(session);
        selected.GetProperty("selection").GetProperty("connection_ids").GetArrayLength().ShouldBe(0);
        selected.GetProperty("selection").GetProperty("frozen_path_ids").GetArrayLength().ShouldBe(0);
    }

    [AvaloniaFact]
    public async Task Summary_ReportsDieSurfaceClickSelection_AndLockedDieSelection()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Call(session, "new_design");
        var main = session.Main;
        var canvas = main.Canvas;
        var part = DieTestFixtures.Part("surface-part", 100, 100);
        var die = DieTestFixtures.Die("Die 1", 0, 0, 1000, 1000, children: [part]);
        canvas.AddComponent(die);
        main.WorkspaceSwitch.Current = Workspace.Layout;
        main.CanvasInteraction.SetSelectModeCommand.Execute(null);
        canvas.Surface.IsEditable.ShouldBeTrue();
        var surfacePart = canvas.Surface.Items.Single();
        canvas.Components.ShouldNotContain(surfacePart);

        main.CanvasClicked(surfacePart.X + surfacePart.Width / 2, surfacePart.Y + surfacePart.Height / 2);
        canvas.Selection.SelectedComponents.Single().ShouldBeSameAs(surfacePart);
        var summary = await Summary(session);
        AssertRoot(summary);
        summary.GetProperty("selection").GetProperty("component_ids").EnumerateArray()
            .Select(id => id.GetString()).ShouldBe(new[] { part.Identifier });
        canvas.Selection.SelectedComponents.Single().ShouldBeSameAs(surfacePart);

        main.WorkspaceSwitch.Current = Workspace.System;
        canvas.Surface.IsEditable.ShouldBeFalse();
        canvas.Selection.ClearSelection();
        canvas.Selection.SelectedComponents.Add(surfacePart);
        summary = await Summary(session);
        summary.GetProperty("selection").GetProperty("component_ids").GetArrayLength().ShouldBe(0);
        main.CanvasClicked(125, 110);
        canvas.Selection.SelectedComponents.Single().Component.ShouldBeSameAs(die);
        summary = await Summary(session);
        summary.GetProperty("selection").GetProperty("component_ids").EnumerateArray()
            .Select(id => id.GetString()).ShouldBe(new[] { die.Identifier });
    }

    [AvaloniaFact]
    public async Task Summary_LargeSelection_IsCappedWithTotalsAndTruncatedFlag()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        await Call(session, "new_design");
        var canvas = session.Main.Canvas;
        const int selectedCount = 150;
        for (var i = 0; i < selectedCount; i++)
            canvas.AddComponent(new ComponentGroup($"G{i}"));
        foreach (var component in canvas.Components)
            canvas.Selection.SelectedComponents.Add(component);

        var selection = (await Summary(session)).GetProperty("selection");

        selection.GetProperty("component_ids").GetArrayLength().ShouldBe(100);
        selection.GetProperty("component_count").GetInt32().ShouldBe(selectedCount);
        selection.GetProperty("truncated").GetBoolean().ShouldBeTrue();
        canvas.Selection.SelectedComponents.Count.ShouldBe(selectedCount);
    }

    private static void AssertRoot(JsonElement summary)
    {
        summary.GetProperty("editing_group").ValueKind.ShouldBe(JsonValueKind.Null);
        summary.GetProperty("group_path").GetArrayLength().ShouldBe(0);
    }

    private static void AssertScope(JsonElement summary, params ComponentGroup[] groups)
    {
        var path = summary.GetProperty("group_path").EnumerateArray().ToArray();
        path.Select(g => g.GetProperty("id").GetString()).ShouldBe(groups.Select(g => g.Identifier));
        path.Select(g => g.GetProperty("name").GetString()).ShouldBe(groups.Select(g => g.GroupName));
        summary.GetProperty("editing_group").GetRawText().ShouldBe(path[^1].GetRawText());
    }

    private static async Task<JsonElement> Summary(HeadlessAgentSession session)
    {
        var main = session.Main;
        var stamp = main.Canvas.Document.CaptureRevision();
        var undo = main.CommandManager.UndoCount;
        var dirty = main.FileOperations.HasUnsavedChanges;
        var routingEvents = 0;
        void RoutingChanged() => routingEvents++;
        main.Canvas.Routing.StateChanged += RoutingChanged;
        try
        {
            var result = await Call(session, "get_design_summary");
            main.Canvas.Document.CaptureRevision().ShouldBe(stamp);
            main.CommandManager.UndoCount.ShouldBe(undo);
            main.FileOperations.HasUnsavedChanges.ShouldBe(dirty);
            routingEvents.ShouldBe(0);
            result.GetProperty("component_count").GetInt32().ShouldBe(main.Canvas.Components.Count);
            result.GetProperty("connection_count").GetInt32().ShouldBe(main.Canvas.Connections.Count);
            result.GetProperty("undo_count").GetInt32().ShouldBe(undo);
            return result;
        }
        finally { main.Canvas.Routing.StateChanged -= RoutingChanged; }
    }

    private static async Task<JsonElement> Call(HeadlessAgentSession session, string name, object? arguments = null)
    {
        var request = JsonSerializer.SerializeToElement(new
        {
            jsonrpc = "2.0", id = 1, method = "tools/call",
            @params = new { name, arguments = arguments ?? new { } }
        });
        var response = await session.Dispatcher.DispatchAsync(request, default).WaitAsync(TimeSpan.FromSeconds(30));
        using var document = JsonDocument.Parse(response!);
        var result = document.RootElement.GetProperty("result");
        result.GetProperty("isError").GetBoolean().ShouldBeFalse(result.GetRawText());
        return JsonDocument.Parse(result.GetProperty("content")[0].GetProperty("text").GetString()!).RootElement.Clone();
    }
}

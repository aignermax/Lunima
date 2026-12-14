using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Tools;
using CAP.Avalonia.Services.AgentBridge.Tools.Edit;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core;
using Shouldly;
using Xunit;

namespace UnitTests.AgentBridge;

/// <summary>
/// The undo/redo bridge tools report a failing history step, or routing that fails after an
/// applied step, as a tool error and a log entry; the shared history stays usable afterwards.
/// </summary>
[Collection("LocalizationSingleton")]
public sealed class AgentHistoryStepFailureTests
{
    private const double ChipSize = 3000;
    private const double WaveguideSize = 250;

    private readonly DesignCanvasViewModel _canvas = FailingRoutingWorker.CreateCanvas();
    private readonly CommandManager _commands = new();
    private readonly ErrorConsoleService _console = new();
    private readonly AgentDesignSession _session;
    private readonly ComponentViewModel _a;

    public AgentHistoryStepFailureTests()
    {
        _canvas.InitializeAStarRouting(0, 0, ChipSize, ChipSize);
        _a = AddWaveguide("wgA", 100, 100);
        var b = AddWaveguide("wgB", 1000, 100);
        _canvas.ConnectPins(_a.Component.PhysicalPins.Single(p => p.Name == "out"),
            b.Component.PhysicalPins.Single(p => p.Name == "in"));
        _session = new AgentDesignSession(_canvas, _commands, () => null,
            new ExampleDesignsService(new FileExampleCatalog()));
    }

    private FailingRoutingWorker Worker => (FailingRoutingWorker)_canvas.Routing;

    [AvaloniaFact]
    public async Task Undo_RoutingFailsAfterAppliedStep_ReportsToolErrorAndKeepsHistoryUsable()
    {
        Body(await new DeleteComponentTool(_session).ExecuteAsync(Args("""{"id":"wgA"}""")));
        Worker.FailRoutes = true;

        var result = await Undo();

        result.IsError.ShouldBeTrue();
        Text(result).ShouldContain("undo was applied, but routing afterwards failed");
        Text(result).ShouldContain(FailingRoutingWorker.FailureText);
        _canvas.Components.ShouldContain(vm => vm.Component == _a.Component);
        ShouldHaveLogged("routing afterwards failed", nameof(KeyNotFoundException));
        Worker.FailRoutes = false;
        Body(await Redo());
        _canvas.Components.ShouldNotContain(vm => vm.Component == _a.Component);
        Body(await Undo());
        _canvas.Components.ShouldContain(vm => vm.Component == _a.Component);
    }

    [AvaloniaFact]
    public async Task Redo_RoutingFailsAfterAppliedStep_ReportsToolErrorAndKeepsHistoryUsable()
    {
        Body(await new DeleteComponentTool(_session).ExecuteAsync(Args("""{"id":"wgA"}""")));
        Body(await Undo());
        Worker.FailRoutes = true;

        var result = await Redo();

        result.IsError.ShouldBeTrue();
        Text(result).ShouldContain("redo was applied, but routing afterwards failed");
        _canvas.Components.ShouldNotContain(vm => vm.Component == _a.Component);
        ShouldHaveLogged("routing afterwards failed", nameof(KeyNotFoundException));
        Worker.FailRoutes = false;
        Body(await Undo());
        _canvas.Components.ShouldContain(vm => vm.Component == _a.Component);
    }

    [AvaloniaFact]
    public async Task Redo_StepThrows_ReportsSkippedStepAndCanUndoEarlierEdit()
    {
        Body(await new DeleteComponentTool(_session).ExecuteAsync(Args("""{"id":"wgA"}""")));
        var broken = new RedoBreaksCommand();
        _commands.ExecuteCommand(broken);
        Body(await Undo());
        broken.FailExecute = true;

        var result = await Redo();

        result.IsError.ShouldBeTrue();
        Text(result).ShouldContain("Could not redo 'Delete crossing'");
        Text(result).ShouldNotContain("stale wire id");
        _commands.RedoCount.ShouldBe(0);
        ShouldHaveLogged("Could not redo", "stale wire id");
        Body(await Undo());
        _canvas.Components.ShouldContain(vm => vm.Component == _a.Component);
    }

    [AvaloniaFact]
    public async Task Undo_StepThrows_LogsCauseForGetLog()
    {
        var broken = new RedoBreaksCommand { FailUndo = true };
        _commands.ExecuteCommand(broken);

        var result = await Undo();

        result.IsError.ShouldBeTrue();
        ShouldHaveLogged("Could not undo 'Delete crossing'", "stale wire id");
    }

    private Task<AgentToolResult> Undo() => new UndoTool(_session, _console).ExecuteAsync(Args("{}"));
    private Task<AgentToolResult> Redo() => new RedoTool(_session, _console).ExecuteAsync(Args("{}"));

    private void ShouldHaveLogged(params string[] fragments) =>
        _console.Entries.ShouldContain(entry => fragments.All(f => entry.Message.Contains(f, StringComparison.Ordinal)));

    private ComponentViewModel AddWaveguide(string id, double x, double y)
    {
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        component.Identifier = id;
        component.WidthMicrometers = WaveguideSize;
        component.HeightMicrometers = WaveguideSize;
        component.PhysicalX = x;
        component.PhysicalY = y;
        return _canvas.AddComponent(component);
    }

    private static string Text(AgentToolResult result) => result.Content[0].Text.ShouldNotBeNull();

    private static JsonElement Args(string json) => AgentBridgeTestStack.Parse(json);

    private static JsonElement Body(AgentToolResult result)
    {
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        return AgentBridgeTestStack.Parse(result.Content[0].Text!);
    }

    private sealed class RedoBreaksCommand : IUndoableCommand
    {
        public bool FailExecute { get; set; }
        public bool FailUndo { get; set; }
        public string Description => "Delete crossing";
        public void Execute() { if (FailExecute) throw new KeyNotFoundException("stale wire id"); }
        public void Undo() { if (FailUndo) throw new KeyNotFoundException("stale wire id"); }
    }
}

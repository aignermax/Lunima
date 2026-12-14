using Avalonia.Headless.XUnit;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Canvas;
using Shouldly;
using UnitTests.AgentBridge;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.ViewModels;

/// <summary>
/// Ctrl+Z / Ctrl+Y recovery: a failing history step is reported in the status bar and the Error
/// Console, and neither it nor a routing pass that fails afterwards blocks later steps.
/// </summary>
[Collection("LocalizationSingleton")]
public sealed class UndoRedoFailureRecoveryTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    [AvaloniaFact]
    public async Task FailedRedo_ReportsStatusAndErrorConsoleAndKeepsUndo()
    {
        using var scope = new EnglishScope();
        using var vm = MainViewModelTestHelper.CreateMainViewModel();
        var component = AddComponent(vm);
        var broken = new BrokenStep();
        vm.CommandManager.ExecuteCommand(broken);
        await vm.UndoCommand.ExecuteAsync(null);
        broken.FailRedo = true;

        await vm.RedoCommand.ExecuteAsync(null);

        vm.StatusText.ShouldBe(string.Format(LocalizationService.Instance.Translate("Status.RedoFailed"), BrokenStep.Name));
        vm.ErrorConsole.Entries.ShouldContain(entry => entry.Message.Contains("Could not redo")
            && entry.Message.Contains(nameof(KeyNotFoundException)) && entry.Message.Contains(BrokenStep.Cause));
        vm.CommandManager.CanRedo.ShouldBeFalse();
        await vm.UndoCommand.ExecuteAsync(null);
        vm.Canvas.Components.ShouldContain(item => item.Component == component.Component);
    }

    [AvaloniaFact]
    public async Task FailedUndo_WithRedoEntries_SaysRedoHistoryWasClearedAndLogsCause()
    {
        using var scope = new EnglishScope();
        using var vm = MainViewModelTestHelper.CreateMainViewModel();
        vm.CommandManager.ExecuteCommand(new BrokenStep { FailUndo = true });
        vm.CommandManager.ExecuteCommand(new BrokenStep());
        await vm.UndoCommand.ExecuteAsync(null);

        await vm.UndoCommand.ExecuteAsync(null);

        vm.StatusText.ShouldBe(string.Format(
            LocalizationService.Instance.Translate("Status.UndoFailedRedoCleared"), BrokenStep.Name));
        vm.StatusText.ShouldContain("redo history cleared");
        vm.CommandManager.CanRedo.ShouldBeFalse();
        vm.ErrorConsole.Entries.ShouldContain(entry => entry.Message.Contains("Could not undo")
            && entry.Message.Contains(BrokenStep.Cause));
    }

    [AvaloniaFact]
    public async Task RoutingFailureAfterUndo_DoesNotBlockLaterHistorySteps()
    {
        var canvas = FailingRoutingWorker.CreateCanvas();
        var worker = (FailingRoutingWorker)canvas.Routing;
        canvas.InitializeAStarRouting(0, 0, 3000, 3000);
        var component = canvas.AddComponent(TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        var commands = new CommandManager();
        commands.ExecuteCommand(new DeleteComponentCommand(canvas, component));
        worker.FailRoutes = true;

        (await HistoryStep(canvas, commands.Undo, () => commands.CanUndo)).ShouldBeTrue();
        await Should.ThrowAsync<KeyNotFoundException>(() => canvas.RecalculateRoutesAsync().WaitAsync(Timeout));
        worker.FailRoutes = false;

        (await HistoryStep(canvas, commands.Redo, () => commands.CanRedo)).ShouldBeTrue();
        canvas.Components.ShouldNotContain(item => item.Component == component.Component);
        (await HistoryStep(canvas, commands.Undo, () => commands.CanUndo)).ShouldBeTrue();
        canvas.Components.ShouldContain(item => item.Component == component.Component);
    }

    private static Task<bool> HistoryStep(DesignCanvasViewModel canvas, Func<bool> step, Func<bool> canStep) =>
        canvas.Routing.ExecuteHistoryChangeAsync(step, canStep).WaitAsync(Timeout);

    private static ComponentViewModel AddComponent(MainViewModel vm)
    {
        var core = TestComponentFactory.CreateBasicComponent();
        core.PhysicalX = 200;
        core.PhysicalY = 200;
        var component = vm.Canvas.AddComponent(core);
        vm.CommandManager.ExecuteCommand(new DeleteComponentCommand(vm.Canvas, component));
        return component;
    }

    private sealed class EnglishScope : IDisposable
    {
        private readonly string _language = LocalizationService.Instance.ActiveLanguageCode;
        public EnglishScope() => LocalizationService.Instance.SetLanguage("en");
        public void Dispose() => LocalizationService.Instance.SetLanguage(_language);
    }

    private sealed class BrokenStep : IUndoableCommand
    {
        internal const string Name = "Delete Waveguide Crossing";
        internal const string Cause = "stale wire id";
        public bool FailRedo { get; set; }
        public bool FailUndo { get; set; }
        public string Description => Name;
        public void Execute() { if (FailRedo) throw new KeyNotFoundException(Cause); }
        public void Undo() { if (FailUndo) throw new KeyNotFoundException(Cause); }
    }
}

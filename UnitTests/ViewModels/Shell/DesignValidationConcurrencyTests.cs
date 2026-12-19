using UnitTests.Helpers;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels;
using CAP_Core.Components.Core;
using Shouldly;
using UnitTests.UI;
using Xunit;
using UnitTests.Helpers.SyntheticRouting;

namespace UnitTests.ViewModels.Shell;

/// <summary>
/// The design checks run on a worker while the UI thread stays free, so the user can keep
/// editing the canvas — and can close the design — before the run finishes. On the crossing
/// mesh with a sealed wire (16 groups, crossing chains, one blocked path to report): edits made while the checks run must not break the run, and
/// retiring the shell mid-run must cancel it without publishing findings.
/// </summary>
[Collection("LocalizationSingleton")]
public class DesignValidationConcurrencyTests
{
    private const string CommandName = "RunDesignChecksCommand";
    private const int EditedGroupCount = 3;
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    [AvaloniaFact]
    public async Task CanvasEdits_WhileChecksRun_DoNotThrowAndTheRunCompletes()
    {
        await using var loaded = await ResponsivenessFixture.LoadAsync(await RoutingFixtures.PathAsync(RoutingFixture.CrossingMeshSealedWire), CommandName);
        var vm = loaded.Vm;
        var groups = vm.Canvas.Components
            .Where(c => c.Component is ComponentGroup { IsDie: false } && !c.Component.IsLocked)
            .Take(EditedGroupCount)
            .ToList();
        groups.Count.ShouldBe(EditedGroupCount);

        var run = vm.RunDesignChecksCommand.ExecuteAsync(null);
        vm.IsRunningDesignChecks.ShouldBeTrue("the checks must still be running while the user edits");
        EditCanvas(vm, groups);

        await Should.NotThrowAsync(() => run.WaitAsync(Deadline));
        vm.IsRunningDesignChecks.ShouldBeFalse();
        vm.RightPanel.DesignValidation.AllFindings.ShouldNotBeEmpty("the run must finish and report its findings");
    }

    [AvaloniaFact]
    public async Task StoppingTheShell_WhileChecksRun_CancelsWithoutPublishingFindings()
    {
        await using var loaded = await ResponsivenessFixture.LoadAsync(await RoutingFixtures.PathAsync(RoutingFixture.CrossingMeshSealedWire), CommandName);
        var vm = loaded.Vm;

        var run = vm.RunDesignChecksCommand.ExecuteAsync(null);
        vm.IsRunningDesignChecks.ShouldBeTrue();
        await vm.StopAsync().WaitAsync(Deadline);

        await Should.NotThrowAsync(() => run.WaitAsync(Deadline));
        vm.IsRunningDesignChecks.ShouldBeFalse();
        vm.RightPanel.DesignValidation.AllFindings.ShouldBeEmpty("a cancelled run must not commit its findings");
        vm.Canvas.ViewSettings.DesignCheckFindings.ShouldBeEmpty("a cancelled run must not mark the canvas");

        await vm.RunDesignChecksCommand.ExecuteAsync(null).WaitAsync(Deadline);
        vm.RightPanel.DesignValidation.AllFindings.ShouldBeEmpty("a retired shell admits no new run");
    }

    /// <summary>Moves, ungroups and deletes groups through undoable commands, then undoes once.</summary>
    private static void EditCanvas(MainViewModel vm, IReadOnlyList<CAP.Avalonia.ViewModels.Canvas.ComponentViewModel> groups)
    {
        var moved = groups[0];
        vm.CommandManager.ExecuteCommand(new MoveComponentCommand(vm.Canvas, moved, moved.X, moved.Y, moved.X + 1, moved.Y));
        vm.CommandManager.ExecuteCommand(new UngroupCommand(vm.Canvas, (ComponentGroup)groups[1].Component));
        vm.CommandManager.ExecuteCommand(new DeleteComponentCommand(vm.Canvas, groups[2]));
        vm.CommandManager.Undo();
    }
}

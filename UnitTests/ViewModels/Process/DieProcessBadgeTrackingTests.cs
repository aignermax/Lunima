using CAP.Avalonia.Commands.Dies;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;
using CAP_Core.Components.Process;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.ViewModels.Process;

/// <summary>
/// The die that waits for its process is tracked by reference once the chip became "Die 1":
/// the choice reaches it from any edit scope, renaming it changes nothing, paste cannot put
/// parts on it, and undo brings the waiting state back when it restores the die without a process.
/// </summary>
public class DieProcessBadgeTrackingTests
{
    private const string DemoPdk = "Demo PDK";
    private const double Zoom = 0.2;

    /// <summary>Pins English so the lock reason is culture-independent.</summary>
    public DieProcessBadgeTrackingTests()
    {
        LocalizationService.Instance.SetLanguage(SupportedLanguage.English.Code);
    }

    private static async Task<(MainViewModel Vm, ComponentGroup Die1, ComponentGroup Die2)> AssemblyWithWaitingDie1Async()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        vm.UseInlineProcessPrompt = true;
        await vm.NewProjectCommand.ExecuteAsync(null);
        vm.NewDie.Prepare();
        vm.NewDie.SelectedProcess = vm.NewDie.ProcessOptions.First(o => o.Selection!.MemberPdkNames.Contains(DemoPdk));
        vm.NewDie.CreateCommand.Execute(null);
        var dies = vm.Canvas.Dies.RootDies;
        dies.Count.ShouldBe(2);
        dies[0].ProcessBinding.ShouldBeNull();
        return (vm, dies[0], dies[1]);
    }

    private static ActiveProcessSelection Confirm(MainViewModel vm)
    {
        var picker = vm.ProcessPrompt.Picker.ShouldNotBeNull();
        picker.SelectedChoice = picker.Choices.First(c => c.Selection.MemberPdkNames.Contains(DemoPdk));
        picker.ConfirmCommand.Execute(null);
        return picker.SelectedChoice.Selection;
    }

    private static bool IsLocked(MainViewModel vm, ComponentGroup die) =>
        !vm.CanvasInteraction.PlacementContext.CheckPlacementOnDie(DemoPdk, die).IsAllowed;

    [Fact]
    public async Task ChoosingWhileEditingInsideDie1_GivesDie1ItsProcess()
    {
        var (vm, die1, _) = await AssemblyWithWaitingDie1Async();
        var group = new ComponentGroup("Block");
        die1.AddChild(group);
        vm.Canvas.Groups.EnterGroupEditMode(group);
        vm.Canvas.Dies.ActiveDie.ShouldBeSameAs(die1);

        var chosen = Confirm(vm);

        die1.ProcessBinding.ShouldNotBeNull().DisplayName.ShouldBe(chosen.DisplayName);
        vm.ProcessPrompt.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public async Task PastingAtTheAssemblyRootOntoDie1_IsRefused()
    {
        var (vm, die1, die2) = await AssemblyWithWaitingDie1Async();
        var o2 = DieAssembly.OutlineOf(die2);
        var template = vm.LeftPanel.AllTemplates.First(t => t.PdkSource == DemoPdk && t.Name == "2x2 MMI Coupler");
        vm.CanvasInteraction.DropComponentTemplateAt(template, o2.CenterX, o2.CenterY);
        var part = die2.ChildComponents.ShouldHaveSingleItem();
        var partVm = vm.Canvas.Surface.ViewModelFor(part);
        vm.Canvas.Selection.SelectSingle(partVm);
        vm.Canvas.SelectedComponent = partVm;
        vm.CanvasInteraction.CopySelectedCommand.Execute(null);
        vm.DieProcessBadge.Refresh(Zoom);
        var o1 = DieAssembly.OutlineOf(die1);

        vm.CanvasInteraction.PasteSelected(o1.CenterX, o1.CenterY);

        die1.ChildComponents.ShouldBeEmpty("parts must not land on a die without a process");
        vm.StatusText.ShouldBe(vm.ProcessPrompt.PlacementBlockReason);
        vm.DieProcessBadge.IsHintVisible.ShouldBeTrue();

        vm.CanvasInteraction.PasteSelected(o2.CenterX, o2.Y + o2.Height * 0.25);
        die2.ChildComponents.Count.ShouldBe(2, "pasting onto a die with a process still works");
    }

    [Fact]
    public async Task MovingAPartFromDie2OntoDie1_IsRefused()
    {
        var (vm, die1, die2) = await AssemblyWithWaitingDie1Async();
        var o2 = DieAssembly.OutlineOf(die2);
        var template = vm.LeftPanel.AllTemplates.First(t => t.PdkSource == DemoPdk && t.Name == "2x2 MMI Coupler");
        vm.CanvasInteraction.DropComponentTemplateAt(template, o2.CenterX, o2.CenterY);
        var partVm = vm.Canvas.Surface.ViewModelFor(die2.ChildComponents.Single());
        var o1 = DieAssembly.OutlineOf(die1);

        vm.Canvas.Surface.CanMoveTogether(new[] { partVm }, o1.CenterX - o2.CenterX, o1.CenterY - o2.CenterY)
            .ShouldBe(false, "parts stay on their die, so nothing reaches the waiting die by a move");
    }

    [Fact]
    public async Task RenamingDie1_KeepsItWaiting()
    {
        var (vm, die1, _) = await AssemblyWithWaitingDie1Async();

        var rename = UpdateDieCommand.TryCreate(vm.Canvas, die1, DieState.Of(die1) with { Name = "Laser die" }, out _);
        vm.CommandManager.ExecuteCommand(rename.ShouldNotBeNull());
        vm.DieProcessBadge.Refresh(Zoom);

        vm.ProcessPrompt.IsOpen.ShouldBeTrue("a new name is no process");
        vm.DieProcessBadge.IsVisible.ShouldBeTrue();
        IsLocked(vm, die1).ShouldBeTrue();
    }

    [Fact]
    public async Task DeletingDie1_WithdrawsTheChoice_AndUndoBringsItBack()
    {
        var (vm, die1, die2) = await AssemblyWithWaitingDie1Async();
        var die1Vm = vm.Canvas.Components.Single(c => c.Component == die1);

        vm.CommandManager.ExecuteCommand(new DeleteDieCommand(vm.Canvas, die1Vm));
        vm.ProcessPrompt.IsOpen.ShouldBeFalse("no die waits any more");
        IsLocked(vm, die2).ShouldBeFalse();

        vm.CommandManager.Undo().ShouldBeTrue();
        vm.DieProcessBadge.Refresh(Zoom);

        vm.Canvas.Dies.RootDies.ShouldContain(die1);
        vm.ProcessPrompt.IsOpen.ShouldBeTrue("undo brought Die 1 back without a process");
        vm.DieProcessBadge.IsVisible.ShouldBeTrue();
        IsLocked(vm, die1).ShouldBeTrue();
    }

    [Fact]
    public async Task UndoingTheProcessGivenInProperties_MakesDie1WaitAgain()
    {
        var (vm, die1, _) = await AssemblyWithWaitingDie1Async();
        var process = vm.ProcessPrompt.Picker.ShouldNotBeNull().Choices.First(c => !c.IsPlayground).Selection;
        var edit = UpdateDieCommand.TryCreate(vm.Canvas, die1, DieState.Of(die1) with { Process = process }, out _);
        vm.CommandManager.ExecuteCommand(edit.ShouldNotBeNull());
        vm.ProcessPrompt.IsOpen.ShouldBeFalse();

        vm.CommandManager.Undo().ShouldBeTrue();

        vm.ProcessPrompt.IsOpen.ShouldBeTrue();
        IsLocked(vm, die1).ShouldBeTrue();
    }

    [Fact]
    public async Task ADieThatRefusesTheProcess_KeepsTheChoiceOpen_AndLeavesTheDesignWithoutProcess()
    {
        var (vm, die1, die2) = await AssemblyWithWaitingDie1Async();
        var o1 = DieAssembly.OutlineOf(die1);
        var o2 = DieAssembly.OutlineOf(die2);
        // Dies that already overlap make the die edit refuse (it re-checks the outline).
        die2.MoveGroup(o1.X - o2.X, o1.Y - o2.Y);
        vm.DieProcessBadge.Refresh(Zoom);

        Confirm(vm);

        die1.ProcessBinding.ShouldBeNull();
        vm.FileOperations.ActiveProcess.ShouldBeNull("the design process is not set when the die refused it");
        vm.ProcessPrompt.IsOpen.ShouldBeTrue("the choice is asked again");
        vm.DieProcessBadge.IsHintVisible.ShouldBeTrue();
        vm.DieProcessBadge.HintText.ShouldContain("overlap");
    }
}

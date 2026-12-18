using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Canvas.DieSurface;
using CAP.Avalonia.ViewModels.Process.DieProcessBadge;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;
using CAP_Core.Components.Process;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.ViewModels.Process;

/// <summary>
/// A die without a fabrication process carries a "Choose process" badge on the canvas. Only
/// placement onto that die is closed; other dies stay open, the badge follows the die and the
/// choice lands on the die it belongs to.
/// </summary>
public class DieProcessBadgeTests
{
    private const string DemoPdk = "Demo PDK";
    private const double Zoom = 0.2;

    /// <summary>Pins English so the lock reason is culture-independent.</summary>
    public DieProcessBadgeTests()
    {
        LocalizationService.Instance.SetLanguage(SupportedLanguage.English.Code);
    }

    private static async Task<MainViewModel> NewDesignAwaitingProcessAsync()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        vm.UseInlineProcessPrompt = true;
        await vm.NewProjectCommand.ExecuteAsync(null);
        vm.ProcessPrompt.IsOpen.ShouldBeTrue();
        return vm;
    }

    /// <summary>New die while the chip still waits: the chip becomes Die 1 without a process.</summary>
    private static (ComponentGroup Die1, ComponentGroup Die2) AddDemoDie(MainViewModel vm)
    {
        vm.NewDie.Prepare();
        vm.NewDie.SelectedProcess = vm.NewDie.ProcessOptions.First(o => o.Selection!.MemberPdkNames.Contains(DemoPdk));
        vm.NewDie.CreateCommand.Execute(null);
        vm.Canvas.Dies.RootDies.Count.ShouldBe(2);
        return (vm.Canvas.Dies.RootDies[0], vm.Canvas.Dies.RootDies[1]);
    }

    private static ActiveProcessSelection DemoProcess(MainViewModel vm) =>
        vm.ProcessPrompt.Picker.ShouldNotBeNull().Choices.First(c => c.Selection.MemberPdkNames.Contains(DemoPdk)).Selection;

    [Fact]
    public async Task SingleDieDesign_ShowsTheBadgeOnTheChip_AtTheDieCorner()
    {
        var vm = await NewDesignAwaitingProcessAsync();
        vm.Canvas.PanX = 40;
        vm.Canvas.PanY = 25;

        vm.DieProcessBadge.Refresh(Zoom);

        vm.DieProcessBadge.IsVisible.ShouldBeTrue();
        var chip = vm.Canvas.ChipDie.Outline;
        vm.DieProcessBadge.Left.ShouldBe(chip.X * Zoom + 40 + DieProcessBadgeViewModel.InsetPx, 1e-9);
        vm.DieProcessBadge.Top.ShouldBe(chip.Y * Zoom + 25 + DieProcessBadgeViewModel.InsetPx, 1e-9);
        vm.DieProcessBadge.Dies.IsAwaiting(vm.Canvas.ChipDie.Die).ShouldBeTrue();
    }

    [Fact]
    public async Task ChoosingTheProcess_HidesTheBadge()
    {
        var vm = await NewDesignAwaitingProcessAsync();
        vm.DieProcessBadge.Refresh(Zoom);
        var picker = vm.ProcessPrompt.Picker.ShouldNotBeNull();
        picker.SelectedChoice = picker.Choices.First(c => !c.IsPlayground);

        picker.ConfirmCommand.Execute(null);

        vm.DieProcessBadge.IsVisible.ShouldBeFalse();
        vm.DieProcessBadge.Dies.IsAwaiting(vm.Canvas.ChipDie.Die).ShouldBeFalse();
    }

    [Fact]
    public async Task InAnAssembly_OnlyTheDieWithoutProcessIsLocked()
    {
        var vm = await NewDesignAwaitingProcessAsync();
        var (die1, die2) = AddDemoDie(vm);
        var context = vm.CanvasInteraction.PlacementContext;

        die1.GroupName.ShouldBe(ChipDieService.Name);
        die1.ProcessBinding.ShouldBeNull();
        context.CheckPlacementOnDie(DemoPdk, die1).IsAllowed.ShouldBeFalse();
        context.CheckPlacementOnDie(DemoPdk, die1).BlockReason.ShouldNotBeNull().ShouldContain("Properties → Process");
        context.CheckPlacementOnDie(DemoPdk, die2).IsAllowed.ShouldBeTrue("other dies stay open");
    }

    [Fact]
    public async Task InAnAssembly_TheBadgeSitsOnDie1_AndFollowsItWhenMoved()
    {
        var vm = await NewDesignAwaitingProcessAsync();
        var (die1, _) = AddDemoDie(vm);
        vm.DieProcessBadge.Refresh(Zoom);
        var outline = DieAssembly.OutlineOf(die1);
        vm.DieProcessBadge.Left.ShouldBe(outline.X * Zoom + vm.Canvas.PanX + DieProcessBadgeViewModel.InsetPx, 1e-9);
        var before = (vm.DieProcessBadge.Left, vm.DieProcessBadge.Top);

        die1.MoveGroup(-1000, 500);
        vm.DieProcessBadge.Refresh(Zoom);

        vm.DieProcessBadge.Left.ShouldBe(before.Left - 1000 * Zoom, 1e-6);
        vm.DieProcessBadge.Top.ShouldBe(before.Top + 500 * Zoom, 1e-6);
    }

    [Fact]
    public async Task ChoosingInAnAssembly_GivesDie1ItsProcess_AndOpensPlacementThere()
    {
        var vm = await NewDesignAwaitingProcessAsync();
        var (die1, _) = AddDemoDie(vm);
        var picker = vm.ProcessPrompt.Picker.ShouldNotBeNull();
        picker.SelectedChoice = picker.Choices.First(c => c.Selection.MemberPdkNames.Contains(DemoPdk));

        picker.ConfirmCommand.Execute(null);

        die1.ProcessBinding.ShouldNotBeNull().MemberPdkNames.ShouldContain(DemoPdk);
        vm.ProcessPrompt.IsOpen.ShouldBeFalse();
        vm.CanvasInteraction.PlacementContext.CheckPlacementOnDie(DemoPdk, die1).IsAllowed.ShouldBeTrue();
    }

    [Fact]
    public async Task Die1GettingItsProcessInProperties_WithdrawsThePendingChoice()
    {
        var vm = await NewDesignAwaitingProcessAsync();
        var (die1, _) = AddDemoDie(vm);
        var process = DemoProcess(vm);

        var edit = CAP.Avalonia.Commands.Dies.UpdateDieCommand.TryCreate(vm.Canvas, die1,
            CAP.Avalonia.Commands.Dies.DieState.Of(die1) with { Process = process }, out _).ShouldNotBeNull();
        vm.CommandManager.ExecuteCommand(edit);

        vm.ProcessPrompt.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public async Task ARefusedPlacement_ShowsTheHintAtTheDie_OnlyForTheProcessLock()
    {
        var vm = await NewDesignAwaitingProcessAsync();
        vm.DieProcessBadge.Refresh(Zoom);

        vm.DieProcessBadge.ShowRefusalHint("Some other refusal");
        vm.DieProcessBadge.IsHintVisible.ShouldBeFalse();

        var template = vm.LeftPanel.AllTemplates.First(t => t.PdkSource == DemoPdk);
        var chip = vm.Canvas.ChipDie.Outline;
        vm.CanvasInteraction.DropComponentTemplateAt(template, chip.CenterX, chip.CenterY);

        vm.Canvas.Components.ShouldBeEmpty();
        vm.DieProcessBadge.IsHintVisible.ShouldBeTrue();
        vm.DieProcessBadge.HintText.ShouldBe(vm.ProcessPrompt.PlacementBlockReason);
        vm.StatusText.ShouldBe(vm.ProcessPrompt.PlacementBlockReason);
    }

    [Fact]
    public async Task PastingWhileTheChipWaits_IsRefusedWithTheHint()
    {
        var vm = await NewDesignAwaitingProcessAsync();
        vm.FileOperations.SetActiveProcess(ActiveProcessSelection.Playground(), markDirty: false);
        var template = vm.LeftPanel.AllTemplates.First(t => t.PdkSource == DemoPdk);
        var chip = vm.Canvas.ChipDie.Outline;
        vm.CanvasInteraction.DropComponentTemplateAt(template, chip.CenterX, chip.CenterY);
        vm.Canvas.Components.Count.ShouldBe(1);
        vm.Canvas.Selection.SelectSingle(vm.Canvas.Components[0]);
        vm.CanvasInteraction.CopySelectedCommand.Execute(null);
        await vm.NewProjectCommand.ExecuteAsync(null);
        vm.DieProcessBadge.Refresh(Zoom);

        vm.CanvasInteraction.PasteSelected(chip.CenterX, chip.CenterY);

        vm.Canvas.Components.ShouldBeEmpty();
        vm.DieProcessBadge.IsHintVisible.ShouldBeTrue();
    }

    [Fact]
    public void Lock_IsAskedForTheTargetDie()
    {
        ComponentGroup? asked = null;
        var die = new ComponentGroup("Die 2") { Die = new DieDefinition(1000, 1000) };
        var context = new PlacementPolicyContext(() => null, () => Array.Empty<string>(), _ => null)
        {
            PlacementLock = target => { asked = target; return target == null ? "locked" : null; },
        };

        context.CheckPlacementOnDie(DemoPdk, die).IsAllowed.ShouldBeTrue();
        asked.ShouldBeSameAs(die);
        context.CheckPlacementAt(DemoPdk, null).ShouldBe((false, "locked"));
        context.CheckPlacementAt(DemoPdk, new ComponentGroup("plain group")).ShouldBe((false, "locked"),
            "a plain group is not a die: the canvas scope decides");
    }
}

using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels;
using CAP_Core.Components.Process;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.ViewModels.Process;

/// <summary>
/// A new design asks for its fabrication process on the canvas instead of a modal dialog:
/// the design opens at once, placement stays closed until a process is chosen, and opening
/// another design withdraws the question.
/// </summary>
public class InlineProcessPromptTests
{
    private const string DemoPdk = "Demo PDK";

    /// <summary>Pins English so the blocked-placement reason is culture-independent.</summary>
    public InlineProcessPromptTests()
    {
        LocalizationService.Instance.SetLanguage(SupportedLanguage.English.Code);
    }

    private static MainViewModel CreateInlineViewModel(Action? onDialog = null)
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        vm.UseInlineProcessPrompt = true;
        vm.ShowProcessSelectionAsync = _ =>
        {
            onDialog?.Invoke();
            return Task.FromResult<ActiveProcessSelection?>(null);
        };
        return vm;
    }

    [Fact]
    public async Task NewProject_OpensTheInlineChoice_WithoutADialog()
    {
        var dialogShown = false;
        var vm = CreateInlineViewModel(() => dialogShown = true);
        vm.FileOperations.SetActiveProcess(ActiveProcessSelection.Playground(), markDirty: false);

        await vm.NewProjectCommand.ExecuteAsync(null);

        dialogShown.ShouldBeFalse();
        vm.ProcessPrompt.IsOpen.ShouldBeTrue();
        vm.FileOperations.ActiveProcess.ShouldBeNull();
    }

    [Fact]
    public async Task WhileTheChoiceIsOpen_PlacementIsClosedWithAReason()
    {
        var vm = CreateInlineViewModel();

        await vm.NewProjectCommand.ExecuteAsync(null);
        var check = vm.CanvasInteraction.PlacementContext.CheckPlacementAt(DemoPdk, null);

        check.IsAllowed.ShouldBeFalse();
        check.BlockReason.ShouldNotBeNull().ShouldContain("fabrication process");
        vm.CanvasInteraction.PlacementContext.IsPasteEntryAllowed(false, new string?[] { DemoPdk }).ShouldBeFalse();
    }

    [Fact]
    public async Task ChoosingAProcess_AppliesIt_ClosesTheChoice_AndOpensPlacement()
    {
        var vm = CreateInlineViewModel();
        await vm.NewProjectCommand.ExecuteAsync(null);
        var picker = vm.ProcessPrompt.Picker.ShouldNotBeNull();
        picker.SelectedChoice = picker.Choices.First(c => c.Selection.MemberPdkNames.Contains(DemoPdk));

        picker.ConfirmCommand.Execute(null);

        vm.ProcessPrompt.IsOpen.ShouldBeFalse();
        vm.FileOperations.ActiveProcess.ShouldNotBeNull().MemberPdkNames.ShouldContain(DemoPdk);
        vm.FileOperations.HasUnsavedChanges.ShouldBeFalse();
        vm.CanvasInteraction.PlacementContext.CheckPlacementAt(DemoPdk, null).IsAllowed.ShouldBeTrue();
    }

    [Fact]
    public async Task ChoosingPlayground_OpensPlacementForAnyPdk()
    {
        var vm = CreateInlineViewModel();
        await vm.NewProjectCommand.ExecuteAsync(null);
        var picker = vm.ProcessPrompt.Picker.ShouldNotBeNull();
        picker.SelectedChoice = picker.Choices.Single(c => c.IsPlayground);

        picker.ConfirmCommand.Execute(null);

        vm.IsPlayground.ShouldBeTrue();
        vm.CanvasInteraction.PlacementContext.CheckPlacementAt(DemoPdk, null).IsAllowed.ShouldBeTrue();
    }

    [Fact]
    public async Task NewProjectWithPdk_PreselectsThatPdksProcess()
    {
        var vm = CreateInlineViewModel();

        await vm.NewProjectCommand.ExecuteAsync(DemoPdk);

        vm.ProcessPrompt.Picker.ShouldNotBeNull().SelectedChoice.ShouldNotBeNull()
            .Selection.MemberPdkNames.ShouldContain(DemoPdk);
    }

    [Fact]
    public async Task AProcessSetElsewhere_WithdrawsTheChoice()
    {
        var vm = CreateInlineViewModel();
        await vm.NewProjectCommand.ExecuteAsync(null);

        // e.g. a loaded design or a learning journey establishes the process.
        vm.FileOperations.SetActiveProcess(ActiveProcessSelection.Playground(), markDirty: false);

        vm.ProcessPrompt.IsOpen.ShouldBeFalse();
        vm.CanvasInteraction.PlacementContext.CheckPlacementAt(DemoPdk, null).IsAllowed.ShouldBeTrue();
    }

    [Fact]
    public async Task ExternalAgents_KeepTheProcessRules_ButNotTheInteractiveLock()
    {
        var vm = CreateInlineViewModel();
        await vm.NewProjectCommand.ExecuteAsync(null);

        vm.AgentPlacementContext.CheckPlacementAt(DemoPdk, null).IsAllowed.ShouldBeTrue();
        vm.AgentPlacementContext.ShouldNotBeSameAs(vm.CanvasInteraction.PlacementContext);
    }

    [Fact]
    public async Task ADesignOpenedByAnotherPath_WithdrawsTheChoice_EvenWithoutFileOrProcess()
    {
        var vm = CreateInlineViewModel();
        await vm.NewProjectCommand.ExecuteAsync(null);

        // An agent's new_design (or a share link / GDS import) opens a design outside File → New.
        (await vm.FileOperations.TryNewProjectAsync()).ShouldBeTrue();

        vm.FileOperations.ActiveProcess.ShouldBeNull();
        vm.ProcessPrompt.IsOpen.ShouldBeFalse();
        vm.CanvasInteraction.PlacementContext.CheckPlacementAt(DemoPdk, null).IsAllowed.ShouldBeTrue();
    }

    [Fact]
    public async Task InitialPrompt_UsesTheInlineChoice()
    {
        var dialogShown = false;
        var vm = CreateInlineViewModel(() => dialogShown = true);

        await vm.PromptForInitialProcessAsync();

        dialogShown.ShouldBeFalse();
        vm.ProcessPrompt.IsOpen.ShouldBeTrue();
    }

    [Fact]
    public void PlacementLock_RefusesEveryPlacementCheck()
    {
        var context = new PlacementPolicyContext(() => null, () => Array.Empty<string>(), _ => null)
        {
            PlacementLock = () => "locked",
        };

        context.CheckPlacement(DemoPdk).ShouldBe((false, "locked"));
        context.CheckPlacementAt(DemoPdk, null).ShouldBe((false, "locked"));
        context.IsPasteEntryAllowed(true, new string?[] { DemoPdk }).ShouldBeFalse();
    }
}

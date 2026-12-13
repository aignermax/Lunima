using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Process;
using CAP_Core.Components.Process;
using Moq;
using Shouldly;
using UnitTests.Helpers;

namespace UnitTests.ViewModels.Process;

/// <summary>Locked-library recovery preserves process selection and undo/save semantics.</summary>
[Collection("LocalizationSingleton")]
public class LockedPdkActionsTests
{
    [AvaloniaFact]
    public void AddChiplet_PreselectsRequestedPdk_UnlocksIt_AndUndoes()
    {
        using var main = MainViewModelTestHelper.CreateMainViewModel();
        var groups = main.FileOperations.ProcessCatalogProvider!();
        var original = groups.First(g => g.MemberPdkNames.Contains("Demo PDK"));
        main.FileOperations.SetActiveProcess(ActiveProcessSelection.ForGroup(original));
        var row = main.LeftPanel.PdkManager.LoadedPdks.First(p => p.IsLockedByProcess);
        var target = groups.Single(g => g.MemberPdkNames.Contains(row.Name));
        row.LockedProcessCaption.ShouldContain(target.DisplayName);
        row.LockedProcessCaption.ShouldContain(original.DisplayName);
        var actions = new LockedPdkActionsViewModel(row, main.NewDie, _ => Task.CompletedTask);

        actions.AddChipletCommand.Execute(null);
        actions.IsAddingChiplet.ShouldBeTrue();
        main.NewDie.SelectedProcess!.Selection.MemberPdkNames.ShouldContain(row.Name);
        main.Canvas.Dies.RootDies.ShouldBeEmpty();
        main.NewDie.CreateCommand.Execute(null);

        main.Canvas.Dies.RootDies.Count.ShouldBe(2);
        main.ScopeDie!.ProcessBinding!.MemberPdkNames.ShouldContain(row.Name);
        row.IsLockedByProcess.ShouldBeFalse();
        row.IsEnabled.ShouldBeTrue();
        row.ScopeProcessName.ShouldBe(target.DisplayName);
        new CAP_Core.Analysis.DesignValidator().Validate(
            Array.Empty<CAP_Core.Components.Connections.WaveguideConnection>(),
            Array.Empty<CAP_Core.Components.Core.ComponentGroup>(),
            main.Canvas.Components.Select(c => c.Component), null, 1550).ShouldBeEmpty();
        main.CommandManager.Undo();
        main.Canvas.Dies.IsAssemblyRoot.ShouldBeFalse();
        row.IsLockedByProcess.ShouldBeTrue();
        row.ScopeProcessName.ShouldBe(original.DisplayName);
    }

    [AvaloniaFact]
    public async Task NewDesign_PreselectsRequestedProcess_AndNormalNewDoesNotRetainIt()
    {
        using var main = MainViewModelTestHelper.CreateMainViewModel();
        var groups = main.FileOperations.ProcessCatalogProvider!();
        var target = groups.Last();
        var row = main.LeftPanel.PdkManager.LoadedPdks.Single(p => p.Name == target.MemberPdkNames[0]);
        ProcessSelectionViewModel? picker = null;
        main.ShowProcessSelectionAsync = catalog =>
        {
            picker = new ProcessSelectionViewModel(catalog, main.PreselectedProcessPdkName);
            picker.ConfirmCommand.Execute(null);
            return Task.FromResult(picker.Result);
        };
        var actions = new LockedPdkActionsViewModel(row, main.NewDie, name => main.NewProjectCommand.ExecuteAsync(name));

        await actions.NewDesignCommand.ExecuteAsync(null);

        picker!.SelectedChoice!.Selection.MemberPdkNames.ShouldContain(row.Name);
        main.FileOperations.ActiveProcess!.MemberPdkNames.ShouldContain(row.Name);
        main.PreselectedProcessPdkName.ShouldBeNull();
        await main.NewProjectCommand.ExecuteAsync(null);
        picker.SelectedChoice.ShouldBeNull();
    }

    [AvaloniaFact]
    public async Task NewDesign_SaveCancelled_PreservesDesignAndDoesNotOpenPicker()
    {
        using var main = MainViewModelTestHelper.CreateMainViewModel();
        var process = ActiveProcessSelection.ForGroup(main.FileOperations.ProcessCatalogProvider!()[0]);
        main.FileOperations.SetActiveProcess(process);
        var component = TestComponentFactory.CreateStraightWaveGuide();
        main.Canvas.AddComponent(component, "TestTemplate");
        var prompts = new Mock<IMessageBoxService>();
        prompts.Setup(p => p.ShowSavePromptAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(SavePromptResult.Cancel);
        main.FileOperations.MessageBoxService = prompts.Object;
        main.ShowProcessSelectionAsync = _ => throw new InvalidOperationException("Save cancellation must stop navigation");
        var row = main.LeftPanel.PdkManager.LoadedPdks.First(p => p.IsLockedByProcess);
        var actions = new LockedPdkActionsViewModel(row, main.NewDie, name => main.NewProjectCommand.ExecuteAsync(name));

        await actions.NewDesignCommand.ExecuteAsync(null);

        main.Canvas.Components.Single().Component.ShouldBeSameAs(component);
        main.FileOperations.ActiveProcess.ShouldBeSameAs(process);
        main.PreselectedProcessPdkName.ShouldBeNull();
    }

    [AvaloniaFact]
    public void Preselection_UsesPdkMembership_NotProcessDisplayName()
    {
        using var main = MainViewModelTestHelper.CreateMainViewModel();
        var groups = main.FileOperations.ProcessCatalogProvider!();
        foreach (var group in groups)
        {
            var pdk = group.MemberPdkNames.Last();
            main.NewDie.Prepare(pdk);
            main.NewDie.SelectedProcess!.Selection.MemberPdkNames.ShouldContain(pdk);
            new ProcessSelectionViewModel(groups, pdk).SelectedChoice!.Selection.MemberPdkNames.ShouldContain(pdk);
        }
        main.NewDie.Prepare("unloaded-pdk");
        main.NewDie.SelectedProcess.ShouldBeNull();
        new ProcessSelectionViewModel(groups, "unloaded-pdk").SelectedChoice.ShouldBeNull();
    }

    [AvaloniaFact]
    public void Caption_ReactsToLanguageAndScopeChanges_InEveryLanguage()
    {
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        try
        {
            var row = new PdkInfoViewModel("Lab", null, true, 1) { ProcessName = "SiN", ScopeProcessName = "SOI" };
            var notifications = new List<string?>();
            row.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);
            foreach (var language in SupportedLanguage.All)
            {
                LocalizationService.Instance.SetLanguage(language.Code);
                row.LockedProcessCaption.ShouldContain("SiN");
                row.LockedProcessCaption.ShouldContain("SOI");
                foreach (var key in new[] { "ProcessCaption", "Explanation", "AddChiplet", "NewDesign", "Why" })
                    LocalizationService.Instance.Translate("PdkLock." + key).ShouldNotStartWith("PdkLock.");
            }
            row.ScopeProcessName = "InP";
            row.LockedProcessCaption.ShouldContain("InP");
            notifications.ShouldContain(nameof(row.LockedProcessCaption));
        }
        finally { LocalizationService.Instance.SetLanguage(previous); }
    }
}

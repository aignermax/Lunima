using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Shell;
using CAP.Avalonia.ViewModels.Workspaces;
using Shouldly;
using Xunit;

namespace UnitTests.UI.Flows;

/// <summary>
/// User story: the editor's shortcuts and shell-level commands reach the shell from anywhere in
/// the window. The shell registers its key bindings on the top level, so they work when focus sits
/// in a docked panel, exactly as when they were declared on the main window; panels bind to the
/// shell rather than to a window, so the same view works in the browser.
/// </summary>
[Trait("Category", "UiFlows")]
// Boots the real MainWindow through the input pipeline — too heavy for local default runs.
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class UiFlowShellShortcutTests
{
    [AvaloniaFact]
    public void F12_TogglesTheErrorConsole()
    {
        using var host = new UiFlowTestHost();
        var console = host.Vm.BottomPanel.ErrorConsole;
        var before = console.IsVisible;

        UiInput.PressKey(host.Window, Key.F12);
        console.IsVisible.ShouldBe(!before);
        UiInput.PressKey(host.Window, Key.F12);
        console.IsVisible.ShouldBe(before);
    }

    [AvaloniaFact]
    public void CtrlDigit_SwitchesWorkspace_WhileATextBoxInADockedPanelHasFocus()
    {
        using var host = new UiFlowTestHost();
        var search = UiInput.Descendants<TextBox>(host.Window.Shell.FindControl<Control>("LibraryPane").ShouldNotBeNull()).First(box => box.IsEffectivelyVisible);
        search.Focus().ShouldBeTrue();
        UiInput.RunJobs();

        UiInput.PressKey(host.Window, Key.D2, RawInputModifiers.Control);

        host.Vm.WorkspaceSwitch.Current.ShouldBe(Workspace.Optics);
    }

    [AvaloniaFact]
    public void EmptyHierarchy_OpenLibraryButton_ShowsTheLibrary()
    {
        using var host = new UiFlowTestHost();
        var rail = host.Vm.LeftRail;
        rail.Show(LeftRailSection.Hierarchy);
        UiInput.RunJobs();
        var label = LocalizationService.Instance.Translate("Hierarchy.OpenLibrary");
        var button = UiInput.Descendants<Button>(host.Window)
            .First(candidate => Equals(candidate.Content, label) && candidate.IsEffectivelyVisible);

        button.Command.ShouldBeSameAs(rail.ShowLibraryCommand);
        UiInput.Click(host.Window, button);

        rail.IsLibraryActive.ShouldBeTrue();
    }
}

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using AvaloniaEdit;
using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.DesignText;
using CAP.Avalonia.Views;
using Shouldly;
using UnitTests.Helpers;
using Xunit;
using static UnitTests.UI.Flows.DesignTextPaneFlow;

namespace UnitTests.UI.Flows;

/// <summary>
/// The code pane in its own window and in full screen: one live editor that docks back when
/// the window closes, the shell shortcuts that still reach the design from that window, and a
/// hidden canvas that ignores its tool keys.
/// </summary>
[Trait("Category", "UiFlows")]
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class UiFlowDesignTextPaneWindowTests
{
    private const int LargeRowLength = 40;
    private const double LargePitch = 300;

    [AvaloniaFact]
    public async Task SeparateWindow_KeepsOneLiveEditor_AndClosingItDocksThePaneBack()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        await LoadMziAsync(vm);
        vm.DesignText.IsOpen = true;
        UiInput.RunJobs();
        var editor = SingleEditor(win);

        Invoke(RightClick(win, Named<GridSplitter>(win, "DesignTextPaneSplitter")), "OpenWindowItem");

        vm.DesignText.IsDetached.ShouldBeTrue();
        var paneWindow = win.OwnedWindows.OfType<DesignTextPaneWindow>().ShouldHaveSingleItem();
        UiInput.Descendants<TextEditor>(win).ShouldNotContain(e => e.Name == "DesignTextEditor",
            "the editor moved out of the main window");
        SingleEditor(paneWindow).ShouldBeSameAs(editor, "the one editor moves; no second editor binds the text");
        Named<global::Avalonia.Controls.Grid>(win, "DesignTextPaneGrid").IsVisible.ShouldBeFalse();

        var splitter = vm.Canvas.Components.Single(c => c.Component.Identifier == "mzi_splitter");
        vm.CommandManager.ExecuteCommand(new MoveComponentCommand(vm.Canvas, splitter, splitter.X, splitter.Y, 300, splitter.Y));
        await WaitUntil(() => editor.Text.Contains("mzi_splitter: {x: 300,", StringComparison.Ordinal),
            "a canvas edit reaches the editor in the separate window");
        Capture(paneWindow, "08-separate-window.png");

        paneWindow.Close();
        UiInput.RunJobs();
        vm.DesignText.IsDetached.ShouldBeFalse("closing the window docks the pane back");
        vm.DesignText.IsOpen.ShouldBeTrue();
        SingleEditor(win).ShouldBeSameAs(editor);
        Named<global::Avalonia.Controls.Grid>(win, "DesignTextPaneGrid").IsVisible.ShouldBeTrue();
        win.OwnedWindows.OfType<DesignTextPaneWindow>().ShouldBeEmpty();
        paneWindow.Host.Child.ShouldBeNull("the closed window keeps nothing of the pane");

        // Detach and dock repeatedly: still one window at most and one editor, nothing piles up.
        for (var round = 0; round < 3; round++)
        {
            vm.DesignText.ToggleWindowCommand.Execute(null);
            UiInput.RunJobs();
            var again = win.OwnedWindows.OfType<DesignTextPaneWindow>().ShouldHaveSingleItem();
            SingleEditor(again).ShouldBeSameAs(editor);
            vm.DesignText.ToggleWindowCommand.Execute(null);
            UiInput.RunJobs();
            win.OwnedWindows.OfType<DesignTextPaneWindow>().ShouldBeEmpty("docking back closes the window");
            SingleEditor(win).ShouldBeSameAs(editor);
        }
    }

    [AvaloniaFact]
    public async Task SeparateWindow_CtrlEnterApplies_AndCtrlZUndoesTheDesign()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        await LoadMziAsync(vm);
        vm.DesignText.IsOpen = true;
        vm.DesignText.ToggleWindowCommand.Execute(null);
        UiInput.RunJobs();
        var paneWindow = win.OwnedWindows.OfType<DesignTextPaneWindow>().ShouldHaveSingleItem();
        var editor = SingleEditor(paneWindow);
        var splitter = vm.Canvas.Components.Single(c => c.Component.Identifier == "mzi_splitter");

        SelectValue(editor, "mzi_splitter: {x: ", "260");
        UiInput.TypeText(paneWindow, "300");
        UiInput.PressKey(paneWindow, Key.Enter, RawInputModifiers.Control);
        splitter.X.ShouldBe(300, $"Ctrl+Enter applies in the separate window (status '{vm.DesignText.StatusText}')");

        UiInput.PressKey(paneWindow, Key.Z, RawInputModifiers.Control);
        await WaitUntil(() => splitter.X == 260, "Ctrl+Z in the separate window undoes the design edit");
        await WaitUntil(() => editor.Text.Contains("mzi_splitter: {x: 260,", StringComparison.Ordinal),
            "the text follows the canvas after the undo");
        vm.DesignText.HasUnappliedEdits.ShouldBeFalse("text and canvas agree");

        UiInput.PressKey(paneWindow, Key.Y, RawInputModifiers.Control);
        await WaitUntil(() => splitter.X == 300, "Ctrl+Y in the separate window redoes it");

        // Only the press: the shortcut closes the window, so there is nothing left to release on.
        paneWindow.KeyPress(Key.Y, RawInputModifiers.Control | RawInputModifiers.Shift);
        UiInput.RunJobs();
        vm.DesignText.IsOpen.ShouldBeFalse("Ctrl+Shift+Y closes the pane from its own window");
        UiInput.RunJobs();
        win.OwnedWindows.OfType<DesignTextPaneWindow>().ShouldBeEmpty();
    }

    [AvaloniaFact]
    public async Task FullScreen_DeleteOnAButton_LeavesTheHiddenCanvasAlone()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        await LoadMziAsync(vm);
        var count = vm.Canvas.Components.Count;
        vm.Canvas.Selection.SelectSingle(vm.Canvas.Components.First());
        vm.DesignText.IsOpen = true;
        vm.DesignText.ToggleFullScreenCommand.Execute(null);
        UiInput.RunJobs();

        Named<Button>(win, "DesignTextPaneMenuButton").Focus();
        UiInput.PressKey(win, Key.Delete);
        UiInput.PressKey(win, Key.C);
        vm.Canvas.Components.Count.ShouldBe(count, "Delete must not remove a part the user cannot see");
        vm.DesignText.IsFullScreen.ShouldBeTrue();

        UiInput.PressKey(win, Key.Escape);
        vm.DesignText.IsFullScreen.ShouldBeFalse();
        win.Focus();
        UiInput.PressKey(win, Key.Delete);
        vm.Canvas.Components.Count.ShouldBe(count - 1, "with the canvas back, Delete works again");
    }

    [AvaloniaFact]
    public void LargeDesign_ShowsTheExportPausedBar_AndRefreshExports()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        for (var i = 0; i <= DesignTextPaneViewModel.AutoExportSizeLimit; i++)
        {
            var part = TestComponentFactory.CreateBasicComponent();
            (part.PhysicalX, part.PhysicalY) = (i % LargeRowLength * LargePitch, i / LargeRowLength * LargePitch);
            vm.Canvas.AddComponent(part);
        }
        vm.DesignText.IsOpen = true;
        vm.DesignText.ToggleFullScreenCommand.Execute(null);
        vm.DesignText.SelectedTabIndex = DesignTextPaneViewModel.GdsFactoryTab;
        UiInput.RunJobs();

        vm.DesignText.GdsFactoryText.ShouldBeEmpty("a large design is not exported on every edit");
        var refresh = Named<Button>(win, "RefreshGdsFactoryButton");
        refresh.IsEffectivelyVisible.ShouldBeTrue("the paused bar offers Refresh");
        Capture(win, "09-export-paused.png");

        UiInput.Click(win, refresh);
        vm.DesignText.GdsFactoryText.ShouldStartWith("import", customMessage: "Refresh exports the large design");
    }
}

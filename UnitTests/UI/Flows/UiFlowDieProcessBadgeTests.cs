using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Process;
using CAP.Avalonia.ViewModels.Workspaces;
using CAP.Avalonia.Views;
using CAP.Avalonia.Views.Process;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;
using Shouldly;
using UnitTests.UI.Showcase;
using Xunit;

namespace UnitTests.UI.Flows;

/// <summary>
/// The process choice belongs to the die: File → New opens the design at once, the die without
/// a process carries a "Choose process" badge that moves with it, the choice opens as a flyout
/// anchored to the badge (Escape closes it without choosing), placing onto the die is refused
/// with a hint until a process is chosen, and the rest of the canvas — other dies included —
/// stays free. Screenshots land in <c>docs/pr-media/die-process-badge/</c> with <c>UI_SHOT_DIR</c>.
/// </summary>
[Trait("Category", "UiFlows")]
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class UiFlowDieProcessBadgeTests
{
    private const string DemoPdk = "Demo PDK";
    private const string Mmi = "2x2 MMI Coupler";
    private const double PositionTolerancePx = 1.5;
    private const double DragDistancePx = 140;

    [AvaloniaFact]
    public async Task NewDesign_PlacementRefusedAtTheDie_EscapeKeepsItOpen_ChoosingOpensPlacement()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        var shots = Shots();
        await NewDesignAsync(vm);
        var chip = vm.Canvas.ChipDie.Outline;
        ShowcaseCircuit.SetView(win, vm, (chip.X - 400, chip.Y - 400, chip.Width + 800, chip.Height + 800));
        Settle();

        var badge = Badge(win);
        badge.IsEffectivelyVisible.ShouldBeTrue("a die without a process shows the badge");
        AssertAnchoredAt(win, vm, badge, chip.X, chip.Y);
        DieFlowShots.Capture(win, shots, "01-badge-on-die.png");

        // Placing onto the die is refused with a hint right at the die.
        vm.CanvasInteraction.SelectedTemplate = Template(vm);
        UiInput.ClickAt(win, DieFlowShots.CanvasPoint(win, vm, chip.CenterX, chip.CenterY));
        Settle();
        vm.Canvas.Components.ShouldBeEmpty("the die has no process yet");
        Hint(win).IsEffectivelyVisible.ShouldBeTrue("the refusal is explained at the die");
        DieFlowShots.Capture(win, shots, "02-placement-refused-hint.png");
        UiInput.PressKey(win, Key.Escape);

        // The badge opens the choice as a flyout; Escape closes it without choosing.
        var layer = Layer(win);
        UiInput.Click(win, badge);
        layer.ChoiceFlyout.IsOpen.ShouldBeTrue("the badge opens the process choice");
        Settle();
        DieFlowShots.Capture(win, shots, "03-choice-flyout.png");
        UiInput.PressKey(win, Key.Escape);
        layer.ChoiceFlyout.IsOpen.ShouldBeFalse("Escape closes the choice");
        vm.ProcessPrompt.IsOpen.ShouldBeTrue("closing without a choice keeps the die waiting");
        badge.IsEffectivelyVisible.ShouldBeTrue();

        // Choose a process in the flyout: the badge goes away and placement opens.
        UiInput.Click(win, badge);
        var choice = ChoiceIn(layer);
        var chosen = ((ProcessChoiceItem)choice.DataContext!).Selection;
        ClickInFlyout(win, choice);
        Settle();
        win.IsVisible.ShouldBeTrue("confirming must not close the main window");
        layer.ChoiceFlyout.IsOpen.ShouldBeFalse();
        vm.FileOperations.ActiveProcess.ShouldNotBeNull().DisplayName.ShouldBe(chosen.DisplayName);
        badge.IsEffectivelyVisible.ShouldBeFalse();

        vm.CanvasInteraction.SelectedTemplate = Template(vm);
        UiInput.ClickAt(win, DieFlowShots.CanvasPoint(win, vm, chip.CenterX, chip.CenterY));
        vm.Canvas.Components.Count.ShouldBe(1, $"placement is open after choosing ('{vm.StatusText}')");
        Settle();
        DieFlowShots.Capture(win, shots, "04-process-chosen-part-placed.png");
    }

    [AvaloniaFact]
    public async Task UnassignedDie1_BadgeFollowsADrag_AndOtherDiesStaySelectable()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        var shots = Shots();
        await NewDesignAsync(vm);
        vm.WorkspaceSwitch.Current = Workspace.System;
        var (die1, die2) = AddDemoDie(vm);
        DieFlowShots.Fit(win, vm, die1, die2);
        Settle();

        var badge = Badge(win);
        var o1 = DieAssembly.OutlineOf(die1);
        badge.IsEffectivelyVisible.ShouldBeTrue("Die 1 still has no process");
        AssertAnchoredAt(win, vm, badge, o1.X, o1.Y);
        DieFlowShots.Capture(win, shots, "05-assembly-badge-on-die1.png");

        // Drag Die 1: the badge follows the die.
        var grab = DieFlowShots.CanvasPoint(win, vm, o1.CenterX, o1.Bottom - o1.Height * 0.2);
        UiInput.DragMouse(win, grab, grab + new Point(0, DragDistancePx));
        Settle();
        var moved = DieAssembly.OutlineOf(die1);
        moved.Y.ShouldBeGreaterThan(o1.Y, "in System the die moves");
        AssertAnchoredAt(win, vm, badge, moved.X, moved.Y);

        // Another die stays selectable while Die 1 waits.
        var o2 = DieAssembly.OutlineOf(die2);
        UiInput.ClickAt(win, DieFlowShots.CanvasPoint(win, vm, o2.CenterX, o2.CenterY));
        Settle();
        vm.Canvas.SelectedComponent?.Component.ShouldBeSameAs(die2, "selecting another die is not blocked");
        badge.IsEffectivelyVisible.ShouldBeTrue("the badge stays on the die that waits");
        Layer(win).ChoiceFlyout.IsOpen.ShouldBeFalse();
        vm.CanvasInteraction.PlacementContext.CheckPlacementOnDie(DemoPdk, die2).IsAllowed.ShouldBeTrue();
        vm.CanvasInteraction.PlacementContext.CheckPlacementOnDie(DemoPdk, die1).IsAllowed.ShouldBeFalse();
        DieFlowShots.Capture(win, shots, "06-other-die-selected.png");
    }

    [AvaloniaFact]
    public async Task DraggingAPartFromDie2OntoTheWaitingDie1_IsRefusedWithTheHint()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        await NewDesignAsync(vm);
        vm.WorkspaceSwitch.Current = Workspace.Layout;
        var (die1, die2) = AddDemoDie(vm);
        var o2 = DieAssembly.OutlineOf(die2);
        vm.CanvasInteraction.DropComponentTemplateAt(Template(vm), o2.CenterX, o2.CenterY);
        var part = die2.ChildComponents.ShouldHaveSingleItem();
        DieFlowShots.Fit(win, vm, die1, die2);
        Settle();
        Hint(win).IsEffectivelyVisible.ShouldBeFalse();

        var o1 = DieAssembly.OutlineOf(die1);
        var (px, py, pw, ph) = DiePlacement.FootprintOf(part);
        var from = DieFlowShots.CanvasPoint(win, vm, px + pw / 2, py + ph / 2);
        var to = DieFlowShots.CanvasPoint(win, vm, o1.CenterX, o1.CenterY);
        UiInput.DragMouse(win, from, to);
        Settle();

        part.ParentGroup.ShouldBeSameAs(die2, "a part cannot move onto the die that waits for its process");
        die1.ChildComponents.ShouldBeEmpty();
        Hint(win).IsEffectivelyVisible.ShouldBeTrue("the refused move is explained at the waiting die");
        vm.StatusText.ShouldBe(vm.ProcessPrompt.PlacementBlockReason);
    }

    private static async Task NewDesignAsync(MainViewModel vm)
    {
        vm.UseInlineProcessPrompt = true;
        await vm.NewProjectCommand.ExecuteAsync(null);
        Settle();
        vm.ProcessPrompt.IsOpen.ShouldBeTrue();
    }

    private static (ComponentGroup Die1, ComponentGroup Die2) AddDemoDie(MainViewModel vm)
    {
        vm.NewDie.Prepare();
        vm.NewDie.SelectedProcess = vm.NewDie.ProcessOptions.First(o => o.Selection!.MemberPdkNames.Contains(DemoPdk));
        vm.NewDie.CreateCommand.Execute(null);
        UiInput.RunJobs();
        return (vm.Canvas.Dies.RootDies[0], vm.Canvas.Dies.RootDies[1]);
    }

    private static CAP.Avalonia.ViewModels.Library.ComponentTemplate Template(MainViewModel vm) =>
        vm.LeftPanel.AllTemplates.First(t => t.PdkSource == DemoPdk && t.Name == Mmi);

    /// <summary>Renders a frame so the badge re-anchors, then runs the posted re-anchoring.</summary>
    private static void Settle()
    {
        for (var i = 0; i < 2; i++)
        {
            UiInput.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            UiInput.RunJobs();
        }
    }

    private static void AssertAnchoredAt(MainWindow win, MainViewModel vm, Button badge, double x, double y)
    {
        var corner = DieFlowShots.CanvasPoint(win, vm, x, y);
        var at = badge.TranslatePoint(new Point(0, 0), win).ShouldNotBeNull();
        at.X.ShouldBe(corner.X + CAP.Avalonia.ViewModels.Process.DieProcessBadge.DieProcessBadgeViewModel.InsetPx, PositionTolerancePx);
        at.Y.ShouldBe(corner.Y + CAP.Avalonia.ViewModels.Process.DieProcessBadge.DieProcessBadgeViewModel.InsetPx, PositionTolerancePx);
    }

    private static DieProcessBadgeLayer Layer(Window win) =>
        UiInput.Descendants<DieProcessBadgeLayer>(win).Single();

    private static Button Badge(Window win) => UiInput.Named<Button>(win, "DieProcessBadge").ShouldNotBeNull();

    private static Border Hint(Window win) => UiInput.Named<Border>(win, "DieProcessHint").ShouldNotBeNull();

    private static Border ChoiceIn(DieProcessBadgeLayer layer)
    {
        var content = layer.ChoiceFlyout.Content as Control;
        content.ShouldNotBeNull();
        return content!.GetVisualDescendants().OfType<Border>()
            .FirstOrDefault(b => b.DataContext is ProcessChoiceItem { IsPlayground: false })
            ?? content.GetLogicalDescendants().OfType<Border>()
                .First(b => b.DataContext is ProcessChoiceItem { IsPlayground: false });
    }

    /// <summary>Clicks inside the flyout, whether it lives in the window's overlay layer or its own popup root.</summary>
    private static void ClickInFlyout(MainWindow win, Border choice)
    {
        if (ReferenceEquals(choice.GetVisualRoot(), win))
        {
            UiInput.Click(win, choice);
            return;
        }
        choice.RaiseEvent(new global::Avalonia.Input.TappedEventArgs(InputElement.TappedEvent, null!));
        UiInput.RunJobs();
    }

    private static string? Shots()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UI_SHOT_DIR")))
            return null;
        var dir = ScreenshotArtifacts.ResolvePrMediaDirectory("die-process-badge");
        Directory.CreateDirectory(dir);
        return dir;
    }
}

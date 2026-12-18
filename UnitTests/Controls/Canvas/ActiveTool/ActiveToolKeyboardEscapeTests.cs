using Avalonia;
using Avalonia.Input;
using CAP.Avalonia.Controls.Handlers;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Panels;
using CAP_Core.Components.Core;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.Controls.Canvas.ActiveTool;

/// <summary>Escape through the canvas keyboard handler: group edit order and status text (#1868).</summary>
[Collection("LocalizationSingleton")]
public class ActiveToolKeyboardEscapeTests
{
    private const string ConnectPrompt = "Connect mode: Move near a pin to start connection";

    [Fact]
    public void GroupEditWithProbe_FirstEscapeSelects_SecondLeavesGroupEdit()
    {
        var main = MainViewModelTestHelper.CreateMainViewModel();
        var group = new ComponentGroup { Identifier = "Group" };
        group.ChildComponents.Add(new ComponentGroup { Identifier = "Child" });
        main.Canvas.AddComponent(group);
        main.Canvas.EnterGroupEditMode(group);
        main.CanvasInteraction.SetProbeModeCommand.Execute(null);
        var handler = HandlerFor(main);

        handler.OnKeyDown(Escape());
        main.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Select, "the first Escape leaves the tool");
        main.Canvas.IsInGroupEditMode.ShouldBeTrue("…but stays inside the group");

        handler.OnKeyDown(Escape());
        main.Canvas.IsInGroupEditMode.ShouldBeFalse("in Select the next Escape leaves group edit");
    }

    [Fact]
    public void EscapeDroppingAPendingFirstPin_RestoresTheConnectPrompt()
    {
        var main = MainViewModelTestHelper.CreateMainViewModel();
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        main.Canvas.AddComponent(component, "Template");
        main.CanvasInteraction.SetConnectModeCommand.Execute(null);
        main.CanvasInteraction.PinClicked(component.PhysicalPins[0]);
        main.StatusText.ShouldStartWith("Connection started", Case.Insensitive, "sanity: the first pin is pending");

        HandlerFor(main).OnKeyDown(Escape());

        main.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Connect);
        main.StatusText.ShouldBe(ConnectPrompt, "no stale 'connection started' message after Escape");
    }

    private static KeyboardHandler HandlerFor(MainViewModel main) =>
        new(() => main.Canvas, () => main, () => new Rect(0, 0, 800, 600));

    private static KeyEventArgs Escape() => new() { Key = Key.Escape };
}

using Avalonia;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Controls.Canvas.ActiveTool;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Panels;
using Shouldly;
using Xunit;

namespace UnitTests.Controls.Canvas.ActiveTool;

/// <summary>Escape order and the drag-fallback rules of the canvas tools (#1868).</summary>
[Collection("LocalizationSingleton")]
public class ActiveToolEscapeAndFallbackTests
{
    [Theory]
    [InlineData(InteractionMode.Probe)]
    [InlineData(InteractionMode.Delete)]
    [InlineData(InteractionMode.Cut)]
    [InlineData(InteractionMode.PickAnalysisOutput)]
    [InlineData(InteractionMode.Connect)]
    public void Escape_FromAnyTool_ReturnsToSelect(InteractionMode tool)
    {
        var interaction = new CanvasInteractionViewModel(new DesignCanvasViewModel(), new CommandManager());
        interaction.CurrentMode = tool;

        interaction.EscapeToSelect().ShouldBeTrue();

        interaction.CurrentMode.ShouldBe(InteractionMode.Select);
    }

    [Fact]
    public void Escape_InSelect_IsLeftToTheCaller()
    {
        var interaction = new CanvasInteractionViewModel(new DesignCanvasViewModel(), new CommandManager());

        interaction.EscapeToSelect().ShouldBeFalse("in Select the key may still leave group edit mode");
    }

    [Fact]
    public void Escape_WithPendingConnection_DropsItFirst_ThenLeavesTheTool()
    {
        var canvas = new DesignCanvasViewModel();
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        canvas.AddComponent(component, "Template");
        var interaction = new CanvasInteractionViewModel(canvas, new CommandManager());
        interaction.SetConnectModeCommand.Execute(null);
        interaction.PinClicked(component.PhysicalPins[0]);

        interaction.EscapeToSelect().ShouldBeTrue();
        interaction.CurrentMode.ShouldBe(InteractionMode.Connect, "the first Escape only drops the pending first pin");

        interaction.PinClicked(component.PhysicalPins[1]);
        canvas.Connections.ShouldBeEmpty("the dropped first pin must not complete a connection");

        interaction.EscapeToSelect().ShouldBeTrue();
        interaction.EscapeToSelect().ShouldBeTrue();
        interaction.CurrentMode.ShouldBe(InteractionMode.Select);
    }

    [Fact]
    public void ActiveToolText_FollowsTheTool()
    {
        var interaction = new CanvasInteractionViewModel(new DesignCanvasViewModel(), new CommandManager());
        interaction.ActiveToolText.ShouldBeEmpty();

        interaction.SetProbeModeCommand.Execute(null);
        interaction.ActiveToolText.ShouldContain("Esc");

        interaction.SetSelectModeCommand.Execute(null);
        interaction.ActiveToolText.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(InteractionMode.Delete, true)]
    [InlineData(InteractionMode.Probe, true)]
    [InlineData(InteractionMode.PickAnalysisOutput, true)]
    [InlineData(InteractionMode.Cut, true)]
    [InlineData(InteractionMode.Select, false)]
    [InlineData(InteractionMode.Connect, false)]
    [InlineData(InteractionMode.PlaceComponent, false)]
    [InlineData(InteractionMode.PlaceGroupTemplate, false)]
    public void DragFallback_AppliesOnlyToClickOnlyTools(InteractionMode mode, bool expected) =>
        ToolDragFallbackGestureRecognizer.IsClickOnlyTool(mode).ShouldBe(expected);

    [Fact]
    public void DragFallback_TreatsOnlyBareCanvasAsEmpty()
    {
        var canvas = new DesignCanvasViewModel();
        var component = TestComponentFactory.CreateStraightWaveGuide();
        component.PhysicalX = 100;
        component.PhysicalY = 100;
        canvas.AddComponent(component, "Template");
        var centre = new Point(100 + component.WidthMicrometers / 2, 100 + component.HeightMicrometers / 2);

        ToolDragFallbackGestureRecognizer.IsEmptyCanvasAt(centre, canvas).ShouldBeFalse("a press on a part belongs to the tool");
        ToolDragFallbackGestureRecognizer.IsEmptyCanvasAt(new Point(2000, 2000), canvas).ShouldBeTrue();
    }
}

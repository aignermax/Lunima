using Avalonia.Input;
using CAP.Avalonia.Controls.Canvas.ActiveTool;
using CAP.Avalonia.ViewModels.Panels;
using Shouldly;
using Xunit;

namespace UnitTests.Controls.Canvas.ActiveTool;

/// <summary>Per-tool cursor mapping of the canvas (#1868).</summary>
public class CanvasToolCursorsTests
{
    [Theory]
    [InlineData(InteractionMode.Select, StandardCursorType.Arrow)]
    [InlineData(InteractionMode.PlaceComponent, StandardCursorType.Cross)]
    [InlineData(InteractionMode.PlaceGroupTemplate, StandardCursorType.Cross)]
    [InlineData(InteractionMode.Connect, StandardCursorType.Cross)]
    [InlineData(InteractionMode.Probe, StandardCursorType.Cross)]
    [InlineData(InteractionMode.Cut, StandardCursorType.Cross)]
    [InlineData(InteractionMode.Delete, StandardCursorType.Hand)]
    [InlineData(InteractionMode.PickAnalysisOutput, StandardCursorType.Hand)]
    public void TypeFor_MapsEachToolToItsCursor(InteractionMode mode, StandardCursorType expected) =>
        CanvasToolCursors.TypeFor(mode).ShouldBe(expected);

    [Fact]
    public void EveryToolButSelect_LooksDifferentFromTheSelectArrow()
    {
        foreach (var mode in Enum.GetValues<InteractionMode>().Where(m => m != InteractionMode.Select))
            CanvasToolCursors.TypeFor(mode).ShouldNotBe(StandardCursorType.Arrow,
                $"{mode} must not be mistaken for Select");
    }

    [Fact]
    public void PanCursor_IsTheMoveCursor_AndDiffersFromEveryTool()
    {
        CanvasToolCursors.PanCursorType.ShouldBe(StandardCursorType.SizeAll);
        foreach (var mode in Enum.GetValues<InteractionMode>())
            CanvasToolCursors.TypeFor(mode).ShouldNotBe(CanvasToolCursors.PanCursorType);
    }

    /// <summary>
    /// Only cursor types with a native cursor on Windows, macOS and X11 are allowed: the drag
    /// and resize-edge types fall back to an arrow on some platforms and would hide the tool.
    /// </summary>
    [Fact]
    public void AllCursors_AreCrossPlatformStandardTypes()
    {
        var portable = new[] { StandardCursorType.Arrow, StandardCursorType.Cross, StandardCursorType.Hand, StandardCursorType.SizeAll };
        foreach (var mode in Enum.GetValues<InteractionMode>())
            portable.ShouldContain(CanvasToolCursors.TypeFor(mode));
        portable.ShouldContain(CanvasToolCursors.PanCursorType);
    }
}

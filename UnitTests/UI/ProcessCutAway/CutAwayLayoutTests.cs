using Avalonia;
using CAP.Avalonia.Controls.ProcessCutAway;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using Shouldly;
using Xunit;

namespace UnitTests.UI.ProcessCutAway;

/// <summary>The cut-away's compressed scale and layout: monotonic, invertible, hit-testable and fitting its box.</summary>
public class CutAwayLayoutTests
{
    private static readonly Size Box = new(760, 340);

    private static ProcessStackScene Scene(string file, string? xsection = null) =>
        ProcessStackSceneBuilder.Build(ProcessWindowHarness.LoadBundled(file).Process!, xsection);

    [Theory]
    [InlineData(50)]
    [InlineData(220)]
    [InlineData(300)]
    [InlineData(5000)]
    public void ThicknessScale_RoundTrips(double nm) =>
        SchematicScale.ThicknessNm(SchematicScale.ThicknessPx(nm)).ShouldBe(nm, 1e-9);

    [Theory]
    [InlineData(0.25)]
    [InlineData(0.5)]
    [InlineData(1.2)]
    [InlineData(10)]
    public void WidthScale_RoundTrips(double um) =>
        SchematicScale.WidthUm(SchematicScale.WidthPx(um)).ShouldBe(um, 1e-9);

    [Fact]
    public void Scales_GrowWithTheValue_SoAThickerCoreIsDrawnTaller()
    {
        SchematicScale.ThicknessPx(220).ShouldBeLessThan(SchematicScale.ThicknessPx(300));
        SchematicScale.WidthPx(0.5).ShouldBeLessThan(SchematicScale.WidthPx(1.2));

        var thin = CutAwayLayout.Compute(Scene(ProcessWindowHarness.SiepicFile), Box, 1);
        var thick = CutAwayLayout.Compute(Scene(ProcessWindowHarness.CornerstoneFile), Box, 1, thin.Scale);
        thick.CoreFront.Height.ShouldBeGreaterThan(thin.CoreFront.Height);
        thick.CoreFront.Width.ShouldBeGreaterThan(thin.CoreFront.Width);
    }

    [Fact]
    public void Cornerstone_HasThicknessAndWidthHandles_OnTheCore()
    {
        var geometry = CutAwayLayout.Compute(Scene(ProcessWindowHarness.CornerstoneFile), Box, 1);

        geometry.Handles.Select(h => h.Field).ShouldBe(new[] { ProcessValueField.CoreThicknessNm, ProcessValueField.WidthUm });
        geometry.HitTest(geometry.CoreFront.Center).ShouldBe(StackPartIds.Waveguide);
        geometry.HandleAt(geometry.Handles[0].Center + new Point(3, 3), CutAwayPainter.HandleHitRadius)!.Field
            .ShouldBe(ProcessValueField.CoreThicknessNm);
        geometry.MinWidthGhost.ShouldNotBeNull("CornerStone declares a 0.25 µm fab minimum");
    }

    [Fact]
    public void EveryFaceAndLabel_StaysInsideTheBox()
    {
        foreach (var file in new[] { ProcessWindowHarness.CornerstoneFile, ProcessWindowHarness.SiepicFile, ProcessWindowHarness.DemoFile })
        {
            var geometry = CutAwayLayout.Compute(Scene(file), Box, 1);
            var bounds = new Rect(Box).Inflate(1);
            geometry.Faces.SelectMany(f => f.Points).ShouldAllBe(p => bounds.Contains(p), file);
            geometry.Labels.ShouldAllBe(l => bounds.Contains(l.Anchor), file);
        }
    }

    [Fact]
    public void Demo_WithoutOpticalCrossSection_HasNoWidthHandle()
    {
        var geometry = CutAwayLayout.Compute(Scene(ProcessWindowHarness.DemoFile), Box, 1);

        geometry.Handles.Select(h => h.Field).ShouldBe(new[] { ProcessValueField.CoreThicknessNm });
        geometry.Faces.ShouldContain(f => f.PartId == StackPartIds.Band("SHALLOW_TRENCH"));
    }

    [Fact]
    public void FrozenScale_IsKept_SoAHandleDoesNotJumpWhileDragging()
    {
        var scene = Scene(ProcessWindowHarness.CornerstoneFile);
        var fitted = CutAwayLayout.Compute(scene, Box, 1);

        CutAwayLayout.Compute(scene, Box, 1, fitted.Scale * 0.8).Scale.ShouldBe(fitted.Scale * 0.8);
    }

    [Fact]
    public void BuildProgress_RevealsFromTheWaferUp()
    {
        var early = CutAwayLayout.Compute(Scene(ProcessWindowHarness.CornerstoneFile), Box, 0.15);

        early.Faces.Where(f => f.PartId == StackPartIds.Substrate).ShouldAllBe(f => f.Reveal > 0);
        early.Faces.Where(f => f.PartId.StartsWith("metal:")).ShouldAllBe(f => f.Reveal == 0);
        early.HitTest(early.CoreFront.Center).ShouldNotBe(StackPartIds.Waveguide);
    }
}

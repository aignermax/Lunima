using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Controls.ProcessCutAway;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using Shouldly;
using Xunit;

namespace UnitTests.UI.ProcessCutAway;

/// <summary>
/// The process window as a user meets it: the cut-away of a bundled PDK, hover and selection,
/// a drag in the drawing and in the bend top view, German, a metal stack, a PDK without an
/// optical cross-section and the minimum window size. Every shot is checked for clipped text;
/// PNGs go to <c>UI_SHOT_DIR/issue-1786</c> when that variable is set.
/// </summary>
[Trait("Category", "UiScreenshots")]
public class ProcessCutAwayScreenshotTests
{
    private const string Folder = "issue-1786";
    private readonly List<object> _shots = new();

    [AvaloniaFact]
    public void CornerstoneJourney_English()
    {
        using var h = ProcessWindowHarness.Open(ProcessWindowHarness.CornerstoneFile);
        Shot(h, "01-overview", "CornerStone SiN opened: the wafer cut open, the waveguide core selected in the inspector.");

        h.MoveTo(h.Canvas, h.PointOn(StackPartIds.UpperCladding));
        h.Vm.CutAway.HoveredPartId.ShouldBe(StackPartIds.UpperCladding);
        Shot(h, "02-hover-cladding", "Hovering the top cladding: plain-language card, same part lit in the list.");

        h.Click(h.Canvas, h.PointOn(StackPartIds.Substrate));
        h.Vm.CutAway.SelectedPartId.ShouldBe(StackPartIds.Substrate);
        Shot(h, "03-click-wafer", "Clicking the wafer selects it: the PDK does not describe it, so it is hatched.");

        h.Vm.CutAway.SelectedPartId = StackPartIds.Waveguide;
        h.MoveTo(h.Canvas, new Point(4, 4));
        DragThickness(h, -10);
        Shot(h, "04-drag-thickness", "Dragging the thickness handle: the value follows live, one 10 nm step per pixel (Shift: 1 nm).");
        h.Canvas.FinishDrag(cancel: false);

        DragRecommendedRadius(h, 2);
        h.Bend.FinishDrag(cancel: false);
        Shot(h, "05-bend-drag", "After release: the warning that 400 nm is another process; bend top view with the recommended radius dragged to 60 µm.");

        h.Vm.CutAway.SelectedPartId = StackPartIds.Rules;
        Shot(h, "06-rules-gap", "Design rules selected: minimum gap, width and thickness variation.");

        h.Find<Expander>("TablesExpander").IsExpanded = true;
        h.Find<Expander>("GdsExpander").IsExpanded = true;
        ProcessWindowHarness.Pump();
        h.Find<ScrollViewer>("DesignScroller").Offset = new Vector(0, 560);
        Shot(h, "07-tables-and-gds", "All values as tables and the GDS mapping, folded away by default.");
        WriteManifest("en");
    }

    [AvaloniaFact]
    public void CornerstoneJourney_German()
    {
        using var h = ProcessWindowHarness.Open(ProcessWindowHarness.CornerstoneFile, language: "de");
        h.Vm.CutAway.SelectedPartId = StackPartIds.Waveguide;
        h.MoveTo(h.Canvas, h.PointOn(StackPartIds.LowerCladding));
        Shot(h, "08-de-select-and-hover", "German: core selected, hovering the bottom cladding.");
        WriteManifest("de");
    }

    [AvaloniaFact]
    public void SiepicMetalStack_And_DemoWithoutOpticalXsection()
    {
        using (var h = ProcessWindowHarness.Open(ProcessWindowHarness.SiepicFile))
        {
            var heater = h.Vm.CutAway.Parts.First(p => p.Part.Kind == StackPartKind.Metal);
            h.Vm.CutAway.SelectedPartId = heater.Id;
            Shot(h, "09-siepic-heater", "SiEPIC EBeam: heater selected; metals drawn above the cladding.");
        }
        using (var h = ProcessWindowHarness.Open(ProcessWindowHarness.DemoFile))
        {
            h.Vm.CutAway.HasOpticalXsections.ShouldBeFalse();
            h.Vm.CutAway.SelectedPartId = StackPartIds.Waveguide;
            Shot(h, "10-demo-no-optical", "Demo PDK: no optical cross-section, so the core is hatched as schematic.");
        }
        WriteManifest("other-pdks");
    }

    [AvaloniaFact]
    public void MinimumWindowSize_NothingClipped()
    {
        using var h = ProcessWindowHarness.Open(ProcessWindowHarness.CornerstoneFile, 900, 600, "de");
        h.Vm.CutAway.SelectedPartId = StackPartIds.Waveguide;
        Shot(h, "11-de-minimum-size", "Minimum size 900×600 in German: nothing cut off.");
        WriteManifest("min");
    }

    private static void DragThickness(ProcessWindowHarness h, double dy)
    {
        var geometry = h.Canvas.Geometry!;
        var handle = geometry.Handles.Single(x => x.Field == ProcessValueField.CoreThicknessNm);
        h.Canvas.StartDrag(handle, handle.Center, geometry.Scale).ShouldBeTrue();
        h.Canvas.Drag(h.Canvas.ActiveDrag!, handle.Center + new Point(0, dy), fine: false);
        ProcessWindowHarness.Pump();
    }

    private static void DragRecommendedRadius(ProcessWindowHarness h, double factor)
    {
        ProcessWindowHarness.Pump();
        var recommended = h.Bend.Handles.Single(x => x.Field == ProcessValueField.RecommendedRadiusUm);
        h.Bend.StartDrag(recommended).ShouldBeTrue();
        h.Bend.DragTo(h.Bend.Center + (recommended.Center - h.Bend.Center) * factor, fine: false);
        ProcessWindowHarness.Pump();
    }

    private void Shot(ProcessWindowHarness h, string name, string caption)
    {
        ProcessWindowHarness.Pump();
        UnitTests.UI.FdtdWindowShotFixtures.AssertNothingClipped(h.Window);
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root))
            return;
        var directory = Path.Combine(root, Folder);
        Directory.CreateDirectory(directory);
        using var bitmap = h.Window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        var file = name + ".png";
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, file)).Length.ShouldBeGreaterThan(0);
        _shots.Add(new { file, caption });
    }

    private void WriteManifest(string suffix)
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root) || _shots.Count == 0)
            return;
        File.WriteAllText(Path.Combine(root, Folder, $"manifest-{suffix}.json"),
            JsonSerializer.Serialize(_shots, new JsonSerializerOptions { WriteIndented = true }));
    }
}

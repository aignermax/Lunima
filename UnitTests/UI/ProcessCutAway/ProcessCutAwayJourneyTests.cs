using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Process.CutAway;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using CAP_Core.Components.Process;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Components.ComponentDraftMapper;
using Shouldly;
using Xunit;

namespace UnitTests.UI.ProcessCutAway;

/// <summary>
/// The whole interaction on the real window with pointer and keyboard input: select in the
/// drawing and the list, drag the thickness and a bend radius, type a width, undo and redo, save
/// the bundled CornerStone PDK as a custom copy, load that copy again and find the exact values.
/// </summary>
public class ProcessCutAwayJourneyTests : IDisposable
{
    private const int DragMoves = 30;
    private const double FrameBudgetMs = 100;
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "process-cutaway-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); }
        catch (IOException) { }
    }

    [AvaloniaFact]
    public async Task EditBundledCornerstone_SaveAsCopy_ReloadHasExactValues()
    {
        var bundledPath = ProcessWindowHarness.BundledPath(ProcessWindowHarness.CornerstoneFile);
        var bundledBytes = await File.ReadAllBytesAsync(bundledPath);
        var store = new UserPdkStore(Path.Combine(_tempDir, "user-pdks"), new PdkJsonSaver(), new PdkLoader());
        using var h = ProcessWindowHarness.Open(ProcessWindowHarness.CornerstoneFile, store: store);
        h.Vm.PdkFilePathResolver = _ => bundledPath;
        BundledPdkForkSavedEventArgs? fork = null;
        h.Vm.BundledPdkForkSaved += (_, args) => fork = args;

        h.Click(h.Canvas, h.PointOn(StackPartIds.UpperCladding));
        h.Vm.CutAway.SelectedPartId.ShouldBe(StackPartIds.UpperCladding);
        h.Find<ListBox>("PartsList").SelectedItem.ShouldBe(h.Vm.CutAway.SelectedPart);

        h.Find<ListBox>("PartsList").SelectedItem = h.Vm.CutAway.Parts.Single(p => p.Id == StackPartIds.Waveguide);
        h.Vm.CutAway.Inspector.Title.ShouldBe("Waveguide core");

        DragCanvasHandle(h, ProcessValueField.CoreThicknessNm, new Vector(0, -5));
        h.Vm.CoreThicknessNm.ShouldBe(350);

        TypeIntoField(h, ProcessValueField.WidthUm, "1,4");
        h.Vm.XsectionRows.Single(r => r.Name == "xs_nc").WidthUm.ShouldBe(1.4);

        var radiusBeforeDrag = h.Vm.XsectionRows.Single(r => r.Name == "xs_nc").RecommendedRadiusUm;
        DragBendHandle(h, ProcessValueField.RecommendedRadiusUm, 1.5);
        var draggedRadius = h.Vm.XsectionRows.Single(r => r.Name == "xs_nc").RecommendedRadiusUm;
        draggedRadius.ShouldBeGreaterThan(radiusBeforeDrag);

        Press(h, Key.Z, RawInputModifiers.Control);
        h.Vm.XsectionRows.Single(r => r.Name == "xs_nc").RecommendedRadiusUm.ShouldBe(radiusBeforeDrag);
        Press(h, Key.Y, RawInputModifiers.Control);
        h.Vm.XsectionRows.Single(r => r.Name == "xs_nc").RecommendedRadiusUm.ShouldBe(draggedRadius);
        h.Vm.CutAway.IdentityWarning.ShouldNotBeNull("300 → 350 nm is another process");

        await h.Vm.SaveProcessCommand.ExecuteAsync(null);

        fork.ShouldNotBeNull();
        (await File.ReadAllBytesAsync(bundledPath)).ShouldBe(bundledBytes, "the bundled PDK file is never written");
        var reloaded = new PdkLoader().LoadFromFile(fork!.ForkPath);
        var process = reloaded.Process!;
        process.CoreThicknessNm.ShouldBe(350);
        process.MinWaveguideSpacingUm.ShouldBe(0.25);
        process.Xsections.Single(x => x.Name == "xs_nc").WidthUm.ShouldBe(1.4);
        process.Xsections.Single(x => x.Name == "xs_nc").RecommendedRadiusUm.ShouldBe(draggedRadius);
        process.Xsections.Single(x => x.Name == "xs_no").WidthUm.ShouldBe(0.95);
        process.Layers.Count.ShouldBe(h.Draft.Process!.Layers.Count);
        ProcessCompatibility.AreCompatible(ProcessFingerprintFactory.From(h.Draft), ProcessFingerprintFactory.From(reloaded))
            .ShouldBeFalse("a 350 nm core no longer matches components made for the 300 nm process");
    }

    [AvaloniaFact]
    public void Escape_CancelsADragInProgress()
    {
        using var h = ProcessWindowHarness.Open(ProcessWindowHarness.CornerstoneFile);
        var handle = h.Canvas.Geometry!.Handles.Single(x => x.Field == ProcessValueField.CoreThicknessNm);
        var start = h.Canvas.TranslatePoint(handle.Center, h.Window)!.Value;

        h.Window.MouseMove(start);
        h.Window.MouseDown(start, MouseButton.Left, RawInputModifiers.LeftMouseButton);
        h.Window.MouseMove(start + new Vector(0, -8), RawInputModifiers.LeftMouseButton);
        ProcessWindowHarness.Pump();
        h.Vm.CoreThicknessNm.ShouldBe(380);
        Press(h, Key.Escape, RawInputModifiers.LeftMouseButton);
        h.Window.MouseUp(start + new Vector(0, -8), MouseButton.Left);
        ProcessWindowHarness.Pump();

        h.Vm.CoreThicknessNm.ShouldBe(300);
        h.Vm.CutAway.UndoCommand.CanExecute(null).ShouldBeFalse();
    }

    [AvaloniaFact]
    public void DraggingTheThickness_StaysWithinTheFrameBudget()
    {
        using var h = ProcessWindowHarness.Open(ProcessWindowHarness.CornerstoneFile);
        var handle = h.Canvas.Geometry!.Handles.Single(x => x.Field == ProcessValueField.CoreThicknessNm);
        var start = h.Canvas.TranslatePoint(handle.Center, h.Window)!.Value;
        h.Window.MouseMove(start);
        h.Window.MouseDown(start, MouseButton.Left, RawInputModifiers.LeftMouseButton);

        var watch = Stopwatch.StartNew();
        for (var i = 1; i <= DragMoves; i++)
        {
            h.Window.MouseMove(start + new Vector(0, -i), RawInputModifiers.LeftMouseButton);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        watch.Stop();
        h.Window.MouseUp(start + new Vector(0, -DragMoves), MouseButton.Left);

        (watch.Elapsed.TotalMilliseconds / DragMoves).ShouldBeLessThan(FrameBudgetMs);
        h.Vm.CoreThicknessNm.ShouldBe(300 + DragMoves * ProcessValueSpecs.Of(ProcessValueField.CoreThicknessNm).Step);
    }

    private static void DragCanvasHandle(ProcessWindowHarness h, ProcessValueField field, Vector by)
    {
        ProcessWindowHarness.Pump();
        var handle = h.Canvas.Geometry!.Handles.Single(x => x.Field == field);
        var start = h.Canvas.TranslatePoint(handle.Center, h.Window)!.Value;
        h.Window.MouseMove(start);
        h.Window.MouseDown(start, MouseButton.Left, RawInputModifiers.LeftMouseButton);
        h.Window.MouseMove(start + by, RawInputModifiers.LeftMouseButton);
        h.Window.MouseUp(start + by, MouseButton.Left);
        ProcessWindowHarness.Pump();
    }

    private static void DragBendHandle(ProcessWindowHarness h, ProcessValueField field, double factor)
    {
        ProcessWindowHarness.Pump();
        var handle = h.Bend.Handles.Single(x => x.Field == field);
        var from = handle.Center;
        var to = h.Bend.Center + (from - h.Bend.Center) * factor;
        var start = h.Bend.TranslatePoint(from, h.Window)!.Value;
        var end = h.Bend.TranslatePoint(to, h.Window)!.Value;
        h.Window.MouseMove(start);
        h.Window.MouseDown(start, MouseButton.Left, RawInputModifiers.LeftMouseButton);
        h.Window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        h.Window.MouseUp(end, MouseButton.Left);
        ProcessWindowHarness.Pump();
    }

    private static void TypeIntoField(ProcessWindowHarness h, ProcessValueField field, string text)
    {
        var index = h.Vm.CutAway.Inspector.Fields.ToList().FindIndex(f => f.Ref.Field == field);
        var box = h.Find<ItemsControl>("Fields").GetRealizedContainers()
            .Select(c => c.GetVisualDescendants().OfType<TextBox>().Single()).ElementAt(index);
        box.Focus();
        box.SelectAll();
        h.Window.KeyTextInput(text);
        Press(h, Key.Enter, RawInputModifiers.None);
    }

    private static void Press(ProcessWindowHarness h, Key key, RawInputModifiers modifiers)
    {
        h.Window.KeyPress(key, modifiers);
        h.Window.KeyRelease(key, modifiers);
        ProcessWindowHarness.Pump();
    }
}

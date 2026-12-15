using Avalonia;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Controls;
using CAP.Avalonia.Controls.Rendering;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using Shouldly;
using UnitTests.Integration;
using Xunit;

namespace UnitTests.UI.Flows;

[Trait("Category", "UiFlows")]
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class SelectedPositionReadoutTests
{
    [AvaloniaFact]
    public async Task ReadOnlyPositionLabels_DoNotRoundSelectedCoordinates()
    {
        using var host = new UiFlowTestHost();
        var part = await SelectPart(host);
        part.X = 400.123456789;
        part.Y = 100.987654321;
        UiInput.RunJobs();
        part.X.ShouldBe(400.123456789);
        part.Y.ShouldBe(100.987654321);
    }

    [AvaloniaFact]
    public async Task SelectedPartDrag_UndoRestoresExactModelAndViewModelCoordinates()
    {
        using var host = new UiFlowTestHost();
        var part = await SelectPart(host);
        var before = (part.Component.PhysicalX, part.Component.PhysicalY);
        var world = new Point(part.X + part.Width / 2, part.Y + part.Height / 2);
        var canvas = UiInput.Descendants<DesignCanvas>(host.Window).First();
        var point = canvas.TranslatePoint(new Point(world.X * canvas.Zoom + host.Vm.Canvas.PanX,
            world.Y * canvas.Zoom + host.Vm.Canvas.PanY), host.Window)!.Value;
        UiInput.DragMouse(host.Window, point, point + new Vector(30, 0));
        part.Component.PhysicalX.ShouldNotBe(before.PhysicalX);
        host.Vm.CommandManager.Undo();
        (part.Component.PhysicalX, part.Component.PhysicalY).ShouldBe(before);
        (part.X, part.Y).ShouldBe(before);
    }

    private static async Task<ComponentViewModel> SelectPart(UiFlowTestHost host)
    {
        (await host.Vm.FileOperations.OpenDesignAsCopyAsync(Path.Combine(
            ExampleDesignFilesTests.ExamplesDirectory(), "Mach-Zehnder Interferometer.lun"))).ShouldBeTrue();
        await host.Vm.FileOperations.PostLoadRouting;
        UiInput.PressKey(host.Window, Avalonia.Input.Key.F);
        var part = host.Vm.Canvas.Components.Where(c => !c.Component.IsLocked)
            .OrderByDescending(c => c.Width * c.Height).First();
        host.Vm.Canvas.Selection.SelectSingle(part);
        UiInput.RunJobs();
        return part;
    }
}

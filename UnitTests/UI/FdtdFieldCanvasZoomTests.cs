using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.FieldView;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using Shouldly;
using UnitTests.Solvers.Fdtd.FieldView;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// The light-field canvas zooms through its mapping: the mouse wheel zooms at the cursor, a drag
/// pans, the toolbar commands zoom around the centre and fit, and the image is not re-uploaded.
/// </summary>
[Collection("LocalizationSingleton")]
public class FdtdFieldCanvasZoomTests
{
    private const double Tolerance = 1e-6;

    [AvaloniaFact]
    public async Task WheelDragAndCommands_ChangeTheCanvasTransform()
    {
        var vm = new FdtdFieldViewModel();
        var field = SyntheticFieldFactory.Bend();
        await vm.ShowAsync(field, check: null);
        var window = new Window { Width = 600, Height = 400, Content = new FdtdFieldPanel { DataContext = vm } };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var canvas = window.GetVisualDescendants().OfType<FdtdFieldCanvas>().Single();
            canvas.Viewport.ShouldBeSameAs(vm.Viewport);
            var fitted = canvas.ViewTransform()!;
            var cursor = new Point(200, 150);
            var umX = field.MinX + (cursor.X - fitted.OffsetX) / fitted.Scale;
            var umY = field.MaxY - (cursor.Y - fitted.OffsetY) / fitted.Scale;

            window.MouseWheel(canvas.TranslatePoint(cursor, window)!.Value, new Vector(0, 1));
            Dispatcher.UIThread.RunJobs();

            var zoomed = canvas.ViewTransform()!;
            zoomed.Scale.ShouldBe(fitted.Scale * FdtdFieldCanvas.WheelZoomFactor, Tolerance);
            var (x, y) = zoomed.ToView(umX, umY);
            x.ShouldBe(cursor.X, Tolerance, "the point under the cursor stays under the cursor");
            y.ShouldBe(cursor.Y, Tolerance);

            var start = canvas.TranslatePoint(cursor, window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Point(-30, -20));
            window.MouseUp(start + new Point(-30, -20), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            var panned = canvas.ViewTransform()!;
            panned.OffsetX.ShouldBe(zoomed.OffsetX - 30, Tolerance);
            panned.OffsetY.ShouldBe(zoomed.OffsetY - 20, Tolerance);
            panned.Scale.ShouldBe(zoomed.Scale, Tolerance);

            vm.Viewport.FitCommand.Execute(null);
            canvas.ViewTransform()!.Scale.ShouldBe(fitted.Scale, Tolerance);
            canvas.ViewTransform()!.OffsetX.ShouldBe(fitted.OffsetX, Tolerance);

            vm.Viewport.ZoomInCommand.Execute(null);
            canvas.ViewTransform()!.Scale.ShouldBe(fitted.Scale * FieldViewportViewModel.StepFactor, Tolerance);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public async Task NewField_ReturnsTheCanvasToTheFittedView()
    {
        var vm = new FdtdFieldViewModel();
        await vm.ShowAsync(SyntheticFieldFactory.Bend(), check: null);
        var window = new Window { Width = 600, Height = 400, Content = new FdtdFieldPanel { DataContext = vm } };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var canvas = window.GetVisualDescendants().OfType<FdtdFieldCanvas>().Single();
            var fitted = canvas.ViewTransform()!.Scale;
            vm.Viewport.ZoomInCommand.Execute(null);
            canvas.ViewTransform()!.Scale.ShouldBeGreaterThan(fitted);

            await vm.ShowAsync(SyntheticFieldFactory.Bend(wavelengths: 1), check: null);

            canvas.ViewTransform()!.Scale.ShouldBe(fitted, Tolerance);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}

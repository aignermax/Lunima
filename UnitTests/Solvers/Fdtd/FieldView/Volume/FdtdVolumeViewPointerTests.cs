using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using CAP.Avalonia.Controls.FieldView;
using Shouldly;

namespace UnitTests.Solvers.Fdtd.FieldView.Volume;

/// <summary>The rotatable 3D view stops dragging when it loses the pointer without a release.</summary>
public class FdtdVolumeViewPointerTests
{
    [AvaloniaFact]
    public void LostCapture_EndsTheDrag()
    {
        var view = new FdtdVolumeView { Width = 200, Height = 200 };
        var window = new Window { Width = 200, Height = 200, Content = view };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            window.MouseMove(new Point(100, 100));
            window.MouseDown(new Point(100, 100), MouseButton.Left, RawInputModifiers.LeftMouseButton);
            view.IsDragging.ShouldBeTrue();

            var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
            view.RaiseEvent(new PointerCaptureLostEventArgs(view, pointer));

            view.IsDragging.ShouldBeFalse("a move after the lost capture must not keep rotating");
        }
        finally
        {
            window.Close();
        }
    }
}

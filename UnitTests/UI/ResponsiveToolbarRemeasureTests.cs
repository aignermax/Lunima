using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.ResponsiveToolbar;
using CAP.Avalonia.Views.Shell;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// The real toolbar must settle on one layout at every width: re-measuring it again (hover,
/// focus, tour polling) may not flip between the compressed and the full variant, which would
/// move a button between press and release and swallow the click.
/// </summary>
[Collection("LocalizationSingleton")]
public class ResponsiveToolbarRemeasureTests
{
    private const int NarrowestWidth = 900;
    private const int WidestWidth = 1500;
    private const int WidthStep = 8;
    private const int Remeasures = 3;

    /// <summary>Repeated measure passes keep the Run group's width at every window width.</summary>
    [AvaloniaFact]
    public void Remeasure_KeepsOneLayoutAtEveryWidth()
    {
        var toolbar = new MainToolbarView { DataContext = MainViewModelTestHelper.CreateMainViewModel() };
        var window = new Window { Width = NarrowestWidth, Height = 200, Content = toolbar };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var panel = toolbar.FindControl<PriorityToolbarPanel>("MainToolbar")!;
            var run = toolbar.FindControl<Button>("RunSimulationButton")!
                .GetVisualAncestors().OfType<ToolbarGroup>().First();
            var flips = new List<string>();
            for (var width = NarrowestWidth; width <= WidestWidth; width += WidthStep)
            {
                window.Width = width;
                Dispatcher.UIThread.RunJobs();
                var settled = run.Bounds.Width;
                for (var pass = 0; pass < Remeasures; pass++)
                {
                    panel.InvalidateMeasure();
                    Dispatcher.UIThread.RunJobs();
                    if (run.Bounds.Width != settled)
                        flips.Add($"{width}px pass {pass}: {settled} -> {run.Bounds.Width}");
                }
            }
            flips.ShouldBeEmpty();
        }
        finally { window.Close(); }
    }
}

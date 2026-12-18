using Avalonia.Headless.XUnit;
using CAP.Avalonia.ViewModels.DesignText;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using Xunit;
using Xunit.Abstractions;

namespace UnitTests.DesignText;

/// <summary>
/// The generated tabs export on the UI thread, so one export of a shipped example must fit the
/// UI budget. Measures every example (warm, best of a few runs) and reports the times.
/// </summary>
[Collection("LocalizationSingleton")]
public class DesignTextExportTimingTests(ITestOutputHelper output)
{
    /// <summary>The UI-thread budget of one interaction (a warm export takes well under 1 ms locally).</summary>
    private static readonly TimeSpan Ceiling = TimeSpan.FromMilliseconds(100);
    private const int Runs = 3;

    [AvaloniaFact]
    public async Task ExportOfEveryShippedExample_FitsTheUiBudget()
    {
        foreach (var path in Directory.GetFiles(ExampleDesignFilesTests.ExamplesDirectory(), "*.lun"))
        {
            var vm = MainViewModelTestHelper.CreateMainViewModel();
            (await vm.FileOperations.LoadDesignFromPathAsync(path)).ShouldBeTrue();
            var pane = vm.DesignText;
            pane.IsOpen = true;
            foreach (var tab in new[] { DesignTextPaneViewModel.GdsFactoryTab, DesignTextPaneViewModel.NazcaTab })
            {
                pane.SelectedTabIndex = tab;
                var times = new List<double>();
                for (var run = 0; run < Runs; run++)
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    await pane.RegenerateCodeNowAsync();
                    times.Add(clock.Elapsed.TotalMilliseconds);
                }
                var text = tab == DesignTextPaneViewModel.NazcaTab ? pane.NazcaText : pane.GdsFactoryText;
                text.ShouldStartWith("import", customMessage: "a real export, not an error comment");
                output.WriteLine($"{Path.GetFileName(path)} tab {tab}: best {times.Min():F1} ms, {text.Length} chars");
                var best = TimeSpan.FromMilliseconds(times.Min());
                best.ShouldBeLessThan(Ceiling, $"{Path.GetFileName(path)} tab {tab}");
            }
            pane.IsOpen = false;
            vm.Dispose();
        }
    }
}

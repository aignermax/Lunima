using System.Diagnostics;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.ViewModels.DesignText;
using Shouldly;
using UnitTests.Helpers;
using Xunit;
using Xunit.Abstractions;
using static UnitTests.DesignText.DesignTextTestDesigns;

namespace UnitTests.DesignText;

/// <summary>
/// The generated tabs export on the UI thread, so a large design or a slow exporter must not
/// block it on every edit: such a tab pauses and waits for Refresh.
/// </summary>
[Collection("LocalizationSingleton")]
public class DesignTextExportBudgetTests(ITestOutputHelper output)
{
    private const int LargeDesignParts = 2500;
    private const int PartsPerRow = 50;
    private const double PartPitch = 300;
    private static readonly TimeSpan SlowExport = TimeSpan.FromMilliseconds(150);

    [AvaloniaFact]
    public void LargeDesign_DoesNotExportAutomatically_AndRefreshStillExportsIt()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        for (var i = 0; i < LargeDesignParts; i++)
        {
            var part = TestComponentFactory.CreateBasicComponent();
            part.PhysicalX = i % PartsPerRow * PartPitch;
            part.PhysicalY = i / PartsPerRow * PartPitch;
            vm.Canvas.AddComponent(part);
        }
        var pane = vm.DesignText;
        pane.IsOpen = true;

        foreach (var tab in new[] { DesignTextPaneViewModel.GdsFactoryTab, DesignTextPaneViewModel.NazcaTab })
        {
            var clock = Stopwatch.StartNew();
            pane.SelectedTabIndex = tab;
            pane.NotifyDesignChanged();
            clock.Elapsed.ShouldBeLessThan(DesignTextPaneViewModel.ExportBudget,
                $"tab {tab}: the automatic path must not run the export of {LargeDesignParts} parts on the UI thread");
            pane.IsExportPaused.ShouldBeTrue($"tab {tab} offers Refresh instead");
            Text(pane, tab).ShouldBeEmpty("nothing was exported automatically");

            clock.Restart();
            pane.RefreshCodeCommand.Execute(null);
            output.WriteLine($"tab {tab}: manual export of {LargeDesignParts} parts took {clock.Elapsed.TotalMilliseconds:F0} ms");
            Text(pane, tab).ShouldStartWith("import", customMessage: "Refresh exports the large design");
            pane.IsExportPaused.ShouldBeTrue("a large design stays on Refresh");
        }
        pane.IsOpen = false;
        vm.Dispose();
    }

    [AvaloniaFact]
    public async Task ExporterThatKeepsOverrunningTheBudget_PausesItsTab_AndAFastRefreshResumesIt()
    {
        var vm = await LoadExampleAsync();
        var calls = 0;
        var delay = SlowExport;
        var pane = new DesignTextPaneViewModel(ApplierOf(vm), new DesignTextGenerators(
            GdsFactory: () =>
            {
                calls++;
                Thread.Sleep(delay);
                return "import gdsfactory as gf";
            },
            Nazca: () => "import nazca as nd"));
        pane.IsOpen = true;

        pane.SelectedTabIndex = DesignTextPaneViewModel.GdsFactoryTab;
        pane.IsExportPaused.ShouldBeFalse("one slow export can be the exporter's cold start");
        ReselectGdsFactory(pane);
        pane.IsExportPaused.ShouldBeTrue("a second overrun pauses the tab");
        calls.ShouldBe(2);

        ReselectGdsFactory(pane);
        calls.ShouldBe(2, "a paused tab is not exported automatically");
        pane.SelectedTabIndex = DesignTextPaneViewModel.NazcaTab;
        pane.IsExportPaused.ShouldBeFalse("the pause belongs to the slow tab only");
        pane.NazcaText.ShouldBe("import nazca as nd");

        pane.SelectedTabIndex = DesignTextPaneViewModel.GdsFactoryTab;
        delay = TimeSpan.Zero;
        pane.RefreshCodeCommand.Execute(null);
        pane.IsExportPaused.ShouldBeFalse("an export within budget resumes automatic updates");
        ReselectGdsFactory(pane);
        calls.ShouldBe(4);
    }

    private static void ReselectGdsFactory(DesignTextPaneViewModel pane)
    {
        pane.SelectedTabIndex = DesignTextPaneViewModel.YamlTab;
        pane.SelectedTabIndex = DesignTextPaneViewModel.GdsFactoryTab;
    }

    private static string Text(DesignTextPaneViewModel pane, int tab) =>
        tab == DesignTextPaneViewModel.NazcaTab ? pane.NazcaText : pane.GdsFactoryText;
}

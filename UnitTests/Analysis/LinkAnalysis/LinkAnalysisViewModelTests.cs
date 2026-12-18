using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Analysis.LinkAnalysis;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Analysis.LinkAnalysis;
using CAP_Core.Components.Core;
using Shouldly;
using UnitTests.Services.GdsImport;
using Xunit;

namespace UnitTests.Analysis.LinkAnalysis;

/// <summary>
/// The Link tab view model: the run leaves the UI thread free (the command is not complete when
/// it returns), publishes one row per receiver, stays cancellable and rejects invalid inputs
/// without running.
/// </summary>
public class LinkAnalysisViewModelTests
{
    [Fact]
    public async Task Run_CompletesAsynchronously_ThenPublishesTheReport()
    {
        var vm = new LinkAnalysisViewModel();
        vm.Configure(await MinimalLink());

        var run = vm.RunLinkAnalysisCommand.ExecuteAsync(null);

        run.IsCompleted.ShouldBeFalse("the simulation must run off the UI thread");
        vm.IsRunning.ShouldBeTrue();
        await run.WaitAsync(TimeSpan.FromSeconds(60));
        vm.IsRunning.ShouldBeFalse();
        vm.HasResult.ShouldBeTrue($"link run failed: {vm.StatusText}");
        vm.Rows.Count.ShouldBe(1, "the laser-off output coupler is the only receiver");
        vm.EnergyLines.Count.ShouldBeGreaterThan(0);
        vm.SummaryText.ShouldNotBeNullOrWhiteSpace();
        vm.LastReport!.Assumptions.BitRateHz.ShouldBe(25e9);
        vm.LastReport!.Assumptions.EnergySource.ShouldBe(LinkAssumptions.GenericSource);
    }

    [Fact]
    public async Task Cancel_WhileRunning_PublishesNoReport()
    {
        var vm = new LinkAnalysisViewModel();
        vm.Configure(await MinimalLink());

        var run = vm.RunLinkAnalysisCommand.ExecuteAsync(null);
        vm.CancelLinkAnalysisCommand.Execute(null);
        await run.WaitAsync(TimeSpan.FromSeconds(60));

        vm.IsRunning.ShouldBeFalse();
        vm.HasResult.ShouldBeFalse();
        vm.StatusText.ShouldBe(LocalizationService.Instance.Translate("LinkAnalysis.Cancelled"));
    }

    [Fact]
    public async Task Run_WithInvalidBitRate_ReportsAndDoesNotRun()
    {
        var vm = new LinkAnalysisViewModel { BitRateGbps = 0 };
        vm.Configure(await MinimalLink());

        await vm.RunLinkAnalysisCommand.ExecuteAsync(null);

        vm.HasResult.ShouldBeFalse();
        vm.StatusText.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Run_OnEmptyCanvas_ReportsNoCircuit()
    {
        var vm = new LinkAnalysisViewModel();
        vm.Configure(new DesignCanvasViewModel());

        await vm.RunLinkAnalysisCommand.ExecuteAsync(null);

        vm.HasResult.ShouldBeFalse();
        vm.StatusText.ShouldBe(LocalizationService.Instance.Translate("Analysis.Common.NoCircuit"));
    }

    [Fact]
    public void BuildAssumptions_LabelsEditedEnergyValuesCustom()
    {
        var vm = new LinkAnalysisViewModel();
        vm.BuildAssumptions().ShouldBe(new LinkAssumptions());

        vm.ReceiverPowerMw = 5;
        var edited = vm.BuildAssumptions();

        edited.EnergySource.ShouldBe("custom");
        edited.ExtinctionRatioSource.ShouldBe("generic");
        edited.ReceiverPowerWatts.ShouldBe(5e-3, 1e-15);

        vm.ExtinctionRatioDb = 9;
        var extinction = vm.BuildAssumptions();
        extinction.ExtinctionRatioDb.ShouldBe(9);
        extinction.ExtinctionRatioSource.ShouldBe("custom");
    }

    /// <summary>Grating coupler (laser on) → 100 µm waveguide → grating coupler (laser off).</summary>
    private static async Task<DesignCanvasViewModel> MinimalLink()
    {
        var templates = TestPdkLoader.LoadAllTemplates();
        var canvas = new DesignCanvasViewModel();
        Component Place(string name, double x)
        {
            var template = templates.First(t => t.Name == name && t.PdkSource == "Demo PDK");
            var component = ComponentTemplates.CreateFromTemplate(template, x, 0);
            canvas.AddComponent(component, name, template.PdkSource);
            return component;
        }

        var input = Place("Grating Coupler", 0);
        var waveguide = Place("Straight Waveguide 100µm", 300);
        var output = Place("Grating Coupler", 700);
        canvas.Components.First(c => c.Component == output).LaserConfig!.IsEnabled = false;
        canvas.ConnectPins(input.PhysicalPins.First(p => p.Name == "waveguide"), waveguide.PhysicalPins.First(p => p.Name == "a0"));
        canvas.ConnectPins(waveguide.PhysicalPins.First(p => p.Name == "b0"), output.PhysicalPins.First(p => p.Name == "waveguide"));
        await canvas.RecalculateRoutesAsync();
        return canvas;
    }
}

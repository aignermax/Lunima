using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using Shouldly;
using Xunit;

namespace UnitTests.ComponentSettings;

/// <summary>The run metrics of the simulation card: time, memory and resolution of the next run.</summary>
[Collection("LocalizationSingleton")]
public class FdtdRunMetricsTests
{
    private const long Terabyte = 1L << 40;

    public FdtdRunMetricsTests() => LocalizationService.Instance.SetLanguage(SupportedLanguage.English.Code);

    private static FdtdRunFootprint Footprint() => new()
    {
        WidthUm = 10, HeightUm = 4, PortCount = 2,
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Estimate_FillsEveryMetric(bool is3D)
    {
        var mode = new FdtdRunModeViewModel { AvailableMemoryBytes = () => Terabyte, Is3DMode = is3D };

        mode.Estimate(Footprint());

        mode.HasEstimate.ShouldBeTrue();
        mode.RunTimeText.ShouldNotBeNullOrWhiteSpace();
        mode.MemoryText.ShouldMatch(@"\d+(\.\d)? (MB|GB)$");
        mode.ResolutionText.ShouldContain(FdtdResolutionPolicy.For(mode.SelectedDimensionality) + " px/µm");
        mode.ResolutionText.ShouldContain("cores");
        mode.RunEstimateText.ShouldContain(mode.RunTimeText);
    }

    [Fact]
    public void Clear_HidesTheMetrics()
    {
        var mode = new FdtdRunModeViewModel { AvailableMemoryBytes = () => Terabyte };
        mode.Estimate(Footprint());

        mode.Estimate(null);

        mode.HasEstimate.ShouldBeFalse();
        mode.MemoryText.ShouldBeEmpty();
        mode.ResolutionText.ShouldBeEmpty();
    }
}

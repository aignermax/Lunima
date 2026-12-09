using Avalonia.Headless.XUnit;
using CAP_Core.LightCalculation.Photodetection;
using Shouldly;

namespace UnitTests.Analysis.Snapshots;

/// <summary>Physical power and receiver inputs must reach the captured Monte Carlo eye.</summary>
public sealed class MonteCarloAbsolutePowerTests
{
    [AvaloniaFact]
    public async Task LaserPowerScalesEyeHeightInWatts()
    {
        await using var fixture = new MonteCarloEyeFixture();
        fixture.Circuit.Wire.RestoreCachedPath(SweepSnapshotFixture.Path(0));
        fixture.Input.LaserConfig!.RinDbPerHz = -180;
        fixture.Circuit.First.LaserOutputPowerMw = 1;
        var low = (await fixture.Capture().SampleAsync(default)).Single();
        fixture.Circuit.First.LaserOutputPowerMw = 4;
        var high = (await fixture.Capture().SampleAsync(default)).Single();
        low.ShouldBeInRange(0.0008, 0.001);
        high.ShouldBeInRange(0.0038, 0.004);
        (high / low).ShouldBe(4, 0.1);
        var expected = await MonteCarloEyeReference.SampleAsync(fixture.Canvas, fixture.Resolution);
        high.ShouldBe(expected.Single(), 1e-10);
    }

    [AvaloniaTheory]
    [InlineData("rin")]
    [InlineData("responsivity")]
    [InlineData("dark-current")]
    public async Task ReceiverChangesAffectNewCaptureButNotExistingSnapshot(string change)
    {
        await using var fixture = new MonteCarloEyeFixture();
        fixture.Circuit.Wire.RestoreCachedPath(SweepSnapshotFixture.Path(0));
        fixture.Circuit.Second.Photodetector = new(0.7, 12, -19, 25e9, 1e-12, 1550, "foundry", "Test qualification");
        var captured = fixture.Capture();
        var original = (await captured.SampleAsync(default)).Single();
        if (change == "rin") fixture.Input.LaserConfig!.RinDbPerHz = -100;
        else fixture.Circuit.Second.Photodetector = new(change == "responsivity" ? 0.1 : 0.7,
            change == "dark-current" ? 1e7 : 12, -19, 25e9, 1e-12, 1550, "custom", "Test receiver");
        var changed = (await fixture.Capture().SampleAsync(default)).Single();
        changed.ShouldBeLessThan(original - 1e-6);
        var expected = await MonteCarloEyeReference.SampleAsync(fixture.Canvas, fixture.Resolution);
        changed.ShouldBe(expected.Single(), 1e-10);
        (await captured.SampleAsync(default)).Single().ShouldBe(original, 1e-10);
    }
}

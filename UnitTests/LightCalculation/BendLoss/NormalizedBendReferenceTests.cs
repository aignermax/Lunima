using System.Globalization;
using CAP_Core.LightCalculation.BendLoss;
using CAP_Core.Routing;
using CAP_Core.Routing.InterconnectRouting;
using Shouldly;
using Xunit;

namespace UnitTests.LightCalculation.BendLoss;

/// <summary>Checks the benchmark's frozen compact prediction against real routed geometry.</summary>
public class NormalizedBendReferenceTests
{
    /// <summary>The fixed reference is numerical evidence, including valid disagreements.</summary>
    [Fact]
    public void FrozenPredictions_MatchRoutedLossWithoutPropagation()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "BendReference", "comparison.csv");
        var lines = File.ReadAllLines(path);
        lines.Length.ShouldBe(22);
        var header = lines[0].Split(',');
        foreach (var line in lines.Skip(1))
        {
            var cells = line.Split(',');
            double Value(string name) => double.Parse(cells[Array.IndexOf(header, name)], CultureInfo.InvariantCulture);
            double radius = Value("radius_um");
            var routed = Corner(radius);
            var loss = ConnectionLossCalculator.Compute(routed, BendLossPresets.SoiStrip, 0);

            loss.BendCount.ShouldBe(1);
            loss.JunctionCount.ShouldBe(2);
            loss.PropagationLossDb.ShouldBe(0);
            loss.BendLossDb.ShouldBe(Value("radiation_db"), 1e-12);
            loss.JunctionLossDb.ShouldBe(Value("junction_db"), 1e-12);
            loss.TotalLossDb.ShouldBe(Value("compact_db"), 1e-12);

            var eim = ConnectionLossCalculator.Compute(routed, BendLossPresets.SoiStrip2dEimReference, 0);
            eim.BendLossDb.ShouldBe(Value("eim2d_radiation_db"), 1e-12);
            eim.JunctionLossDb.ShouldBe(Value("eim2d_junction_db"), 1e-12);
            eim.TotalLossDb.ShouldBe(Value("eim2d_compact_db"), 1e-12);
        }
    }

    /// <summary>The 2D fit is opt-in: a family lookup never returns it.</summary>
    [Fact]
    public void TwoDimensionalFit_IsNotTheFamilyDefault()
    {
        BendLossPresets.ForFamily(WaveguideFamily.SoiStrip).ShouldBeSameAs(BendLossPresets.SoiStrip);
        BendLossPresets.SoiStrip2dEimReference.ShouldNotBe(BendLossPresets.SoiStrip);
    }

    /// <summary>Equal length straight normalization removes propagation, retaining both junctions.</summary>
    [Theory]
    [InlineData(0.75)]
    [InlineData(1)]
    [InlineData(1.5)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void EqualPathNormalization_CancelsPropagation(double radius)
    {
        var bend = Corner(radius);
        double length = 4 + Math.PI * radius / 2;
        bend.TotalLengthMicrometers.ShouldBe(length, 1e-12);
        var straight = new RoutedPath();
        straight.Segments.Add(new StraightSegment(0, 0, length, 0, 0));
        const double propagationDbPerCm = 100;
        var bendLoss = ConnectionLossCalculator.Compute(bend, BendLossPresets.SoiStrip, propagationDbPerCm);
        var straightLoss = ConnectionLossCalculator.Compute(straight, BendLossPresets.SoiStrip, propagationDbPerCm);
        var isolated = ConnectionLossCalculator.Compute(bend, BendLossPresets.SoiStrip, 0);
        double powerRatio = Math.Pow(bendLoss.AmplitudeTransmission / straightLoss.AmplitudeTransmission, 2);

        straightLoss.TotalLossDb.ShouldBe(propagationDbPerCm * length / 10_000, 1e-12);
        (-10 * Math.Log10(powerRatio)).ShouldBe(isolated.TotalLossDb, 1e-12);
        (bendLoss.TotalLossDb - straightLoss.TotalLossDb).ShouldBe(isolated.TotalLossDb, 1e-12);
    }

    private static RoutedPath Corner(double radius)
    {
        var path = new RoutedPath();
        path.Segments.Add(new StraightSegment(-2, 0, 0, 0, 0));
        path.Segments.Add(new BendSegment(0, radius, radius, 0, 90));
        path.Segments.Add(new StraightSegment(radius, radius, radius, radius + 2, 90));
        return path;
    }
}

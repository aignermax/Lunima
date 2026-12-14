using System.Text;
using CAP.Avalonia.Services;
using CAP_Core.Components.Core;
using CAP_Core.Export;
using CAP_Core.Routing;
using Shouldly;
using Xunit;

namespace UnitTests.Export.MetalRouting;

/// <summary>Degenerate editor leads cannot become zero-length GDS primitives.</summary>
public class NazcaDegenerateSegmentTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(0.001)]
    [InlineData(0.004)]
    public void TerminalStraight_RoundingToZero_IsNotEmitted(double length)
    {
        var output = new StringBuilder();
        PathSegment[] segments = [new StraightSegment(0, 0, 20, 0, 0),
            new StraightSegment(20, 0, 20 + length, 0, 0)];

        SimpleNazcaExporter.AppendSegmentExport(output, segments, metal: MetalTraceStyle.Default);

        output.ToString().ShouldNotContain("length=0.00");
        output.ToString().ShouldContain("nd.strt(length=20.00, width=10.00, layer=(11, 0)).put(0.00, 0.00, 0.00)");
    }

    [Fact]
    public void ShortStraight_RepresentableAtExportPrecision_IsEmitted()
    {
        var output = new StringBuilder();
        SimpleNazcaExporter.AppendSegmentExport(output, [new StraightSegment(0, 0, 0.006, 0, 0)],
            metal: MetalTraceStyle.Default);

        output.ToString().ShouldContain("nd.strt(length=0.01, width=10.00, layer=(11, 0))");
    }

    [Fact]
    public void CoincidentPins_DoNotEmitStraight()
    {
        var output = new StringBuilder();
        var component = new ComponentGroup("pins");
        var start = new PhysicalPin { ParentComponent = component };
        var end = new PhysicalPin { ParentComponent = component };

        SimpleNazcaExporter.AppendSegmentExport(output, [new StraightSegment(0, 0, 0, 0, 0)],
            start, end, MetalTraceStyle.Default);

        output.ToString().ShouldNotContain("nd.strt");
    }
}

using CAP.Avalonia.Controls.HelpAnimations;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>Colour maps (row flip, ramps) and the pure timing of the help animation.</summary>
public class FdtdFieldRenderingTests
{
    [Fact]
    public void Intensity_FlipsRowsSoTheBottomRowOfTheFieldIsTheLastImageRow()
    {
        // 1×2 field: row 0 (bottom, y = MinY) dark, row 1 (top) bright.
        var image = FdtdFieldColorMap.Intensity(new[] { 0f, 1f }, 1, 2);

        Brightness(image.Bgra, 0).ShouldBeGreaterThan(Brightness(image.Bgra, 1));
        image.Bgra[3].ShouldBe((byte)255);
    }

    [Fact]
    public void Signed_MapsZeroToDarkAndCrestsTroughsToDistinctHues()
    {
        var image = FdtdFieldColorMap.Signed(new[] { -1f, 0f, 1f }, 3, 1);

        Brightness(image.Bgra, 1).ShouldBeLessThan(Brightness(image.Bgra, 0));
        Brightness(image.Bgra, 1).ShouldBeLessThan(Brightness(image.Bgra, 2));
        image.Bgra[0].ShouldBeGreaterThan(image.Bgra[2]); // trough: blue > red
        image.Bgra[10].ShouldBeGreaterThan(image.Bgra[8]); // crest: red > blue
    }

    [Fact]
    public void ColorMap_ClampsOutOfRangeAndNaN()
    {
        var image = FdtdFieldColorMap.Intensity(new[] { -3f, float.NaN, 0f, 7f }, 4, 1);

        image.Bgra.AsSpan(0, 4).ToArray().ShouldBe(image.Bgra.AsSpan(8, 4).ToArray());
        image.Bgra.AsSpan(4, 4).ToArray().ShouldBe(image.Bgra.AsSpan(8, 4).ToArray());
        Brightness(image.Bgra, 3).ShouldBeGreaterThan(Brightness(image.Bgra, 2));
    }

    [Fact]
    public void ColorMap_RejectsAMapThatDoesNotMatchTheSize() =>
        Should.Throw<ArgumentException>(() => FdtdFieldColorMap.Intensity(new float[3], 2, 2));

    [Fact]
    public void HelpAnimation_PacketEntersMovesForwardAndLeaves()
    {
        FieldViewHelpAnimation.PacketFractionAt(0, 0).ShouldBe(0);
        FieldViewHelpAnimation.PacketFractionAt(0.5, 0).ShouldBeGreaterThan(FieldViewHelpAnimation.PacketFractionAt(0.3, 0));
        FieldViewHelpAnimation.PacketFractionAt(0.5, 1).ShouldBeLessThan(FieldViewHelpAnimation.PacketFractionAt(0.5, 0));
        FieldViewHelpAnimation.PacketFractionAt(1, FieldViewHelpAnimation.PacketDots - 1).ShouldBeGreaterThan(1);
    }

    [Fact]
    public void HelpAnimation_TrailLightsTheWholeBendByTheLastFrame()
    {
        FieldViewHelpAnimation.TrailFractionAt(0).ShouldBe(0);
        FieldViewHelpAnimation.TrailFractionAt(0.4).ShouldBe(0.4);
        FieldViewHelpAnimation.TrailFractionAt(1).ShouldBe(1);
    }

    private static int Brightness(byte[] bgra, int pixel) => bgra[pixel * 4] + bgra[pixel * 4 + 1] + bgra[pixel * 4 + 2];
}

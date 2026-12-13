using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using Shouldly;
using Xunit;

namespace UnitTests.ViewModels.Process.CutAway;

/// <summary>Layers that are not drawn are grouped by what their name or description says they do.</summary>
public class OtherLayerCategorizerTests
{
    [Theory]
    [InlineData("CLAD_OPEN", null, OtherLayerCategory.Opening)]
    [InlineData("PAD_OPEN", null, OtherLayerCategory.Opening)]
    [InlineData("DEVREC", null, OtherLayerCategory.Marker)]
    [InlineData("FLOORPLAN", null, OtherLayerCategory.Marker)]
    [InlineData("LBL", null, OtherLayerCategory.Marker)]
    [InlineData("NITRIDE_ETCH", null, OtherLayerCategory.Shaping)]
    [InlineData("SLAB150", null, OtherLayerCategory.Shaping)]
    [InlineData("SHALLOW_TRENCH", null, OtherLayerCategory.Shaping)]
    [InlineData("L42", "deep etch for edge couplers", OtherLayerCategory.Shaping)]
    [InlineData("M1_DISTRIBUTION", null, OtherLayerCategory.Unassigned)]
    [InlineData("L7", null, OtherLayerCategory.Unassigned)]
    [InlineData(null, null, OtherLayerCategory.Unassigned)]
    public void Categorize_ByNameOrDescription(string? name, string? description, OtherLayerCategory expected) =>
        OtherLayerCategorizer.Categorize(name, description).ShouldBe(expected);
}

using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using CAP_Core.Routing.WaveguideCompanions;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Shouldly;
using UnitTests.UI.ProcessCutAway;
using Xunit;

namespace UnitTests.ViewModels.Process.CutAway;

/// <summary>The cut-away scene is built from the bundled PDKs' own data, never from invented values.</summary>
public class ProcessStackSceneBuilderTests
{
    private static ProcessDefinition Bundled(string file) => ProcessWindowHarness.LoadBundled(file).Process!;

    [Fact]
    public void Cornerstone_CarriesDeclaredValuesOfTheFirstOpticalCrossSection()
    {
        var scene = ProcessStackSceneBuilder.Build(Bundled(ProcessWindowHarness.CornerstoneFile), null);

        scene.CoreMaterial.ShouldBe("Si3N4");
        scene.CladdingMaterial.ShouldBe("SiO2");
        scene.CoreThicknessNm.ShouldBe(300);
        scene.MinSpacingUm.ShouldBe(0.25);
        scene.Waveguide.ShouldBe(new WaveguideSpec("xs_nc", 1.2, 0.25, 30, 30));
        scene.Metals.Select(m => (m.Name, m.WidthUm, m.IsHeater))
            .ShouldBe(new[] { ("heater_metal", 4.0, true), ("metal_routing", 10.0, false) });
        scene.Bands.ShouldBeEmpty();
    }

    [Fact]
    public void Cornerstone_SelectedCrossSection_IsDrawn()
    {
        var scene = ProcessStackSceneBuilder.Build(Bundled(ProcessWindowHarness.CornerstoneFile), "xs_no");

        scene.Waveguide.XsectionName.ShouldBe("xs_no");
        scene.Waveguide.WidthUm.ShouldBe(0.95);
    }

    [Fact]
    public void Cornerstone_PartsRunTopToBottom_ThenRules_ThenOtherLayers()
    {
        var scene = ProcessStackSceneBuilder.Build(Bundled(ProcessWindowHarness.CornerstoneFile), null);

        scene.Parts.Select(p => p.Kind).ShouldBe(new[]
        {
            StackPartKind.Metal, StackPartKind.Metal, StackPartKind.UpperCladding, StackPartKind.Waveguide,
            StackPartKind.LowerCladding, StackPartKind.Substrate, StackPartKind.Rules,
            StackPartKind.OtherLayer, StackPartKind.OtherLayer, StackPartKind.OtherLayer, StackPartKind.OtherLayer,
        });
        scene.Parts.Where(p => p.Kind == StackPartKind.OtherLayer).Select(p => (p.Name, p.Category)).ShouldBe(new[]
        {
            ("NITRIDE_ETCH", OtherLayerCategory.Shaping), ("CLAD_OPEN", OtherLayerCategory.Opening),
            ("FLOORPLAN", OtherLayerCategory.Marker), ("LBL", OtherLayerCategory.Marker),
        });
        var core = scene.Parts.Single(p => p.Kind == StackPartKind.Waveguide);
        core.Gds.ShouldBe(new GdsRef("NITRIDE", 203, 0, core.Gds!.Field));
        core.IsSchematic.ShouldBeFalse();
        scene.Parts.Single(p => p.Kind == StackPartKind.Substrate).IsSchematic.ShouldBeTrue();
    }

    [Fact]
    public void Siepic_SiliconStrip_WithHeaterAboveTheCore()
    {
        var scene = ProcessStackSceneBuilder.Build(Bundled(ProcessWindowHarness.SiepicFile), null);

        scene.CoreMaterial.ShouldBe("Si");
        scene.CoreThicknessNm.ShouldBe(220);
        scene.Waveguide.ShouldBe(new WaveguideSpec("strip", 0.5, null, 5, 10));
        scene.MinSpacingUm.ShouldBeNull();
        scene.Metals.First().IsHeater.ShouldBeTrue();
        scene.Parts.Where(p => p.Kind == StackPartKind.OtherLayer).Select(p => (p.Name, p.Category)).ShouldBe(new[]
        {
            ("SLAB150", OtherLayerCategory.Shaping), ("PAD_OPEN", OtherLayerCategory.Opening), ("DEVREC", OtherLayerCategory.Marker),
        });
    }

    [Fact]
    public void Demo_WithoutOpticalCrossSection_DrawsSchematicCore_AndItsTrenchBand()
    {
        var scene = ProcessStackSceneBuilder.Build(Bundled(ProcessWindowHarness.DemoFile), null);

        scene.Waveguide.XsectionName.ShouldBeNull();
        scene.Waveguide.WidthUm.ShouldBeNull();
        scene.Parts.Single(p => p.Kind == StackPartKind.Waveguide).IsSchematic.ShouldBeTrue();
        scene.Bands.Single().ShouldBe(new BandSpec(StackPartIds.Band("SHALLOW_TRENCH"), "SHALLOW_TRENCH",
            WaveguideCompanionRole.Trench, 8, null));
        scene.Parts.ShouldNotContain(p => p.Kind == StackPartKind.OtherLayer && p.Name == "SHALLOW_TRENCH");
        scene.Parts.ShouldNotContain(p => p.Kind == StackPartKind.OtherLayer && p.Name == "WAVEGUIDE");
    }

    [Fact]
    public void EmptyProcess_DeclaresNothing_ButStillDrawsTheBasicStack()
    {
        var scene = ProcessStackSceneBuilder.Build(new ProcessDefinition(), null);

        scene.CoreThicknessNm.ShouldBeNull();
        scene.CoreMaterial.ShouldBeNull();
        scene.Parts.Select(p => p.Kind).ShouldBe(new[]
        {
            StackPartKind.UpperCladding, StackPartKind.Waveguide, StackPartKind.LowerCladding,
            StackPartKind.Substrate, StackPartKind.Rules,
        });
        scene.Parts.Where(p => p.Kind != StackPartKind.Rules).ShouldAllBe(p => p.IsSchematic);
    }
}

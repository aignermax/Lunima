using CAP_Core.Components.Process;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Shouldly;
using Xunit;

namespace UnitTests.Components;

/// <summary>
/// The waveguide core layer layout exports take from the PDK process model instead of a
/// hard-coded default: the shipped PDKs, the fallbacks inside a process, and the active selection.
/// </summary>
public class WaveguideCoreLayerResolverTests
{
    [Theory]
    [InlineData("demo-pdk.json", 1, 0)]
    [InlineData("siepic-ebeam-pdk.json", 1, 0)]
    [InlineData("cornerstone-sin-pdk.json", 203, 0)]
    public void ShippedPdks_NameTheirCoreLayer(string file, int layer, int dataType)
    {
        var pdk = new PdkLoader().LoadFromFile(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PDKs", file));

        WaveguideCoreLayerResolver.FromDefinition(pdk.Process).ShouldBe((layer, dataType));
    }

    [Fact]
    public void OpticalCrossSection_WinsOverALayerNamedLikeACore()
    {
        var process = new ProcessDefinition
        {
            Layers = { Layer("WG", 1, 0), Layer("RIB", 7, 2) },
            Xsections =
            {
                new ProcessXsection { Name = "metal", Kind = XsectionKind.Metal, Layers = { "WG" } },
                new ProcessXsection { Name = "rib", Kind = XsectionKind.Optical, Layers = { "RIB" } },
            },
        };

        WaveguideCoreLayerResolver.FromDefinition(process).ShouldBe((7, 2));
    }

    [Fact]
    public void ProcessWithoutCoreHints_ResolvesNothing()
    {
        var process = new ProcessDefinition { Layers = { Layer("METAL", 11, 0) } };

        WaveguideCoreLayerResolver.FromDefinition(process).ShouldBeNull();
        WaveguideCoreLayerResolver.FromDefinition(null).ShouldBeNull();
    }

    [Fact]
    public void ActiveSelection_UsesTheFirstMemberWithACore_AndPlaygroundUsesNone()
    {
        var drafts = new List<PdkDraft>
        {
            new() { Name = "Metal Only", Process = new ProcessDefinition { Layers = { Layer("M1", 11, 0) } } },
            new() { Name = "Core", Process = new ProcessDefinition { Layers = { Layer("CORE", 5, 1) } } },
        };
        var active = new ActiveProcessSelection("P", null, new List<string> { "metal only", "Core" }, IsPlayground: false);

        WaveguideCoreLayerResolver.FromActiveProcess(active, drafts).ShouldBe((5, 1));
        WaveguideCoreLayerResolver.FromActiveProcess(ActiveProcessSelection.Playground(), drafts).ShouldBeNull();
        WaveguideCoreLayerResolver.FromActiveProcess(null, drafts).ShouldBeNull();
    }

    private static ProcessLayer Layer(string name, int layer, int dataType) =>
        new() { Name = name, Layer = layer, Datatype = dataType };
}

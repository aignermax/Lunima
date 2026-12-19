using CAP_Core.Components.Process;
using CAP_Core.Routing.MetalRouting;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Shouldly;

namespace UnitTests.Routing.MetalRouting;

/// <summary>Metal defaults follow component provenance, independently of member and load order.</summary>
public class MetalPdkSelectionTests
{
    /// <summary>Both catalog orders give the same result for empty, tied and majority designs.</summary>
    [Theory]
    [InlineData(false, 0, 0, 11)]
    [InlineData(true, 0, 0, 11)]
    [InlineData(false, 1, 1, 11)]
    [InlineData(true, 1, 1, 11)]
    [InlineData(false, 0, 2, 12)]
    [InlineData(true, 0, 2, 12)]
    [InlineData(false, 1, 2, 12)]
    [InlineData(true, 2, 1, 11)]
    public void ComponentCountsThenOrdinalNamesDetermineMetal(bool reverse, int demoCount, int ebeamCount, int layer)
    {
        var drafts = new[] { Pdk("Demo", 11), Pdk("EBeam", 12) };
        if (reverse) Array.Reverse(drafts);
        var active = new ActiveProcessSelection("SOI", null, drafts.Select(d => d.Name).ToArray(), false);
        var sources = Enumerable.Repeat("demo", demoCount).Concat(Enumerable.Repeat("EBEAM", ebeamCount));

        var spec = MetalRoutingSpecFactory.FromActiveProcess(active, drafts, componentPdkSources: sources);

        spec.MetalGdsLayer.ShouldBe(layer);
        spec.MetalGdsDatatype.ShouldBe(0);
        spec.TraceWidthMicrometers.ShouldBe(layer);
        spec.MinBendRadiusMicrometers.ShouldBe(layer * MetalRoutingSpec.RfMinRadiusToWidthFactor);
    }

    /// <summary>The effective process filter wins over component counts, while bridge policy remains a union.</summary>
    [Fact]
    public void ExplicitMembersExcludeForeignSourcesAndRetainBridgePolicy()
    {
        var demo = Pdk("Demo", 11);
        var ebeam = Pdk("EBeam", 12);
        demo.Process!.ElectricalBridgeRequired = true;
        var active = new ActiveProcessSelection("SOI", null, new[] { "Demo", "EBeam" }, false);
        var sources = new[] { "EBeam", "EBeam", "Foreign" };

        MetalRoutingSpecFactory.FromActiveProcess(active, new[] { demo, ebeam }, new[] { "Demo" }, sources)
            .MetalGdsLayer.ShouldBe(11);
        var spec = MetalRoutingSpecFactory.FromActiveProcess(active, new[] { demo, ebeam }, componentPdkSources: sources);
        spec.MetalGdsLayer.ShouldBe(12);
        spec.CrossingPolicy.ShouldBe(ElectricalCrossingPolicy.BridgeRequired);
    }

    /// <summary>A preferred optical-only PDK does not hide a member's metal definition.</summary>
    [Fact]
    public void MissingMetalFallsBackToNextMemberAndPlaygroundKeepsDefaults()
    {
        var demo = Pdk("Demo", 11);
        var ebeam = Pdk("EBeam", 12);
        ebeam.Process!.Xsections.Clear();
        var active = new ActiveProcessSelection("SOI", null, new[] { "EBeam", "Demo" }, false);
        MetalRoutingSpecFactory.FromActiveProcess(active, new[] { ebeam, demo }, componentPdkSources: new[] { "EBeam" })
            .MetalGdsLayer.ShouldBe(11);
        MetalRoutingSpecFactory.FromActiveProcess(ActiveProcessSelection.Playground(), new[] { demo }, new[] { "Demo" })
            .ShouldBe(MetalRoutingSpec.Default);
    }

    private static PdkDraft Pdk(string name, int layer) => new()
    {
        Name = name,
        Process = new ProcessDefinition
        {
            Layers = { new ProcessLayer { Name = "metal", Layer = layer } },
            Xsections = { new ProcessXsection { Name = "routing", Kind = XsectionKind.Metal, WidthUm = layer, Layers = { "metal" } } }
        }
    };
}

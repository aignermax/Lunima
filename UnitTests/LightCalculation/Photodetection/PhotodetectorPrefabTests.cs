using System.IO;
using System.Text.Json.Nodes;
using CAP_Core.Components.Core;
using CAP_Core.Components.Creation;
using CAP_Core.LightCalculation.Photodetection;
using Shouldly;
using Xunit;

namespace UnitTests.LightCalculation.Photodetection;

/// <summary>Prefab persistence retains qualified receiver assumptions through instantiation.</summary>
public sealed class PhotodetectorPrefabTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveLoadInstantiateAndExtractChildPreservesDetector(bool nested)
    {
        var detector = new PhotodetectorDescription(0.37, 83, -17, 25e9, 1e-9, 1310,
            "foundry", "Synthetic qualification at -2 V");
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        component.Photodetector = detector;
        var group = new ComponentGroup("Receiver");
        group.AddChild(component);
        if (nested)
        {
            var parent = new ComponentGroup("Nested receiver");
            parent.AddChild(group);
            group = parent;
        }
        var directory = Path.Combine(Path.GetTempPath(), $"detector-prefab-{Guid.NewGuid():N}");
        try
        {
            new GroupLibraryManager(directory).SaveTemplate(group, "Receiver");
            var reloaded = new GroupLibraryManager(directory);
            reloaded.LoadTemplates();
            var instance = reloaded.InstantiateTemplate(reloaded.Templates.Single(), 0, 0);
            var child = instance.ChildComponents.Single();
            if (nested) child = ((ComponentGroup)child).ChildComponents.Single();
            var actual = child.Photodetector.ShouldNotBeNull();
            actual.ResponsivityAmpsPerWatt.ShouldBe(detector.ResponsivityAmpsPerWatt);
            actual.DarkCurrentNa.ShouldBe(detector.DarkCurrentNa);
            actual.SensitivityDbm.ShouldBe(detector.SensitivityDbm);
            actual.BitRateHz.ShouldBe(detector.BitRateHz);
            actual.Ber.ShouldBe(detector.Ber);
            actual.WavelengthNm.ShouldBe(detector.WavelengthNm);
            actual.Provenance.ShouldBe(detector.Provenance);
            actual.Source.ShouldBe(detector.Source);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void LegacyPrefabWithoutDetectorStillLoadsWithGenericFallback()
    {
        var group = new ComponentGroup("Legacy");
        group.AddChild(TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        var json = JsonNode.Parse(GroupTemplateSerializer.Serialize(group))!;
        json["Children"]![0]!.AsObject().Remove("Photodetector");
        var child = GroupTemplateSerializer.Deserialize(json.ToJsonString())!.ChildComponents.Single();
        child.Photodetector.ShouldBeNull();
        PhotodetectorResolver.Resolve(child.Photodetector).ShouldBeSameAs(PhotodetectorResolver.Generic);
    }
}

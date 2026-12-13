using System.IO;
using System.Text.Json;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels.DesignModels;
using CAP.Avalonia.ViewModels.Panels.NativeDesign;
using CAP_Core.Components.Core;
using CAP_Core.Components.Creation;
using CAP_Core.LightCalculation;
using CAP_Core.LightCalculation.Amplification;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Persistence.NativeDesign;
using Shouldly;
using Xunit;

namespace UnitTests.LightCalculation.Amplification;

/// <summary>The amplifier declaration flows from the PDK to placed components and survives persistence.</summary>
public class AmplifierPersistenceTests
{
    private const string PdkJson = """
        {"fileFormatVersion":1, "name":"Amp test", "components":[{
          "name":"Test SOA", "category":"Amplifiers", "nazcaFunction":"demo.soa",
          "widthMicrometers":500, "heightMicrometers":20, "nazcaOriginOffsetX":0, "nazcaOriginOffsetY":10,
          "pins":[{"name":"in","offsetXMicrometers":0,"offsetYMicrometers":10,"angleDegrees":180},
                  {"name":"out","offsetXMicrometers":500,"offsetYMicrometers":10,"angleDegrees":0}],
          "sMatrix":{"wavelengthNm":1550,"connections":[{"fromPin":"in","toPin":"out","magnitude":10.0,"phaseDegrees":0}]},
          "amplifier":{"smallSignalGainDb":20,"saturationOutputPowerDbm":10,"noiseFigureDb":7,
                       "wavelengthNm":1550,"provenance":"literature","source":"Synthetic test citation"}
        }]}
        """;

    private static readonly SoaDescription Expected = new(20, 10, 7, 1550, "literature", "Synthetic test citation");

    private static string Serialized(SoaDescription? soa) => JsonSerializer.Serialize(soa);

    [Fact]
    public void PdkSection_ReachesTemplateAndPlacedComponent()
    {
        var pdk = new PdkLoader().LoadFromJson(PdkJson);
        var draft = pdk.Components.Single();
        Serialized(draft.Amplifier).ShouldBe(Serialized(Expected));
        var template = PdkTemplateConverter.ConvertToTemplate(draft, pdk.Name, null);
        var component = ComponentTemplates.CreateFromTemplate(template, 0, 0);
        Serialized(component.Amplifier).ShouldBe(Serialized(Expected));
        Serialized(((Component)component.Clone()).Amplifier).ShouldBe(Serialized(Expected));
    }

    [Fact]
    public void PdkWithoutSection_StaysPassive()
    {
        var pdk = new PdkLoader().LoadFromJson(PdkJson.Replace("\"amplifier\"", "\"unusedAmplifier\""));
        pdk.Components.Single().Amplifier.ShouldBeNull();
    }

    [Fact]
    public void InvalidSection_FailsPdkLoading()
    {
        Should.Throw<Exception>(() => new PdkLoader().LoadFromJson(PdkJson.Replace("\"noiseFigureDb\":7", "\"noiseFigureDb\":1")));
        Should.Throw<Exception>(() => new PdkLoader().LoadFromJson(PdkJson.Replace("\"source\":\"Synthetic test citation\"", "\"source\":\"\"")));
    }

    [Fact]
    public void PdkFile_RoundTripsTheSection()
    {
        var pdk = new PdkLoader().LoadFromJson(PdkJson);
        var path = Path.Combine(Path.GetTempPath(), $"amp-{Guid.NewGuid()}.json");
        try
        {
            new PdkJsonSaver().SaveToFile(pdk, path);
            Serialized(new PdkLoader().LoadFromFile(path).Components.Single().Amplifier).ShouldBe(Serialized(Expected));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void InvalidAmplifierInASavedDesign_IsACleanLoadError()
    {
        const string json = """
            {"Components":[{"TemplateName":"Test SOA","Amplifier":{"smallSignalGainDb":20,
              "saturationOutputPowerDbm":10,"noiseFigureDb":1,"wavelengthNm":1550,
              "provenance":"generic","source":"bad"}}]}
            """;
        var error = Should.Throw<InvalidDataException>(() => NativeDesignCodec.Parse(json));
        error.Message.ShouldContain("invalid model description");
        error.Message.ShouldContain("Noise figure");
    }

    [Fact]
    public void GroupTemplate_RoundTripsTheDeclaration()
    {
        var amplifier = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        amplifier.Amplifier = Expected;
        var group = new ComponentGroup("Amplified prefab");
        group.AddChild(amplifier);
        var restored = GroupTemplateSerializer.Deserialize(GroupTemplateSerializer.Serialize(group))!;
        Serialized(restored.ChildComponents.Single().Amplifier).ShouldBe(Serialized(Expected));
        DeclaredGainCollector.DeclaredFieldGain(restored)!.Value.ShouldBe(10, 1e-12);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task NativeDesign_RoundTripsTopLevelAndGroupedAmplifiers(bool grouped, bool legacy)
    {
        var pdk = new PdkLoader().LoadFromJson(PdkJson);
        var template = PdkTemplateConverter.ConvertToTemplate(pdk.Components.Single(), pdk.Name, null);
        var soa = ComponentTemplates.CreateFromTemplate(template, 0, 0);
        var custom = new SoaDescription(15, 8, 6, 1310, "custom", "Instance override");
        soa.Amplifier = custom;
        Component placed = soa;
        if (grouped)
        {
            var group = new ComponentGroup("Amplified group");
            group.AddChild(soa);
            placed = group;
        }
        var canvas = new DesignCanvasViewModel();
        var vm = canvas.AddComponent(placed, grouped ? null : template.Name);
        var resolver = new ComponentTemplateResolver(canvas.Components, [template]);
        var data = new DesignFileData();
        if (grouped)
            data.Groups = new NativeGroupCapture(canvas, resolver).Capture([vm], _ => null);
        else
            data.Components.Add(new NativeComponentMapper(canvas, resolver).CreateComponentData(vm));

        var directory = Path.Combine(Path.GetTempPath(), "amp-native-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var files = new NativeDesignFileStore();
            var path = Path.Combine(directory, "amp.lun");
            await files.WriteAsync(path, data);
            var json = System.Text.Json.Nodes.JsonNode.Parse(await files.ReadAsync(path))!;
            if (legacy)
            {
                // Files written before the amplifier section existed: no "Amplifier" property.
                foreach (var item in json["Components"]!.AsArray())
                    item!.AsObject().Remove("Amplifier");
                if (json["Groups"] is System.Text.Json.Nodes.JsonArray groups)
                    foreach (var savedGroup in groups)
                        foreach (var child in savedGroup!["ChildComponents"]!.AsArray())
                            child!.AsObject().Remove("Amplifier");
            }
            var saved = NativeDesignCodec.Parse(json.ToJsonString())!;
            var reopened = new DesignCanvasViewModel();
            var loadResolver = new ComponentTemplateResolver(reopened.Components, [template]);
            if (grouped)
            {
                var failures = new List<string>();
                new NativeGroupLoader(reopened, loadResolver).LoadGroups(saved.Groups!, _ => null, failures);
                failures.ShouldBeEmpty();
            }
            else
                new NativeComponentMapper(reopened, loadResolver).LoadComponentFromData(saved.Components.Single());
            var restored = reopened.Components.Single().Component;
            while (restored is ComponentGroup group) restored = group.ChildComponents.Single();
            // Legacy files take the library template's declaration, like the photodetector.
            var expected = legacy ? Expected : custom;
            Serialized(restored.Amplifier).ShouldBe(Serialized(expected));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}

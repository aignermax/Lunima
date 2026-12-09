using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels.DesignModels;
using CAP.Avalonia.ViewModels.Panels.NativeDesign;
using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.Components.Core;
using CAP_Core.Components.Creation;
using CAP_Core.LightCalculation.Photodetection;
using CAP_DataAccess.Persistence.NativeDesign;
using Shouldly;

namespace UnitTests.LightCalculation.Photodetection;

/// <summary>Receiver assumptions survive prefab placement and native design persistence.</summary>
public sealed class PhotodetectorNativeDesignTests
{
    /// <summary>Stored receivers override changed library defaults for extracted and grouped children.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public async Task PrefabToNativeDesignPreservesReceiver(int groupDepth, bool legacy)
    {
        var expected = new PhotodetectorDescription(0.37, 83, -17, 25e9, 1e-9, 1310,
            "foundry", "Synthetic qualification at -2 V");
        var template = new ComponentTemplate
        {
            Name = "Receiver", WidthMicrometers = 10, HeightMicrometers = 10,
            PinDefinitions = [new("in", 0, 5, 180), new("out", 10, 5, 0)],
            CreateWavelengthSMatrixMap = _ => TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins().WaveLengthToSMatrixMap,
            Photodetector = PhotodetectorResolver.Generic
        };
        var receiver = ComponentTemplates.CreateFromTemplate(template, 0, 0);
        receiver.Photodetector = expected;
        var prefab = new ComponentGroup("Receiver prefab");
        prefab.AddChild(receiver);
        var placed = GroupTemplateSerializer.Deserialize(GroupTemplateSerializer.Serialize(prefab))!;
        Component component = placed.ChildComponents.Single();
        if (groupDepth > 0) component = placed;
        if (groupDepth > 1)
        {
            var parent = new ComponentGroup("Nested receiver");
            parent.AddChild(component);
            component = parent;
        }
        var canvas = new DesignCanvasViewModel();
        var vm = canvas.AddComponent(component, groupDepth == 0 ? template.Name : null);
        var resolver = new ComponentTemplateResolver(canvas.Components, [template]);
        var data = new DesignFileData();
        if (groupDepth == 0)
            data.Components.Add(new NativeComponentMapper(canvas, resolver).CreateComponentData(vm));
        else
            data.Groups = new NativeGroupCapture(canvas, resolver).Capture([vm], _ => null);

        var directory = Path.Combine(Path.GetTempPath(), "receiver-native-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var files = new NativeDesignFileStore();
            var path = Path.Combine(directory, "receiver.lun");
            await files.WriteAsync(path, data);
            var json = System.Text.Json.Nodes.JsonNode.Parse(await files.ReadAsync(path))!;
            if (legacy)
            {
                foreach (var item in json["Components"]!.AsArray())
                    item!.AsObject().Remove("Photodetector");
                if (json["Groups"] is System.Text.Json.Nodes.JsonArray groups)
                    foreach (var group in groups)
                        foreach (var child in group!["ChildComponents"]!.AsArray())
                            child!.AsObject().Remove("Photodetector");
            }
            var saved = NativeDesignCodec.Parse(json.ToJsonString())!;
            var reopened = new DesignCanvasViewModel();
            var loadResolver = new ComponentTemplateResolver(reopened.Components, [template]);
            if (groupDepth == 0)
                new NativeComponentMapper(reopened, loadResolver).LoadComponentFromData(saved.Components.Single());
            else
            {
                var failures = new List<string>();
                new NativeGroupLoader(reopened, loadResolver).LoadGroups(saved.Groups!, _ => null, failures);
                failures.ShouldBeEmpty();
            }
            var restored = reopened.Components.Single().Component;
            while (restored is ComponentGroup group) restored = group.ChildComponents.Single();
            var expectedReceiver = legacy ? template.Photodetector! : expected;
            System.Text.Json.JsonSerializer.Serialize(restored.Photodetector)
                .ShouldBe(System.Text.Json.JsonSerializer.Serialize(expectedReceiver));
            var before = ReceiverNoiseBudget.Calculate(1e-6, new NoiseModel { Detector = expectedReceiver });
            var after = ReceiverNoiseBudget.Calculate(1e-6, new NoiseModel { Detector = restored.Photodetector });
            after.QFactor.ShouldBe(before.QFactor);
            after.Ber.ShouldBe(before.Ber);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}

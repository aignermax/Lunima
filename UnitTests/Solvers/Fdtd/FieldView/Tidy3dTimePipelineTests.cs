using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP_Core.Solvers.Fdtd.FieldView;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>Production Python output through parser, bounded store and playback.</summary>
[Collection("LocalizationSingleton")]
public class Tidy3dTimePipelineTests
{
    public static string Fixture => JsonNode.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "tidy3d-time-field.json")))!.ToJsonString();

    [AvaloniaFact]
    public async Task ConvertedSamples_SurviveStoreAndPlayStepSeekWithPhysicalTime()
    {
        var result = Tidy3dFieldPipelineTests.Parse(Fixture);
        result.Success.ShouldBeTrue();
        var field = result.Field.ShouldNotBeNull();
        field.FrameTimeUnit.ShouldBe("s");
        field.FrameTimes.ShouldBe(new[] { 0d, 2e-12, 7e-12 });
        field.SnapshotComponent.ShouldBe("Hz");
        field.Frames[0][0].ShouldBe(1f / 9, .0003f);
        field.Frames[0][8].ShouldBe(1);
        field.Frames[1][8].ShouldBe(.5f);
        field.Frames[2][8].ShouldBe(-1);
        field.SliceZ.ShouldBe(.2);
        var directory = Path.Combine(Path.GetTempPath(), "tidy3d-time-" + Guid.NewGuid().ToString("N"));
        var language = LocalizationService.Instance.ActiveLanguageCode;
        try
        {
            LocalizationService.Instance.SetLanguage("en");
            var store = new FdtdFieldStore(directory);
            var saved = store.Save("time", field);
            saved.Bytes.ShouldBeLessThan(FdtdFieldBudget.MaxEncodedBytes);
            var loaded = store.TryLoad("time", out var error).ShouldNotBeNull();
            error.ShouldBeNull();
            loaded.FrameTimes.ShouldBe(field.FrameTimes);
            loaded.FrameTimeUnit.ShouldBe("s");
            loaded.Outline.SelectMany(p => p.Points).ShouldBe(field.Outline.SelectMany(p => p.Points));
            var vm = new FdtdFieldViewModel();
            await vm.ShowAsync(loaded, FdtdFieldPowerCheck.Evaluate(loaded.PortPower, result), saved.Bytes);
            vm.TogglePlayCommand.Execute(null);
            vm.IsPlaying.ShouldBeTrue();
            vm.FrameText.ShouldContain("physical time 0 ps");
            vm.Tick();
            vm.FrameIndex.ShouldBe(1);
            vm.FrameText.ShouldContain("physical time 2 ps");
            vm.CurrentImage!.Bgra.ShouldBe(FdtdFieldColorMap.Signed(loaded.Frames[1], 3, 3).Bgra);
            vm.StepFrameCommand.Execute(null);
            vm.IsPlaying.ShouldBeFalse();
            vm.FrameIndex.ShouldBe(2);
            vm.FrameText.ShouldContain("physical time 7 ps");
            vm.FrameText.ShouldContain("Hz");
            vm.FrameText.ShouldContain("magnetic field");
            vm.FrameIndex = 0;
            vm.CurrentImage!.Bgra.ShouldBe(FdtdFieldColorMap.Signed(loaded.Frames[0], 3, 3).Bgra);
            vm.FrameText.ShouldContain("physical time 0 ps");
            vm.SourceText.ShouldContain("Tidy3D 3D");
            vm.PowerCheckAgrees.ShouldBeTrue();
            vm.ShowHeatMapCommand.Execute(null);
            vm.ShowAnimation.ShouldBeFalse();
            vm.SelectedWavelengthIndex = 0;
            vm.CurrentImage!.Bgra.ShouldBe(FdtdFieldColorMap.Intensity(loaded.Intensity[0], 3, 3).Bgra);
        }
        finally
        {
            LocalizationService.Instance.SetLanguage(language);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("dimensions")]
    [InlineData("nonfinite")]
    [InlineData("times")]
    [InlineData("order")]
    [InlineData("unit")]
    [InlineData("component")]
    [InlineData("overflow")]
    [InlineData("wrong_type")]
    public void MalformedTime_PreservesStaticFieldAndSMatrix(string failure)
    {
        var root = JsonNode.Parse(Fixture)!;
        var field = root["field"]!;
        switch (failure)
        {
            case "absent": field.AsObject().Remove("frames_f16"); break;
            case "dimensions": field["frames_f16"]![0] = "AAA="; break;
            case "nonfinite": field["frames_f16"]![0] = "AHwAfAB8AHwAfAB8AHwAfAB8"; break;
            case "times": field["frame_times"] = new JsonArray(0); break;
            case "order": field["frame_times"]![1] = 0; break;
            case "unit": field.AsObject().Remove("frame_time_unit"); break;
            case "component": field["snapshot_component"] = "Ex"; break;
            case "wrong_type": field["frames_f16"] = 42; break;
            case "overflow":
                while (field["frames_f16"]!.AsArray().Count < 49)
                    field["frames_f16"]!.AsArray().Add(field["frames_f16"]![0]!.DeepClone());
                break;
        }
        var result = Tidy3dFieldPipelineTests.Parse(root.ToJsonString());
        var baseline = Tidy3dFieldPipelineTests.Parse(Fixture);
        result.Success.ShouldBeTrue();
        result.FieldError.ShouldBeNull();
        var actual = result.Field.ShouldNotBeNull();
        actual.Frames.ShouldBeEmpty();
        actual.FrameTimes.ShouldBeEmpty();
        actual.Intensity.ShouldBeEquivalentTo(baseline.Field!.Intensity);
        actual.PortPower.ShouldBe(baseline.Field.PortPower);
        result.Entries.ShouldBeEquivalentTo(baseline.Entries);
    }
}

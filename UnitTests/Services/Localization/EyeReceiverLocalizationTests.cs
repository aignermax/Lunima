using System.Globalization;
using System.Text.Json;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Analysis.EyeDiagram;
using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.LightCalculation.Photodetection;
using OxyPlot.Axes;
using Shouldly;
using Xunit;

namespace UnitTests.Services.Localization;

/// <summary>Checks receiver display translations without changing machine-facing data.</summary>
[Collection("LocalizationSingleton")]
public class EyeReceiverLocalizationTests
{
    [Theory]
    [InlineData("en", "Received power", "none", "Custom")]
    [InlineData("de", "Empfangsleistung", "keines", "Benutzerdefiniert")]
    [InlineData("es", "Potencia recibida", "ninguno", "Personalizado")]
    [InlineData("ja", "受信電力", "なし", "カスタム")]
    [InlineData("zh-Hans", "接收功率", "无", "自定义")]
    public void ReceiverCopyUsesDisplayLanguageAndPreservesSource(
        string language, string power, string none, string custom)
    {
        var loc = LocalizationService.Instance;
        var previous = loc.ActiveLanguageCode;
        try
        {
            loc.SetLanguage(language);
            var detector = new PhotodetectorDescription(0.8, 10, -20, 25e9, 1e-12, 1550,
                "custom", "Measured receiver A");
            var noise = new NoiseModel { Detector = detector, RinDbPerHz = double.NegativeInfinity };
            var receiver = new EyeReceiverAssumptions(Guid.NewGuid(), 0.0005, 0.001, noise);
            var names = new Dictionary<Guid, string> { [receiver.PinId] = "Receiver A" };
            var text = EyeReceiverFormatter.Format(receiver, names);
            text.ShouldContain(power);
            text.ShouldContain(none);
            text.ShouldContain(custom + ": Measured receiver A");
            text.ShouldContain(0.001.ToString("E3", CultureInfo.GetCultureInfo(language)) + " W");
            text.ShouldNotContain("Analysis.Eye.");
            text.Split(Environment.NewLine).Length.ShouldBe(6);
            EyeDiagramPlotBuilder.CreateEmptyPlotModel().Axes.Single(a => a.Position == AxisPosition.Left)
                .Title.ShouldBe(power + " (W)");
            JsonSerializer.Serialize(detector).ShouldContain("\"responsivityAmpsPerWatt\":0.8");
            detector.Provenance.ShouldBe("custom");
            foreach (var provenance in new[] { "generic", "literature", "foundry", "custom" })
                LocalizationResourceLoader.Load(language).ContainsKey("Analysis.Eye.Receiver.Provenance." + provenance).ShouldBeTrue();
            var finite = receiver with { Noise = new NoiseModel { Detector = detector, RinDbPerHz = -145 } };
            EyeReceiverFormatter.Format(finite, names)
                .ShouldContain((-145.0).ToString("F2", CultureInfo.GetCultureInfo(language)) + " dB/Hz");
            EyeReceiverFormatter.Format(null, names).ShouldBeEmpty();
        }
        finally { loc.SetLanguage(previous); }
    }
}

using System.Globalization;
using CAP_Core.Analysis.EyeDiagram;
using CAP.Avalonia.Services.Localization;

namespace CAP.Avalonia.ViewModels.Analysis.EyeDiagram;

/// <summary>Formats the assumptions of a completed run rather than the mutable editor state.</summary>
internal static class EyeReceiverFormatter
{
    internal static string Format(EyeReceiverAssumptions? receiver, IReadOnlyDictionary<Guid, string> names)
    {
        if (receiver == null) return "";
        var loc = LocalizationService.Instance;
        var culture = CultureInfo.GetCultureInfo(loc.ActiveLanguageCode);
        string Text(string key, params object[] args) =>
            string.Format(culture, loc.Translate("Analysis.Eye.Receiver." + key), args);
        var noise = receiver.Noise;
        var detector = noise.Detector!;
        var name = names.GetValueOrDefault(receiver.PinId) ?? receiver.PinId.ToString();
        var rin = double.IsFinite(noise.RinDbPerHz)
            ? noise.RinDbPerHz.ToString("F2", culture) + " dB/Hz" : Text("None");
        return string.Join(Environment.NewLine,
            Text("Receiver", name, Text("Provenance." + detector.Provenance), detector.Source),
            Text("Power", receiver.MeanPowerWatts, receiver.PeakPowerWatts),
            Text("Detector", detector.ResponsivityAmpsPerWatt, detector.DarkCurrentNa),
            Text("Bandwidth", noise.BandwidthHz / 1e9, noise.TemperatureKelvin, noise.LoadResistanceOhm),
            Text("Rin", rin), Text("Estimate"));
    }
}

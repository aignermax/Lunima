using System.Globalization;
using CAP_Core.Analysis.EyeDiagram;

namespace CAP.Avalonia.ViewModels.Analysis.EyeDiagram;

/// <summary>Formats the assumptions of a completed run rather than the mutable editor state.</summary>
internal static class EyeReceiverFormatter
{
    internal static string Format(EyeReceiverAssumptions? receiver, IReadOnlyDictionary<Guid, string> names)
    {
        if (receiver == null) return "";
        var noise = receiver.Noise;
        var detector = noise.Detector!;
        var name = names.GetValueOrDefault(receiver.PinId) ?? receiver.PinId.ToString();
        var rin = double.IsFinite(noise.RinDbPerHz)
            ? noise.RinDbPerHz.ToString("F2", CultureInfo.InvariantCulture) + " dB/Hz" : "none";
        return string.Join(Environment.NewLine,
            $"Receiver: {name} | {detector.Provenance}: {detector.Source}",
            FormattableString.Invariant($"Received power: mean {receiver.MeanPowerWatts:E3} W | peak {receiver.PeakPowerWatts:E3} W"),
            FormattableString.Invariant($"Responsivity {detector.ResponsivityAmpsPerWatt:G4} A/W | dark current {detector.DarkCurrentNa:G4} nA"),
            FormattableString.Invariant($"Bandwidth {noise.BandwidthHz / 1e9:G4} GHz (0.75 x bit rate) | {noise.TemperatureKelvin:G4} K | {noise.LoadResistanceOhm:G4} ohm"),
            $"Effective receiver RIN: {rin} | independent lasers; waveform-weighted",
            "Gaussian direct-detection estimate; captured receiver assumptions.");
    }
}

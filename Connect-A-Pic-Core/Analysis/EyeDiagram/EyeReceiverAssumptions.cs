namespace CAP_Core.Analysis.EyeDiagram;

/// <summary>Absolute received waveform powers and the detector/noise assumptions used by eye analysis.</summary>
public sealed record EyeReceiverAssumptions(Guid PinId, double MeanPowerWatts, double PeakPowerWatts, NoiseModel Noise);

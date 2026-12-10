using System.Text.Json.Serialization;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Analysis;

/// <summary>Output powers with explicit absolute-unit JSON names, alongside legacy normalized fields.</summary>
public sealed record AbsoluteOutputReport(
    string Component,
    string Name,
    string Kind,
    double Power,
    double PowerDb,
    [property: JsonPropertyName("powerMw")] double? PowerMw,
    [property: JsonPropertyName("powerDbm")] double? PowerDbm,
    double? TransmissionDb,
    double? PhaseRad);

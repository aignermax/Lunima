using CAP_Core.LightCalculation.Photodetection;

namespace CAP_Core.Analysis.PowerBudget;

/// <summary>One explicitly qualified loss contribution; unqualified models remain generic.</summary>
public sealed record PowerBudgetLoss(string Kind, string Element, Guid ElementId,
    double LossDb, string SourceLabel, string Source);

/// <summary>An optical receiver input with its operating assumptions.</summary>
public sealed record PowerBudgetDetector(Guid FlowId, string Name, PhotodetectorDescription Description);

/// <summary>Chiplet link losses remain inspectable even when the design has no receiver.</summary>
public sealed record PowerBudgetLink(int WavelengthNm, PowerBudgetLoss Contribution);

/// <summary>A single simple optical path, before interference with other paths.</summary>
public sealed record PowerBudgetPath(string Id, string Source, string Detector, int WavelengthNm,
    double LaunchPowerDbm, double TotalLossDb, double ReceivedPowerDbm,
    PhotodetectorDescription Sensitivity, double MarginDb, string Status,
    IReadOnlyList<PowerBudgetLoss> Breakdown);

/// <summary>Path budget results; an empty report cannot establish a passing design.</summary>
public sealed record PowerBudgetReport(double RequiredMarginDb, double MinimumTransmission,
    IReadOnlyList<PowerBudgetPath> Paths, PowerBudgetPath? WeakestPath, IReadOnlyList<string> Warnings,
    IReadOnlyList<PowerBudgetLink> LinkBreakdown)
{
    /// <summary>Identifies the calculation's scope independently of its warnings.</summary>
    public string Method => "simple-path; no coherent interference or repeated round trips";
}

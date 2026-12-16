using CAP_Core.Analysis.PowerBudget;
using CAP_Core.LightCalculation.Photodetection;

namespace CAP_Core.Analysis.LinkAnalysis;

/// <summary>One optical receiver of the design with its simulated absolute input.</summary>
/// <param name="Name">Receiver component identifier, matching the power-budget detector name.</param>
/// <param name="Detector">Responsivity, dark current and stated sensitivity of the receiver.</param>
/// <param name="ReceivedPowerWatts">Coherent CW power reaching the receiver, taken as the mark level, in W.</param>
/// <param name="RinDbPerHz">Effective laser RIN at this receiver in dB/Hz (−∞ without RIN).</param>
public sealed record LinkReceiverInput(string Name, PhotodetectorDescription Detector,
    double ReceivedPowerWatts, double RinDbPerHz);

/// <summary>A transient eye result (Eye/BER tab) to combine with the link budget.</summary>
/// <param name="QFactor">Measured Q at the optimal sampling instant.</param>
/// <param name="Ber">Estimated BER of the eye.</param>
/// <param name="BitRateHz">Bit rate the eye was simulated at.</param>
public sealed record MeasuredEye(double QFactor, double Ber, double BitRateHz);

/// <summary>Detached input of <see cref="LinkAnalyzer"/>.</summary>
/// <param name="Lasers">Datasheets of the enabled sources.</param>
/// <param name="Receivers">Receivers with their simulated received power and RIN.</param>
/// <param name="Budget">Simple-path power budget providing the itemized loss breakdown.</param>
/// <param name="Assumptions">Bit rate, target BER, margin and energy assumptions.</param>
/// <param name="Eye">Optional transient eye result.</param>
public sealed record LinkAnalysisInput(IReadOnlyList<LaserDatasheet> Lasers,
    IReadOnlyList<LinkReceiverInput> Receivers, PowerBudgetReport Budget,
    LinkAssumptions Assumptions, MeasuredEye? Eye = null);

/// <summary>
/// Link result at one receiver. Values that do not exist (no light, RIN-limited receiver,
/// no laser RIN) are null rather than infinite. <see cref="ExtinctionPenaltyDb"/> is the extra
/// received power the finite extinction ratio costs against an ideal space level of zero.
/// </summary>
public sealed record LinkReceiverResult(
    string Receiver,
    double LaunchPowerDbm,
    double? LinkLossDb,
    double? ReceivedPowerDbm,
    double SensitivityDbm,
    double? SensitivityMarginDb,
    double QFactor,
    double Ber,
    double? RequiredReceivedPowerDbm,
    double? TargetBerMarginDb,
    double? RequiredLaunchPowerDbm,
    double? RinDbPerHz,
    PhotodetectorDescription Detector,
    LinkEnergyBudget Energy,
    string Status,
    IReadOnlyList<PowerBudgetPath> Paths,
    double? ExtinctionPenaltyDb);

/// <summary>Whole-link verdict: one row per receiver, the weakest one drives the summary.</summary>
public sealed record LinkAnalysisReport(
    LinkAssumptions Assumptions,
    double TargetQFactor,
    IReadOnlyList<LaserDatasheet> Lasers,
    IReadOnlyList<LinkReceiverResult> Receivers,
    LinkReceiverResult? WeakestReceiver,
    MeasuredEye? Eye,
    double SummaryBer,
    string Status,
    IReadOnlyList<string> Warnings)
{
    /// <summary>Calculation scope, independent of the warnings.</summary>
    public string Method { get; init; } = "coherent linear CW simulation as mark level; on-off keying with the " +
        "space level at mark / extinction ratio, no ISI; Gaussian shot, thermal (50 ohm Johnson), dark-current " +
        "and RIN noise on both levels";

    /// <summary>True when every receiver closes with margin and no eye result contradicts it.</summary>
    public bool Passes => Status == LinkAnalyzer.PassStatus;
}

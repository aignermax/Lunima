using System.Globalization;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using CAP.Avalonia.Services.Localization;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

/// <summary>Formats a run estimate and its memory verdict for the FDTD dialog.</summary>
public static class FdtdRunEstimateText
{
    private const double BytesPerMegabyte = 1024.0 * 1024.0;
    private const double BytesPerGigabyte = BytesPerMegabyte * 1024.0;
    private const int PercentScale = 100;

    /// <summary>"Estimate (3D, 32 px/µm, 8 cores): ~1 h 12 min run time, ~3.4 GB memory."</summary>
    public static string Describe(FdtdRunEstimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        return string.Format(CultureInfo.CurrentCulture,
            LocalizationService.Instance.Translate("CompSettings.RunEstimate"),
            FdtdDimensionalityTag.For(estimate.Dimensionality), estimate.Resolution, estimate.Ranks,
            FormatDuration(estimate.Duration), FormatBytes(estimate.MemoryBytes));
    }

    /// <summary>"20 px/µm · 2 cores": the mesh resolution and solver processes of a run.</summary>
    public static string Resolution(FdtdRunEstimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        return string.Format(CultureInfo.CurrentCulture,
            LocalizationService.Instance.Translate("FdtdWindow.ResolutionValue"), estimate.Resolution, estimate.Ranks);
    }

    /// <summary>
    /// What the run's accuracy is: for 3D the resolution and the expected deviation from the
    /// converged value, for 2D that it is an approximation.
    /// </summary>
    public static string Accuracy(FdtdRunEstimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        return estimate.Dimensionality == FdtdDimensionality.ThreeD
            ? string.Format(CultureInfo.CurrentCulture, LocalizationService.Instance.Translate("CompSettings.RunAccuracy3D"),
                estimate.Resolution, FdtdResolutionPolicy.ThreeDExpectedDeviationPercent)
            : LocalizationService.Instance.Translate("CompSettings.RunAccuracy2D");
    }

    /// <summary>The note for <paramref name="verdict"/>, empty when the run comfortably fits.</summary>
    public static string Warning(FdtdRunEstimate estimate, FdtdMemoryVerdict verdict, long availableBytes)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        var share = availableBytes > 0 ? (int)Math.Round(PercentScale * (double)estimate.MemoryBytes / availableBytes) : 0;
        return verdict switch
        {
            FdtdMemoryVerdict.Tight => string.Format(CultureInfo.CurrentCulture,
                LocalizationService.Instance.Translate("CompSettings.RunEstimateTight"),
                share, FormatBytes(availableBytes, approximate: false)),
            FdtdMemoryVerdict.Exceeds => string.Format(CultureInfo.CurrentCulture,
                LocalizationService.Instance.Translate("CompSettings.RunEstimateExceeds"),
                FormatBytes(estimate.MemoryBytes), FormatBytes(availableBytes, approximate: false)),
            _ => string.Empty,
        };
    }

    /// <summary>"under 1 min", "~12 min" or "~1 h 12 min".</summary>
    public static string FormatDuration(TimeSpan duration)
    {
        if (duration < TimeSpan.FromMinutes(1))
            return LocalizationService.Instance.Translate("CompSettings.RunEstimateUnderMinute");
        var minutes = (int)Math.Round(duration.TotalMinutes);
        return minutes < 60
            ? string.Format(CultureInfo.InvariantCulture, "~{0} min", minutes)
            : string.Format(CultureInfo.InvariantCulture, "~{0} h {1} min", minutes / 60, minutes % 60);
    }

    /// <summary>"~350 MB" below a gigabyte, otherwise "~3.4 GB"; without "~" for a measured size.</summary>
    public static string FormatBytes(long bytes, bool approximate = true)
    {
        var prefix = approximate ? "~" : string.Empty;
        return bytes < BytesPerGigabyte
            ? string.Format(CultureInfo.CurrentCulture, "{0}{1:0} MB", prefix, bytes / BytesPerMegabyte)
            : string.Format(CultureInfo.CurrentCulture, "{0}{1:0.0} GB", prefix, bytes / BytesPerGigabyte);
    }
}

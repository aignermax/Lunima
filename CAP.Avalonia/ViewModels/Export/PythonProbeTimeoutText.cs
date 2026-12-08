using System.Globalization;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Export.Contracts;

namespace CAP.Avalonia.ViewModels.Export;

/// <summary>
/// Localized text for an inconclusive package probe (issue #1654): Python answered, but the
/// package check ran past its deadline. Keeps the interpreter path and the deadline visible
/// so an expert can tell which interpreter was slow.
/// </summary>
public static class PythonProbeTimeoutText
{
    /// <summary>Formats <paramref name="timeout"/> in the active UI language.</summary>
    public static string Format(PythonProbeTimeout timeout) => string.Format(
        CultureInfo.CurrentCulture,
        LocalizationService.Instance.Translate("Export.Status.ProbeTimedOut"),
        timeout.ModuleName, timeout.PythonPath,
        timeout.Timeout.TotalSeconds.ToString("g", CultureInfo.CurrentCulture));

    /// <summary>Localized text for a timeout exception, falling back to its English message.</summary>
    public static string Format(TimeoutException error) =>
        error is PythonProbeTimeoutException probe ? Format(probe.Timeout) : error.Message;
}

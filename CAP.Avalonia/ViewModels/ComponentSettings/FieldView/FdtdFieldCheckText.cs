using System.Globalization;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Solvers.Fdtd.FieldView;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FieldView;

/// <summary>Localized sentences for the field view's physics check.</summary>
public static class FdtdFieldCheckText
{
    private const double NanometresPerMicrometre = 1000;

    /// <summary>"Physics check at 1550 nm: … from the field 80.5 % vs |S21|² 80.5 % — agrees."</summary>
    public static string Describe(FdtdFieldPowerCheckResult check)
    {
        ArgumentNullException.ThrowIfNull(check);
        var key = check.Agrees ? "FieldView.CheckAgrees" : "FieldView.CheckDiffers";
        return string.Format(CultureInfo.CurrentCulture, Translate(key),
            check.WavelengthUm * NanometresPerMicrometre, check.OutputPort,
            check.FieldTransmission, check.SMatrixTransmission, check.Tolerance, check.Deviation);
    }

    /// <summary>"19 % of the light reaching o2 is not in the fundamental mode …"</summary>
    public static string NonFundamental(FdtdFieldPowerCheckResult check)
    {
        ArgumentNullException.ThrowIfNull(check);
        return string.Format(CultureInfo.CurrentCulture, Translate("FieldView.NonFundamental"),
            check.NonFundamentalShare, check.OutputPort, check.TotalTransmission);
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}

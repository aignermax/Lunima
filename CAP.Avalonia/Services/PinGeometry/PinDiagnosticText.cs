using System.Globalization;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Solvers.Fdtd.PinGeometry;

namespace CAP.Avalonia.Services.PinGeometry;

/// <summary>Localizes shared pin diagnostics at the UI boundary.</summary>
public static class PinDiagnosticText
{
    /// <summary>Formats a pin diagnostic using the active UI language.</summary>
    public static string Format(PinGeometryDiagnostic diagnostic) => string.Format(
        CultureInfo.GetCultureInfo(LocalizationService.Instance.ActiveLanguageCode),
        LocalizationService.Instance.Translate("PinGeometry." + diagnostic.Code),
        diagnostic.PinName, diagnostic.DistanceUm, diagnostic.DeclaredWidthUm, diagnostic.MeasuredWidthUm);
}

using System.Globalization;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Solvers.Fdtd;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

/// <summary>Localizes geometry assumptions at the presentation boundary and retains them beside run status.</summary>
internal static class FdtdGeometryWarningText
{
    internal static string Format(FdtdPortWidthWarning warning) => string.Format(
        CultureInfo.GetCultureInfo(LocalizationService.Instance.ActiveLanguageCode),
        LocalizationService.Instance.Translate("CompSettings.FdtdPortWidthFallback"),
        warning.PortName, warning.FallbackWidthUm);

    internal static string Append(FdtdSMatrixRequest request, string status) =>
        request.GeometryWarnings.Count == 0 && request.PinDiagnostics.Count == 0
            ? status
            : status + "\n" + string.Join("\n", request.GeometryWarnings.Select(Format)
                .Concat(request.PinDiagnostics.Select(Services.PinGeometry.PinDiagnosticText.Format)));
}

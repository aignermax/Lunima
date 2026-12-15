namespace CAP_Core.Solvers.Fdtd.PinGeometry;

/// <summary>Machine-readable pin validation result; distances and widths use µm.</summary>
public sealed record PinGeometryDiagnostic(string PinName, string Code, bool IsError,
    double? DistanceUm = null, double? DeclaredWidthUm = null, double? MeasuredWidthUm = null);

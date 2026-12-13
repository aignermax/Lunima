namespace CAP_Core.Solvers.Fdtd;

/// <summary>A port whose width could not be resolved from its declared width or connected core geometry.</summary>
/// <param name="PortName">Exact mapped port name used by the solver.</param>
/// <param name="FallbackWidthUm">Numeric width assumed for this port, in micrometers.</param>
public sealed record FdtdPortWidthWarning(string PortName, double FallbackWidthUm);

namespace CAP_Core.Solvers.Fdtd.Setup;

/// <summary>Plane dimensions and launch unit vector in xyz; monitors have zero direction.</summary>
public sealed record FdtdSetupPlane(double[] Center, double[] Size, string Port, double[] Direction);

/// <summary>Localizable geometric plausibility hint associated with a port.</summary>
public sealed record FdtdSetupHint(string Port, string Kind);

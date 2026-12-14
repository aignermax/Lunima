namespace CAP_Core.Routing;

/// <summary>
/// A physical reference point for the routing cell lattice, independent of its allocated bounds.
/// </summary>
public sealed record RoutingGridOrigin(double X, double Y);

namespace CAP_Core.Components.Core;

/// <summary>Validated source and unrotated geometry owned by one placed instance.</summary>
public sealed record ComponentSource(string Code, string Backend, double WidthUm, double HeightUm,
    IReadOnlyList<ComponentSourcePin> Pins);

/// <summary>One source port in component-local, Y-down coordinates.</summary>
public sealed record ComponentSourcePin(string Name, double XUm, double YUm, double AngleDegrees,
    double? WidthUm, int? Layer);

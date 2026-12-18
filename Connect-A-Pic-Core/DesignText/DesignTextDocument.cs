using System;
using System.Collections.Generic;

namespace CAP_Core.DesignText;

/// <summary>
/// The declarative text form of one visible design level: named instances with their
/// placement and parameters, and the waveguide connections between their ports. Close to
/// gdsfactory's YAML netlist (instances / placements / routes) so the text reads familiar.
/// </summary>
/// <param name="Instances">Placed components, in document order.</param>
/// <param name="Connections">Waveguide connections between instance ports, in document order.</param>
public sealed record DesignTextDocument(
    IReadOnlyList<DesignTextInstance> Instances,
    IReadOnlyList<DesignTextConnection> Connections)
{
    /// <summary>A document without instances or connections.</summary>
    public static DesignTextDocument Empty { get; } = new(Array.Empty<DesignTextInstance>(), Array.Empty<DesignTextConnection>());
}

/// <summary>One placed component of the design text.</summary>
/// <param name="Name">Stable, readable instance name (unique within the document).</param>
/// <param name="Component">Component template name as shown in the library.</param>
/// <param name="Pdk">PDK the template comes from; null when unknown.</param>
/// <param name="X">Left edge of the placed bounding box in µm.</param>
/// <param name="Y">Top edge of the placed bounding box in µm (Y grows downward, as on the canvas).</param>
/// <param name="Rotation">Rotation in degrees, counter-clockwise quarter turns as on the canvas.</param>
/// <param name="Settings">Parameter values by slider number.</param>
/// <param name="Line">1-based source line of the instance entry; 0 when generated from the canvas.</param>
/// <param name="PlacementLine">1-based source line of the placement entry; 0 when generated.</param>
public sealed record DesignTextInstance(
    string Name,
    string Component,
    string? Pdk,
    double X,
    double Y,
    double Rotation,
    IReadOnlyDictionary<int, double> Settings,
    int Line = 0,
    int PlacementLine = 0);

/// <summary>An instance port reference written as <c>instance,port</c>.</summary>
/// <param name="Instance">Instance name.</param>
/// <param name="Port">Pin name on that instance.</param>
public readonly record struct DesignTextPort(string Instance, string Port)
{
    /// <summary>Text form used in the document.</summary>
    public override string ToString() => $"{Instance},{Port}";
}

/// <summary>One waveguide connection of the design text.</summary>
/// <param name="From">Start port.</param>
/// <param name="To">End port.</param>
/// <param name="BendRadius">Minimum bend radius in µm; null keeps the default.</param>
/// <param name="Frozen">True for a frozen (hand-drawn or imported) route.</param>
/// <param name="Waypoints">Frozen-route corner points in µm; empty for routed connections.</param>
/// <param name="Line">1-based source line of the entry; 0 when generated.</param>
public sealed record DesignTextConnection(
    DesignTextPort From,
    DesignTextPort To,
    double? BendRadius,
    bool Frozen,
    IReadOnlyList<(double X, double Y)> Waypoints,
    int Line = 0)
{
    /// <summary>Order-independent identity of the connection (a,b equals b,a).</summary>
    public DesignTextConnectionKey Key => DesignTextConnectionKey.Of(From, To);
}

/// <summary>Order-independent identity of a connection between two ports.</summary>
/// <param name="First">Lexicographically smaller port.</param>
/// <param name="Second">Lexicographically larger port.</param>
public readonly record struct DesignTextConnectionKey(DesignTextPort First, DesignTextPort Second)
{
    /// <summary>Builds the key with a canonical port order.</summary>
    public static DesignTextConnectionKey Of(DesignTextPort a, DesignTextPort b) =>
        string.CompareOrdinal(a.ToString(), b.ToString()) <= 0 ? new(a, b) : new(b, a);
}

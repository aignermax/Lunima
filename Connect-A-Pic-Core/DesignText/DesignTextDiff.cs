using System;
using System.Collections.Generic;
using System.Linq;

namespace CAP_Core.DesignText;

/// <summary>What changed on one instance that exists on both sides.</summary>
/// <param name="Current">The instance as the design has it.</param>
/// <param name="Desired">The instance as the text wants it.</param>
/// <param name="Moved">True when x or y differ.</param>
/// <param name="Rotated">True when the rotation differs.</param>
/// <param name="Settings">Parameter values that differ, by slider number.</param>
public sealed record DesignTextInstanceChange(
    DesignTextInstance Current, DesignTextInstance Desired, bool Moved, bool Rotated, IReadOnlyDictionary<int, double> Settings);

/// <summary>The edits that turn the current design text into the desired one.</summary>
public sealed record DesignTextChangeSet(
    IReadOnlyList<DesignTextConnection> RemovedConnections,
    IReadOnlyList<DesignTextInstance> RemovedInstances,
    IReadOnlyList<DesignTextInstance> AddedInstances,
    IReadOnlyList<DesignTextInstanceChange> ChangedInstances,
    IReadOnlyList<DesignTextConnection> ChangedBendRadii,
    IReadOnlyList<DesignTextConnection> AddedConnections,
    IReadOnlyList<DesignTextDiagnostic> Errors)
{
    /// <summary>Number of individual edits (each move, rotation, parameter, add, remove counts once).</summary>
    public int Count => RemovedConnections.Count + RemovedInstances.Count + AddedInstances.Count
        + ChangedInstances.Sum(c => (c.Moved ? 1 : 0) + (c.Rotated ? 1 : 0) + c.Settings.Count)
        + ChangedBendRadii.Count + AddedConnections.Count;

    /// <summary>True when the text matches the design.</summary>
    public bool IsEmpty => Count == 0;
}

/// <summary>
/// Compares two design-text documents by instance name and connection endpoints. Values that
/// round to the same written number count as equal, so regenerating the text never creates edits.
/// </summary>
public static class DesignTextDiff
{
    /// <summary>Half of the last written decimal: differences below it are formatting noise.</summary>
    public const double Tolerance = 0.5e-6;

    /// <summary>Computes the edits from <paramref name="current"/> to <paramref name="desired"/>.</summary>
    public static DesignTextChangeSet Compute(DesignTextDocument current, DesignTextDocument desired)
    {
        var errors = new List<DesignTextDiagnostic>();
        var currentByName = current.Instances.ToDictionary(i => i.Name, StringComparer.Ordinal);
        var desiredNames = desired.Instances.Select(i => i.Name).ToHashSet(StringComparer.Ordinal);
        var removed = current.Instances.Where(i => !desiredNames.Contains(i.Name)).ToList();
        var added = new List<DesignTextInstance>();
        var changed = new List<DesignTextInstanceChange>();
        foreach (var want in desired.Instances)
        {
            if (!currentByName.TryGetValue(want.Name, out var have))
                added.Add(want);
            else if (CompareInstance(have, want, errors) is { } change)
                changed.Add(change);
        }

        var (removedConnections, changedRadii, addedConnections) = CompareConnections(current, desired, errors);
        return new DesignTextChangeSet(removedConnections, removed, added, changed, changedRadii, addedConnections, errors);
    }

    /// <summary>True when two lengths or angles are equal as written.</summary>
    public static bool Same(double a, double b) => Math.Abs(a - b) <= Tolerance;

    private static DesignTextInstanceChange? CompareInstance(DesignTextInstance have, DesignTextInstance want, List<DesignTextDiagnostic> errors)
    {
        if (!string.Equals(have.Component, want.Component, StringComparison.Ordinal)
            || want.Pdk != null && have.Pdk != null && !string.Equals(have.Pdk, want.Pdk, StringComparison.Ordinal))
        {
            errors.Add(DesignTextDiagnostic.Error(want.Line, DesignTextMessages.ComponentChanged, want.Name));
            return null;
        }
        var moved = !Same(have.X, want.X) || !Same(have.Y, want.Y);
        var rotated = !Same(Normalize(have.Rotation), Normalize(want.Rotation));
        var settings = want.Settings
            .Where(s => !have.Settings.TryGetValue(s.Key, out var old) || !Same(old, s.Value))
            .ToDictionary(s => s.Key, s => s.Value);
        return moved || rotated || settings.Count > 0 ? new DesignTextInstanceChange(have, want, moved, rotated, settings) : null;
    }

    private static (List<DesignTextConnection>, List<DesignTextConnection>, List<DesignTextConnection>) CompareConnections(
        DesignTextDocument current, DesignTextDocument desired, List<DesignTextDiagnostic> errors)
    {
        var currentByKey = current.Connections.GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First());
        var desiredKeys = desired.Connections.Select(c => c.Key).ToHashSet();
        var removed = current.Connections.Where(c => !desiredKeys.Contains(c.Key)).ToList();
        var radii = new List<DesignTextConnection>();
        var added = new List<DesignTextConnection>();
        foreach (var want in desired.Connections)
        {
            if (!currentByKey.TryGetValue(want.Key, out var have))
            {
                if (want.Frozen)
                    errors.Add(DesignTextDiagnostic.Error(want.Line, DesignTextMessages.FrozenEdited, want.Key.First.ToString()));
                added.Add(want);
                continue;
            }
            if (FrozenGeometryDiffers(have, want))
                errors.Add(DesignTextDiagnostic.Error(want.Line, DesignTextMessages.FrozenEdited, want.Key.First.ToString()));
            else if (want.BendRadius is double radius && (have.BendRadius is not double old || !Same(old, radius)))
                radii.Add(want);
        }
        return (removed, radii, added);
    }

    private static bool FrozenGeometryDiffers(DesignTextConnection have, DesignTextConnection want)
    {
        if (have.Frozen != want.Frozen)
            return true;
        if (!want.Frozen || want.Waypoints.Count == 0)
            return false;
        return want.Waypoints.Count != have.Waypoints.Count
            || want.Waypoints.Zip(have.Waypoints).Any(p => !Same(p.First.X, p.Second.X) || !Same(p.First.Y, p.Second.Y));
    }

    /// <summary>Maps an angle to [0, 360).</summary>
    public static double Normalize(double degrees)
    {
        var value = degrees % 360;
        if (value < 0)
            value += 360;
        return Same(value, 360) ? 0 : value;
    }
}

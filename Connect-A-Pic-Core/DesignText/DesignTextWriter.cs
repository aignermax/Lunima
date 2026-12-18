using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CAP_Core.DesignText;

/// <summary>
/// Writes a <see cref="DesignTextDocument"/> as deterministic, diff-friendly YAML:
/// a <c>lunima</c> format-version key, then <c>instances</c>, <c>placements</c> and <c>routes</c>
/// sections, invariant-culture numbers.
/// </summary>
public static class DesignTextWriter
{
    /// <summary>Top-level key holding the format version of the text.</summary>
    public const string VersionKey = "lunima";

    /// <summary>The format version this build writes and reads.</summary>
    public const int FormatVersion = 1;

    /// <summary>Decimal places written for lengths and angles (1 pm resolution).</summary>
    public const int Decimals = 6;

    private static readonly Regex PlainPort = new("^[A-Za-z0-9_.\\-]+,[A-Za-z0-9_.\\-]+$", RegexOptions.Compiled);

    /// <summary>Writes the document.</summary>
    /// <param name="document">The design text to write.</param>
    /// <param name="notes">Optional comment lines placed under the header (e.g. what is not listed).</param>
    public static string Write(DesignTextDocument document, IEnumerable<string>? notes = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var sb = new StringBuilder();
        sb.Append("# Lunima design text. µm, Y down, rotation in 90° steps.\n");
        sb.Append("# Edit, then Ctrl+Enter (or Apply).\n");
        foreach (var note in notes ?? Enumerable.Empty<string>())
            sb.Append("# ").Append(note.Replace('\n', ' ')).Append('\n');
        sb.Append('\n').Append(VersionKey).Append(": ").Append(FormatVersion.ToString(CultureInfo.InvariantCulture)).Append('\n');
        AppendInstances(sb, document.Instances);
        AppendPlacements(sb, document.Instances);
        AppendRoutes(sb, document.Connections);
        return sb.ToString();
    }

    /// <summary>Formats a length or angle the way the document writes it.</summary>
    public static string FormatNumber(double value)
    {
        var rounded = Math.Round(value, Decimals);
        if (rounded == 0)
            rounded = 0; // no "-0"
        return rounded.ToString("0.######", CultureInfo.InvariantCulture);
    }

    private static void AppendInstances(StringBuilder sb, IReadOnlyList<DesignTextInstance> instances)
    {
        sb.Append('\n').Append(instances.Count == 0 ? "instances: {}\n" : "instances:\n");
        foreach (var instance in instances)
        {
            sb.Append("  ").Append(instance.Name).Append(":\n");
            sb.Append("    component: ").Append(Quote(instance.Component)).Append('\n');
            if (instance.Pdk is { Length: > 0 } pdk)
                sb.Append("    pdk: ").Append(Quote(pdk)).Append('\n');
            if (instance.Settings.Count > 0)
                sb.Append("    settings: {").Append(FormatSettings(instance.Settings)).Append("}\n");
        }
    }

    private static void AppendPlacements(StringBuilder sb, IReadOnlyList<DesignTextInstance> instances)
    {
        sb.Append('\n').Append(instances.Count == 0 ? "placements: {}\n" : "placements:\n");
        foreach (var instance in instances)
        {
            sb.Append("  ").Append(instance.Name)
              .Append(": {x: ").Append(FormatNumber(instance.X))
              .Append(", y: ").Append(FormatNumber(instance.Y))
              .Append(", rotation: ").Append(FormatNumber(instance.Rotation)).Append("}\n");
        }
    }

    private static void AppendRoutes(StringBuilder sb, IReadOnlyList<DesignTextConnection> connections)
    {
        sb.Append('\n').Append(connections.Count == 0 ? "routes: []\n" : "routes:\n");
        foreach (var connection in connections)
        {
            sb.Append("  - from: ").Append(FormatPort(connection.From)).Append('\n');
            sb.Append("    to: ").Append(FormatPort(connection.To)).Append('\n');
            if (connection.BendRadius is double radius)
                sb.Append("    bend_radius: ").Append(FormatNumber(radius)).Append('\n');
            if (!connection.Frozen)
                continue;
            sb.Append("    frozen: true\n");
            if (connection.Waypoints.Count > 0)
                sb.Append("    waypoints: [").Append(FormatWaypoints(connection.Waypoints)).Append("]\n");
        }
    }

    private static string FormatSettings(IReadOnlyDictionary<int, double> settings) =>
        string.Join(", ", settings.OrderBy(s => s.Key)
            .Select(s => $"{DesignTextSettings.KeyFor(s.Key)}: {FormatNumber(s.Value)}"));

    private static string FormatWaypoints(IReadOnlyList<(double X, double Y)> points) =>
        string.Join(", ", points.Select(p => $"[{FormatNumber(p.X)}, {FormatNumber(p.Y)}]"));

    private static string FormatPort(DesignTextPort port)
    {
        var text = port.ToString();
        return PlainPort.IsMatch(text) ? text : Quote(text);
    }

    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}

/// <summary>Naming of parameter (slider) keys in the <c>settings</c> map.</summary>
public static class DesignTextSettings
{
    /// <summary>Prefix of a slider key: <c>slider_0</c>, <c>slider_1</c>, …</summary>
    public const string SliderPrefix = "slider_";

    /// <summary>The settings key of a slider number.</summary>
    public static string KeyFor(int sliderNumber) => SliderPrefix + sliderNumber.ToString(CultureInfo.InvariantCulture);

    /// <summary>Parses a settings key back to its slider number.</summary>
    public static bool TryParseKey(string key, out int sliderNumber)
    {
        sliderNumber = -1;
        return key.StartsWith(SliderPrefix, StringComparison.Ordinal)
               && int.TryParse(key.AsSpan(SliderPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out sliderNumber);
    }
}

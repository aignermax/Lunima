using System;
using System.Collections.Generic;
using YamlDotNet.RepresentationModel;

namespace CAP_Core.DesignText;

/// <summary>Reads and checks the <c>routes</c> section of the design text.</summary>
internal static class DesignTextRouteParser
{
    /// <summary>Reads every route entry; malformed entries are reported and skipped.</summary>
    public static IEnumerable<DesignTextConnection> Read(DesignTextYamlReader reader, YamlNode node)
    {
        if (reader.Sequence(node, "routes (a list of from / to entries)") is not { } sequence)
            yield break;
        foreach (var entry in sequence.Children)
        {
            if (ReadEntry(reader, entry) is { } connection)
                yield return connection;
        }
    }

    /// <summary>Checks references to instances and that no port carries two connections.</summary>
    public static void Validate(DesignTextYamlReader reader, IReadOnlyList<DesignTextConnection> routes, ISet<string> instances)
    {
        var used = new HashSet<DesignTextPort>();
        foreach (var route in routes)
        {
            foreach (var port in new[] { route.From, route.To })
            {
                if (!instances.Contains(port.Instance))
                    reader.Errors.Add(DesignTextDiagnostic.Error(route.Line, DesignTextMessages.UnknownInstance, port.Instance));
                else if (!used.Add(port))
                    reader.Errors.Add(DesignTextDiagnostic.Error(route.Line, DesignTextMessages.PortUsedTwice, port.ToString()));
            }
        }
    }

    private static DesignTextConnection? ReadEntry(DesignTextYamlReader reader, YamlNode entry)
    {
        if (reader.Mapping(entry, "from / to / bend_radius") is not { } body)
            return null;
        DesignTextPort? from = null, to = null;
        double? radius = null;
        bool frozen = false;
        var waypoints = new List<(double X, double Y)>();
        foreach (var (key, keyNode, value) in reader.Entries(body))
        {
            switch (key)
            {
                case "from": from = ReadPort(reader, value); break;
                case "to": to = ReadPort(reader, value); break;
                case "bend_radius": radius = ReadRadius(reader, value); break;
                case "frozen": frozen = reader.Boolean(value, key) ?? false; break;
                case "waypoints": ReadWaypoints(reader, value, waypoints); break;
                default: reader.Error(keyNode, DesignTextMessages.UnknownKey, key); break;
            }
        }
        if (from is { } start && to is { } end)
            return new DesignTextConnection(start, end, radius, frozen, waypoints, DesignTextYamlReader.LineOf(entry));
        foreach (var field in new[] { "from", "to" })
        {
            if (!body.Children.ContainsKey(new YamlScalarNode(field)))
                reader.Error(entry, DesignTextMessages.Missing, field, "route");
        }
        return null;
    }

    private static DesignTextPort? ReadPort(DesignTextYamlReader reader, YamlNode node)
    {
        var text = reader.Scalar(node, "instance,port");
        if (text == null)
            return null;
        var comma = text.IndexOf(',');
        if (comma > 0 && comma < text.Length - 1)
            return new DesignTextPort(text[..comma].Trim(), text[(comma + 1)..].Trim());
        reader.Error(node, DesignTextMessages.BadPort, text);
        return null;
    }

    private static double? ReadRadius(DesignTextYamlReader reader, YamlNode node)
    {
        if (reader.Number(node, "bend_radius") is not double radius)
            return null;
        if (radius > 0)
            return radius;
        reader.Error(node, DesignTextMessages.BadBendRadius, radius);
        return null;
    }

    private static void ReadWaypoints(DesignTextYamlReader reader, YamlNode node, List<(double X, double Y)> points)
    {
        if (reader.Sequence(node, "waypoints ([[x, y], …])") is not { } sequence)
            return;
        foreach (var point in sequence.Children)
        {
            if (point is YamlSequenceNode { Children.Count: 2 } pair
                && reader.Number(pair.Children[0], "x") is double x && reader.Number(pair.Children[1], "y") is double y)
                points.Add((x, y));
            else if (point is not YamlSequenceNode { Children.Count: 2 })
                reader.Error(point, DesignTextMessages.Expected, "[x, y]");
        }
    }
}

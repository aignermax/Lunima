using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace CAP_Core.DesignText;

/// <summary>Result of parsing design text: a document when the text is valid, otherwise errors.</summary>
/// <param name="Document">The parsed document; null when <paramref name="Errors"/> is not empty.</param>
/// <param name="Errors">Syntax and structure errors with line numbers.</param>
public sealed record DesignTextParseResult(DesignTextDocument? Document, IReadOnlyList<DesignTextDiagnostic> Errors)
{
    /// <summary>True when the text parsed without errors.</summary>
    public bool IsValid => Document != null;
}

/// <summary>
/// Strict parser of the design-text YAML subset written by <see cref="DesignTextWriter"/>.
/// Unknown keys, wrong shapes, non-numbers and dangling references are errors with line numbers;
/// nothing is guessed. Checks that need the live design (templates, pins) happen when applying.
/// </summary>
public static class DesignTextParser
{
    private static readonly string[] InstanceKeys = { "component", "pdk", "settings" };
    private static readonly string[] PlacementKeys = { "x", "y", "rotation" };

    /// <summary>Parses design text.</summary>
    public static DesignTextParseResult Parse(string text)
    {
        var reader = new DesignTextYamlReader();
        var root = LoadRoot(text ?? "", reader);
        if (root == null)
            return Fail(reader);

        var instances = new Dictionary<string, (string Component, string? Pdk, Dictionary<int, double> Settings, int Line)>(StringComparer.Ordinal);
        var order = new List<string>();
        var placements = new Dictionary<string, (double X, double Y, double Rotation, int Line)>(StringComparer.Ordinal);
        var declaredPlacements = new HashSet<string>(StringComparer.Ordinal);
        var routes = new List<DesignTextConnection>();
        foreach (var (key, keyNode, value) in reader.Entries(root))
        {
            switch (key)
            {
                case "instances": ReadInstances(reader, value, instances, order); break;
                case "placements": ReadPlacements(reader, value, placements, declaredPlacements); break;
                case "routes": routes.AddRange(DesignTextRouteParser.Read(reader, value)); break;
                case DesignTextWriter.VersionKey: CheckVersion(reader, value); break;
                default: reader.Error(keyNode, DesignTextMessages.UnknownKey, key); break;
            }
        }

        var document = Assemble(reader, instances, order, placements, declaredPlacements, routes);
        return reader.Errors.Count > 0 ? Fail(reader) : new DesignTextParseResult(document, Array.Empty<DesignTextDiagnostic>());
    }

    /// <summary>
    /// YamlDotNet rejects a repeated key (a name written twice) while loading; that case gets the
    /// friendly "defined twice" message with the repeated name instead of the raw parser text.
    /// </summary>
    private static DesignTextDiagnostic SyntaxError(YamlException ex, string text)
    {
        var line = (int)ex.Start.Line;
        var message = ex.InnerException?.Message ?? ex.Message;
        var lines = text.Split('\n');
        if (!message.Contains(DuplicateKeyMessage, StringComparison.Ordinal) || line < 1 || line > lines.Length)
            return DesignTextDiagnostic.Error(line, DesignTextMessages.Syntax, message);
        var name = lines[line - 1].Split(':')[0].Trim().TrimStart('-', ' ').Trim('"', '\'');
        // A repeated top-level key (two "lunima:" lines, two "routes:" sections) is no instance.
        var topLevel = lines[line - 1].Length > 0 && !char.IsWhiteSpace(lines[line - 1][0]);
        return DesignTextDiagnostic.Error(line, topLevel ? DesignTextMessages.DuplicateKey : DesignTextMessages.DuplicateInstance, name);
    }

    private const string DuplicateKeyMessage = "Duplicate key";

    /// <summary>
    /// The format version is optional (texts without it are version 1) but, when written, must be
    /// one this build reads: a newer text could mean something this parser would silently misread.
    /// </summary>
    private static void CheckVersion(DesignTextYamlReader reader, YamlNode node)
    {
        if (reader.Number(node, DesignTextWriter.VersionKey) is not double version)
            return;
        if (version != DesignTextWriter.FormatVersion)
            reader.Error(node, DesignTextMessages.UnsupportedVersion, ((YamlScalarNode)node).Value!, DesignTextWriter.FormatVersion);
    }

    private static YamlMappingNode? LoadRoot(string text, DesignTextYamlReader reader)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(text));
        }
        catch (YamlException ex)
        {
            reader.Errors.Add(SyntaxError(ex, text));
            return null;
        }
        if (stream.Documents.Count == 0)
            return new YamlMappingNode();
        return reader.Mapping(stream.Documents[0].RootNode, "instances / placements / routes");
    }

    private static void ReadInstances(DesignTextYamlReader reader, YamlNode node,
        Dictionary<string, (string, string?, Dictionary<int, double>, int)> instances, List<string> order)
    {
        if (reader.Mapping(node, "instances") is not { } mapping)
            return;
        foreach (var (name, keyNode, value) in reader.Entries(mapping))
        {
            if (ReadInstance(reader, name, keyNode, value) is { } instance)
            {
                instances[name] = instance;
                order.Add(name);
            }
        }
    }

    private static (string, string?, Dictionary<int, double>, int)? ReadInstance(
        DesignTextYamlReader reader, string name, YamlNode keyNode, YamlNode value)
    {
        if (reader.Mapping(value, "component / pdk / settings") is not { } body)
            return null;
        string? component = null, pdk = null;
        var settings = new Dictionary<int, double>();
        foreach (var (key, fieldNode, fieldValue) in reader.Entries(body))
        {
            switch (key)
            {
                case "component": component = reader.Scalar(fieldValue, key); break;
                case "pdk": pdk = reader.Scalar(fieldValue, key); break;
                case "settings": ReadSettings(reader, fieldValue, settings); break;
                default: reader.Error(fieldNode, DesignTextMessages.UnknownKey, key); break;
            }
        }
        if (component != null)
            return (component, pdk, settings, DesignTextYamlReader.LineOf(keyNode));
        reader.Error(keyNode, DesignTextMessages.Missing, InstanceKeys[0], name);
        return null;
    }

    private static void ReadSettings(DesignTextYamlReader reader, YamlNode node, Dictionary<int, double> settings)
    {
        if (reader.Mapping(node, "settings") is not { } mapping)
            return;
        foreach (var (key, keyNode, value) in reader.Entries(mapping))
        {
            if (!DesignTextSettings.TryParseKey(key, out var slider))
                reader.Error(keyNode, DesignTextMessages.BadSetting, key);
            else if (reader.Number(value, key) is double number)
                settings[slider] = number;
        }
    }

    private static void ReadPlacements(DesignTextYamlReader reader, YamlNode node,
        Dictionary<string, (double, double, double, int)> placements, HashSet<string> declared)
    {
        if (reader.Mapping(node, "placements") is not { } mapping)
            return;
        foreach (var (name, keyNode, value) in reader.Entries(mapping))
        {
            declared.Add(name);
            if (reader.Mapping(value, "x / y / rotation") is not { } body)
                continue;
            var fields = new Dictionary<string, double>(StringComparer.Ordinal);
            var written = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (key, fieldNode, fieldValue) in reader.Entries(body))
            {
                written.Add(key);
                if (!PlacementKeys.Contains(key))
                    reader.Error(fieldNode, DesignTextMessages.UnknownKey, key);
                else if (reader.Number(fieldValue, key) is double number)
                    fields[key] = number;
            }
            // A written but invalid x or y already has its own error; only an absent one is "missing".
            if (!written.Contains("x") || !written.Contains("y"))
                reader.Error(keyNode, DesignTextMessages.Missing, "x, y", name);
            if (!fields.ContainsKey("x") || !fields.ContainsKey("y"))
                continue;
            placements[name] = (fields["x"], fields["y"], fields.GetValueOrDefault("rotation"), DesignTextYamlReader.LineOf(keyNode));
        }
    }

    private static DesignTextDocument Assemble(DesignTextYamlReader reader,
        Dictionary<string, (string Component, string? Pdk, Dictionary<int, double> Settings, int Line)> instances,
        List<string> order, Dictionary<string, (double X, double Y, double Rotation, int Line)> placements,
        HashSet<string> declaredPlacements, List<DesignTextConnection> routes)
    {
        var result = new List<DesignTextInstance>();
        foreach (var name in order)
        {
            var instance = instances[name];
            if (!placements.TryGetValue(name, out var placement))
            {
                if (declaredPlacements.Contains(name))
                    continue;
                reader.Errors.Add(DesignTextDiagnostic.Error(instance.Line, DesignTextMessages.Missing, "placements", name));
                continue;
            }
            result.Add(new DesignTextInstance(name, instance.Component, instance.Pdk, placement.X, placement.Y,
                placement.Rotation, instance.Settings, instance.Line, placement.Line));
        }
        foreach (var (name, placement) in placements.Where(p => !instances.ContainsKey(p.Key)))
            reader.Errors.Add(DesignTextDiagnostic.Error(placement.Line, DesignTextMessages.PlacementWithoutInstance, name));
        DesignTextRouteParser.Validate(reader, routes, instances.Keys.ToHashSet(StringComparer.Ordinal));
        return new DesignTextDocument(result, routes);
    }

    private static DesignTextParseResult Fail(DesignTextYamlReader reader) =>
        new(null, reader.Errors.OrderBy(e => e.Line).ToList());
}

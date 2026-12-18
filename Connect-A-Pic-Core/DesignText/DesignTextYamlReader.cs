using System.Collections.Generic;
using System.Globalization;
using YamlDotNet.RepresentationModel;

namespace CAP_Core.DesignText;

/// <summary>
/// Shared strict readers over YamlDotNet nodes: every problem becomes a
/// <see cref="DesignTextDiagnostic"/> with the node's line instead of an exception.
/// </summary>
internal sealed class DesignTextYamlReader
{
    /// <summary>Diagnostics collected so far.</summary>
    public List<DesignTextDiagnostic> Errors { get; } = new();

    /// <summary>1-based line of a node.</summary>
    public static int LineOf(YamlNode node) => (int)node.Start.Line;

    /// <summary>Records an error.</summary>
    public void Error(YamlNode node, string key, params object[] args) =>
        Errors.Add(DesignTextDiagnostic.Error(LineOf(node), key, args));

    /// <summary>The node as a mapping, or an error naming what was expected.</summary>
    public YamlMappingNode? Mapping(YamlNode node, string expected)
    {
        if (node is YamlMappingNode mapping)
            return mapping;
        if (IsEmpty(node))
            return new YamlMappingNode();
        Error(node, DesignTextMessages.Expected, expected);
        return null;
    }

    /// <summary>The node as a sequence, or an error naming what was expected.</summary>
    public YamlSequenceNode? Sequence(YamlNode node, string expected)
    {
        if (node is YamlSequenceNode sequence)
            return sequence;
        if (IsEmpty(node))
            return new YamlSequenceNode();
        Error(node, DesignTextMessages.Expected, expected);
        return null;
    }

    /// <summary>The scalar text of a node, or an error.</summary>
    public string? Scalar(YamlNode node, string field)
    {
        if (node is YamlScalarNode { Value: { } value })
            return value;
        Error(node, DesignTextMessages.Expected, field);
        return null;
    }

    /// <summary>A finite invariant-culture number, or an error.</summary>
    public double? Number(YamlNode node, string field)
    {
        if (node is not YamlScalarNode { Value: { } text })
        {
            Error(node, DesignTextMessages.NotANumber, field, "");
            return null;
        }
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value))
            return value;
        Error(node, DesignTextMessages.NotANumber, field, text);
        return null;
    }

    /// <summary>A YAML boolean (<c>true</c>/<c>false</c>), or an error.</summary>
    public bool? Boolean(YamlNode node, string field)
    {
        var text = Scalar(node, field);
        if (text == null)
            return null;
        if (bool.TryParse(text, out var value))
            return value;
        Error(node, DesignTextMessages.Expected, field);
        return null;
    }

    /// <summary>Reads the entries of a mapping as (key text, key node, value node).</summary>
    public IEnumerable<(string Key, YamlNode KeyNode, YamlNode Value)> Entries(YamlMappingNode mapping)
    {
        foreach (var (keyNode, value) in mapping.Children)
        {
            if (keyNode is YamlScalarNode { Value: { } key })
                yield return (key, keyNode, value);
            else
                Error(keyNode, DesignTextMessages.Expected, "name");
        }
    }

    private static bool IsEmpty(YamlNode node) =>
        node is YamlScalarNode { Value: null or "" or "~" or "null" } scalar && scalar.Style == YamlDotNet.Core.ScalarStyle.Plain;
}

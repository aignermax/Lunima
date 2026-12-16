using System.Text;
using System.Text.RegularExpressions;
using CAP.Avalonia.Services.GdsFactoryExport.MixedBackend;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;
using CAP_Core.Export.NativeGds;
using CAP_Core.Routing.InterconnectRouting;
using CAP_Core.Routing.MetalRouting;

namespace CAP.Avalonia.Services.NativeGdsExport;

/// <summary>
/// An immutable copy of the design for the native export, taken on the UI thread. The export
/// service builds from it on a worker without touching any live design object.
/// </summary>
/// <param name="Design">The captured design.</param>
public sealed record NativeGdsSnapshot(NativeGdsCapturedDesign Design);

/// <summary>
/// Captures a <see cref="NativeGdsSnapshot"/> from the canvas. A component has real GDS when
/// its library template (or its own source override) carries the machine-generated
/// <c>nd.load_gds(filename="…", cellname="…")</c> raw code of a GDS import — the same
/// resolution the Nazca export's raw-code inlining uses.
/// </summary>
public static class NativeGdsSnapshotFactory
{
    private static readonly Regex LoadGdsRegex = new(
        @"load_gds\(\s*filename\s*=\s*""(?<path>(?:[^""\\]|\\.)*)""\s*,\s*cellname\s*=\s*""(?<cell>(?:[^""\\]|\\.)*)""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Captures the canvas state into immutable records. Must run on the thread that owns the
    /// canvas (the UI thread); the agent tool catalog and the menu command both call it there.
    /// </summary>
    /// <param name="canvas">The design canvas.</param>
    /// <param name="library">Loaded component templates (raw-code lookup); null exports every component as a placeholder.</param>
    /// <param name="interconnect">Global interconnect settings; null uses the defaults.</param>
    /// <param name="metal">Process metal routing spec; null uses <see cref="MetalRoutingSpec.Default"/>.</param>
    public static NativeGdsSnapshot Capture(
        DesignCanvasViewModel canvas, IEnumerable<ComponentTemplate>? library,
        InterconnectSettings? interconnect, MetalRoutingSpec? metal)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        var components = canvas.Components.Select(vm => vm.Component).ToList();
        var input = new NativeGdsDesignInput
        {
            Components = components,
            Connections = canvas.Connections.Select(vm => vm.Connection).ToList(),
            CanvasFrozenPaths = canvas.CanvasFrozenPaths.Select(vm => vm.Path).ToList(),
            Interconnect = interconnect?.Clone() ?? new InterconnectSettings(),
            Metal = metal ?? MetalRoutingSpec.Default,
            DieOutlines = DieOutlines(canvas, components),
            CompanionProvider = canvas.WaveguideCompanionSpecProvider,
            CellSources = ResolveCellSources(components, library),
        };
        return new NativeGdsSnapshot(NativeGdsDesignCapture.Capture(input));
    }

    /// <summary>The real-GDS source of every leaf component that has one.</summary>
    public static IReadOnlyDictionary<Component, GdsCellSource> ResolveCellSources(
        IReadOnlyList<Component> components, IEnumerable<ComponentTemplate>? library)
    {
        var templates = library?.ToList() ?? new List<ComponentTemplate>();
        var sources = new Dictionary<Component, GdsCellSource>();
        foreach (var component in NativeGdsDesignCapture.LeafComponents(components))
        {
            var template = InherentBackendClassifier.ResolveTemplate(component, templates);
            if (TryParseLoadGds(template?.RawCode) is { } source)
                sources[component] = source;
        }
        return sources;
    }

    /// <summary>Extracts the file and cell of a raw-code <c>nd.load_gds</c> call, or null.</summary>
    public static GdsCellSource? TryParseLoadGds(string? rawCode)
    {
        if (string.IsNullOrEmpty(rawCode))
            return null;
        var match = LoadGdsRegex.Match(rawCode);
        if (!match.Success)
            return null;
        var (path, cell) = (Unescape(match.Groups["path"].Value), Unescape(match.Groups["cell"].Value));
        if (path.Length == 0 || cell.Length == 0)
            return null;
        try
        {
            return new GdsCellSource(path, cell);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>
    /// Die outlines of an assembly, or the chip rectangle of a single-die design.
    /// </summary>
    private static IReadOnlyList<NativeGdsRectangle> DieOutlines(DesignCanvasViewModel canvas, IReadOnlyList<Component> components)
    {
        if (DieAssembly.IsAssembly(components))
        {
            return DieAssembly.DiesOf(components)
                .Select(DieAssembly.OutlineOf)
                .Select(o => new NativeGdsRectangle(o.X, o.Y, o.Width, o.Height))
                .ToList();
        }
        var width = canvas.ChipMaxX - canvas.ChipMinX;
        var height = canvas.ChipMaxY - canvas.ChipMinY;
        return width > 0 && height > 0
            ? new[] { new NativeGdsRectangle(canvas.ChipMinX, canvas.ChipMinY, width, height) }
            : Array.Empty<NativeGdsRectangle>();
    }

    /// <summary>Inverts the producer's Python string escaping (<c>\\</c> and <c>\"</c>).</summary>
    private static string Unescape(string escaped)
    {
        var sb = new StringBuilder(escaped.Length);
        for (var i = 0; i < escaped.Length; i++)
            sb.Append(escaped[i] == '\\' && i + 1 < escaped.Length ? escaped[++i] : escaped[i]);
        return sb.ToString();
    }
}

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

/// <summary>Where a component's real GDS cell lives: the file and the cell name its raw code loads.</summary>
/// <param name="GdsPath">Absolute path of the .gds file.</param>
/// <param name="CellName">Cell inside that file.</param>
public sealed record NativeGdsCellSource(string GdsPath, string CellName);

/// <summary>
/// Everything the native export needs, captured on the UI thread so the build itself can run
/// on a worker thread: the design input without embedded cells, plus the GDS source of every
/// component that has one.
/// </summary>
/// <param name="Input">Design input; its embedded cells are filled in by the export service.</param>
/// <param name="CellSources">Real-GDS sources by component.</param>
public sealed record NativeGdsSnapshot(
    NativeGdsDesignInput Input, IReadOnlyDictionary<Component, NativeGdsCellSource> CellSources);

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

    /// <summary>Captures the canvas state. Must run on the thread that owns the canvas.</summary>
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
        };
        return new NativeGdsSnapshot(input, ResolveCellSources(components, library));
    }

    /// <summary>The real-GDS source of every leaf component that has one.</summary>
    public static IReadOnlyDictionary<Component, NativeGdsCellSource> ResolveCellSources(
        IReadOnlyList<Component> components, IEnumerable<ComponentTemplate>? library)
    {
        var templates = library?.ToList() ?? new List<ComponentTemplate>();
        var sources = new Dictionary<Component, NativeGdsCellSource>();
        foreach (var component in NativeGdsLayoutBuilder.LeafComponents(components))
        {
            var template = InherentBackendClassifier.ResolveTemplate(component, templates);
            if (TryParseLoadGds(template?.RawCode) is { } source)
                sources[component] = source;
        }
        return sources;
    }

    /// <summary>Extracts the file and cell of a raw-code <c>nd.load_gds</c> call, or null.</summary>
    public static NativeGdsCellSource? TryParseLoadGds(string? rawCode)
    {
        if (string.IsNullOrEmpty(rawCode))
            return null;
        var match = LoadGdsRegex.Match(rawCode);
        if (!match.Success)
            return null;
        return new NativeGdsCellSource(Unescape(match.Groups["path"].Value), Unescape(match.Groups["cell"].Value));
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

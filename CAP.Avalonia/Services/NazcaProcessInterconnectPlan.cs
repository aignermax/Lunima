using System.Globalization;
using System.Text;
using CAP.Avalonia.Services.WaveguideCompanions;
using CAP_Core.Export.LayoutPlan;
using CAP_Core.Routing.InterconnectRouting;

namespace CAP.Avalonia.Services;

/// <summary>
/// The per-process interconnect table of one Nazca export. The global
/// <c>ic = Interconnect(width=WG_WIDTH, …)</c> from the user preferences stays the
/// fallback for connections whose pins carry no process stamps; every optical
/// connection or frozen path whose endpoint pins DO carry PDK width/layer stamps gets
/// an interconnect of its own cross-section (<c>ic_p1</c>, <c>ic_p2</c>, …), so each
/// chiplet's routed waveguides land on their own process' width, bend radius and GDS
/// layer. Deterministic: names follow the sorted cross-section keys, never canvas order.
/// <para>
/// Per-process routing only activates on a genuinely multi-process canvas — at least
/// two DISTINCT stamped width/layer stacks (<see cref="UsesPerProcessCrossSections"/>).
/// A single-process design has nothing to distinguish, so it keeps the legacy global
/// interconnect and exports byte-identically to before, preserving established GDS
/// round-trip geometry (the reason the demo/SiEPIC round-trip designs stay stable).
/// </para>
/// </summary>
internal sealed class NazcaProcessInterconnectPlan
{
    private const string LegacyName = "ic";

    private readonly record struct CrossSectionKey(double Width, double Radius, int? Layer);

    private readonly InterconnectSettings _settings;
    private readonly Dictionary<CrossSectionKey, string> _names = new();
    private readonly List<(CrossSectionKey Key, string Name)> _ordered = new();

    private NazcaProcessInterconnectPlan(InterconnectSettings settings) => _settings = settings;

    /// <summary>
    /// Names the distinct stamped cross-sections of the plan's optical connections and pinned
    /// frozen paths. Connections without process stamps and metal traces keep the legacy
    /// interconnect (or the metal emission).
    /// </summary>
    public static NazcaProcessInterconnectPlan Build(LayoutExportPlan layout, InterconnectSettings settings)
    {
        var plan = new NazcaProcessInterconnectPlan(settings) { UsesPerProcessCrossSections = layout.UsesPerProcessCrossSections };
        foreach (var route in layout.Connections)
        {
            if (route.IsMetal || route.Kind == LayoutConnectionKind.AnalysisTool)
                continue;
            if (route.Origin != LayoutConnectionOrigin.Connection && (route.Start == null || route.End == null))
                continue;
            plan.Register(route.ResolvedCrossSection, route.BendRadiusMicrometers);
        }
        plan.AssignNames();
        plan.Companions = NazcaCompanionXsectionPlan.Build(layout.Connections);
        return plan;
    }

    /// <summary>
    /// The companion-layer xsections (cladding / trench / keep-out bands) of this export;
    /// routed optical segments are drawn a second time through them.
    /// </summary>
    public NazcaCompanionXsectionPlan Companions { get; private set; } = NazcaCompanionXsectionPlan.Empty;

    /// <summary>
    /// True when the canvas carries at least two distinct stamped process stacks
    /// (width/layer) — only then do per-process interconnects and per-segment
    /// cross-section kwargs apply; a single-process canvas exports byte-identically
    /// to the legacy global-interconnect output.
    /// </summary>
    public bool UsesPerProcessCrossSections { get; private init; }

    /// <summary>The interconnect variable a planned route's pin-to-pin fallback routes through.</summary>
    public string InterconnectFor(LayoutConnectionPlan route) =>
        NameFor(route.ResolvedCrossSection, route.BendRadiusMicrometers);

    /// <summary>Appends the per-process interconnect definitions after the legacy one.</summary>
    public void AppendTo(StringBuilder sb)
    {
        if (!UsesPerProcessCrossSections || _ordered.Count == 0)
            return;

        sb.AppendLine("# Per-process interconnects: connections whose pins carry PDK stamps route");
        sb.AppendLine("# on their own process' cross-section (width/radius/layer), not the global one.");
        var ci = CultureInfo.InvariantCulture;
        foreach (var (key, name) in _ordered)
        {
            var width = key.Width.ToString("0.0###", ci);
            var radius = key.Radius.ToString("0.###", ci);
            var layer = key.Layer.HasValue
                ? $", layer={key.Layer.Value.ToString(ci)}"
                : string.Empty;
            sb.AppendLine($"{name} = Interconnect(width={width}, radius={radius}{layer})");
        }
        sb.AppendLine();
    }

    private void Register(LayoutCrossSection crossSection, double radiusMicrometers)
    {
        if (crossSection.IsBackendDefault)
            return;
        var key = KeyOf(crossSection, radiusMicrometers);
        if (!key.Equals(DefaultKey()))
            _names.TryAdd(key, string.Empty); // placeholder; names are assigned in AssignNames
    }

    private void AssignNames()
    {
        var index = 0;
        foreach (var key in _names.Keys
                     .OrderBy(k => k.Layer ?? -1)
                     .ThenBy(k => k.Width)
                     .ThenBy(k => k.Radius)
                     .ToList())
        {
            var name = $"ic_p{++index}";
            _names[key] = name;
            _ordered.Add((key, name));
        }
    }

    private string NameFor(LayoutCrossSection crossSection, double radiusMicrometers)
    {
        if (!UsesPerProcessCrossSections || crossSection.IsBackendDefault)
            return LegacyName;
        var key = KeyOf(crossSection, radiusMicrometers);
        return _names.TryGetValue(key, out var name) && name.Length > 0 ? name : LegacyName;
    }

    private CrossSectionKey KeyOf(LayoutCrossSection crossSection, double radiusMicrometers) =>
        new(
            crossSection.WidthMicrometers ?? _settings.WidthMicrometers,
            radiusMicrometers,
            crossSection.GdsLayer ?? _settings.GdsLayer);

    private CrossSectionKey DefaultKey() =>
        new(_settings.WidthMicrometers, _settings.BendRadiusMicrometers, _settings.GdsLayer);
}

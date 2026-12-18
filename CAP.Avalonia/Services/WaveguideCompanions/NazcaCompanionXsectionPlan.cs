using System.Globalization;
using System.Text;
using CAP_Core.Export.LayoutPlan;

namespace CAP.Avalonia.Services.WaveguideCompanions;

/// <summary>
/// The Nazca xsections that carry the process companion layers of one export. Every
/// distinct set of (layer, datatype, growx) bands becomes one xsection
/// (<c>nd.add_xsection</c> + <c>nd.add_layer2xsection(..., growx=…)</c>) — exactly Nazca's
/// model of a waveguide cross-section as a core plus layers grown beyond it — and every
/// routed optical segment is drawn a second time through that xsection, so the GDS carries
/// the bands along straights and arcs alike. Names follow the sorted band signatures, so
/// the script is deterministic regardless of canvas order.
/// </summary>
internal sealed class NazcaCompanionXsectionPlan
{
    private const string NamePrefix = "LUNIMA_WG_COMPANIONS_";

    private readonly SortedDictionary<string, IReadOnlyList<LayoutCompanionBand>> _bandsBySignature = new(StringComparer.Ordinal);
    private Dictionary<string, string> _nameBySignature = new(StringComparer.Ordinal);

    /// <summary>A plan that draws no companion layers.</summary>
    public static NazcaCompanionXsectionPlan Empty { get; } = new();

    /// <summary>True when no exported waveguide carries a companion layer.</summary>
    public bool IsEmpty => _bandsBySignature.Count == 0;

    /// <summary>
    /// Collects the companion bands of every planned route whose endpoints resolve to a process
    /// with companion layers (the layout plan leaves them empty for metal and missing pins).
    /// </summary>
    public static NazcaCompanionXsectionPlan Build(IEnumerable<LayoutConnectionPlan> routes)
    {
        var plan = new NazcaCompanionXsectionPlan();
        foreach (var route in routes)
        {
            var signature = SignatureOf(route.CompanionBands);
            if (signature != null)
                plan._bandsBySignature.TryAdd(signature, route.CompanionBands);
        }
        plan.AssignNames();
        return plan;
    }

    /// <summary>
    /// The xsection a route is drawn through a second time to emit its companion bands, or null
    /// when it draws none (metal, imported layer tag, or no bands in its process).
    /// </summary>
    public string? XsectionFor(LayoutConnectionPlan route)
    {
        if (!route.DrawsCompanions)
            return null;
        var signature = SignatureOf(route.CompanionBands);
        return signature != null && _nameBySignature.TryGetValue(signature, out var name) ? name : null;
    }

    /// <summary>Appends the xsection definitions; emits nothing for an empty plan.</summary>
    public void AppendDefinitions(StringBuilder sb)
    {
        if (IsEmpty)
            return;

        var ci = CultureInfo.InvariantCulture;
        sb.AppendLine("# Waveguide companion layers (process cladding / trench / keep-out bands):");
        sb.AppendLine("# Nazca xsections whose layers grow beyond the core by growx µm on each side.");
        foreach (var (signature, bands) in _bandsBySignature)
        {
            var name = _nameBySignature[signature];
            sb.AppendLine($"nd.add_xsection('{name}')");
            foreach (var band in bands)
            {
                sb.AppendLine(
                    $"nd.add_layer2xsection(xsection='{name}', layer=({band.Layer.Layer.ToString(ci)}, {band.Layer.DataType.ToString(ci)}), " +
                    $"growx={band.GrowMicrometers.ToString("0.0###", ci)})");
            }
        }
        sb.AppendLine();
    }

    private void AssignNames()
    {
        int index = 0;
        _nameBySignature = _bandsBySignature.Keys.ToDictionary(
            signature => signature, _ => NamePrefix + (++index).ToString(CultureInfo.InvariantCulture),
            StringComparer.Ordinal);
    }

    private static string? SignatureOf(IReadOnlyList<LayoutCompanionBand> bands)
    {
        if (bands.Count == 0)
            return null;
        var ci = CultureInfo.InvariantCulture;
        return string.Join("|", bands.Select(b =>
            $"{b.Layer.Layer.ToString(ci)}/{b.Layer.DataType.ToString(ci)}:{b.GrowMicrometers.ToString("0.0###", ci)}"));
    }
}

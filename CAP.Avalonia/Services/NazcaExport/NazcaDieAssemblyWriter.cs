using System.Globalization;
using System.Text;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Core;
using CAP.Avalonia.Services.LayoutPlan;
using CAP_Core.Export.LayoutPlan;
using CAP_Core.Routing.InterconnectRouting;
using CAP_Core.Routing.MetalRouting;
using static CAP.Avalonia.Services.NazcaExport.NazcaComponentPlacementWriter;
using static CAP.Avalonia.Services.NazcaExport.NazcaComponentStubWriter;
using static CAP.Avalonia.Services.NazcaExport.NazcaScriptEnvelope;

namespace CAP.Avalonia.Services.NazcaExport;

/// <summary>Builds die-local cells and places them under the assembly top cell without inter-die waveguides.</summary>
internal static class NazcaDieAssemblyWriter
{
    internal const int DieFrameLayer = 999;

    /// <summary>
    /// Exports a die assembly: every die as its own cell under one top cell, or — with
    /// <paramref name="onlyDie"/> — just that die as the top cell (the "one file per die" export).
    /// </summary>
    internal static string ExportAssembly(
        DesignCanvasViewModel canvas,
        InterconnectSettings interconnectSettings,
        ComponentGroup? onlyDie = null,
        MetalRoutingSpec? metalSpec = null,
        List<string>? skippedConnections = null,
        IEnumerable<ComponentTemplate>? library = null,
        List<string>? exportWarnings = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        var sb = new StringBuilder();
        var metal = metalSpec ?? MetalRoutingSpec.Default;
        // The plan is canvas-wide (it detects heterogeneous process stacks); geometry
        // dependencies, however, must belong to the selected fabrication die.
        var layout = LayoutExportPlanFactory.Build(canvas, new LayoutExportPlanFactory.Options(
            interconnectSettings, metal, Assembly: true, OnlyDie: onlyDie));
        var interconnectPlan = NazcaProcessInterconnectPlan.Build(layout, interconnectSettings);
        var members = onlyDie == null ? null : new HashSet<Component>(onlyDie.GetAllComponentsRecursive());
        Func<Component, bool> include = component => (members == null || members.Contains(component))
            && string.IsNullOrEmpty(component.GdsFactoryFunction);
        var rawCodePlan = NazcaRawCodeCellWriter.BuildPlan(canvas, include, library, exportWarnings);
        var wrapperPlan = NazcaPinLabelWrapperWriter.BuildPlan(canvas, include, rawCodePlan, library);

        AppendHeader(sb, interconnectSettings, metal);
        interconnectPlan.AppendTo(sb);
        interconnectPlan.Companions.AppendDefinitions(sb);
        AppendPdkComponentStubs(sb, canvas, include, rawCodePlan, wrapperPlan, false);
        NazcaRawCodeCellWriter.AppendCells(sb, rawCodePlan, CultureInfo.InvariantCulture);
        NazcaPinLabelWrapperWriter.AppendCells(sb, wrapperPlan);

        foreach (var die in layout.Dies)
            AppendDieFunctions(sb, layout, die, metal, interconnectPlan, rawCodePlan, wrapperPlan);

        if (onlyDie != null)
        {
            sb.AppendLine("def create_design():");
            sb.AppendLine("    design = create_die_0()");
        }
        else
        {
            AppendAssemblyTopCell(sb, canvas, layout.Dies);
        }
        skippedConnections?.AddRange(layout.SkippedConnections);
        AppendFooter(sb);
        return sb.ToString();
    }

    /// <summary>Python-safe cell name for a die ("Die 2" → "Die_2").</summary>
    internal static string DieCellName(ComponentGroup die) => LayoutExportPlanBuilder.DieCellName(die);

    private static void AppendDieFunctions(
        StringBuilder sb, LayoutExportPlan layout, LayoutDiePlan die, MetalRoutingSpec metal,
        NazcaProcessInterconnectPlan interconnectPlan, RawCodeExportPlan rawCodePlan, PinLabelWrapperPlan wrapperPlan)
    {
        var ci = CultureInfo.InvariantCulture;
        var index = die.Index;
        sb.AppendLine($"# Die '{die.Die.GroupName}' ({die.Die.ProcessBinding?.DisplayName ?? "no process"})");
        var componentNames = AppendComponents(sb, layout.Components.Where(c => c.DieIndex == index && !c.IsGdsFactoryOnly).ToList(),
            emitVerification: false, topCellName: die.ContentCellName, rawCodePlan: rawCodePlan, wrapperPlan: wrapperPlan,
            functionName: $"create_die_{index}_content");
        // Empty dies (including dies whose backend-only components were omitted) still
        // need a Python statement inside the content cell's with block.
        if (componentNames.Count == 0)
            sb.AppendLine("        pass");
        var metalStyle = metal.ToTraceStyle();
        foreach (var route in die.Connections)
            NazcaConnectionWriter.AppendRoute(sb, route, layout, metalStyle, componentNames, interconnectPlan);
        sb.AppendLine("    return design");
        sb.AppendLine();

        var outline = die.Outline;
        string w = outline.Width.ToString("F3", ci), h = outline.Height.ToString("F3", ci);
        sb.AppendLine($"def create_die_{index}():");
        sb.AppendLine($"    content = create_die_{index}_content()");
        sb.AppendLine($"    with nd.Cell(name='{die.CellName}') as die:");
        sb.AppendLine("        # Die-local coordinates: the die's lower-left corner is the cell origin.");
        sb.AppendLine($"        content.put({(-outline.X).ToString("F3", ci)}, {(outline.Y + outline.Height).ToString("F3", ci)}, 0)");
        sb.AppendLine($"        nd.Polygon(points=[(0, 0), ({w}, 0), ({w}, {h}), (0, {h})], layer=({DieFrameLayer}, 0)).put(0, 0)");
        sb.AppendLine("    return die");
        sb.AppendLine();
    }

    private static void AppendAssemblyTopCell(StringBuilder sb, DesignCanvasViewModel canvas, IReadOnlyList<LayoutDiePlan> dies)
    {
        var ci = CultureInfo.InvariantCulture;
        sb.AppendLine("def create_design():");
        sb.AppendLine("    with nd.Cell(name='ConnectAPIC_Design') as design:");
        sb.AppendLine("        # Assembly: every die placed where it sits on the carrier");
        foreach (var die in dies)
        {
            var outline = die.Outline;
            sb.AppendLine($"        create_die_{die.Index}().put({outline.X.ToString("F3", ci)}, {(-(outline.Y + outline.Height)).ToString("F3", ci)}, 0)");
        }
        foreach (var connection in canvas.Connections.Select(c => c.Connection).Where(c => c.IsCrossChipletFacetLink))
            sb.AppendLine("        # Cross-chiplet facet link (free-space edge coupling) - no waveguide exported");
    }
}

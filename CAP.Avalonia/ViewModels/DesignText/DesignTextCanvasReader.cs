using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.DesignText;
using CAP_Core.Routing.CrossingInsertion;

namespace CAP.Avalonia.ViewModels.DesignText;

/// <summary>The visible design level as design text, plus the live objects behind every name.</summary>
/// <param name="Document">The design text of the visible level.</param>
/// <param name="Components">Live component per instance name.</param>
/// <param name="Connections">Live connection view model per connection key.</param>
/// <param name="Notes">Comment lines saying what the text leaves out.</param>
public sealed record DesignTextCanvasState(
    DesignTextDocument Document,
    IReadOnlyDictionary<string, ComponentViewModel> Components,
    IReadOnlyDictionary<DesignTextConnectionKey, WaveguideConnectionViewModel> Connections,
    IReadOnlyList<string> Notes);

/// <summary>
/// Reads the visible design level (the root, or the group/die being edited) into design text.
/// Groups, dies and routing-placed crossings are not instances: wires through a crossing are
/// listed as the one wire the user drew; wires to a group's inner pins are left out.
/// Reads view-model state, so it runs on the UI thread; it is a cheap O(n) walk.
/// </summary>
public static class DesignTextCanvasReader
{
    /// <summary>Reads the canvas.</summary>
    public static DesignTextCanvasState Read(DesignCanvasViewModel canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        var listed = canvas.Components.Where(IsListed).ToList();
        var names = DesignTextNaming.Assign(listed.Select(c => c.Component.Identifier));
        var byName = new Dictionary<string, ComponentViewModel>(StringComparer.Ordinal);
        var nameOf = new Dictionary<Component, string>(ReferenceEqualityComparer.Instance);
        var instances = new List<DesignTextInstance>();
        for (var i = 0; i < listed.Count; i++)
        {
            byName[names[i]] = listed[i];
            nameOf[listed[i].Component] = names[i];
            instances.Add(ToInstance(names[i], listed[i]));
        }

        var (connections, views, skipped) = ReadConnections(canvas, nameOf);
        var notes = BuildNotes(canvas.Components.Count(c => c.Component is ComponentGroup), skipped);
        return new DesignTextCanvasState(new DesignTextDocument(instances, connections), byName, views, notes);
    }

    private static bool IsListed(ComponentViewModel vm) =>
        vm.Component is not ComponentGroup && !ChainCrossingMaintenance.IsTemporaryCrossing(vm.Component);

    private static DesignTextInstance ToInstance(string name, ComponentViewModel vm)
    {
        var component = vm.Component;
        var settings = component.GetAllSliders().ToDictionary(s => s.Number, s => s.Value);
        return new DesignTextInstance(name, vm.TemplateName ?? component.HumanReadableName ?? component.Identifier,
            vm.TemplatePdkSource, component.PhysicalX, component.PhysicalY,
            DesignTextDiff.Normalize(component.RotationDegrees), settings);
    }

    private static (List<DesignTextConnection>, Dictionary<DesignTextConnectionKey, WaveguideConnectionViewModel>, int) ReadConnections(
        DesignCanvasViewModel canvas, IReadOnlyDictionary<Component, string> nameOf)
    {
        var crossing = canvas.ConnectionManager.CrossingService;
        var connections = new List<DesignTextConnection>();
        var views = new Dictionary<DesignTextConnectionKey, WaveguideConnectionViewModel>();
        var skipped = 0;
        foreach (var view in canvas.Connections)
        {
            var wire = crossing?.ResolveToOriginal(view.Connection) ?? view.Connection;
            if (!nameOf.TryGetValue(wire.StartPin.ParentComponent, out var from)
                || !nameOf.TryGetValue(wire.EndPin.ParentComponent, out var to))
            {
                skipped++;
                continue;
            }
            var connection = ToConnection(wire, new DesignTextPort(from, wire.StartPin.Name), new DesignTextPort(to, wire.EndPin.Name));
            if (views.TryAdd(connection.Key, view))
                connections.Add(connection);
        }
        return (connections, views, skipped);
    }

    private static DesignTextConnection ToConnection(WaveguideConnection wire, DesignTextPort from, DesignTextPort to) =>
        new(from, to, wire.BendRadiusMicrometers, wire.IsRouteFrozen,
            wire.IsRouteFrozen ? Waypoints(wire) : Array.Empty<(double, double)>());

    private static IReadOnlyList<(double X, double Y)> Waypoints(WaveguideConnection wire)
    {
        var points = new List<(double X, double Y)>();
        foreach (var segment in wire.GetPathSegments())
        {
            Add(points, segment.StartPoint);
            Add(points, segment.EndPoint);
        }
        return points;
    }

    private static void Add(List<(double X, double Y)> points, (double X, double Y) point)
    {
        if (points.Count == 0 || !DesignTextDiff.Same(points[^1].X, point.X) || !DesignTextDiff.Same(points[^1].Y, point.Y))
            points.Add(point);
    }

    /// <summary>
    /// Comment lines for the text header. They stay English on purpose: the design text is a
    /// machine-facing source format (like the generated scripts), so its content must not depend
    /// on the UI language; the pane's own labels and messages are localized.
    /// </summary>
    private static IReadOnlyList<string> BuildNotes(int groups, int skippedConnections)
    {
        var notes = new List<string>();
        if (groups > 0)
            notes.Add($"{groups} group(s) or die(s) at this level are not listed; double-click one on the canvas to see its contents.");
        if (skippedConnections > 0)
            notes.Add($"{skippedConnections} connection(s) to pins inside groups are not listed.");
        return notes;
    }
}

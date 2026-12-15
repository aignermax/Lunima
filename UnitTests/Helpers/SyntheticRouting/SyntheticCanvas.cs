using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Core;
using CAP_Core.Routing;
using Shouldly;

namespace UnitTests.Helpers.SyntheticRouting;

/// <summary>
/// A canvas for building synthetic routing fixtures from Demo PDK parts: places parts with
/// stable identifiers, wires pins, routes, and groups parts the way a user would
/// (<see cref="CreateGroupCommand"/> freezes the routed internal wires).
/// </summary>
internal sealed class SyntheticCanvas
{
    private const string Pdk = "Demo PDK";
    private readonly List<ComponentTemplate> _templates;

    public SyntheticCanvas(double chipWidth, double chipHeight)
    {
        _templates = TestPdkLoader.LoadAllTemplates();
        Canvas = new DesignCanvasViewModel(new WaveguideRouter(),
            (router, manager, components, connections, document) =>
                new OfflineBakeRouting(router, manager, components, connections, document));
        Canvas.SetRootChipSize(chipWidth, chipHeight);
        Canvas.ChipMinX = 0;
        Canvas.ChipMinY = 0;
        Canvas.ChipMaxX = chipWidth;
        Canvas.ChipMaxY = chipHeight;
        Canvas.InitializeAStarRouting(0, 0, chipWidth, chipHeight);
    }

    /// <summary>The canvas the fixture is built on.</summary>
    public DesignCanvasViewModel Canvas { get; }

    /// <summary>All PDK templates the fixture parts and crossings come from.</summary>
    public IReadOnlyList<ComponentTemplate> Templates => _templates;

    /// <summary>Places a Demo PDK part with its top-left corner at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public Component Place(string templateName, string identifier, double x, double y)
    {
        var template = _templates.First(t => t.PdkSource == Pdk && t.Name == templateName);
        var component = ComponentTemplates.CreateFromTemplate(template, x, y);
        component.Identifier = identifier;
        Canvas.AddComponent(component, template.Name, template.PdkSource);
        return component;
    }

    /// <summary>Wires pin <paramref name="fromPin"/> of <paramref name="from"/> to pin <paramref name="toPin"/> of <paramref name="to"/>.</summary>
    public void Wire(Component from, string fromPin, Component to, string toPin) =>
        Canvas.ConnectPins(Pin(from, fromPin), Pin(to, toPin)).ShouldNotBeNull($"{from.Identifier}.{fromPin} → {to.Identifier}.{toPin}");

    /// <summary>Groups the given top-level items under <paramref name="name"/>.</summary>
    public ComponentGroup Group(string name, IEnumerable<Component> members)
    {
        var set = members.ToHashSet();
        var vms = Canvas.Components.Where(vm => set.Contains(vm.Component)).ToList();
        vms.Count.ShouldBe(set.Count, $"every member of '{name}' must be a top-level item");
        new CreateGroupCommand(Canvas, vms, name).Execute();
        return Canvas.Components.Select(vm => vm.Component).OfType<ComponentGroup>().Single(g => g.GroupName == name);
    }

    /// <summary>A physical pin by name.</summary>
    public static PhysicalPin Pin(Component component, string name) =>
        component.PhysicalPins.Single(p => p.Name == name);
}

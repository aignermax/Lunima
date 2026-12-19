using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.DesignText;

namespace CAP.Avalonia.ViewModels.DesignText;

internal sealed partial class DesignTextEditPlanner
{
    private const string NameRule = "name (letters, digits and _)";

    /// <summary>
    /// A new instance: template from the library, process placement rules, quarter-turn rotation,
    /// free space at the exact position and valid parameters. The component is created up front
    /// (named after the instance) so later connections can refer to its pins.
    /// </summary>
    private void PlanPlace(DesignTextInstance instance)
    {
        if (CheckPlaceable(instance) is not { } template
            || QuarterTurnsBetween(0, instance.Rotation, instance.PlacementLine) is not int turns
            || !HasRoom(instance, template, turns)
            || !SettingsFitTemplate(instance, template))
        {
            _unresolved.Add(instance.Name);
            return;
        }
        _pinNames[instance.Name] = template.PinDefinitions.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        if (_dryRun)
            return;
        var command = PlaceComponentCommand.CreateExact(_canvas, template, instance.X, instance.Y, turns);
        var component = command.PlacedComponent!;
        component.Identifier = instance.Name;
        foreach (var (number, value) in instance.Settings)
            component.GetSlider(number)!.Value = value;
        _components[instance.Name] = component;
        _steps.Add(command);
    }

    private readonly HashSet<string> _unresolved = new(StringComparer.Ordinal);

    private ComponentTemplate? CheckPlaceable(DesignTextInstance instance)
    {
        if (!DesignTextNaming.IsValidName(instance.Name))
            return Fail(instance.Line, DesignTextMessages.Expected, NameRule);
        if (_canvas.Dies.IsAssemblyRoot)
            return Fail(instance.Line, DesignTextMessages.AssemblyRoot);
        var template = _templates.FirstOrDefault(t => t.Name == instance.Component
            && (instance.Pdk == null || string.Equals(t.PdkSource, instance.Pdk, StringComparison.Ordinal)));
        if (template == null)
            return Fail(instance.Line, DesignTextMessages.UnknownTemplate, instance.Component, instance.Pdk ?? "");
        var (allowed, reason) = _canvas.Dies.ActiveDie is { } die
            ? _placement.CheckPlacementOnDie(template.PdkSource, die)
            : _placement.CheckPlacementAt(template.PdkSource, _canvas.CurrentEditGroup);
        return allowed ? template : Fail(instance.Line, DesignTextMessages.PlacementRefused, instance.Name, reason ?? "");
    }

    private bool HasRoom(DesignTextInstance instance, ComponentTemplate template, int turns)
    {
        var (width, height) = turns % 2 == 1
            ? (template.HeightMicrometers, template.WidthMicrometers)
            : (template.WidthMicrometers, template.HeightMicrometers);
        if (_canvas.CanPlaceComponent(instance.X, instance.Y, width, height))
            return true;
        Error(instance.PlacementLine, DesignTextMessages.NoRoom, instance.Name);
        return false;
    }

    private bool SettingsFitTemplate(DesignTextInstance instance, ComponentTemplate template)
    {
        var ok = true;
        foreach (var (number, value) in instance.Settings)
        {
            var range = SliderRange(template, number);
            if (range == null)
                Error(instance.Line, DesignTextMessages.UnknownSlider, instance.Name, number);
            else if (value < range.Value.Min || value > range.Value.Max)
                Error(instance.Line, DesignTextMessages.SliderRange, instance.Name, value, range.Value.Min, range.Value.Max);
            else
                continue;
            ok = false;
        }
        return ok;
    }

    private static (double Min, double Max)? SliderRange(ComponentTemplate template, int number)
    {
        if (template.SliderDefinitions.FirstOrDefault(d => d.Number == number) is { } definition)
            return (definition.Min, definition.Max);
        return template.SliderDefinitions.Count == 0 && template.HasSlider && number == 0
            ? (template.SliderMin, template.SliderMax)
            : null;
    }

    private ComponentTemplate? Fail(int line, string key, params object[] args)
    {
        Error(line, key, args);
        return null;
    }
}

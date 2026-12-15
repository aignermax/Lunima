using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.ViewModels.Panels.DesignModels;

/// <summary>
/// Template names and PDK sources of many components at once, answering exactly as
/// <see cref="ComponentTemplateResolver"/> does, with its linear searches replaced by tables built
/// once. Valid while the placed instances and the library stay unchanged, i.e. within one
/// synchronous capture of a design: hundreds of groups otherwise rescan the library per child.
/// </summary>
public sealed class ComponentTemplateLookup
{
    private readonly Dictionary<Component, ComponentViewModel> _instances = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<string> _templateNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ComponentTemplate> _byNazcaFunction = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ComponentTemplate> _byGdsFactoryFunction = new(StringComparer.Ordinal);

    /// <summary>Builds the tables; the first instance or template wins, as with a linear search.</summary>
    public ComponentTemplateLookup(IEnumerable<ComponentViewModel> instances, IEnumerable<ComponentTemplate> library)
    {
        foreach (var instance in instances)
            _instances.TryAdd(instance.Component, instance);
        foreach (var template in library)
        {
            _templateNames.Add(template.Name);
            _byNazcaFunction.TryAdd(ComponentPdkSourceResolver.NazcaFunctionOf(template), template);
            if (template.GdsFactoryFunction != null)
                _byGdsFactoryFunction.TryAdd(template.GdsFactoryFunction, template);
        }
    }

    /// <summary>Same result as <see cref="ComponentTemplateResolver.Name"/>.</summary>
    public string Name(Component component)
    {
        if (_instances.TryGetValue(component, out var instance) && instance.TemplateName != null)
            return instance.TemplateName;
        if (!string.IsNullOrEmpty(component.TemplateName) && _templateNames.Contains(component.TemplateName))
            return component.TemplateName;
        var nazcaFunction = component.NazcaFunctionName;
        if (!string.IsNullOrEmpty(nazcaFunction) && _byNazcaFunction.TryGetValue(nazcaFunction, out var match))
            return match.Name;
        return component.Identifier;
    }

    /// <summary>Same result as <see cref="ComponentTemplateResolver.PdkSource"/>.</summary>
    public string? PdkSource(Component component)
    {
        if (!string.IsNullOrEmpty(component.GdsFactoryFunction)
            && _byGdsFactoryFunction.TryGetValue(component.GdsFactoryFunction, out var gdsFactoryTemplate))
            return gdsFactoryTemplate.PdkSource;
        var nazcaFunction = component.NazcaFunctionName;
        if (string.IsNullOrEmpty(nazcaFunction))
            return null;
        return _byNazcaFunction.TryGetValue(nazcaFunction, out var match) ? match.PdkSource : null;
    }
}

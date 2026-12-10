using CAP_Core.Components.Core;

namespace CAP_Core.LightCalculation;

/// <summary>
/// Collects declared gain elements for <see cref="TransitiveClosureContext.DeclaredFieldGainByInstance"/>.
/// A component with an amplifier description declares its field gain sqrt(G0); a group
/// declares the product over the amplifiers it contains (its closed matrix may amplify
/// that much). Passive components and groups without amplifiers declare nothing.
/// </summary>
public static class DeclaredGainCollector
{
    /// <summary>Field gain the component may show, or null when it is passive.</summary>
    public static double? DeclaredFieldGain(Component component)
    {
        ArgumentNullException.ThrowIfNull(component);
        if (component.Amplifier is { } amplifier)
            return amplifier.MaxFieldGain;
        if (component is not ComponentGroup group)
            return null;
        double product = 1.0;
        bool any = false;
        foreach (var child in group.ChildComponents)
        {
            if (DeclaredFieldGain(child) is not { } gain) continue;
            product *= gain;
            any = true;
        }
        return any ? product : null;
    }

    /// <summary>Adds the component's declaration under its instance id, when it declares gain.</summary>
    public static void Add(Component component, IDictionary<Guid, double> declared)
    {
        ArgumentNullException.ThrowIfNull(declared);
        if (DeclaredFieldGain(component) is { } gain)
            declared[component.Id] = gain;
    }
}
